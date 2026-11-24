using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class RecintoRetangularTests
    {
        private static Ponto P(double x, double y) => new Ponto(x, y, 900);
        private static ParedeImplantacao S(int id, double x0, double y0, double x1, double y1) =>
            new ParedeImplantacao(id, P(x0,y0), P(x1,y1));
        private static List<ParedeImplantacao> Sala() => new List<ParedeImplantacao> {
            S(18,0,0,3000,0), S(22,3000,0,3000,2400), S(35,3000,2400,0,2400), S(41,0,2400,0,0) };

        [Fact]
        public void ReconheceOMesmoRecintoMaisProximoEm24OrientacoesDoVinculo()
        {
            for (int i = 0; i < 24; i++)
            {
                double ang = i * Math.PI / 12, c = Math.Cos(ang), s = Math.Sin(ang);
                Ponto Transformar(Ponto p) => new Ponto(107320 + p.X*c - p.Y*s, -55100 + p.X*s + p.Y*c, p.Z + 3250);
                var espessas = Sala();
                espessas.AddRange(new[] { S(18,-150,-150,3150,-150), S(22,3150,-150,3150,2550), S(35,3150,2550,-150,2550),
                    S(41,-150,2550,-150,-150), S(49,-150,-1100,3150,-1100) });
                var segmentos = espessas.Select(w => new ParedeImplantacao(w.Id,Transformar(w.InicioMm),Transformar(w.FimMm))).ToArray();
                var piso = Transformar(new Ponto(0,0,0));
                var a = RecintoRetangular.Reconhecer("vinculo", Transformar(P(1300,1000)), piso, segmentos, segmentos);
                var b = RecintoRetangular.Reconhecer("vinculo", Transformar(P(220,160)), piso, segmentos, segmentos);
                Assert.NotNull(a); Assert.Equal(a.Id, b.Id); Assert.False(a.BoxConfirmado);
                Assert.Equal(new[] {18,22,35,41}, a.Paredes.Select(w => w.Id).OrderBy(id=>id));
                var esperado = Transformar(P(0,0));
                Assert.Contains(a.ContornosMm.Single(), p => Math.Abs(p.X - esperado.X) < 0.01 && Math.Abs(p.Y - esperado.Y) < 0.01 && p.Z == piso.Z);
            }
        }

        [Theory]
        [InlineData("abertura")]
        [InlineData("curta")]
        [InlineData("divisoria")]
        [InlineData("duplicada")]
        [InlineData("curva")]
        [InlineData("incompleta")]
        public void RejeitaLimitesAmbiguosAbertosOuNaoRetos(string caso)
        {
            var lados = Sala();
            if (caso == "abertura")
            {
                lados.RemoveAt(0); lados.Add(S(18,0,0,1900,0)); lados.Add(S(18,2600,0,3000,0));
                lados.Add(S(48,0,-1100,3000,-1100)); // A parede do corredor além da porta não completa a face.
            }
            if (caso == "curta") lados[0] = S(18,80,0,3000,0);
            if (caso == "divisoria") lados.Add(S(51,2400,1500,2550,1710)); // Fora dos quatro raios de sondagem.
            if (caso == "duplicada") lados.Add(S(81,0,0,3000,0));
            if (caso == "incompleta") lados.RemoveAt(2);
            var retas = caso == "curva" ? lados.Skip(1).ToList() : lados;
            Assert.Null(RecintoRetangular.Reconhecer("host",P(1300,1000),new Ponto(0,0,0),lados,retas));
        }

        [Fact]
        public void UmaFacePartidaEmTrechosContiguosDoMesmoElementoContinuaFechada()
        {
            var lados = Sala(); lados.RemoveAt(0);
            lados.Add(S(18,0,0,1380,0)); lados.Add(S(18,1380,0,3000,0));
            Assert.NotNull(RecintoRetangular.Reconhecer("host",P(1380,800),new Ponto(0,0,0),lados,lados));
        }
    }
}
