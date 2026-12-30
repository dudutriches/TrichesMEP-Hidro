using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    /// <summary>Um tubo da prumada, como lido no modelo.</summary>
    public sealed class TrechoDaPrumada
    {
        public TrechoDaPrumada(int elementoId, Ponto baseMm, double topoMm, double dnMm, double zMinimoMm, double distanciaDoCliqueMm, bool livre)
        {
            ElementoId = elementoId; BaseMm = baseMm; TopoMm = topoMm; DnMm = dnMm;
            ZMinimoMm = zMinimoMm; DistanciaDoCliqueMm = distanciaDoCliqueMm; Livre = livre;
        }

        public int ElementoId { get; }
        public Ponto BaseMm { get; }
        public double TopoMm { get; }
        public double DnMm { get; }
        /// <summary>Cota mais baixa que ainda é do pavimento das peças.</summary>
        public double ZMinimoMm { get; }
        /// <summary>Zero em todos quando ninguém clicou na prumada.</summary>
        public double DistanciaDoCliqueMm { get; }
        /// <summary>O comando pode cortar este tubo e ligar o ramal nele.</summary>
        public bool Livre { get; }
    }

    /// <summary>Em que altura, em que rumo e com que junção o ramal de esgoto entra na prumada.</summary>
    public static class EntradaNaPrumada
    {
        // A junção a 45° pode ficar até este passo abaixo da primeira altura em que o ramal chega a ela.
        private const double PassoDaDescidaMm = 25;
        // A recusa não tem junção montada para medir. Com o centro 6 DN do ramal abaixo da altura pedida, o ramal chegou em 7.636 das 7.642 cenas
        // sorteadas que têm rota em alguma altura, com um tipo de junção no catálogo ou com os dois.
        private const double DescidaDoTuboPedidoEmDn = 6;

        /// <summary>Cota em que o ramal desta peça chega a este ponto com a queda mínima.</summary>
        public static double ChegadaMm(PecaSanitaria peca, Ponto pontoMm, double dnMm) =>
            peca.SaidaMm.Z - Medida.Horizontal(peca.SaidaMm, pontoMm) * DeclividadeRamal.MinimoUsual(dnMm) / 100;

        /// <summary>
        /// A altura do centro da junção em cada trecho livre que a recebe, na ordem de ensaio: primeiro os trechos em que cabe a altura pedida, do
        /// mais perto do clique ao mais longe; depois os que só a recebem mais abaixo, da junção mais alta para a mais baixa. O motivo só vem
        /// quando a causa é a falta de tubo nessa altura ou o tubo que o comando não pode cortar.
        /// </summary>
        public static IReadOnlyList<(TrechoDaPrumada Trecho, double ZMm)> Alturas(IReadOnlyCollection<TrechoDaPrumada> trechos,
            IReadOnlyCollection<PecaSanitaria> pecas, double dnMm, out string motivo) =>
            Lugares(trechos, pecas, dnMm, out motivo).Select(l => (l.Trecho, l.ZMm)).ToArray();

        private static Lugar[] Lugares(IReadOnlyCollection<TrechoDaPrumada> trechos, IReadOnlyCollection<PecaSanitaria> pecas, double dnMm,
            out string motivo)
        {
            var lugares = trechos.Select(t => new Lugar(t, pecas, dnMm)).ToArray();
            var cabem = lugares.Where(l => l.Cabe).OrderBy(l => l.Desce).ThenBy(l => l.Desce ? -l.ZMm : l.Trecho.DistanciaDoCliqueMm).ToArray();
            var livres = cabem.Where(l => l.Trecho.Livre).ToArray();
            motivo = livres.Length > 0 ? null : cabem.Length == 0 ? TuboQueFalta(lugares, pecas, dnMm) :
                $"O tubo {cabem[0].Trecho.ElementoId} da prumada tem lugar para a junção, mas o comando não pode cortá-lo. Ele precisa estar " +
                $"desafixado, fora de grupo e com DN {dnMm:0} ou maior.";
            return livres;
        }

        /// <summary>
        /// A boca da junção nova que recebe o ramal desta rede. Em cada trecho vem primeiro a junção a 45°, que desce até o ramal chegar a ela, e
        /// depois o tê, na altura pedida; em cada uma, os rumos do traçado, do mais perto ao mais longe das peças. O ensaio monta no modelo a junção
        /// com esse centro e essa direção de boca, mede a boca e desfaz; sem montagem, devolve o motivo.
        /// </summary>
        public static DestinoSanitario Procurar(IReadOnlyCollection<TrechoDaPrumada> trechos, IReadOnlyList<PecaSanitaria> pecas,
            TipoTrechoSanitario rede, double dnMm, Func<TrechoDaPrumada, double, Ponto, (DestinoSanitario Boca, string Motivo)> ensaiar,
            out string motivo)
        {
            var origens = pecas.Where(p => PlanejadorSanitario.Rede(p) == rede).ToArray();
            string semMontagem = null, semChegada = null;
            var semMedida = new List<Lugar>();
            var lugares = Lugares(trechos, origens, dnMm, out string semTubo);
            foreach (var lugar in lugares)
            {
                var rumos = PlanejadorSanitario.RumosDaBoca(pecas, rede, lugar.Trecho.BaseMm);
                foreach (bool inclinada in new[] { true, false })
                {
                    var boca = NoLugar(lugar, rumos, inclinada, lugar.ZMm);
                    if (boca == null) continue;
                    motivo = null;
                    return boca;
                }
            }
            // Antes da recusa, a junção a 45° que falhou tenta 1 DN abaixo: a causa pode ser só a altura.
            foreach (var lugar in semMedida)
            {
                var boca = NoLugar(lugar, PlanejadorSanitario.RumosDaBoca(pecas, rede, lugar.Trecho.BaseMm), true, lugar.ZMm - lugar.FolgaMm / 2);
                if (boca == null) continue;
                motivo = null;
                return boca;
            }
            motivo = semChegada ?? semMontagem ?? semTubo;
            return null;

            DestinoSanitario NoLugar(Lugar lugar, double[] rumos, bool inclinada, double altoMm)
            {
                // Só a junção a 45° desce: a boca dela fica acima do centro, e o traçado reserva um tubo a 45° antes dela.
                double[] alturas = inclinada ? lugar.Descida().Where(z => z <= altoMm).ToArray() : new[] { altoMm };
                if (alturas.Length == 0) return null;
                // A distância do centro à boca vem da peça do catálogo, medida nesta montagem. Nas outras posições, a boca é prevista com ela.
                var (medida, recusa) = ensaiar(lugar.Trecho, alturas[0], Direcao(rumos[0], inclinada));
                if (medida == null)
                {
                    if (altoMm < lugar.ZMm) return null;
                    semMontagem = recusa;
                    if (inclinada) semMedida.Add(lugar);
                    return null;
                }
                foreach (double rumo in rumos)
                {
                    double? zMm = alturas.Cast<double?>().FirstOrDefault(z => PlanejadorSanitario.RamalChega(pecas,
                        Levar(medida, lugar.Trecho.BaseMm, rumo - rumos[0], z.Value - alturas[0]), out recusa));
                    if (rumo == rumos[0] && zMm == alturas[0]) return medida;
                    if (zMm.HasValue)
                    {
                        // A prévia parte da boca montada, e não da prevista.
                        var (boca, falha) = ensaiar(lugar.Trecho, zMm.Value, Direcao(rumo, inclinada));
                        if (boca == null) semChegada = falha;
                        else if (PlanejadorSanitario.RamalChega(pecas, boca, out recusa)) return boca;
                    }
                    semChegada = semChegada ??
                        $"A junção cabe na prumada, mas o ramal não chega a ela. {recusa} Com uma peça em outro lugar, pode haver rota.";
                }
                return null;
            }
        }

        // A mesma boca com a junção girada em torno da prumada e levada para outra altura.
        private static DestinoSanitario Levar(DestinoSanitario boca, Ponto eixoMm, double giro, double subidaMm)
        {
            double cos = Math.Cos(giro), sen = Math.Sin(giro);
            Ponto n = boca.DirecaoExterna, raio = Medida.Diferenca(boca.PontoMm, eixoMm);
            return new DestinoSanitario(boca.ElementoId, boca.ConectorId, boca.Rede,
                new Ponto(eixoMm.X + raio.X * cos - raio.Y * sen, eixoMm.Y + raio.X * sen + raio.Y * cos, boca.PontoMm.Z + subidaMm),
                new Ponto(n.X * cos - n.Y * sen, n.X * sen + n.Y * cos, n.Z), boca.DnMm);
        }

        // A boca da junção a 45° sobe a 45°, e a do tê é horizontal.
        private static Ponto Direcao(double rumo, bool inclinada)
        {
            double emPlanta = inclinada ? Math.Sqrt(.5) : 1;
            return new Ponto(emPlanta * Math.Cos(rumo), emPlanta * Math.Sin(rumo), inclinada ? Math.Sqrt(.5) : 0);
        }

        private static string TuboQueFalta(IEnumerable<Lugar> lugares, IEnumerable<PecaSanitaria> pecas, double dnMm)
        {
            // O tubo mais perto da altura pedida dá o DN e o pavimento do que falta ali.
            var perto = lugares.Where(l => l.TemAltura).OrderBy(l => l.AteAAlturaMm).FirstOrDefault();
            if (perto == null) return null;
            var peca = pecas.OrderBy(p => ChegadaMm(p, perto.Trecho.BaseMm, dnMm)).First();
            double altoMm = Math.Max(perto.PedidaMm - DescidaDoTuboPedidoEmDn * dnMm, perto.PisoMm);
            string deCima = Centimetros(peca.SaidaMm.Z - altoMm, "0"), deBaixo = Centimetros(peca.SaidaMm.Z - perto.PisoMm, "0");
            string daSaida = $"abaixo da saída da peça {peca.Id}.";
            // Um tubo mais comprido, mas ainda preso, traria a recusa sem a causa. A medida pedida só vale para o DN dito aqui.
            string preso = perto.Trecho.Livre ? "" : " O comando também precisa poder cortar esse tubo: desafixado, fora de grupo e com " +
                $"DN {Math.Max(perto.Trecho.DnMm, dnMm):0}.";
            // Os 2 cm a mais cobrem o arredondamento das medidas.
            return "Nenhum trecho livre da prumada tem 2 DN de cada lado na altura do ramal. Para a junção caber e o ramal chegar a ela, a prumada " +
                $"precisa de um tubo sem emenda de {Centimetros(2 * perto.FolgaMm + 20, "0")} ou mais, com o meio " + (deCima == deBaixo ?
                $"{deCima} {daSaida}" : $"entre {deCima} e {deBaixo} {daSaida} Quanto mais baixo, mais queda sobra para o ramal.") + preso;
        }

        private sealed class Lugar
        {
            internal Lugar(TrechoDaPrumada trecho, IEnumerable<PecaSanitaria> pecas, double dnMm)
            {
                Trecho = trecho;
                // Tubo reservado para o corpo da junção: acima e abaixo do centro, e entre o centro e a cota em que o ramal chega.
                FolgaMm = EncaminhamentoVentilacao.MargemNasPontas(Math.Max(trecho.DnMm, dnMm));
                // A 1 mm do limite do pavimento, a boca na altura do centro ainda passa na conferência do ensaio.
                PisoMm = trecho.ZMinimoMm + 1;
                double limite = pecas.Min(p => ChegadaMm(p, trecho.BaseMm, dnMm));
                PedidaMm = Math.Max(limite - FolgaMm, PisoMm);
                ZMm = Math.Min(PedidaMm, trecho.TopoMm - FolgaMm);
                TemAltura = PedidaMm <= limite;
            }

            internal TrechoDaPrumada Trecho { get; }
            internal double FolgaMm { get; }
            internal double PisoMm { get; }
            internal double PedidaMm { get; }
            internal double ZMm { get; }
            // Falso quando o ramal, com a queda mínima, já chega abaixo do pavimento.
            internal bool TemAltura { get; }
            internal bool Cabe => CabeEm(ZMm);
            internal bool Desce => ZMm < PedidaMm;
            internal double AteAAlturaMm => Math.Max(Trecho.BaseMm.Z - PedidaMm, PedidaMm - Trecho.TopoMm);

            // As alturas da junção neste tubo, de cima para baixo, enquanto ela couber nele e no pavimento.
            internal IEnumerable<double> Descida()
            {
                for (double zMm = ZMm; CabeEm(zMm); zMm -= PassoDaDescidaMm) yield return zMm;
            }

            private bool CabeEm(double zMm) => TemAltura && zMm >= PisoMm && zMm > Trecho.BaseMm.Z + FolgaMm;
        }
    }
}
