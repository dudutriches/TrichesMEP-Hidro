using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.FerramentasMep.Vetor;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    // Um lugar da junção medida, da boca do coletor ao pé da descida da bacia.
    internal sealed class LugarDaJuncaoLateral
    {
        internal LugarDaJuncaoLateral(double sobraEmDn, double tuboNoColetorMm, double tuboNaPernaMm, Ponto cotovelo, Ponto peDaBacia,
            PlanoDaJuncaoLateral plano)
        {
            SobraEmDn = sobraEmDn; TuboNoColetorMm = tuboNoColetorMm; TuboNaPernaMm = tuboNaPernaMm;
            Cotovelo = cotovelo; PeDaBacia = peDaBacia; Plano = plano;
        }

        // Tubo da caixa em planta, além do corpo da tomada de ventilação, em DN da caixa.
        internal double SobraEmDn { get; }
        internal double TuboNoColetorMm { get; }
        internal double TuboNaPernaMm { get; }
        internal Ponto Cotovelo { get; }
        internal Ponto PeDaBacia { get; }
        internal PlanoDaJuncaoLateral Plano { get; }
    }

    // Onde a junção medida cabe entre a caixa, a bacia e a boca do coletor. Com a inclinação da boca lateral fixa, todos os pontos andam em
    // linha reta com o tubo da caixa. Cada exigência vira uma reta ou uma parábola na sobra do tubo, e a faixa em que tudo cabe sai exata.
    internal sealed class LugaresDaJuncaoLateral
    {
        // Em centésimos de DN.
        private const int SobraMinima = 65, SobraMaxima = 400;
        // Em centésimos de por cento. Cada passo muda a altura da face lateral em 0,01 mm, o mesmo que a montagem tolera na bolsa.
        private const int InclinacaoMaxima = 150, InclinacaoMinima = -100;
        // O extremo da faixa entra recuado, para a montagem não cair em cima do limite.
        private const double RecuoDoExtremoMm = .1;
        private const double DesvioMaximoGraus = 1.2;

        private readonly PecaSanitaria _bacia, _caixa;
        private readonly PerfilJuncaoLateral _perfil;
        private readonly Ponto _boca, _coletor, _tronco, _saidaDaCaixa;
        private readonly double _recuoDaCurvaMm, _quedaMinimaPercentual;
        private readonly int _db, _dc;

        private LugaresDaJuncaoLateral(PecaSanitaria bacia, PecaSanitaria caixa, DestinoSanitario destino, Ponto tronco, Ponto saidaDaCaixa,
            int db, int dc, double quedaMinimaPercentual)
        {
            _bacia = bacia; _caixa = caixa; _perfil = destino.PerfilLateral;
            _boca = destino.PontoMm; _coletor = destino.DirecaoExterna; _recuoDaCurvaMm = destino.RecuoCurva45Mm.Value;
            _tronco = tronco; _saidaDaCaixa = saidaDaCaixa;
            _db = db; _dc = dc; _quedaMinimaPercentual = quedaMinimaPercentual;
        }

        internal static IEnumerable<LugarDaJuncaoLateral> Achar(PecaSanitaria bacia, PecaSanitaria caixa, DestinoSanitario destino,
            int db, int dc, double qb, double qc)
        {
            var nenhum = Enumerable.Empty<LugarDaJuncaoLateral>();
            if (!destino.RecuoCurva45Mm.HasValue || !caixa.DirecaoSaida.HasValue || !PerfilServe(destino, db, dc)) return nenhum;
            var coletor = destino.DirecaoExterna;
            if (Math.Abs(coletor.Z) > .12 || coletor.Z + 1e-7 < qb / Math.Sqrt(10000 + qb * qb)) return nenhum;
            Ponto rumo = EmPlanta(coletor), saida = EmPlanta(caixa.DirecaoSaida.Value), lateral = new Ponto(-rumo.Y, rumo.X, 0);
            // A caixa sai paralela ao coletor. A mudança de alinhamento é feita no DN maior.
            if (Produto(saida, rumo) > -Math.Cos(Math.PI / 180)) return nenhum;
            int lado = Math.Sign(Produto(Subtrair(caixa.SaidaMm, destino.PontoMm), lateral));
            if (lado == 0) return nenhum;
            var tronco = Unitario(Avanco(EmPlanta(Avanco(rumo, lateral, lado)), new Ponto(0, 0, 1), (qb + .01) / 100));
            return new LugaresDaJuncaoLateral(bacia, caixa, destino, tronco, saida, db, dc, qc + .002).EmOrdem();
        }

        private static bool PerfilServe(DestinoSanitario destino, int db, int dc)
        {
            var p = destino.PerfilLateral;
            return p != null && Math.Abs(p.DnTronco - db) <= .5 && Math.Abs(p.DnLateral - dc) <= .5 && Math.Abs(p.DnTronco - destino.DnMm) <= .5 &&
                p.CossenoLateral > .69 && p.CossenoLateral < .73 && Medida.Finito(p.FaceLateral) &&
                Medida.Positivo(p.ComprimentoTomada) && Medida.Positivo(p.ComprimentoTronco) &&
                CentroMm(p) > 0 && CentroMm(p) < p.ComprimentoTronco;
        }

        // Da maior sobra para a menor e, na mesma sobra, do menor desvio para o maior. Entram os dois extremos de cada faixa, em cada inclinação.
        // De cada sobra de 0,01 em 0,01 DN basta a de menor desvio: a inclinação quase não muda os choques, porque move a face cerca de 1 mm
        // na altura a cada 1%. Sai uma posição por vez, porque a primeira costuma servir.
        private IEnumerable<LugarDaJuncaoLateral> EmOrdem()
        {
            var faixas = Enumerable.Range(InclinacaoMinima, InclinacaoMaxima - InclinacaoMinima + 1).Select(i => BocaLateral(i / 100d))
                .SelectMany(boca => Faixas(boca).Select(f => (Boca: boca, f.De, f.Ate))).ToArray();
            var extremos = faixas.SelectMany(f =>
            {
                double recuo = Math.Min(RecuoDoExtremoMm / _dc, (f.Ate - f.De) / 2);
                return new[] { Em(f.Boca, f.De + recuo), Em(f.Boca, f.Ate - recuo) };
            }).ToLookup(l => (int)(l.SobraEmDn * 100));
            for (int centesimo = SobraMaxima; centesimo >= SobraMinima; centesimo--)
            {
                double sobra = centesimo / 100d;
                var maisAlinhado = faixas.Where(f => sobra >= f.De && sobra <= f.Ate).Select(f => Em(f.Boca, sobra))
                    .OrderBy(l => l.Plano.DesvioGraus).Take(1);
                foreach (var lugar in extremos[centesimo].Concat(maisAlinhado).OrderByDescending(l => l.SobraEmDn).ThenBy(l => l.Plano.DesvioGraus))
                    yield return lugar;
            }
        }

        // A boca lateral aponta para a caixa com a inclinação pedida: a normal dela e o caminho da saída da junção até a face.
        private (Ponto Normal, Ponto Face) BocaLateral(double inclinacaoPercentual)
        {
            var paraACaixa = Unitario(new Ponto(-_saidaDaCaixa.X, -_saidaDaCaixa.Y, inclinacaoPercentual / 100));
            var radial = Unitario(Avanco(paraACaixa, _tronco, -Produto(paraACaixa, _tronco)));
            var face = _perfil.FaceLateral;
            return (Unitario(Avanco(Escalar(_tronco, _perfil.CossenoLateral), radial, Seno(_perfil))),
                Avanco(Avanco(Escalar(_tronco, face.X), radial, face.Y), Vetorial(_tronco, radial), face.Z));
        }

        // As faixas de sobra em que tudo cabe com a boca nessa inclinação. Entre duas viradas seguidas nenhuma exigência troca de sinal.
        private IEnumerable<(double De, double Ate)> Faixas((Ponto Normal, Ponto Face) boca)
        {
            const double minima = SobraMinima / 100d, maxima = SobraMaxima / 100d, meia = (maxima - minima) / 2;
            double[] noInicio = Exigencias(Em(boca, minima)), noMeio = Exigencias(Em(boca, minima + meia)), noFim = Exigencias(Em(boca, maxima));
            var viradas = Enumerable.Range(0, noMeio.Length).SelectMany(i => Raizes(noInicio[i], noMeio[i], noFim[i]))
                .Where(u => u > 0 && u < 2).Select(u => minima + u * meia).Concat(new[] { minima, maxima }).OrderBy(s => s).ToArray();
            for (int i = 1; i < viradas.Length; i++)
                if (Exigencias(Em(boca, (viradas[i - 1] + viradas[i]) / 2)).All(folga => folga >= 0)) yield return (viradas[i - 1], viradas[i]);
        }

        // Raízes da reta ou parábola que passa por esses valores em 0, 1 e 2.
        private static IEnumerable<double> Raizes(double em0, double em1, double em2)
        {
            double a = (em0 - 2 * em1 + em2) / 2, b = em1 - em0 - a, delta = b * b - 4 * a * em0;
            if (delta < 0) yield break;
            double q = -(b + (b < 0 ? -1 : 1) * Math.Sqrt(delta)) / 2;
            yield return q / a;
            yield return em0 / q;
        }

        private LugarDaJuncaoLateral Em((Ponto Normal, Ponto Face) boca, double sobraEmDn)
        {
            // Da curva de 45° na boca do coletor até a face, na ponta do tubo da caixa, o que falta em planta divide-se entre o tubo no eixo
            // do coletor e o da perna a 45°.
            var curva = Avanco(Avanco(_boca, _coletor, _recuoDaCurvaMm), _tronco, _recuoDaCurvaMm);
            var falta = Subtrair(Avanco(_caixa.SaidaMm, _saidaDaCaixa, TuboDaCaixaMm(sobraEmDn)), Somar(curva, boca.Face));
            double seno = Vetorial(_coletor, _tronco).Z, noColetor = Vetorial(falta, _tronco).Z / seno, naPerna = Vetorial(_coletor, falta).Z / seno;
            var saida = Avanco(Avanco(curva, _coletor, noColetor), _tronco, naPerna);
            var face = Somar(saida, boca.Face);
            double alinhamento = Produto(Unitario(Subtrair(_caixa.SaidaMm, face)), boca.Normal);
            return new LugarDaJuncaoLateral(sobraEmDn, noColetor, naPerna, Avanco(_boca, _coletor, noColetor + _recuoDaCurvaMm),
                Avanco(saida, _tronco, _perfil.ComprimentoTronco + .85 * _db),
                new PlanoDaJuncaoLateral
                {
                    Centro = Avanco(saida, _tronco, CentroMm(_perfil)), Saida = saida, FaceLateral = face, NormalLateral = boca.Normal,
                    IdCaixa = _caixa.Id, IdBacia = _bacia.Id, DesvioGraus = Math.Acos(Math.Max(-1, Math.Min(1, alinhamento))) * 180 / Math.PI
                });
        }

        // O que sobra em cada exigência; negativo onde a junção não cabe. Todas são retas ou parábolas na sobra do tubo.
        private double[] Exigencias(LugarDaJuncaoLateral lugar)
        {
            var plano = lugar.Plano;
            Ponto tubo = Subtrair(_caixa.SaidaMm, plano.FaceLateral), bacia = Subtrair(_bacia.SaidaMm, lugar.PeDaBacia);
            double tubo2 = Produto(tubo, tubo), planta2 = Quadrado(bacia.X) + Quadrado(bacia.Y);

            double noColetor = lugar.TuboNoColetorMm - .4 * _db, naPerna = lugar.TuboNaPernaMm - .5 * _db;
            double queda = tubo.Z - _quedaMinimaPercentual / 100 * TuboDaCaixaMm(lugar.SobraEmDn);
            double desvio = Quadrado(Produto(tubo, plano.NormalLateral)) - Quadrado(Math.Cos(DesvioMaximoGraus * Math.PI / 180)) * tubo2;
            double geratriz = plano.FaceLateral.Z - _dc / 2d - (plano.Saida.Z - _db / 2d);
            // A tomada da caixa a 2 DN da boca (NBR 8160), com o corpo do tê antes da face.
            double tomada = tubo2 - Quadrado(2 * _dc + _perfil.ComprimentoTomada / 2);
            double afastamento = planta2 - Quadrado(_perfil.ComprimentoTronco / Math.Sqrt(2) + .6 * _db);
            // A bacia desce a 45°: a altura cobre a distância em planta e mais 1,35 DN.
            double altura = bacia.Z - 1.35 * _db, descida = Quadrado(altura) - planta2;
            return new[] { noColetor, naPerna, queda, desvio, geratriz, tomada, afastamento, altura, descida };
        }

        private double TuboDaCaixaMm(double sobraEmDn) => _perfil.ComprimentoTomada + sobraEmDn * _dc;
        // Da saída da junção ao encontro do eixo da lateral com o do tronco.
        private static double CentroMm(PerfilJuncaoLateral perfil) => perfil.FaceLateral.X - perfil.FaceLateral.Y * perfil.CossenoLateral / Seno(perfil);
        private static double Seno(PerfilJuncaoLateral perfil) => Math.Sqrt(1 - Quadrado(perfil.CossenoLateral));
        private static double Quadrado(double x) => x * x;
        private static Ponto EmPlanta(Ponto v) => Unitario(new Ponto(v.X, v.Y, 0));
        private static Ponto Avanco(Ponto de, Ponto rumo, double mm) => Somar(de, Escalar(rumo, mm));
    }
}
