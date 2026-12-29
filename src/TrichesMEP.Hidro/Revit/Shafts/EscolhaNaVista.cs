using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Interop;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using TrichesMEP.Hidro.Core.Shafts;
using TrichesMEP.Hidro.Janelas;
using TrichesMEP.Hidro.Revit.FerramentasMep;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.Shafts
{
    internal enum PapelDaRegiao { SemShaft, SemTubo, Destino }

    /// <summary>O que o usuário escolheu na planta. As escolhas se somam, sem repetir. Guarda os ids e os pontos clicados, e lê o
    /// elemento de novo a cada uso.</summary>
    internal sealed class EscolhaNaVista
    {
        private const ObjectSnapTypes Encaixes = ObjectSnapTypes.Endpoints | ObjectSnapTypes.Midpoints |
            ObjectSnapTypes.Centers | ObjectSnapTypes.Intersections;

        // Como a janela os chama.
        private static readonly IReadOnlyDictionary<PapelDaRegiao, string> Nomes = new Dictionary<PapelDaRegiao, string>
        {
            [PapelDaRegiao.SemShaft] = "Sem shaft", [PapelDaRegiao.SemTubo] = "Sem shaft e sem tubo",
            [PapelDaRegiao.Destino] = "Destino",
        };

        private readonly UIDocument _ui;
        private Document _doc => _ui.Document;
        private readonly JanelaShafts _janela;
        private readonly List<ElementId> _tubos = new List<ElementId>();
        private readonly List<(RedeDaPrumada Rede, double DnMm, double? ExternoMm, Ponto Ponto)> _pontos =
            new List<(RedeDaPrumada, double, double?, Ponto)>();
        private readonly List<Ponto> _meusPontos = new List<Ponto>();
        private readonly List<(int Nivel, TipoDeAparelho Tipo, Ponto Ponto)> _aparelhos = new List<(int, TipoDeAparelho, Ponto)>();
        private readonly Dictionary<PapelDaRegiao, List<ElementId>> _regioes =
            Nomes.Keys.ToDictionary(papel => papel, papel => new List<ElementId>());

        internal EscolhaNaVista(UIDocument ui, JanelaShafts janela) { _ui = ui; _janela = janela; }

        /// <summary>De onde os tubos vieram, quando desceram de outra análise.</summary>
        internal TubosDaTransicao Transicao { get; private set; }

        /// <summary>A mesma, quando a análise compara as origens ou parte da sugestão do plano.</summary>
        internal TubosDaTransicao Grupo { get; private set; }

        /// <summary>Os aparelhos dos tubos que vieram da descida. Os tubos somados à mão entram no mesmo shaft.</summary>
        internal IdentidadeDoShaft Atende { get; private set; }

        /// <summary>Os pontos trazidos da descida já têm o diâmetro externo. As regiões sem shaft e os aparelhos ficam.</summary>
        internal void TrocarPorPontos(TubosDaTransicao transicao, bool compartilhar)
        {
            Transicao = transicao;
            Grupo = compartilhar ? transicao : null;
            Atende = transicao.Identidade(Atende);
            _tubos.Clear();
            _pontos.Clear();
            _meusPontos.Clear();
            _regioes[PapelDaRegiao.Destino].Clear();
            foreach (TuboDaDescida tubo in transicao.Tubos) _pontos.Add((tubo.Rede, tubo.DnMm, tubo.ExternoMm, tubo.Centro));
        }

        /// <summary>As escolhas de agora. A função devolvida põe de volta as que a transição troca. As áreas sem shaft e sem tubo e os
        /// aparelhos valem para os dois estudos: ela é falsa quando eles mudaram.</summary>
        internal Func<bool> Guardar()
        {
            var (transicao, grupo, atende) = (Transicao, Grupo, Atende);
            var (tubos, pontos, meusPontos) = (_tubos.ToList(), _pontos.ToList(), _meusPontos.ToList());
            var (destinos, aparelhos) = (_regioes[PapelDaRegiao.Destino].ToList(), _aparelhos.ToList());
            List<(PapelDaRegiao, ElementId)> Areas() => new[] { PapelDaRegiao.SemShaft, PapelDaRegiao.SemTubo }
                .SelectMany(papel => _regioes[papel].Select(id => (papel, id))).ToList();
            var areas = Areas();
            void Repor<T>(List<T> escolhidos, List<T> antes) { escolhidos.Clear(); escolhidos.AddRange(antes); }
            return () =>
            {
                (Transicao, Grupo, Atende) = (transicao, grupo, atende);
                Repor(_tubos, tubos);
                Repor(_pontos, pontos);
                Repor(_meusPontos, meusPontos);
                Repor(_regioes[PapelDaRegiao.Destino], destinos);
                return areas.SequenceEqual(Areas()) && aparelhos.SequenceEqual(_aparelhos);
            };
        }

        /// <summary>Os lugares que o usuário quer analisar.</summary>
        internal IReadOnlyList<Ponto> MeusPontos => _meusPontos;
        /// <summary>A janela conta os cliques do nível escolhido, mesmo ao trocar de nível fora do contexto do Revit.</summary>
        internal IReadOnlyList<int> NiveisDosAparelhos => _aparelhos.Select(a => a.Nivel).ToList();

        internal IReadOnlyList<(TipoDeAparelho Tipo, Ponto Ponto)> Aparelhos(ElementId nivel) =>
            _aparelhos.Where(a => a.Nivel == nivel.IntegerValue).Select(a => (a.Tipo, a.Ponto)).ToList();
        internal int Quantas(PapelDaRegiao papel) => _regioes[papel].Count;

        /// <summary>Faz a escolha na planta, ou a limpeza, que a janela pediu. Falso quando nada mudou, como no Esc e na troca de
        /// vista.</summary>
        internal bool Fazer(AcaoDaJanelaShafts acao)
        {
            switch (acao)
            {
                case AcaoDaJanelaShafts.SelecionarPrumadas:
                    return NaPlanta(() => Somar(_tubos, Ids(SelecaoMep.PedirVarios(_ui, new Filtro(EhPrumada),
                        "Selecione os tubos verticais de esgoto, gordura, serviço ou ventilação e clique em Concluir"))));
                case AcaoDaJanelaShafts.AdicionarPonto:
                    // A rede e o DN são os da janela no momento do clique.
                    EscolhasDoUsuario daJanela = _janela.Escolhas ??
                        throw new InvalidOperationException(_janela.MotivoParaNaoAnalisar);
                    return NaPlanta(() => Somar(_pontos, new[] { (daJanela.RedeDoPonto, daJanela.DnDoPontoMm, (double?)null,
                        Clicar("Clique onde a prumada chega pela laje de cima")) }));
                case AcaoDaJanelaShafts.MeuPonto:
                    return NaPlanta(() => Somar(_meusPontos,
                        new[] { Clicar("Clique no centro do shaft que você quer analisar") }));
                case AcaoDaJanelaShafts.ClicarAparelho:
                case AcaoDaJanelaShafts.LimparAparelhos:
                    var escolhas = _janela.Escolhas ?? throw new InvalidOperationException(_janela.MotivoParaNaoAnalisar);
                    if (acao == AcaoDaJanelaShafts.LimparAparelhos)
                        return _aparelhos.RemoveAll(a => a.Nivel == escolhas.Analisado) > 0;
                    return NaPlanta(() => ClicarAparelhos(escolhas));
                case AcaoDaJanelaShafts.SelecionarSemShaft: return PedirRegioes(PapelDaRegiao.SemShaft);
                case AcaoDaJanelaShafts.SelecionarSemTubo: return PedirRegioes(PapelDaRegiao.SemTubo);
                case AcaoDaJanelaShafts.SelecionarDestino: return PedirRegioes(PapelDaRegiao.Destino);
                case AcaoDaJanelaShafts.LimparPrumadas:
                    Transicao = Grupo = null;
                    Atende = null;
                    _tubos.Clear();
                    _pontos.Clear();
                    return true;
                case AcaoDaJanelaShafts.LimparSemShaft: _regioes[PapelDaRegiao.SemShaft].Clear(); return true;
                case AcaoDaJanelaShafts.LimparSemTubo: _regioes[PapelDaRegiao.SemTubo].Clear(); return true;
                case AcaoDaJanelaShafts.LimparDestino: _regioes[PapelDaRegiao.Destino].Clear(); return true;
                case AcaoDaJanelaShafts.LimparPontos: _meusPontos.Clear(); return true;
                default: throw new ArgumentOutOfRangeException(nameof(acao), acao, "Não é uma escolha.");
            }
        }

        /// <summary>Tira das escolhas o que foi apagado ou não serve mais, e diz o que saiu. O que lê as escolhas vem depois
        /// daqui.</summary>
        internal IReadOnlyList<string> Conferir()
        {
            var saidas = new NotasDaLeitura();
            void Tirar(List<ElementId> grupo, Func<Element, bool> serve, string texto)
            {
                foreach (ElementId id in grupo.Where(id => !serve(_doc.GetElement(id))).ToList())
                {
                    grupo.Remove(id);
                    saidas.Somar(texto, id);
                }
            }
            Tirar(_tubos, EhPrumada, "Tubos que saíram das prumadas, apagados ou que não são mais verticais de rede conhecida");
            foreach (var grupo in _regioes)
                Tirar(grupo.Value, e => e is FilledRegion regiao && Areas(regiao).Count > 0,
                    $"Regiões que saíram de {Nomes[grupo.Key]}, apagadas ou sem área");
            return saidas.Textos();
        }

        /// <summary>Os tubos, juntados em prumadas, e depois os pontos clicados, com os avisos da junção.</summary>
        internal (IReadOnlyList<PrumadaDeEntrada> Prumadas, IReadOnlyList<string> Avisos) Prumadas(double nivelDeCimaPes,
            double? declividadePercentual)
        {
            var (dosTubos, avisos) = PrumadasDaSelecao.Juntar(
                _tubos.Select(id => Tubo((Pipe)_doc.GetElement(id), nivelDeCimaPes)).ToList(), nivelDeCimaPes * Medida.MmPorPe,
                declividadePercentual);
            IEnumerable<PrumadaDeEntrada> dosPontos = _pontos.Select((p, i) => new PrumadaDeEntrada(
                $"{TextoDeShafts.DaRede(p.Rede)}, ponto {i + 1}", p.Rede, p.Ponto, p.DnMm, p.ExternoMm, declividadePercentual));
            return (dosTubos.Concat(dosPontos).ToList(), avisos);
        }

        internal IReadOnlyList<RegiaoEmPlanta> Regioes(PapelDaRegiao papel) =>
            PorPlanta(papel).SelectMany(regiao => regiao.Areas).ToList();

        /// <summary>Cada região com as áreas dela e a cota do nível da planta em que foi desenhada, e não o da vista aberta. Nula quando a
        /// vista dela não tem nível.</summary>
        internal IReadOnlyList<(double? PlantaMm, IReadOnlyList<RegiaoEmPlanta> Areas)> PorPlanta(PapelDaRegiao papel) =>
            _regioes[papel].Select(id => (FilledRegion)_doc.GetElement(id)).Select(regiao =>
            {
                Level nivel = (_doc.GetElement(regiao.OwnerViewId) as View)?.GenLevel;
                return (nivel == null ? (double?)null : ColetorDoPavimento.CotaMm(nivel), Areas(regiao));
            }).ToList();

        private bool PedirRegioes(PapelDaRegiao papel) => NaPlanta(() => Somar(_regioes[papel],
            Ids(SelecaoMep.PedirVarios(_ui, new Filtro(e => e is FilledRegion),
                $"Selecione as regiões preenchidas de {Nomes[papel]} e clique em Concluir"))));

        /// <summary>Com a janela escondida, para o Esc e as teclas irem ao Revit. O Esc e a troca de vista cancelam a escolha, e
        /// o que já havia fica.</summary>
        private bool NaPlanta(Func<bool> pedir)
        {
            if (PreviaRamal.PlantaDePiso(_ui.ActiveGraphicalView) == null)
                throw new InvalidOperationException("Abra uma planta de piso e tente de novo.");
            _janela.Hide();
            try { return pedir(); }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return false; }
            finally
            {
                // A troca de documento no meio da escolha encerra a sessão: a janela fechada fica sem identificador, e o Show
                // dela lança.
                if (new WindowInteropHelper(_janela).Handle != IntPtr.Zero) { _janela.Show(); _janela.Activate(); }
            }
        }

        private static IEnumerable<ElementId> Ids(IEnumerable<Element> elementos) => elementos.Select(e => e.Id);

        private static bool Somar<T>(List<T> escolhidos, IEnumerable<T> outros)
        {
            List<T> novos = outros.Except(escolhidos).ToList();
            escolhidos.AddRange(novos);
            return novos.Count > 0;
        }

        private bool ClicarAparelhos(EscolhasDoUsuario escolhas)
        {
            if (PreviaRamal.PlantaDePiso(_ui.ActiveGraphicalView)?.GenLevel?.Id.IntegerValue != escolhas.Analisado)
                throw new InvalidOperationException("Abra uma planta de piso do nível analisado para clicar os aparelhos.");
            var novos = new List<(int, TipoDeAparelho, Ponto)>();
            try
            {
                while (true) novos.Add((escolhas.Analisado, escolhas.TipoDoAparelho,
                    Clicar("Clique nos aparelhos do tipo escolhido e pressione Esc para terminar")));
            }
            // Neste pedido, Esc conclui a série e mantém os cliques já feitos.
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return Somar(_aparelhos, novos); }
        }

        private Ponto Clicar(string pedido)
        {
            Log.Info("pedido: " + pedido);
            try { return EmPlanta(_ui.Selection.PickPoint(Encaixes, pedido)); }
            // A do Revit não deriva da do .NET.
            catch (Exception ex) when (ex is InvalidOperationException or Autodesk.Revit.Exceptions.InvalidOperationException)
            {
                Log.Erro("Analisar Shafts: o Revit não abriu o pedido de ponto.", ex);
                throw new InvalidOperationException(
                    "Esta vista está sem plano de trabalho. No Revit, use Plano de trabalho, Definir, e tente de novo.", ex);
            }
        }

        private static bool EhPrumada(Element elemento) => elemento is Pipe tubo && Rede(tubo) != null;

        // Nula no tubo que não é vertical ou não é de uma dessas redes.
        private static RedeDaPrumada? Rede(Pipe tubo)
        {
            PipingSystemType sistema = PrumadaDeDescarga.Vertical(tubo) ? LeituraDeTubo.Sistema(tubo) : null;
            // Uma por uma: os dois enums têm as redes em outra ordem, e a conversão direta trocaria serviço por ventilação.
            switch (sistema == null ? null : TiposDeTuboDaPrevia.RedeDoSistema(sistema.SystemClassification, sistema.Name))
            {
                case TipoTrechoSanitario.Esgoto: return RedeDaPrumada.Esgoto;
                case TipoTrechoSanitario.Gordura: return RedeDaPrumada.Gordura;
                case TipoTrechoSanitario.Servico: return RedeDaPrumada.Servico;
                case TipoTrechoSanitario.Ventilacao: return RedeDaPrumada.Ventilacao;
                default: return null;
            }
        }

        private static TuboDaSelecao Tubo(Pipe tubo, double nivelDeCimaPes)
        {
            var eixo = (Line)((LocationCurve)tubo.Location).Curve;
            XYZ ponta = eixo.GetEndPoint(0), outra = eixo.GetEndPoint(1), direcao = eixo.Direction;
            double externoMm = (tubo.get_Parameter(BuiltInParameter.RBS_PIPE_OUTER_DIAMETER)?.AsDouble() ?? 0) * Medida.MmPorPe;
            // Na cota do nível, também no tubo que termina antes dela: inclinado 1°, ele anda 52 mm em 3 m.
            return new TuboDaSelecao(tubo.Id.IntegerValue, Rede(tubo).Value,
                EmPlanta(ponta + direcao * ((nivelDeCimaPes - ponta.Z) / direcao.Z)), tubo.Diameter * Medida.MmPorPe,
                externoMm > 0 ? externoMm : (double?)null, Math.Max(ponta.Z, outra.Z) * Medida.MmPorPe);
        }

        private static IReadOnlyList<RegiaoEmPlanta> Areas(FilledRegion regiao) =>
            ContornosEmPlanta.Separar(regiao.GetBoundaries()
                .Select(laco => PrismaDoElemento.EmPlanta(PrismaDoElemento.Laco(laco, Transform.Identity))));

        private static Ponto EmPlanta(XYZ ponto) => new Ponto(ponto.X * Medida.MmPorPe, ponto.Y * Medida.MmPorPe, 0);

        private sealed class Filtro : ISelectionFilter
        {
            private readonly Func<Element, bool> _aceita;

            internal Filtro(Func<Element, bool> aceita) { _aceita = aceita; }

            public bool AllowElement(Element elemento) => _aceita(elemento);
            public bool AllowReference(Reference referencia, XYZ ponto) => false;
        }
    }
}
