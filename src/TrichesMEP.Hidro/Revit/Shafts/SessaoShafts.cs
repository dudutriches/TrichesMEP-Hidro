using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Events;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.Shafts;
using TrichesMEP.Hidro.Janelas;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.Shafts
{
    /// <summary>A janela do Analisar Shafts, ao lado da planta e sem bloquear o Revit. Ela só enfileira o que o usuário pede: o
    /// que toca o Revit roda no Execute do evento, quando nenhum comando está ativo. Uma sessão por vez.</summary>
    internal sealed class SessaoShafts : IDisposable
    {
        // Criados uma vez e nunca liberados: liberar o evento dentro do Execute derrubava o Revit.
        private static readonly Tratador _tratador = new Tratador();
        private static ExternalEvent _evento;
        private static SessaoShafts _atual;

        private readonly UIApplication _app;
        private readonly Document _doc;
        private readonly EstadoDeShafts _estado = new EstadoDeShafts();
        private readonly JanelaShafts _janela;
        private readonly EscolhaNaVista _escolha;
        private readonly PedidoDaSessao _pedidos;
        private readonly CalculoDeShafts _calculo;
        private readonly InsercaoPelaJanela _insercao;
        private readonly DispatcherTimer _espera = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        private readonly Queue<AcaoDaJanelaShafts> _fila = new Queue<AcaoDaJanelaShafts>();
        private PreviaShafts _previa;
        private LocalAnalisado _local; // o da linha escolhida na janela
        private bool _previaPendente, _instruindo, _fechando, _descartada;

        private SessaoShafts(UIApplication app, UIDocument ui, ViewPlan planta)
        {
            _app = app; _doc = ui.Document;
            _janela = new JanelaShafts(app.MainWindowHandle, _estado);
            _escolha = new EscolhaNaVista(ui, _janela);
            _pedidos = new PedidoDaSessao(_doc, planta.Id, _janela, _escolha);
            _calculo = new CalculoDeShafts(_janela, _estado);
            _insercao = new InsercaoPelaJanela(_doc, _janela, _estado, _pedidos);
            _espera.Tick += (_, __) => Proteger(() => { _espera.Stop(); Instruir("Termine o comando ativo no Revit."); });
            _janela.Pedido += acao => Proteger(() => Pedir(acao));
            _janela.Selecionado += local => Proteger(() => Selecionar(local));
        }

        internal static void Iniciar(UIApplication app)
        {
            UIDocument ui = app.ActiveUIDocument;
            ViewPlan planta = PreviaRamal.PlantaDePiso(ui?.ActiveGraphicalView);
            if (planta == null || ui.Document.IsFamilyDocument || ui.Document.IsReadOnly)
                throw new InvalidOperationException("Abra uma planta de piso de um projeto editável e tente de novo.");
            EncerrarSeAtiva();
            SessaoImplantacao.EncerrarSeAtiva(devolverSelecao: false);
            SessaoTracadoRamal.EncerrarSeAtiva();
            _evento = _evento ?? ExternalEvent.Create(_tratador);
            var sessao = new SessaoShafts(app, ui, planta);
            _atual = sessao;
            try { sessao.Abrir(ui); }
            catch { sessao.Dispose(); throw; }
        }

        /// <summary>Falso sem sessão no documento ativo. Com o Fechar já pedido, a próxima abre no lugar dela.</summary>
        internal static bool MostrarSeAtiva()
        {
            if (_atual == null || _atual._fechando || !_atual.ContextoAtual()) return false;
            _atual._janela.Show();
            _atual._janela.Activate();
            return true;
        }

        internal static void EncerrarSeAtiva() => _atual?.Encerrar("outro comando do Hidro");

        private void Abrir(UIDocument ui)
        {
            var relogio = Stopwatch.StartNew();
            _app.ViewActivated += VistaAtivada;
            _app.Application.DocumentChanged += DocumentoAlterado;
            _app.Application.DocumentClosing += DocumentoFechando;
            _pedidos.Abrir();
            _previa = new PreviaShafts(ui);
            _janela.Show();
            Log.Info($"Analisar Shafts: aberto em {relogio.ElapsedMilliseconds} ms.");
        }

        private bool ContextoAtual() => _doc.IsValidObject && _app.ActiveUIDocument?.Document.Equals(_doc) == true;

        // Na thread da janela, sem tocar no Revit.
        private void Pedir(AcaoDaJanelaShafts acao)
        {
            if (_fechando || _descartada) return;
            if (acao == AcaoDaJanelaShafts.CancelarCalculo) { _calculo.Cancelar(); return; }
            if (acao == AcaoDaJanelaShafts.Fechar) { _fechando = true; _calculo.Cancelar(); }
            else if (!_fila.Contains(acao)) _fila.Enqueue(acao);
            Acordar();
        }

        private void Selecionar(LocalAnalisado local)
        {
            if (_fechando || _descartada) return;
            _local = local;
            _previaPendente = true;
            if (local == null) _evento.Raise(); // para só apagar, não vale pedir ao usuário que termine o comando
            else Acordar();
        }

        private void Acordar()
        {
            if (_evento.Raise() is ExternalEventRequest.Accepted or ExternalEventRequest.Pending) _espera.Start();
            // Negado o Fechar, o comando mostra a janela de novo, com a frase. O que ficasse na fila rodaria no próximo pedido.
            else { _fechando = false; _fila.Clear(); Dizer("O Revit não aceitou o pedido. Tente de novo."); }
        }

        private void Dizer(string texto) { _instruindo = false; _janela.MostrarMensagem(texto); }

        // Some quando o Revit atende. As pendências da leitura voltam, salvo com resultado, que já as mostra; a recusa, não.
        private void Instruir(string texto) { Dizer(texto); _instruindo = true; }

        private void Atender()
        {
            _espera.Stop();
            if (_instruindo) { Dizer(null); if (_estado.Fase != FaseDaAnalise.ComResultado) _pedidos.MostrarPendencias(); }
            if (_fechando) { Encerrar("fechado pelo usuário"); return; }
            if (!ContextoAtual()) { Encerrar("o documento da sessão não é o ativo"); return; }
            while (!_descartada && _fila.Count > 0)
            {
                AcaoDaJanelaShafts acao = _fila.Dequeue();
                if (!Tentar(() => Fazer(acao))) _fila.Clear(); // o resto foi pedido antes de a recusa aparecer
            }
            if (!_descartada && _previaPendente) Tentar(MostrarPrevia);
        }

        /// <summary>Falso na recusa, na falha e no que o usuário cancelou: a leitura ou a pergunta antes de inserir.</summary>
        private bool Tentar(Action acao)
        {
            string texto = null;
            try { acao(); return true; }
            catch (OperationCanceledException) { Log.Info("Analisar Shafts: cancelado pelo usuário."); }
            catch (InvalidOperationException recusa)
            {
                Log.Info("Analisar Shafts: recusado: " + TextoDeShafts.ParaOLog(recusa.Message));
                texto = recusa.Message;
            }
            catch (Exception ex)
            {
                Log.Erro("Analisar Shafts: a ação falhou.", ex);
                texto = $"O comando falhou: {TextoDeShafts.PrimeiraLinha(ex).TrimEnd('.')}. Confira o modelo: se algo mudou, desfaça com " +
                    "Ctrl+Z.";
            }
            if (!_descartada) { Dizer(texto); _janela.MostrarEstado(); }
            return false;
        }

        private void Fazer(AcaoDaJanelaShafts acao)
        {
            if (!_estado.PodeAnalisar) return; // pedida antes de o cálculo em curso começar
            switch (acao)
            {
                case AcaoDaJanelaShafts.LerAlturas: _pedidos.Ler(); break;
                case AcaoDaJanelaShafts.Analisar: Analisar(); break;
                case AcaoDaJanelaShafts.Refinar: Refinar(buscar: false); break;
                case AcaoDaJanelaShafts.BuscarAlternativas: Refinar(buscar: true); break;
                case AcaoDaJanelaShafts.MeuPonto: if (Escolher(acao)) Analisar(); break;
                case AcaoDaJanelaShafts.Inserir: _insercao.Inserir(); break;
                case AcaoDaJanelaShafts.LevarParaATransicao: LevarParaATransicao(); break;
                case AcaoDaJanelaShafts.VoltarAoTipo: VoltarAoTipo(); break;
                default: Escolher(acao); break;
            }
        }

        private bool Escolher(AcaoDaJanelaShafts acao)
        {
            // Trocar de documento no meio da escolha encerra a sessão.
            if (!_escolha.Fazer(acao) || _descartada) return false;
            _estado.Mudou();
            _pedidos.MostrarEscolhas();
            return true;
        }

        private void Analisar()
        {
            // Se este cálculo for cancelado, a lista de antes volta: ela só vale para inserir com a mesma leitura.
            if (!_pedidos.AindaVale()) _estado.Mudou();
            var (conta, prumadas, analisado, abaixo, plantas) = _pedidos.Montar();
            if (conta == null) return; // a janela já diz o que falta
            _calculo.Iniciar(conta, resultado =>
            {
                if (_escolha.Transicao == null) GuardarTipo(null); // é outro estudo
                _insercao.Analise = new Analise(prumadas, resultado, analisado, abaixo, plantas);
            });
        }

        private void GuardarTipo(EstudoDoTipo tipo)
        {
            _insercao.Tipo = tipo;
            _janela.OferecerVolta(tipo != null);
        }

        private void Refinar(bool buscar)
        {
            var analise = _insercao.Analise;
            bool? disponivel = buscar ? analise?.Resultado.PodeBuscarAlternativas : analise?.Resultado.PodeRefinar;
            if (!_estado.PodeInserir || disponivel != true || !_insercao.ConferirAnalise())
            {
                _estado.Mudou();
                throw new InvalidOperationException(TextoDeShafts.AnaliseDesatualizada);
            }
            _calculo.Refinar(analise.Resultado, buscar, propostas =>
            {
                if (_fechando || _descartada || _insercao.Analise != analise) return;
                var janela = new JanelaDeRefinamento(propostas, analise.Resultado, buscar) { Owner = _janela };
                if (janela.ShowDialog() != true || !_estado.PodeInserir || _insercao.Analise != analise) return;
                _insercao.Analise = analise.Com(janela.Escolhido);
                Log.Info($"Analisar Shafts: {janela.Escolhido.AlteracoesAceitas.Count} de {propostas.Alteracoes.Count} propostas aceitas.");
                int marcados = _janela.Marcados.Count;
                _janela.AtualizarResultado(janela.Escolhido, _janela.Marcados);
                Dizer(TextoDeShafts.DoPlanoAtualizado(semMarca: marcados - _janela.Marcados.Count));
            });
        }

        private void LevarParaATransicao()
        {
            var lugar = _janela.LugarParaTransicao ?? throw new InvalidOperationException(
                "A linha selecionada mudou. Confira a seleção e clique de novo em Levar para a transição.");
            var plantas = _insercao.Analise.Plantas.Select(id => id.IntegerValue).ToList();
            // De uma transição para a seguinte, a volta continua sendo ao tipo.
            var tipo = _escolha.Transicao != null ? _insercao.Tipo : new EstudoDoTipo(_janela, _escolha, _insercao.Analise, _pedidos.Guardar());
            string mensagem = TransicaoDoShaft.Levar(_estado, _janela, _escolha, lugar, plantas, _insercao.ConferirAnalise);
            _insercao.Analise = null;
            GuardarTipo(tipo);
            _pedidos.MostrarEscolhas();
            Dizer(mensagem);
        }

        private void VoltarAoTipo()
        {
            if (!(_insercao.Tipo is EstudoDoTipo tipo)) return; // o segundo clique
            _insercao.Analise = tipo.Devolver();
            GuardarTipo(null);
            _pedidos.MostrarEscolhas();
            Dizer(tipo.Inseridos);
            Log.Info($"Analisar Shafts: de volta ao tipo, {(_estado.PodeInserir ? "com a análise valendo" : "desatualizado")}.");
        }

        private void MostrarPrevia()
        {
            _previaPendente = false;
            ElementId nivel = PreviaRamal.PlantaDePiso(_app.ActiveUIDocument.ActiveGraphicalView)?.GenLevel?.Id;
            PrumadaNaPlanta naPlanta = _local == null ? null : LocalNaPlanta.De(nivel, _local, _insercao.Analise);
            if (naPlanta != null) { _previa.Mostrar(naPlanta); return; }
            _previa.Ocultar();
            if (_local != null) Instruir(LocalNaPlanta.OndeVer(_local, _insercao.Analise, id => _doc.GetElement(id)?.Name));
        }

        private void VistaAtivada(object sender, ViewActivatedEventArgs e) => Proteger(() =>
        {
            if (e.Status != RevitAPIEventStatus.Succeeded) return;
            if (!ContextoAtual()) { Encerrar("outro documento ativado"); return; }
            if (_local == null) return;
            // O Execute apaga a prévia da vista de antes e, na planta de um dos níveis, a desenha na nova.
            _previaPendente = true;
            _evento.Raise();
        });

        private void DocumentoAlterado(object sender, DocumentChangedEventArgs e) => Proteger(() =>
        {
            if (_insercao.Inserindo || !e.GetDocument().Equals(_doc)) return;
            _estado.Mudou();
            if (_insercao.Tipo != null) _insercao.Tipo.Desatualizado = true;
            _pedidos.Esquecer(); // também mostra o estado
        });

        private void DocumentoFechando(object sender, DocumentClosingEventArgs e) =>
            Proteger(() => { if (e.Document.Equals(_doc)) Encerrar("documento fechado"); });

        // Uma exceção que saísse daqui subiria para o Revit.
        private static void Proteger(Action acao, string falha = "falha num evento do Revit ou da janela")
        {
            try { acao(); }
            catch (Exception ex) { Log.Erro($"Analisar Shafts: {falha}.", ex); }
        }

        public void Dispose() => Encerrar("a abertura falhou");

        private void Encerrar(string motivo)
        {
            if (_descartada) return;
            _descartada = true;
            _estado.Encerrar();
            void Limpar(Action acao) => Proteger(acao, "falha ao encerrar a sessão");
            Limpar(_espera.Stop);
            Limpar(_calculo.Encerrar);
            Limpar(() => _app.ViewActivated -= VistaAtivada);
            Limpar(() => _app.Application.DocumentChanged -= DocumentoAlterado);
            Limpar(() => _app.Application.DocumentClosing -= DocumentoFechando);
            Limpar(() => _previa?.Dispose());
            Limpar(_janela.Encerrar);
            if (ReferenceEquals(_atual, this)) _atual = null;
            Log.Info($"Analisar Shafts: encerrado: {motivo}.");
        }

        private sealed class Tratador : IExternalEventHandler
        {
            public string GetName() => "TrichesMEP Hidro: Analisar Shafts";
            public void Execute(UIApplication app) => Proteger(() => _atual?.Atender(), "falha ao atender a janela");
        }
    }
}
