using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.Shafts;
using TrichesMEP.Hidro.Janelas;

namespace TrichesMEP.Hidro.Revit.Shafts
{
    /// <summary>Lê o modelo, mostra na janela o que leu e monta o pedido da análise. Uma leitura serve enquanto o modelo e os papéis
    /// forem os mesmos e os níveis estiverem entre os lidos; tubos, regiões e shafts são relidos a cada pedido. Só roda no contexto da
    /// API.</summary>
    internal sealed class PedidoDaSessao
    {
        private readonly Document _doc;
        private readonly ElementId _planta;
        private readonly JanelaShafts _janela;
        private readonly EscolhaNaVista _escolha;
        private readonly List<string> _saidas = new List<string>(); // das escolhas, até a análise que as leva nos avisos
        private IReadOnlyList<FonteDoModelo> _fontes;
        private IReadOnlyList<PapelDaFonte> _sugeridos;
        // Quem é pavimento com cada escolha de papéis. Nula depois de o modelo ou as fontes mudarem: os pisos são lidos de novo.
        private Func<IReadOnlyDictionary<string, PapelDaFonte>, IReadOnlyCollection<int>> _contados;
        private LeituraDaSessao _leitura; // nula antes da primeira, na cancelada e depois de o modelo mudar
        private LeituraDaSessao _doPedido; // a do último pedido montado
        private SessaoDeTransicoes _transicoes;

        /// <param name="planta">A planta em que a sessão abriu: a fase de toda leitura é a dela.</param>
        internal PedidoDaSessao(Document doc, ElementId planta, JanelaShafts janela, EscolhaNaVista escolha)
        {
            _doc = doc; _planta = planta; _janela = janela; _escolha = escolha;
        }

        private ViewPlan Planta => _doc.GetElement(_planta) as ViewPlan ?? throw new InvalidOperationException(
            "A planta em que o Analisar Shafts abriu foi apagada. Feche a janela e abra a ferramenta em outra planta.");

        /// <summary>A da planta da sessão, qualquer que seja a vista da frente.</summary>
        internal ElementId Fase => Planta.get_Parameter(BuiltInParameter.VIEW_PHASE)?.AsElementId();

        /// <summary>Quem os tubos escolhidos atendem. Mudar a escolha desatualiza a análise, e só a que vale é inserida.</summary>
        internal IdentidadeDoShaft Atende => _escolha.Atende;

        private EscolhasDoUsuario Escolhas =>
            _janela.Escolhas ?? throw new InvalidOperationException(_janela.MotivoParaNaoAnalisar);

        /// <summary>Mostra os níveis e as fontes, com os papéis sugeridos. Não lê geometria.</summary>
        internal void Abrir()
        {
            ViewPlan planta = Planta;
            MostrarFontes(FontesDoModelo.Ler(_doc, planta));
            MostrarPavimentos(_fontes);
            List<int?> pavimentos = _contados(_fontes.Zip(_sugeridos, (fonte, papel) => (fonte.Id, Papel: papel))
                .ToDictionary(par => par.Id, par => par.Papel)).Select(id => (int?)id).ToList();
            int daVista = pavimentos.IndexOf(planta.GenLevel.Id.IntegerValue);
            MostrarNiveis(Niveis(), planta.GenLevel.Id.IntegerValue, pavimentos.ElementAtOrDefault(daVista + 1),
                pavimentos.ElementAtOrDefault(daVista - 1));
        }

        /// <summary>Lê o que mudou desde a última leitura e mostra na janela as alturas lidas e as escolhas.</summary>
        internal void Ler()
        {
            EscolhasDoUsuario pedidas = Escolhas;
            var niveis = NiveisEscolhidos(pedidas);
            IReadOnlyList<(FonteDoModelo Fonte, PapelDaFonte Papel)> fontes = Fontes();
            MostrarPavimentos(fontes.Select(par => par.Fonte).ToList());
            EscolhasDoUsuario escolhas = Escolhas; // com os níveis e os pavimentos de agora
            // O pavimento da saída pode não existir mais. Sem ela, a análise seria outra, que o usuário não pediu.
            if (pedidas.Saida != null && escolhas.Saida == null) throw new InvalidOperationException(NiveisEFontes.SaidaPerdida);
            List<Level> maisAbaixo = CaminhoDaSessao.MaisAbaixo(escolhas.Conferidos, escolhas.PavimentoDaSaida)
                .Select(id => (Level)_doc.GetElement(new ElementId(id))).ToList();
            IReadOnlyList<(Level Nivel, Level Acima)> pavimentos = LeituraDaSessao.DaAnalise(niveis, maisAbaixo);
            if (_leitura == null || !_leitura.Serve(pavimentos, fontes))
            {
                EsquecerLeitura(); // cancelada, não sobra nenhuma
                _leitura = LerDoModelo(niveis, pavimentos, fontes);
            }
            _leitura = _leitura.Para(niveis).AteASaida(escolhas.Saida, maisAbaixo);
            _janela.MostrarAlturas(_leitura.AlturasDoAnalisado, _leitura.AlturasDoAbaixo);
            MostrarEscolhas();
        }

        /// <summary>O pedido com o que está escolhido agora, e os níveis dele, como em <see cref="Analise"/>. Nulo quando falta algo: a
        /// janela diz o quê.</summary>
        internal (Func<IProgress<double>, CancellationToken, ResultadoDaAnalise> Conta, IReadOnlyList<PrumadaDeEntrada> Prumadas,
            ElementId Analisado, ElementId Abaixo, IReadOnlyList<ElementId> Plantas) Montar()
        {
            Ler();
            // Vale a altura lida, e não a de um resultado, que já conta a digitada.
            if (_janela.MotivoParaNaoAnalisar is string motivo)
            {
                Log.Info("Analisar Shafts: não analisado: " + motivo);
                return default;
            }
            EscolhasDoUsuario escolhas = Escolhas;
            var (prumadas, avisosDasPrumadas) =
                _escolha.Prumadas(_leitura.Acima.ProjectElevation, escolhas.DeclividadePercentual);
            IReadOnlyList<RegiaoEmPlanta> semTubo = _escolha.Regioes(PapelDaRegiao.SemTubo);
            var (descida, avisosDaDescida) = _leitura.Saida == null ? (null, new string[0]) :
                CaminhoDaSessao.Montar(_leitura.Saida, _leitura.Atravessados, _escolha.PorPlanta(PapelDaRegiao.SemShaft), semTubo,
                    DoPredio(escolhas));
            var existentes = FamiliaShaft.Existentes(_doc, _leitura.Analisado);
            var avisos = _leitura.Avisos.Concat(avisosDasPrumadas).Concat(avisosDaDescida).Concat(_saidas).ToList();
            // Só o pedido do Core vai para a outra thread. A escolha na vista e a leitura do modelo terminam aqui.
            Func<IProgress<double>, CancellationToken, ResultadoDaAnalise> conta;
            if (prumadas.Count == 0)
            {
                var clicados = _escolha.Aparelhos(_leitura.Analisado.Id);
                PedidoPorAparelho pedido;
                try
                {
                    pedido = new PedidoPorAparelho(descida, clicados, escolhas.LarguraDigitadaMm, escolhas.ProfundidadeDigitadaMm,
                        escolhas.TubosDeEsgoto, escolhas.TubosDePluvial, existentes, _escolha.MeusPontos, escolhas.AlturasDoAnalisado,
                        _leitura.Pendencias, avisos);
                }
                catch (ArgumentException recusa) { throw new InvalidOperationException(recusa.Message, recusa); }
                if (_janela.PlanejarTransicoes)
                {
                    // A primeira planta é o tipo. Só dados do núcleo seguem para a tarefa em segundo plano.
                    var porNivel = _leitura.Atravessados.Skip(1).Select(p =>
                        FamiliaShaft.Existentes(_doc, (Level)_doc.GetElement(new ElementId(p.Id)))).ToList();
                    var sessao = _transicoes ??= new SessaoDeTransicoes();
                    conta = (progresso, cancelar) => sessao.Planejar(pedido, porNivel,
                        escolhas.DeclividadePercentual, escolhas.DescidaDaCurvaMm, progresso, cancelar);
                }
                else conta = (progresso, cancelar) => AnalisePorAparelho.Executar(pedido, progresso, cancelar);
            }
            else
            {
                // Na descida, a região e a vaga de cada pavimento já estão no dele.
                IEnumerable<RegiaoEmPlanta> semShaft = descida == null ? _escolha.Regioes(PapelDaRegiao.SemShaft).Concat(Vagas())
                    : descida.Analisado.AreasSemShaft.Concat(descida.Analisado.Vagas);
                var pedido = new PedidoDeAnalise(_leitura.DoAnalisado.Pavimento, _leitura.DoAbaixo?.Pavimento,
                    escolhas.AlturasDoAnalisado, escolhas.AlturasDoAbaixo, prumadas, escolhas.Dimensoes, escolhas.DescidaDaCurvaMm,
                    semShaft.ToList(), semTubo, _escolha.Regioes(PapelDaRegiao.Destino),
                    existentes, _escolha.MeusPontos, _leitura.Pendencias, avisos, descida);
                var grupo = _escolha.Grupo;
                if (grupo != null && pedido.Descida != null && pedido.Destinos.Count == 0 && pedido.Prumadas.Count == grupo.Tubos.Count)
                    conta = (progresso, cancelar) => grupo.Analisar(pedido, progresso, cancelar);
                else conta = (progresso, cancelar) => AnaliseDeShafts.Executar(pedido, progresso, cancelar);
            }
            _saidas.Clear();
            _doPedido = _leitura;
            return (conta, prumadas, _leitura.Analisado.Id, _leitura.Abaixo?.Id,
                _leitura.Atravessados.Select(pavimento => new ElementId(pavimento.Id)).ToList());
        }

        /// <summary>As pendências e os avisos que a transição de uma das plantas do último pedido receberia.</summary>
        internal (IReadOnlyList<string> Pendencias, IReadOnlyList<string> Avisos) NotasDe(int planta)
        {
            var (pendencias, avisos) = _leitura.NotasDe(planta);
            var (_, daDescida) = CaminhoDaSessao.Montar(_leitura.Saida, _leitura.Atravessados.Skip(planta).ToList(),
                _escolha.PorPlanta(PapelDaRegiao.SemShaft), _escolha.Regioes(PapelDaRegiao.SemTubo), DoPredio(Escolhas));
            return (pendencias, avisos.Concat(daDescida).ToList());
        }

        /// <summary>Se o modelo ainda é o do último pedido. Não é quando outra leitura tomou o lugar da dele, nem quando um vínculo
        /// foi recarregado ou descarregado, do que o Revit não avisa a sessão.</summary>
        internal bool AindaVale() => _leitura != null && ReferenceEquals(_leitura, _doPedido) &&
            LeituraDaSessao.MesmasFontes(FontesDoModelo.Ler(_doc, Planta), _leitura.Fontes);

        /// <summary>A leitura de agora. A função devolvida a põe de volta, com as alturas dela: falsa, sem leitura nenhuma, quando o modelo
        /// ou o papel de uma fonte não é mais o mesmo.</summary>
        internal Func<bool> Guardar()
        {
            var (leitura, doPedido, transicoes) = (_leitura, _doPedido, _transicoes);
            return () =>
            {
                (_leitura, _doPedido, _transicoes) = (leitura, doPedido, transicoes);
                if (!AindaVale() || !(_janela.Escolhas is EscolhasDoUsuario escolhas) || !_leitura.ComPapeis(escolhas.Papeis))
                {
                    Esquecer();
                    return false;
                }
                _janela.MostrarAlturas(_leitura.AlturasDoAnalisado, _leitura.AlturasDoAbaixo);
                return true;
            };
        }

        /// <summary>Mostra na janela o que está escolhido, depois de tirar o que não existe mais, e a mensagem com as pendências
        /// da leitura guardada e o que saiu.</summary>
        internal void MostrarEscolhas()
        {
            _saidas.AddRange(_escolha.Conferir());
            // Sem o nível de cima, vale a cota zero: daqui a janela só tira os nomes e o tamanho sugerido.
            double nivelDeCimaPes = _janela.Escolhas is EscolhasDoUsuario escolhas &&
                _doc.GetElement(new ElementId(escolhas.Acima)) is Level acima ? acima.ProjectElevation : 0;
            _janela.MostrarPrumadas(_escolha.Prumadas(nivelDeCimaPes, null).Prumadas);
            MostrarAreas();
            _janela.MostrarPontos(_escolha.MeusPontos.Count);
            _janela.MostrarAparelhos(_escolha.NiveisDosAparelhos);
            MostrarPendencias();
        }

        /// <summary>A mensagem com as pendências da leitura guardada e o que saiu das escolhas. Não lê o modelo.</summary>
        internal void MostrarPendencias()
        {
            string mensagem = string.Join("\n", (_leitura?.Pendencias ?? Array.Empty<string>()).Concat(_saidas).Distinct());
            _janela.MostrarMensagem(mensagem.Length == 0 ? null : mensagem);
        }

        /// <summary>O modelo mudou: a leitura não vale mais, nem as alturas e as vagas dela na janela, nem quem é pavimento.</summary>
        internal void Esquecer()
        {
            _contados = null;
            EsquecerLeitura();
        }

        private void EsquecerLeitura()
        {
            _leitura = null;
            _transicoes = null;
            _janela.MostrarAlturas(null, null);
            MostrarAreas();
        }

        private void MostrarAreas() => _janela.MostrarAreas(_escolha.Quantas(PapelDaRegiao.SemShaft),
            _escolha.Quantas(PapelDaRegiao.SemTubo), _escolha.Quantas(PapelDaRegiao.Destino), Vagas().Count);

        // Desde que a janela abriu, um nível pode ter sido criado, apagado ou mudado de cota. O que ainda vale fica escolhido.
        private (Level Analisado, Level Acima, Level Abaixo) NiveisEscolhidos(EscolhasDoUsuario escolhas)
        {
            List<Level> niveis = Niveis();
            MostrarNiveis(niveis, escolhas.Analisado, escolhas.Acima, escolhas.Abaixo);
            Level Achar(int? id) => niveis.Find(nivel => nivel.Id.IntegerValue == id);
            Level analisado = Achar(escolhas.Analisado) ??
                throw new InvalidOperationException("O nível analisado foi apagado. Escolha outro.");
            Level acima = Achar(escolhas.Acima), abaixo = Achar(escolhas.Abaixo);
            if (acima == null || acima.ProjectElevation <= analisado.ProjectElevation)
                throw new InvalidOperationException("O nível de cima foi apagado ou não fica acima do analisado. Escolha outro.");
            if (escolhas.Abaixo.HasValue && (abaixo == null || abaixo.ProjectElevation >= analisado.ProjectElevation))
                throw new InvalidOperationException("O nível de baixo foi apagado ou não fica abaixo do analisado. " +
                    "Escolha outro.");
            return (analisado, acima, abaixo);
        }

        // Todos os do projeto, em ordem de cota.
        private List<Level> Niveis()
        {
            using (var busca = new FilteredElementCollector(_doc))
                return busca.OfClass(typeof(Level)).Cast<Level>().OrderBy(nivel => nivel.ProjectElevation)
                    .ThenBy(nivel => nivel.Id.IntegerValue).ToList();
        }

        // Os pavimentos: os contados com os papéis escolhidos e, mesmo que a conta não os tenha, o analisado e o de baixo.
        private List<(int Id, string Nome, double NivelMm)> DoPredio(EscolhasDoUsuario escolhas)
        {
            List<int?> ids = _contados(escolhas.Papeis).Select(id => (int?)id).Append(escolhas.Analisado).Append(escolhas.Abaixo).ToList();
            return Niveis().Where(nivel => ids.Contains(nivel.Id.IntegerValue))
                .Select(nivel => (nivel.Id.IntegerValue, nivel.Name, ColetorDoPavimento.CotaMm(nivel))).ToList();
        }

        private void MostrarNiveis(List<Level> niveis, int analisado, int? acima, int? abaixo) => _janela.MostrarNiveis(
            niveis.Select(nivel => (nivel.Id.IntegerValue, nivel.Name, ColetorDoPavimento.CotaMm(nivel))).ToList(), analisado, acima,
            abaixo);

        // Os papéis vêm da janela, pelo id. A fonte que ela não mostra, a de opção secundária, fica com o sugerido.
        private IReadOnlyList<(FonteDoModelo Fonte, PapelDaFonte Papel)> Fontes()
        {
            IReadOnlyList<FonteDoModelo> fontes = FontesDoModelo.Ler(_doc, Planta);
            if (!LeituraDaSessao.MesmasFontes(fontes, _fontes)) MostrarFontes(fontes);
            IReadOnlyDictionary<string, PapelDaFonte> papeis = Escolhas.Papeis;
            return fontes.Select((fonte, i) =>
                (fonte, papeis.TryGetValue(fonte.Id, out PapelDaFonte papel) ? papel : _sugeridos[i])).ToList();
        }

        private void MostrarPavimentos(IReadOnlyList<FonteDoModelo> fontes)
        {
            if (_contados != null) return;
            _contados = ColetorDoPavimento.Pavimentos(fontes, Planta);
            _janela.MostrarPavimentos(_contados);
        }

        private void MostrarFontes(IReadOnlyList<FonteDoModelo> fontes)
        {
            _contados = null;
            _fontes = fontes;
            _sugeridos = FontesDoModelo.Sugerir(fontes);
            IReadOnlyList<string> nomes = FontesDoModelo.Nomes(fontes);
            // A de opção secundária não é lida, e um papel para ela enganaria.
            _janela.MostrarFontes(fontes.Select((fonte, i) => (Fonte: fonte, Nome: nomes[i], Sugerido: _sugeridos[i]))
                .Where(f => !f.Fonte.EmOpcaoSecundaria)
                .Select(f => (f.Fonte.Id, f.Fonte.Carregada ? f.Nome : f.Nome + " (descarregado)", f.Sugerido)).ToList());
        }

        private static LeituraDaSessao LerDoModelo((Level Analisado, Level Acima, Level Abaixo) niveis,
            IReadOnlyList<(Level Nivel, Level Acima)> pavimentos, IReadOnlyList<(FonteDoModelo Fonte, PapelDaFonte Papel)> fontes)
        {
            // A leitura congela o Revit: o progresso roda em outra thread, com o Cancelar.
            using (var progresso = new ProgressoOperacao("TrichesMEP Hidro — Analisar Shafts"))
            {
                LeituraDosPavimentos lidos = ColetorDoPavimento.Ler(fontes, pavimentos, progresso.Informar, progresso.Token);
                progresso.Informar("Medindo as alturas…");
                var leitura = new LeituraDaSessao(niveis, pavimentos, fontes, lidos);
                progresso.Token.ThrowIfCancellationRequested();
                return leitura;
            }
        }

        // Sem destino, a prumada continua descendo, e contam as vagas de cada pavimento que ela atravessa. Com ele, o tubo corre no teto
        // de baixo.
        private IReadOnlyList<RegiaoEmPlanta> Vagas()
        {
            if (_leitura == null) return Array.Empty<RegiaoEmPlanta>();
            // Na transição, a leitura guardada pode começar vários pavimentos acima da nova planta.
            int? atual = _janela.Escolhas?.Analisado;
            var plantas = _leitura.Atravessados.SkipWhile(p => p.Id != atual);
            if (_escolha.Quantas(PapelDaRegiao.Destino) > 0) plantas = plantas.Take(1);
            return plantas.SelectMany(pavimento => pavimento.Lido.Vagas).ToList();
        }
    }
}
