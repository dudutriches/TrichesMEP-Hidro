using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    // O desenho que o projetista faz com uma bacia e uma caixa DN 50 num coletor DN 100: a junção fica junto da boca do coletor, a caixa
    // entra a 45° pela lateral, todas as curvas são de 45° e só a caixa tem tê, que também ventila a bacia (NBR 8160, tabela 8).
    public static partial class PlanejadorSanitario
    {
        // A junção 100×50 montada na boca tem o centro a 52,5 mm dela. O centímetro a mais é o tubo que a luva da chegada pede.
        private const double CentroAteABocaMm = 62.5;
        // Entre os centros, em mm: as peças e 1 cm de tubo. Pé da bacia 58, joelho DN 100 28,5, junção 88,5; joelho DN 50 16, tê 27,4.
        private const double PeAteJuncaoMm = 157, PeAteJoelhoMm = 97, EntreJoelhosDaBaciaMm = 67, JoelhoAteJuncaoMm = 127;
        private const double EntreJoelhosDaCaixaMm = 100, JoelhoAteOTeMm = 54, QuedaDaBaciaMm = 200;
        // Acima disto o desenho deixa de ser um acerto de cota: segue só a recusa. As redes executadas medidas pediam até 21 mm.
        private const double QuedaFaltanteMaximaMm = 50;
        // Com mais queda do que isto, as outras rotas já põem uma descida no ramal da caixa.
        private const double DeclividadeMaximaDaCaixa = 5;
        private const double AcomodacaoDoRumoGraus = 0.5;

        // Rumos em graus a partir do eixo do coletor. O último da caixa é sempre -45 (o outro lado sai pelo espelho).
        private static readonly int[][] RumosDaBacia =
            { new[] { 0 }, new[] { 45, 0 }, new[] { -45, 0 }, new[] { 90, 45, 0 }, new[] { -90, -45, 0 } };

        private static (List<TrechoSanitario> Trechos, double FaltaMm)? DesenhoDoProjetista(PecaSanitaria[] saidas,
            Dictionary<PecaSanitaria, double> cargas, List<TrechoSanitario> entradas, DestinoSanitario d)
        {
            var caixa = saidas.First(p => p.Tipo == TipoPecaSanitaria.CaixaSifonada);
            var bacia = saidas.First(p => p.Tipo == TipoPecaSanitaria.Bacia);
            double inclinacaoDaBoca = d.DirecaoExterna.Z / Medida.Horizontal(default, d.DirecaoExterna);
            bool atende = Math.Abs(d.DnMm - 100) <= TracadoRamal.ToleranciaDeDnMm && DnRamal(cargas[caixa], Diametro(caixa)) == 50 &&
                DnRamal(cargas[bacia] + cargas[caixa], Diametro(bacia)) == 100 && DnVentilacao(cargas[bacia] + cargas[caixa], comBacia: true) == 50 &&
                caixa.DirecaoSaida.HasValue && Math.Abs(caixa.DirecaoSaida.Value.Z) < 0.03 && bacia.SaidaVertical &&
                Math.Abs(Math.Atan(inclinacaoDaBoca) - Math.Atan(.01)) * 180 / Math.PI <= TracadoRamal.LimiteDeAlinhamentoGraus;
            if (!atende) return null;
            var candidatas = new List<(double Falta, int Rumos, double Comprimento, List<TrechoSanitario> Trechos)>();
            foreach (int espelho in new[] { 1, -1 })
            {
                var quadro = new QuadroDaBoca(d, espelho);
                double rumo = quadro.Rumo(caixa.DirecaoSaida.Value);
                foreach (var rumos in RumosDaCaixa(rumo))
                foreach (var rumosDaBacia in RumosDaBacia)
                // A alça sai para o lado oposto ao da bacia e, se ali não houver passagem, para o lado dela.
                foreach (int ladoDaAlca in new[] { 1, -1 })
                {
                    var rede = Desenhar(quadro, caixa, bacia, cargas[caixa], cargas[bacia], d, rumos, rumosDaBacia, ladoDaAlca);
                    if (rede.HasValue) candidatas.Add((rede.Value.Falta, rumos.Length + rumosDaBacia.Length, rede.Value.Comprimento, rede.Value.Trechos));
                }
            }
            // Primeiro o que cabe na queda; depois, menos curvas e menos tubo.
            foreach (var c in candidatas.OrderBy(c => c.Falta > 0).ThenBy(c => c.Rumos).ThenBy(c => c.Comprimento))
            {
                var completa = entradas.Concat(c.Trechos).ToList();
                if (ConferirTomadas(completa, saidas) == null && TopologiaConexoesSanitarias.Analisar(completa).Pendencias.Count == 0 &&
                    !InterferenciaSanitaria.TemChoque(completa)) return (completa, c.Falta);
            }
            return null;
        }

        private static void AcrescentarDesenho(List<AlternativaSanitaria> alternativas,
            (List<TrechoSanitario> Trechos, FaltaDeQueda Queda)? desenho, DestinoSanitario d, List<string> pendencias)
        {
            if (!desenho.HasValue) return;
            const string nome = "Junção na boca do coletor (caixa a 45°, bacia ventilada pela caixa)";
            var (trechos, queda) = desenho.Value;
            if (queda == null)
            {
                alternativas.Insert(0, new AlternativaSanitaria(nome, trechos, pendencias)
                    { DestinosAtendidos = new[] { d }, DesenhoDoProjetista = true });
                return;
            }
            alternativas.Add(new AlternativaSanitaria(nome + ", sem queda suficiente", trechos, pendencias).ComQueda(queda));
        }

        // Nenhuma outra rota chegou: fica o desenho, se houver, com o motivo da recusa quando lhe falta queda.
        private static IReadOnlyList<AlternativaSanitaria> SoODesenho((List<TrechoSanitario> Trechos, FaltaDeQueda Queda)? desenho,
            IReadOnlyList<DestinoSanitario> alvos, List<string> pendencias, string motivo)
        {
            if (!desenho.HasValue) throw new ArgumentException(motivo);
            if (desenho.Value.Queda != null) pendencias.Add(motivo);
            var alternativas = new List<AlternativaSanitaria>();
            AcrescentarDesenho(alternativas, desenho, alvos[0], pendencias);
            return alternativas.AsReadOnly();
        }

        // Um a três rumos, de 45° em 45°, da boca da caixa até a porta lateral. O primeiro é o da boca, com a acomodação do encaixe.
        private static IEnumerable<double[]> RumosDaCaixa(double rumo)
        {
            double inicial = Math.Round(rumo / 45) * 45;
            if (Math.Abs(rumo - inicial) > AcomodacaoDoRumoGraus) yield break;
            if (MesmoRumo(inicial, -45)) yield return new[] { rumo };
            foreach (int a in new[] { 45, -45 })
            {
                if (MesmoRumo(inicial + a, -45)) yield return new[] { rumo, -45d };
                foreach (int b in new[] { 45, -45 })
                    if (MesmoRumo(inicial + a + b, -45)) yield return new[] { rumo, inicial + a, -45d };
            }
        }

        private static bool MesmoRumo(double a, double b) => Math.Abs(Math.IEEERemainder(a - b, 360)) < 1;

        private static (double Falta, double Comprimento, List<TrechoSanitario> Trechos)? Desenhar(QuadroDaBoca quadro, PecaSanitaria caixa,
            PecaSanitaria bacia, double cargaCaixa, double cargaBacia, DestinoSanitario d, double[] rumos, int[] rumosDaBacia, int ladoDaAlca)
        {
            const int dc = 50, db = 100;
            const double qc = 2, qb = 1;
            var juncao = new Ponto(-CentroAteABocaMm, 0, 0);
            int n = rumos.Length, m = rumosDaBacia.Length;
            var minimos = Enumerable.Range(0, n).Select(i => i == n - 1 ? (n == 1 ? 2 * dc + MinimoDoTeAteJuncao(dc, 50) : MinimoAteJuncao(dc)) :
                i == 0 ? 2d * dc : EntreJoelhosDaCaixaMm).ToArray();
            var minimosDaBacia = m == 1 ? new[] { PeAteJuncaoMm } :
                new[] { PeAteJoelhoMm }.Concat(Enumerable.Repeat(EntreJoelhosDaBaciaMm, m - 2)).Concat(new[] { JoelhoAteJuncaoMm }).ToArray();
            var planta = Encaixar(quadro.Ida(caixa.SaidaMm), juncao, rumos, minimos);
            var plantaDaBacia = Encaixar(quadro.Ida(bacia.SaidaMm), juncao, rumosDaBacia.Select(r => (double)r).ToArray(), minimosDaBacia);
            if (planta == null || plantaDaBacia == null) return null;

            // A caixa desce o mesmo tanto em todo o ramal até a face da porta lateral; dela ao centro, a queda é a da junção.
            double porta = PortaLateralDaJuncao(dc), comprimento = Extensao(planta), ateAFace = comprimento - porta;
            double cotaDaJuncao = d.PontoMm.Z + CentroAteABocaMm * qb / 100;
            double q = 100 * (caixa.SaidaMm.Z - cotaDaJuncao - porta * qb / 100 * Math.Sqrt(.5)) / ateAFace;
            double falta = Math.Max(0, (qc - q) * ateAFace / 100);
            if (falta < 1e-6) falta = 0;
            // Quando a queda dá os 2% até o centro, a junção gira e o ramal desce por igual, sem contar com a queda da porta.
            double ateOCentro = 100 * (caixa.SaidaMm.Z - cotaDaJuncao) / comprimento;
            if (ateOCentro >= qc) { porta = 0; q = ateOCentro; }
            if (q > DeclividadeMaximaDaCaixa || falta > QuedaFaltanteMaximaMm) return null;
            q = Math.Max(q, qc);
            cotaDaJuncao -= falta;

            double z = cotaDaJuncao + Extensao(plantaDaBacia) * qb / 100;
            if (bacia.SaidaMm.Z - z < QuedaDaBaciaMm) return null;
            var tomada = LugarDoTe(planta, dc, bacia.SaidaMm.Z - z + Extensao(plantaDaBacia));
            if (!tomada.HasValue) return null;
            // Entre os dois casos, o eixo do último tubo pode quebrar mais do que a luva monta.
            double marcado = Medida.Horizontal(planta[n - 1], planta[n]) - (tomada.Value.Trecho == n ? tomada.Value.AteOTeMm : 0);
            if (Math.Atan(q / 100) - Math.Atan(q / 100 - CreditoDaPortaLateral(porta, q, qb) / marcado) > TracadoRamal.LimiteDeAlinhamentoGraus * Math.PI / 180)
                return null;

            var trechos = new List<TrechoSanitario>();
            void Tubo(Ponto a, Ponto b, int dn, double carga, int? id) =>
                trechos.Add(new TrechoSanitario(a, b, dn, carga, TipoTrechoSanitario.Esgoto, id));
            var centro = quadro.Volta(juncao, cotaDaJuncao);
            var anterior = new Ponto(bacia.SaidaMm.X, bacia.SaidaMm.Y, z);
            Tubo(bacia.SaidaMm, anterior, db, cargaBacia, bacia.Id);
            for (int i = 1; i <= m; i++)
            {
                z -= Medida.Horizontal(plantaDaBacia[i - 1], plantaDaBacia[i]) * qb / 100;
                var ponto = i == m ? centro : quadro.Volta(plantaDaBacia[i], z);
                Tubo(anterior, ponto, db, cargaBacia, i == m ? (int?)null : bacia.Id);
                anterior = ponto;
            }
            var (trechoDoTe, ateOTe) = tomada.Value;
            Ponto te = default;
            double percorrido = 0;
            anterior = caixa.SaidaMm;
            for (int i = 1; i <= n; i++)
            {
                double reta = Medida.Horizontal(planta[i - 1], planta[i]);
                if (i == trechoDoTe)
                {
                    double f = ateOTe / reta;
                    te = quadro.Volta(new Ponto(planta[i - 1].X + (planta[i].X - planta[i - 1].X) * f,
                        planta[i - 1].Y + (planta[i].Y - planta[i - 1].Y) * f, 0), caixa.SaidaMm.Z - (percorrido + ateOTe) * q / 100);
                    Tubo(anterior, te, dc, cargaCaixa, caixa.Id);
                    anterior = te;
                }
                percorrido += reta;
                var ponto = i == n ? centro : quadro.Volta(planta[i], caixa.SaidaMm.Z - percorrido * q / 100);
                Tubo(anterior, ponto, dc, cargaCaixa, caixa.Id);
                anterior = ponto;
            }
            trechos.Last().PortaLateralMm = porta;
            Tubo(centro, new Ponto(d.PontoMm.X, d.PontoMm.Y, d.PontoMm.Z - falta), db, cargaBacia + cargaCaixa, null);
            var u = Medida.Diferenca(quadro.Volta(planta[trechoDoTe], 0), quadro.Volta(planta[trechoDoTe - 1], 0));
            double ux = -u.Y / Medida.Horizontal(default, u), uy = u.X / Medida.Horizontal(default, u);
            if (ux * (bacia.SaidaMm.X - te.X) + uy * (bacia.SaidaMm.Y - te.Y) > 0) { ux = -ux; uy = -uy; }
            Ventilar(te, ux * ladoDaAlca, uy * ladoDaAlca, 50, cargaBacia + cargaCaixa, caixa.Id, trechos).VentilaPecaId = bacia.Id;
            return (falta, comprimento + Extensao(plantaDaBacia), trechos);
        }

        // O tê vai no meio do espaço livre do trecho mais folgado: a 2 DN da boca, até a distância da tabela 1, longe dos joelhos e da junção.
        // Pelo tubo, da bacia à junção e dela ao tê, vale a distância do DN 100.
        private static (int Trecho, double AteOTeMm)? LugarDoTe(List<Ponto> planta, int dn, double daBaciaAJuncao)
        {
            (int, double)? melhor = null;
            double maiorFolga = -1e-6, percorrido = 0;
            double primeiro = Math.Max(2 * dn, Extensao(planta) + daBaciaAJuncao - DistanciaVentilada(100) + 1);
            for (int i = 1; i < planta.Count; i++)
            {
                double reta = Medida.Horizontal(planta[i - 1], planta[i]);
                double de = Math.Max(i == 1 ? 0 : JoelhoAteOTeMm, primeiro - percorrido);
                double ate = Math.Min(reta - (i == planta.Count - 1 ? MinimoDoTeAteJuncao(dn, 50) : JoelhoAteOTeMm),
                    DistanciaVentilada(dn) - 1 - percorrido);
                if (ate - de > maiorFolga) { maiorFolga = ate - de; melhor = (i, (de + ate) / 2); }
                percorrido += reta;
            }
            return melhor;
        }

        // Vértices do menor caminho nesses rumos, com os comprimentos mínimos. Null quando não cabe em planta.
        private static List<Ponto> Encaixar(Ponto de, Ponto ate, double[] rumos, double[] minimos)
        {
            Ponto Eixo(double graus) => new Ponto(Math.Cos(graus * Math.PI / 180), Math.Sin(graus * Math.PI / 180), 0);
            int n = rumos.Length;
            if (n == 1)
            {
                double direto = Math.Atan2(ate.Y - de.Y, ate.X - de.X) * 180 / Math.PI;
                return Medida.Horizontal(de, ate) >= minimos[0] &&
                    Math.Abs(Math.IEEERemainder(direto - rumos[0], 360)) <= AcomodacaoDoRumoGraus ? new List<Ponto> { de, ate } : null;
            }
            Ponto a = Eixo(rumos[n - 2]), b = Eixo(rumos[n - 1]);
            double det = a.X * b.Y - a.Y * b.X;
            if (Math.Abs(det) < 1e-9) return null;
            double dx = ate.X - de.X, dy = ate.Y - de.Y;
            double p0 = (dx * b.Y - dy * b.X) / det, u0 = (a.X * dy - a.Y * dx) / det;
            if (n == 2)
                return p0 < minimos[0] - 1e-6 || u0 < minimos[1] - 1e-6 ? null : new List<Ponto> { de, Avancar(de, a.X, a.Y, p0, 0), ate };
            Ponto e0 = Eixo(rumos[0]);
            double dp = -(e0.X * b.Y - e0.Y * b.X) / det, du = -(a.X * e0.Y - a.Y * e0.X) / det;
            double livreMin = minimos[0], livreMax = double.PositiveInfinity;
            if (!LimitarIntervaloAfim(p0, dp, minimos[1], ref livreMin, ref livreMax) ||
                !LimitarIntervaloAfim(u0, du, minimos[2], ref livreMin, ref livreMax)) return null;
            // O comprimento total varia com taxa 1 + dp + du. Escolha a extremidade mais curta.
            double livre = 1 + dp + du < -1e-9 && !double.IsInfinity(livreMax) ? Math.Max(livreMin, livreMax) : livreMin;
            var inicio = Avancar(de, e0.X, e0.Y, livre, 0);
            return new List<Ponto> { de, inicio, Avancar(inicio, a.X, a.Y, p0 + dp * livre, 0), ate };
        }

        private static bool LimitarIntervaloAfim(double baseMm, double taxa, double minimoMm, ref double min, ref double max)
        {
            if (Math.Abs(taxa) < 1e-9) return baseMm >= minimoMm - 1e-6;
            double fronteira = (minimoMm - baseMm) / taxa;
            if (taxa > 0) min = Math.Max(min, fronteira);
            else max = Math.Min(max, fronteira);
            return min <= max + 1e-6;
        }

        private static double Extensao(List<Ponto> planta) =>
            Enumerable.Range(1, planta.Count - 1).Sum(i => Medida.Horizontal(planta[i - 1], planta[i]));

        // Planta com a boca na origem e o escoamento no X. O espelho troca o lado da caixa.
        private sealed class QuadroDaBoca
        {
            private readonly Ponto _boca;
            private readonly double _x, _y;
            private readonly int _espelho;

            public QuadroDaBoca(DestinoSanitario d, int espelho)
            {
                double h = Medida.Horizontal(default, d.DirecaoExterna);
                _boca = d.PontoMm; _x = -d.DirecaoExterna.X / h; _y = -d.DirecaoExterna.Y / h; _espelho = espelho;
            }

            public Ponto Ida(Ponto p)
            {
                double dx = p.X - _boca.X, dy = p.Y - _boca.Y;
                return new Ponto(dx * _x + dy * _y, (dy * _x - dx * _y) * _espelho, 0);
            }

            public Ponto Volta(Ponto p, double z) =>
                new Ponto(_boca.X + p.X * _x - p.Y * _espelho * _y, _boca.Y + p.X * _y + p.Y * _espelho * _x, z);

            public double Rumo(Ponto direcao) =>
                Math.Atan2((direcao.Y * _x - direcao.X * _y) * _espelho, direcao.X * _x + direcao.Y * _y) * 180 / Math.PI;
        }
    }
}
