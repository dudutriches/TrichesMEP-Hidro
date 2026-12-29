using System;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    // A reserva é ensaiada no Revit quando a primeira geometria da opção não monta. Se ela for a mesma, o ensaio repete a falha.
    public class ReservaDeMontagemTests
    {
        private static Ponto P(double x, double y, double z = 0) => new Ponto(x, y, z);

        private static bool Iguais(ImplantacaoSanitaria a, ImplantacaoSanitaria b) =>
            a.Posicoes.Zip(b.Posicoes, (p, o) => Perto(p.CentroPropostoMm, o.CentroPropostoMm) && Math.Abs(p.RotacaoGraus - o.RotacaoGraus) < .1).All(i => i) &&
            a.Rede.Trechos.Count == b.Rede.Trechos.Count && a.Rede.Trechos.Zip(b.Rede.Trechos,
                (t, o) => t.DnMm == o.DnMm && Perto(t.InicioMm, o.InicioMm) && Perto(t.FimMm, o.FimMm)).All(i => i);

        private static bool Perto(Ponto a, Ponto b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) + Math.Abs(a.Z - b.Z) < 1;

        [Fact]
        public void AReservaTemOutraGeometria()
        {
            double n = Math.Sqrt(1.0001);
            var opcoes = GeradorImplantacoes.Gerar(new[]
            {
                new PecaSanitaria(1, TipoPecaSanitaria.CaixaSifonada, P(0, 0), 50) { DirecaoSaida = P(0, 1) },
                new PecaSanitaria(2, TipoPecaSanitaria.Bacia, P(635.3, -37, 331.6), 100) { DirecaoSaida = P(0, 0, -1) }
            }, new ContextoImplantacao
            {
                Destinos = new[] { new DestinoSanitario(3, 0, TipoTrechoSanitario.Esgoto, P(-121.8, 1256.7, -285.9), P(-1 / n, 0, .01 / n), 100) }
            });
            var comReserva = opcoes.Where(o => o.ReservaDeMontagem != null).ToArray();
            Assert.NotEmpty(comReserva);
            Assert.All(comReserva, o => Assert.False(Iguais(o, o.ReservaDeMontagem), o.Nome));
        }
    }
}
