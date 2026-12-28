using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Core.Geometria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.FerramentasMep
{
    public sealed class CadeiaMepTests
    {
        // Tubo horizontal em z = 0 com os dois conectores de ponta livres, direção para fora, DN 100.
        // Ids de conector 0 e 1 em todo elemento, como no ConnectorManager do Revit.
        private static ElementoMep El(int id, double x0, double y0, double x1, double y1)
        {
            double dx = x1 - x0, dy = y1 - y0, n = Math.Sqrt(dx * dx + dy * dy);
            return new ElementoMep(id, new[]
            {
                new ConectorMep(0, new Ponto(x0, y0, 0), new Ponto(-dx / n, -dy / n, 0), 100, false, "Piping", "Round"),
                new ConectorMep(1, new Ponto(x1, y1, 0), new Ponto(dx / n, dy / n, 0), 100, false, "Piping", "Round"),
            });
        }

        private static void AssertPonto(double x, double y, double z, Ponto p)
        {
            Assert.Equal(x, p.X, 3);
            Assert.Equal(y, p.Y, 3);
            Assert.Equal(z, p.Z, 3);
        }

        [Fact]
        public void CadeiaColinearTransladaUmPorVez() // C32
        {
            var p = CadeiaMep.Planejar(El(1, 0, 0, 1000, 0), new[] { El(2, 1300, 0, 2300, 0), El(3, 2600, 0, 3600, 0) }, 10, false);
            Assert.Equal(new[] { 2, 3 }, p.Select(x => x.IdElemento));
            Assert.Equal(new[] { 1, 2 }, p.Select(x => x.IdElementoFixo));
            Assert.Equal(1, p[1].Par.Fixo.Id); // conector 1 do elemento 2, não do 1
            Assert.Equal(0, p[1].Par.Movel.Id);
            AssertPonto(-300, 0, 0, p[0].TranslacaoMm);
            AssertPonto(-600, 0, 0, p[1].TranslacaoMm);
            Assert.Null(p[0].Rotacao);
        }

        [Fact]
        public void CadeiaComAlinhamentoCorrigeDesvioLateral() // C33
        {
            var p = CadeiaMep.Planejar(El(1, 0, 0, 1000, 0), new[] { El(2, 1300, 300, 2300, 300), El(3, 2600, -200, 3600, -200) }, 10, true);
            Assert.Equal(new[] { 2, 3 }, p.Select(x => x.IdElemento));
            AssertPonto(-300, -300, 0, p[0].TranslacaoMm);
            AssertPonto(-600, 200, 0, p[1].TranslacaoMm);
        }

        [Fact]
        public void CadeiaComAlinhamentoGiraEDepoisUsaAPontaGirada()
        {
            // O 2 está a 15° em planta; girado em torno da ponta (1300, 0), a outra ponta vai para (2300, 0).
            double c = Math.Cos(15 * Math.PI / 180) * 1000, s = Math.Sin(15 * Math.PI / 180) * 1000;
            var p = CadeiaMep.Planejar(El(1, 0, 0, 1000, 0), new[] { El(2, 1300, 0, 1300 + c, s), El(3, 2600, 0, 3600, 0) }, 10, true);
            Assert.Equal(new[] { 2, 3 }, p.Select(x => x.IdElemento));
            Assert.Equal(-15 * Math.PI / 180, p[0].Rotacao.Radianos, 6);
            AssertPonto(-300, 0, 0, p[0].TranslacaoMm);
            AssertPonto(-600, 0, 0, p[1].TranslacaoMm);
        }

        [Fact]
        public void ElementoJaLigadoAoFixoNaoSeMove()
        {
            // A está ligado ao fixo F em x = 1000 e entra como fixo; só B anda, até a ponta livre de A.
            var f = El(1, 0, 0, 1000, 0);
            var a = El(2, 1000, 0, 2000, 0);
            f = new ElementoMep(1, new[] { f.Conectores[0], Ligado(f.Conectores[1]) });
            a = new ElementoMep(2, new[] { Ligado(a.Conectores[0]), a.Conectores[1] });
            var p = CadeiaMep.Planejar(new[] { f, a }, new[] { El(3, 3300, 0, 4300, 0) }, 10, false);
            Assert.Single(p);
            Assert.Equal(3, p[0].IdElemento);
            Assert.Equal(2, p[0].IdElementoFixo);
            Assert.Equal(1, p[0].Par.Fixo.Id);
            Assert.Equal(0, p[0].Par.Movel.Id);
            AssertPonto(-1300, 0, 0, p[0].TranslacaoMm);
        }

        [Fact]
        public void SubconjuntoMovelPreLigadoAvancaInteiroEExpandePontaLivre()
        {
            var fixo = El(1, 0, 0, 1000, 0);
            fixo = new ElementoMep(1, new[] { Ligado(fixo.Conectores[0]), fixo.Conectores[1] });
            var a = El(2, 1300, 0, 2300, 0);
            var b = El(3, 2300, 0, 3300, 0);
            a = new ElementoMep(2, new[] { a.Conectores[0], Ligado(a.Conectores[1]) });
            b = new ElementoMep(3, new[] { Ligado(b.Conectores[0]), b.Conectores[1] });
            var grupos = new IReadOnlyList<ElementoMep>[] { new[] { a, b }, new[] { El(4, 3600, 0, 4600, 0) } };

            var p = CadeiaMep.Planejar(new[] { fixo }, grupos, 10, alinhar: false);

            Assert.Equal(new[] { 2, 4 }, p.Select(x => x.IdElemento));
            Assert.Equal(new[] { 1, 3 }, p.Select(x => x.IdElementoFixo));
            AssertPonto(-300, 0, 0, p[0].TranslacaoMm);
            AssertPonto(-600, 0, 0, p[1].TranslacaoMm);
            AssertPonto(3000, 0, 0, p[1].Par.Fixo.OrigemMm);
        }

        [Fact]
        public void SubconjuntoMovelPreLigadoNaoGeraSegundoPassoNaTraseiraDoFixoEGiraComoCorpoRigido()
        {
            var fixo = El(1, 0, 0, 1000, 0);
            double c = Math.Cos(15 * Math.PI / 180) * 1000, s = Math.Sin(15 * Math.PI / 180) * 1000;
            var a = El(2, 1300, 0, 1300 + c, s);
            var b = El(3, 1300 + c, s, 1300 + 2 * c, 2 * s);
            a = new ElementoMep(2, new[] { a.Conectores[0], Ligado(a.Conectores[1]) });
            b = new ElementoMep(3, new[] { Ligado(b.Conectores[0]), b.Conectores[1] });
            var grupos = new IReadOnlyList<ElementoMep>[] { new[] { a, b }, new[] { El(4, 3600, 0, 4600, 0) } };

            var p = CadeiaMep.Planejar(new[] { fixo }, grupos, 10, alinhar: true);

            Assert.Equal(new[] { 2, 4 }, p.Select(x => x.IdElemento));
            Assert.Equal(new[] { 1, 3 }, p.Select(x => x.IdElementoFixo));
            AssertPonto(1300, 0, 0, p[0].Rotacao.PivoMm);
            Assert.Equal(-15 * Math.PI / 180, p[0].Rotacao.Radianos, 6);
            AssertPonto(-300, 0, 0, p[0].TranslacaoMm);
            AssertPonto(3000, 0, 0, p[1].Par.Fixo.OrigemMm);
            AssertPonto(1, 0, 0, p[1].Par.Fixo.Direcao);
            AssertPonto(-600, 0, 0, p[1].TranslacaoMm);
            Assert.Equal(0, p[1].Rotacao.Radianos, 6);
        }

        private static ConectorMep Ligado(ConectorMep c) => new ConectorMep(c.Id, c.OrigemMm, c.Direcao, c.DnMm, true, c.Dominio, c.Forma);

        [Fact]
        public void SemParValidoACadeiaPara()
        {
            // O 2 está em L com o fixo: sem alinhar não tem par válido.
            var p = CadeiaMep.Planejar(El(1, 0, 0, 1000, 0), new[] { El(2, 1300, 300, 1300, 1300) }, 10, false);
            Assert.Empty(p);
        }
    }
}
