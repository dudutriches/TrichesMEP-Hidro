using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.Shafts;
using TrichesMEP.Hidro.Janelas;

namespace TrichesMEP.Hidro.Revit.Shafts
{
    /// <summary>Lê o modelo, mostra na janela o que leu e monta o pedido da análise. Uma leitura serve enquanto o modelo, os
    /// níveis e os papéis forem os mesmos; tubos, regiões e shafts são relidos a cada pedido. Só roda no contexto da API.
    /// </summary>
    internal sealed class PedidoDaSessao
    {
        private readonly Document _doc;
        private readonly ElementId _planta;
        private readonly JanelaShafts _janela;
        private readonly EscolhaNaVista _escolha;
        private readonly List<string> _saidas = new List<string>(); // das escolhas, até a análise que as leva nos avisos
        private IReadOnlyList<FonteDoModelo> _fontes;
        private IReadOnlyList<PapelDaFonte> _sugeridos;
        private Leitura _leitura; // nula antes da primeira, na cancelada e depois de o modelo mudar
        private Leitura _doPedido; // a do último pedido montado

        /// <param name="planta">A planta em que a sessão abriu: a fase de toda leitura é a dela.</param>
        internal PedidoDaSessao(Document doc, ElementId planta, JanelaShafts janela, EscolhaNaVista escolha)
        {
            _doc = doc; _planta = planta; _janela = janela; _escolha = escolha;
        }

        private ViewPlan Planta => _doc.GetElement(_planta) as ViewPlan ?? throw new InvalidOperationException(
            "A planta em que o Analisar Shafts abriu foi apagada. Feche a janela e abra a ferramenta em outra planta.");

        /// <summary>A da planta da sessão, qualquer que seja a vista da frente.</summary>
        internal ElementId Fase => Planta.get_Parameter(BuiltInParameter.VIEW_PHASE)?.AsElementId();

        private EscolhasDoUsuario Escolhas =>
            _janela.Escolhas ?? throw new InvalidOperationException(_janela.MotivoParaNaoAnalisar);

        /// <summary>Mostra os níveis e as fontes, com os papéis sugeridos. Não lê geometria.</summary>
        internal void Abrir()
        {
            ViewPlan planta = Planta;
            MostrarFontes(FontesDoModelo.Ler(_doc, planta));
            List<Level> pavimentos = ColetorDoPavimento
                .Pavimentos(_fontes.Zip(_sugeridos, (fonte, papel) => (fonte, papel)).ToList(), planta).ToList();
            int daVista = pavimentos.FindIndex(nivel => nivel.Id == planta.GenLevel.Id);
            MostrarNiveis(Niveis(), planta.GenLevel.Id.IntegerValue,
                pavimentos.ElementAtOrDefault(daVista + 1)?.Id.IntegerValue,
                pavimentos.ElementAtOrDefault(daVista - 1)?.Id.IntegerValue);
        }

        /// <summary>Lê o que mudou desde a última leitura e mostra na janela as alturas lidas e as escolhas.</summary>
        internal void Ler()
        {
            var niveis = NiveisEscolhidos(Escolhas);
            IReadOnlyList<(FonteDoModelo Fonte, PapelDaFonte Papel)> fontes = Fontes();
            if (_leitura == null || !_leitura.Serve(niveis, fontes))
            {
                Esquecer(); // cancelada, não sobra nenhuma
                _leitura = LerDoModelo(niveis, fontes);
            }
            _janela.MostrarAlturas(_leitura.AlturasDoAnalisado, _leitura.AlturasDoAbaixo);
            MostrarEscolhas();
        }

        /// <summary>O pedido com o que está escolhido agora, e os níveis dele. Nulo quando falta algo: a janela diz o quê.
        /// </summary>
        internal (PedidoDeAnalise Pedido, ElementId Analisado, ElementId Abaixo) Montar()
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
            var pedido = new PedidoDeAnalise(_leitura.DoAnalisado.Pavimento, _leitura.DoAbaixo?.Pavimento,
                escolhas.AlturasDoAnalisado, escolhas.AlturasDoAbaixo, prumadas, escolhas.Dimensoes, escolhas.DescidaDaCurvaMm,
                _escolha.Regioes(PapelDaRegiao.SemShaft).Concat(Vagas()).ToList(), _escolha.Regioes(PapelDaRegiao.SemTubo),
                _escolha.Regioes(PapelDaRegiao.Destino), FamiliaShaft.Existentes(_doc, _leitura.Analisado), _escolha.MeusPontos,
                _leitura.Pendencias.ToList(), _leitura.Avisos.Concat(avisosDasPrumadas).Concat(_saidas).ToList());
            _saidas.Clear();
            _doPedido = _leitura;
            return (pedido, _leitura.Analisado.Id, _leitura.Abaixo?.Id);
        }

        /// <summary>Se o modelo ainda é o do último pedido. Não é quando outra leitura tomou o lugar da dele, nem quando um vínculo
        /// foi recarregado ou descarregado, do que o Revit não avisa a sessão.</summary>
        internal bool AindaVale() => _leitura != null && ReferenceEquals(_leitura, _doPedido) &&
            MesmasFontes(FontesDoModelo.Ler(_doc, Planta), _leitura.Fontes);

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
            MostrarPendencias();
        }

        /// <summary>A mensagem com as pendências da leitura guardada e o que saiu das escolhas. Não lê o modelo.</summary>
        internal void MostrarPendencias()
        {
            string mensagem = string.Join("\n", (_leitura?.Pendencias ?? Array.Empty<string>()).Concat(_saidas).Distinct());
            _janela.MostrarMensagem(mensagem.Length == 0 ? null : mensagem);
        }

        /// <summary>O modelo mudou: a leitura não vale mais, nem as alturas e as vagas dela na janela.</summary>
        internal void Esquecer()
        {
            _leitura = null;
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

        private void MostrarNiveis(List<Level> niveis, int analisado, int? acima, int? abaixo) =>
            _janela.MostrarNiveis(niveis.Select(nivel => (nivel.Id.IntegerValue, nivel.Name)).ToList(), analisado, acima, abaixo);

        // Os papéis vêm da janela, pelo id. A fonte que ela não mostra, a de opção secundária, fica com o sugerido.
        private IReadOnlyList<(FonteDoModelo Fonte, PapelDaFonte Papel)> Fontes()
        {
            IReadOnlyList<FonteDoModelo> fontes = FontesDoModelo.Ler(_doc, Planta);
            if (!MesmasFontes(fontes, _fontes)) MostrarFontes(fontes);
            IReadOnlyDictionary<string, PapelDaFonte> papeis = Escolhas.Papeis;
            return fontes.Select((fonte, i) =>
                (fonte, papeis.TryGetValue(fonte.Id, out PapelDaFonte papel) ? papel : _sugeridos[i])).ToList();
        }

        private void MostrarFontes(IReadOnlyList<FonteDoModelo> fontes)
        {
            _fontes = fontes;
            _sugeridos = FontesDoModelo.Sugerir(fontes);
            IReadOnlyList<string> nomes = FontesDoModelo.Nomes(fontes);
            // A de opção secundária não é lida, e um papel para ela enganaria.
            _janela.MostrarFontes(fontes.Select((fonte, i) => (Fonte: fonte, Nome: nomes[i], Sugerido: _sugeridos[i]))
                .Where(f => !f.Fonte.EmOpcaoSecundaria)
                .Select(f => (f.Fonte.Id, f.Fonte.Carregada ? f.Nome : f.Nome + " (descarregado)", f.Sugerido)).ToList());
        }

        private static bool MesmasFontes(IReadOnlyList<FonteDoModelo> agora, IReadOnlyList<FonteDoModelo> antes) =>
            agora.Count == antes.Count && agora.Zip(antes, MesmaFonte).All(igual => igual);

        // O vínculo recarregado volta com outro documento, e o de antes deixa de valer.
        private static bool MesmaFonte(FonteDoModelo agora, FonteDoModelo antes) => agora.Id == antes.Id &&
            agora.Carregada == antes.Carregada &&
            (!agora.Carregada || (antes.Documento.IsValidObject && antes.Documento.Equals(agora.Documento)));

        private static Leitura LerDoModelo((Level Analisado, Level Acima, Level Abaixo) niveis,
            IReadOnlyList<(FonteDoModelo Fonte, PapelDaFonte Papel)> fontes)
        {
            // A leitura congela o Revit: o progresso roda em outra thread, com o Cancelar.
            using (var progresso = new ProgressoOperacao("TrichesMEP Hidro — Analisar Shafts"))
            {
                LeituraDoPavimento DoPavimento(Level nivel, Level acima) => ColetorDoPavimento.Ler(fontes, nivel, acima,
                    texto => progresso.Informar($"{nivel.Name}\n{texto}"), progresso.Token);
                LeituraDoPavimento doAnalisado = DoPavimento(niveis.Analisado, niveis.Acima);
                LeituraDoPavimento doAbaixo = niveis.Abaixo == null ? null : DoPavimento(niveis.Abaixo, niveis.Analisado);
                progresso.Informar("Medindo as alturas…");
                var leitura = new Leitura(niveis, fontes, doAnalisado, doAbaixo);
                progresso.Token.ThrowIfCancellationRequested();
                return leitura;
            }
        }

        // Sem destino, a prumada continua descendo pelo pavimento de baixo, e a vaga de lá conta. Com ele, o tubo corre no teto
        // de baixo.
        private IReadOnlyList<RegiaoEmPlanta> Vagas()
        {
            if (_leitura == null) return Array.Empty<RegiaoEmPlanta>();
            bool comDestino = _escolha.Quantas(PapelDaRegiao.Destino) > 0;
            return comDestino || _leitura.DoAbaixo == null ? _leitura.DoAnalisado.Vagas
                : _leitura.DoAnalisado.Vagas.Concat(_leitura.DoAbaixo.Vagas).ToList();
        }

        /// <summary>Um pavimento e o de baixo, lidos do modelo, com as alturas lidas, sem as que o usuário informa.</summary>
        private sealed class Leitura
        {
            internal readonly Level Analisado, Acima, Abaixo;
            internal readonly LeituraDoPavimento DoAnalisado, DoAbaixo;
            internal readonly AlturasDoPavimento AlturasDoAnalisado, AlturasDoAbaixo;
            private readonly IReadOnlyList<(FonteDoModelo Fonte, PapelDaFonte Papel)> _fontes;

            internal Leitura((Level Analisado, Level Acima, Level Abaixo) niveis,
                IReadOnlyList<(FonteDoModelo Fonte, PapelDaFonte Papel)> fontes, LeituraDoPavimento doAnalisado,
                LeituraDoPavimento doAbaixo)
            {
                (Analisado, Acima, Abaixo) = niveis;
                _fontes = fontes;
                DoAnalisado = doAnalisado; DoAbaixo = doAbaixo;
                AlturasDoAnalisado = new AlturasDoPavimento(doAnalisado.Pavimento, AlturasInformadas.Nenhuma);
                AlturasDoAbaixo = doAbaixo == null ? null : new AlturasDoPavimento(doAbaixo.Pavimento, AlturasInformadas.Nenhuma);
            }

            internal IReadOnlyList<FonteDoModelo> Fontes => _fontes.Select(par => par.Fonte).ToList();
            internal IEnumerable<string> Pendencias => DosDois(leitura => leitura.Pendencias);
            internal IEnumerable<string> Avisos => DosDois(leitura => leitura.Avisos);

            internal bool Serve((Level Analisado, Level Acima, Level Abaixo) niveis,
                IReadOnlyList<(FonteDoModelo Fonte, PapelDaFonte Papel)> fontes) =>
                Analisado.Id == niveis.Analisado.Id && Acima.Id == niveis.Acima.Id && Equals(Abaixo?.Id, niveis.Abaixo?.Id) &&
                fontes.Count == _fontes.Count && fontes.Zip(_fontes, (agora, antes) =>
                    agora.Papel == antes.Papel && MesmaFonte(agora.Fonte, antes.Fonte)).All(igual => igual);

            private IEnumerable<string> DosDois(Func<LeituraDoPavimento, IReadOnlyList<string>> textos) =>
                textos(DoAnalisado).Concat(DoAbaixo == null ? Array.Empty<string>() : textos(DoAbaixo));
        }
    }
}
