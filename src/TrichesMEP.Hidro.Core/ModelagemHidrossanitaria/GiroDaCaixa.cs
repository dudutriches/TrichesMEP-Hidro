using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    // A mesma opção é estudada com a caixa sifonada em até oito giros. Daqui saem o giro que ela mostra e o que fica de reserva para a montagem.
    internal sealed class GiroDaCaixa
    {
        // O que o acerto de um tubo íngreme pode custar: dois joelhos de 45°, ou ir a outra entrada da mesma caixa, que tem 150 mm de corpo.
        private const int JoelhosDoAcerto = 2;
        private const double AlongamentoDoAcertoMm = 150;

        private readonly double _graus;
        private readonly (int Desvios, int CurvasCaixa, int CurvasTotais, double Comprimento) _custo;
        private readonly (int JuncoesInvertidas, int Curvas, double Comprimento, int CurvasDeVentilacao, double ComprimentoDeVentilacao)? _drenagem;

        public GiroDaCaixa(ImplantacaoSanitaria cenario, double graus,
            (int JuncoesInvertidas, int Curvas, double Comprimento, int CurvasDeVentilacao, double ComprimentoDeVentilacao)? drenagem)
        {
            Cenario = cenario;
            _graus = graus;
            _custo = PlanejadorSanitario.CustoDeRota(cenario.Rede.Trechos, cenario.Pecas);
            _drenagem = drenagem;
        }

        public ImplantacaoSanitaria Cenario { get; }
        public ImplantacaoSanitaria Reserva { get; private set; }
        private int TubosIngremes => Cenario.Rede.AvisosDeTuboIngreme.Count;
        private bool Parada => _graus < 0.1;

        public static IEnumerable<GiroDaCaixa> EmOrdem(IEnumerable<GiroDaCaixa> opcoes) =>
            opcoes.OrderBy(a => a.Cenario.Rede.Preferencia).ThenBy(a => a._drenagem).ThenBy(a => a._custo).ThenBy(a => a._graus);

        public static GiroDaCaixa Escolher(IReadOnlyList<GiroDaCaixa> giros)
        {
            var parada = giros.FirstOrDefault(a => a.Parada);
            var entradas = parada == null ? null : PlanejadorSanitario.RamaisDeEntrada(parada.Cenario);
            var aceitos = giros.Where(a => parada == null || a.Parada || a.NaoPiora(parada, entradas)).OrderBy(a => a.Cenario.Rede.Preferencia)
                .ThenBy(a => a.DrenagemComAcerto()).ThenBy(a => a.CustoComAcerto()).ThenBy(a => a._graus).ToArray();
            var melhor = aceitos[0];
            melhor.Reserva = aceitos.FirstOrDefault(a => !MesmaGeometria(a.Cenario, melhor.Cenario))?.Cenario;
            return melhor;
        }

        // Entre os giros, o tubo íngreme custa o que o acerto dele custaria. Sem isso, os joelhos do ramal acertado fariam o giro dele perder
        // para outro ainda íngreme, e a medida que o aviso manda subir ou baixar não resolveria.
        private (int, int, int, double) CustoComAcerto() => (_custo.Desvios, _custo.CurvasCaixa,
            _custo.CurvasTotais + JoelhosDoAcerto * TubosIngremes, _custo.Comprimento + AlongamentoDoAcertoMm * TubosIngremes);

        private (int, int, double, int, double)? DrenagemComAcerto()
        {
            if (!(_drenagem is var (invertidas, curvas, comprimento, curvasDeVentilacao, comprimentoDeVentilacao))) return null;
            return (invertidas, curvas + JoelhosDoAcerto * TubosIngremes, comprimento + AlongamentoDoAcertoMm * TubosIngremes,
                curvasDeVentilacao, comprimentoDeVentilacao);
        }

        // A caixa só gira quando a rota e os ramais que entram nela não pioram. Tubo que fica íngreme é piora.
        private bool NaoPiora(GiroDaCaixa parada, Dictionary<(int Caixa, int Fonte), (int Curvas, double Comprimento)> entradas)
        {
            int acertos = parada.TubosIngremes - TubosIngremes, joelhos = JoelhosDoAcerto * acertos;
            if (acertos < 0) return false;
            double folga = 0.1 + AlongamentoDoAcertoMm * acertos;
            if (_custo.CurvasTotais > parada._custo.CurvasTotais + joelhos || _custo.Comprimento > parada._custo.Comprimento + folga) return false;
            var ramais = PlanejadorSanitario.RamaisDeEntrada(Cenario);
            return entradas.Count == ramais.Count && entradas.All(e => ramais.TryGetValue(e.Key, out var ramal) &&
                ramal.Curvas <= e.Value.Curvas + joelhos && ramal.Comprimento <= e.Value.Comprimento + folga);
        }

        // O planejador repete a mesma rede em mais de uma tentativa. A reserva tem de ser outra geometria.
        private static bool MesmaGeometria(ImplantacaoSanitaria a, ImplantacaoSanitaria b) =>
            ReferenceEquals(a.Posicoes, b.Posicoes) && a.Rede.Trechos.Count == b.Rede.Trechos.Count &&
            a.Rede.Trechos.Zip(b.Rede.Trechos, (t, o) => t.DnMm == o.DnMm && Medida.Comprimento(t.InicioMm, o.InicioMm) < 1 &&
                Medida.Comprimento(t.FimMm, o.FimMm) < 1).All(igual => igual);
    }
}
