using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    // A mesma opção é estudada com os giros possíveis da caixa sifonada. Daqui saem o giro que ela mostra e o que fica de reserva para a montagem.
    internal sealed class GiroDaCaixa
    {
        // O que o acerto de um tubo íngreme pode custar: dois joelhos de 45°, ou ir a outra entrada da mesma caixa, que tem 150 mm de corpo.
        private const int JoelhosDoAcerto = 2;
        private const double AlongamentoDoAcertoMm = 150;

        private readonly double _graus;
        // A opção fica no lugar da rota que apareceria: o acerto do tubo não muda a ordem da lista.
        private GiroDaCaixa _lugar;
        private Dictionary<(int Caixa, int Fonte), (int Curvas, double Comprimento)> _entradas;
        private readonly (int Desvios, int CurvasCaixa, int CurvasTotais, double Comprimento) _custo;
        private readonly (int JuncoesInvertidas, int Curvas, double Comprimento, int CurvasDeVentilacao, double ComprimentoDeVentilacao)? _drenagem;

        public GiroDaCaixa(ImplantacaoSanitaria cenario, double graus,
            (int JuncoesInvertidas, int Curvas, double Comprimento, int CurvasDeVentilacao, double ComprimentoDeVentilacao)? drenagem)
        {
            Cenario = cenario;
            _graus = graus;
            _custo = PlanejadorSanitario.CustoDeRota(cenario.Rede.Trechos, cenario.Pecas);
            _drenagem = drenagem;
            _lugar = this;
        }

        internal bool GiroNoLocal { get; set; }
        public ImplantacaoSanitaria Cenario { get; }
        public ImplantacaoSanitaria Reserva { get; private set; }
        private int TubosIngremes => Cenario.Rede.AvisosDeTuboIngreme.Count;
        private bool Parada => _graus < 0.1;
        private Dictionary<(int Caixa, int Fonte), (int Curvas, double Comprimento)> Entradas =>
            _entradas ??= PlanejadorSanitario.RamaisDeEntrada(Cenario);

        public static IEnumerable<GiroDaCaixa> EmOrdem(IEnumerable<GiroDaCaixa> opcoes) =>
            opcoes.OrderBy(a => a._lugar.Cenario.Rede.Preferencia).ThenBy(a => a._lugar._drenagem).ThenBy(a => a._lugar._custo).ThenBy(a => a._lugar._graus);

        public static GiroDaCaixa Escolher(IReadOnlyList<GiroDaCaixa> giros, GiroDaCaixa paradaExterna = null, bool exigirGanho = false)
        {
            var parada = paradaExterna ?? giros.FirstOrDefault(a => a.Parada);
            // A caixa só gira quando a rota e os ramais que entram nela não pioram.
            var aceitos = EmOrdem(giros.Where(a => parada == null || (!exigirGanho && a.Parada) ||
                (a.CustaAte(parada, 0) && (!exigirGanho || a.GanhaDe(parada))))).ToArray();
            if (exigirGanho && aceitos.Length == 0)
            {
                if (parada == null) return null;
                var semIngreme = EmOrdem(giros.Where(a => a.TiraTuboIngreme(parada))).FirstOrDefault();
                if (semIngreme == null) return null;
                semIngreme._lugar = parada;
                return semIngreme;
            }
            if (aceitos.Length == 0) return null;
            // O tubo íngreme sai quando o giro que o tira custa no máximo o acerto dele, contado sobre a rota que apareceria.
            var melhor = EmOrdem(giros.Where(a => a.TiraTuboIngreme(aceitos[0]) &&
                (!exigirGanho || a.TiraTuboIngreme(parada) || aceitos.Contains(a)))).FirstOrDefault() ?? aceitos[0];
            melhor.Reserva = aceitos.FirstOrDefault(a => !MesmaGeometria(a.Cenario, melhor.Cenario))?.Cenario;
            melhor._lugar = aceitos[0];
            return melhor;
        }

        private bool GanhaDe(GiroDaCaixa parada)
        {
            int cmpPref = Cenario.Rede.Preferencia.CompareTo(parada.Cenario.Rede.Preferencia);
            if (cmpPref != 0) return cmpPref < 0;
            int cmpDren = Comparer<(int, int, double, int, double)?>.Default.Compare(_drenagem, parada._drenagem);
            if (cmpDren != 0) return cmpDren < 0;
            var nosso = (_custo.Desvios, _custo.CurvasCaixa, _custo.CurvasTotais);
            var outro = (parada._custo.Desvios, parada._custo.CurvasCaixa, parada._custo.CurvasTotais);
            int cmp = nosso.CompareTo(outro);
            return cmp != 0 ? cmp < 0 : _custo.Comprimento < parada._custo.Comprimento - 1;
        }

        private bool TiraTuboIngreme(GiroDaCaixa mostrado) => TubosIngremes < mostrado.TubosIngremes &&
            Cenario.Rede.Preferencia.CompareTo(mostrado.Cenario.Rede.Preferencia) <= 0 &&
            !(_drenagem?.JuncoesInvertidas > mostrado._drenagem?.JuncoesInvertidas) &&
            _custo.Desvios <= mostrado._custo.Desvios && _custo.CurvasCaixa <= mostrado._custo.CurvasCaixa &&
            CustaAte(mostrado, mostrado.TubosIngremes - TubosIngremes);

        // O total e cada ramal que entra na caixa, com o custo de tantos acertos sobre o outro giro.
        private bool CustaAte(GiroDaCaixa outro, int acertos)
        {
            int joelhos = JoelhosDoAcerto * acertos;
            double folga = 0.1 + AlongamentoDoAcertoMm * acertos;
            return _custo.CurvasTotais <= outro._custo.CurvasTotais + joelhos && _custo.Comprimento <= outro._custo.Comprimento + folga &&
                outro.Entradas.Count == Entradas.Count && outro.Entradas.All(e => Entradas.TryGetValue(e.Key, out var ramal) &&
                    ramal.Curvas <= e.Value.Curvas + joelhos && ramal.Comprimento <= e.Value.Comprimento + folga);
        }

        // O planejador repete a mesma rede em mais de uma tentativa. A reserva tem de ser outra geometria.
        private static bool MesmaGeometria(ImplantacaoSanitaria a, ImplantacaoSanitaria b) =>
            ReferenceEquals(a.Posicoes, b.Posicoes) && a.Rede.Trechos.Count == b.Rede.Trechos.Count &&
            a.Rede.Trechos.Zip(b.Rede.Trechos, (t, o) => t.DnMm == o.DnMm && Medida.Comprimento(t.InicioMm, o.InicioMm) < 1 &&
                Medida.Comprimento(t.FimMm, o.FimMm) < 1).All(igual => igual);
    }
}
