using System;
using System.Collections.Generic;
using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Core.Geometria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.FerramentasMep
{
    public sealed class EscolhaDeParTests
    {
        private static int _proximoId;

        // Os dois conectores de ponta de um tubo horizontal em z = 0, direção para fora, DN 100.
        private static IReadOnlyList<ConectorMep> Tubo(double x0, double y0, double x1, double y1, bool ligadoNoFim = false,
            string dominio = "Piping", bool ligadoNoInicio = false)
        {
            double dx = x1 - x0, dy = y1 - y0, n = Math.Sqrt(dx * dx + dy * dy);
            return new[]
            {
                new ConectorMep(++_proximoId, new Ponto(x0, y0, 0), new Ponto(-dx / n, -dy / n, 0), 100, ligadoNoInicio, dominio, "Round"),
                new ConectorMep(++_proximoId, new Ponto(x1, y1, 0), new Ponto(dx / n, dy / n, 0), 100, ligadoNoFim, dominio, "Round"),
            };
        }

        [Fact]
        public void ColinearesComFolgaEscolhemAsPontasVizinhas() // C01
        {
            var r = EscolhaDePar.Escolher(Tubo(0, 0, 1500, 0), Tubo(2000, 0, 3500, 0), 10, true);
            Assert.Equal(1500, r.Par.Fixo.OrigemMm.X, 3);
            Assert.Equal(2000, r.Par.Movel.OrigemMm.X, 3);
            Assert.Equal(500, r.Par.DistanciaMm, 3);
            Assert.Equal(-1, r.Par.Alinhamento, 6);
            Assert.Equal(MotivoSemPar.Nenhum, r.Motivo);
        }

        [Fact]
        public void PerpendicularEmLNaoTemPar() // C03
        {
            var r = EscolhaDePar.Escolher(Tubo(0, 0, 1500, 0), Tubo(2000, 500, 2000, 2000), 10, true);
            Assert.Null(r.Par);
            Assert.Equal(MotivoSemPar.MauAlinhamento, r.Motivo);
        }

        [Fact]
        public void AlinharMangueiraEscolheABocaLivreDoReguladorEAExtremidadeProxima()
        {
            // Coordenadas relativas à saída do regulador de segundo estágio. A entrada liga à rede existente.
            var regulador = new[]
            {
                new ConectorMep(1, new Ponto(0, 0, -148.309), new Ponto(0, 0, -1), 20, true, "Piping", "Round"),
                new ConectorMep(2, new Ponto(0, 0, 0), new Ponto(0, 0, 1), 20, false, "Piping", "Round"),
            };
            var mangueira = new[]
            {
                new ConectorMep(1, new Ponto(27.864, -4.466, -6.873), new Ponto(-1, 0, 0), 20, false, "Piping", "Round"),
                new ConectorMep(2, new Ponto(427.864, -4.505, -6.873), new Ponto(1, 0, 0), 20, false, "Piping", "Round"),
            };
            var par = EscolhaDePar.Escolher(regulador, mangueira, 5, exigirOpostos: false).Par;
            Assert.Equal(2, par.Fixo.Id);
            Assert.Equal(1, par.Movel.Id);
            Assert.Equal(29.045, par.DistanciaMm, 3);
            Assert.Equal(Math.PI / 2, Math.Abs(MovimentoMep.ParaOpor(par).Radianos), 8);
            Assert.Equal(MotivoSemPar.MauAlinhamento, EscolhaDePar.Escolher(regulador, mangueira, 5, exigirOpostos: true).Motivo);
        }

        [Fact]
        public void PontasDistantesLigadasNaoEscondemOMauAlinhamento()
        {
            var r = EscolhaDePar.Escolher(Tubo(0, 0, 1500, 0, ligadoNoInicio: true),
                Tubo(2000, 500, 2000, 2000, ligadoNoFim: true), 10, true);
            Assert.Null(r.Par);
            Assert.Equal(MotivoSemPar.MauAlinhamento, r.Motivo);

            var soUmLado = EscolhaDePar.Escolher(Tubo(0, 0, 1500, 0, ligadoNoInicio: true), Tubo(2000, 500, 2000, 2000), 10, true);
            Assert.Equal(MotivoSemPar.MauAlinhamento, soUmLado.Motivo);
        }

        [Fact]
        public void TodosLigadosDaoSemConectorLivre()
        {
            var r = EscolhaDePar.Escolher(Tubo(0, 0, 1500, 0, ligadoNoFim: true, ligadoNoInicio: true), Tubo(2000, 0, 3500, 0), 10, true);
            Assert.Null(r.Par);
            Assert.Equal(MotivoSemPar.SemConectorLivre, r.Motivo);
        }

        [Fact]
        public void QuinzeGrausSoPassaSemExigirOpostos() // C07
        {
            Assert.Null(EscolhaDePar.Escolher(Tubo(0, 0, 1500, 0), Tubo(2000, 300, 3352, 662), 10, true).Par);
            Assert.NotNull(EscolhaDePar.Escolher(Tubo(0, 0, 1500, 0), Tubo(2000, 300, 3352, 662), 10, false).Par);
        }

        [Fact]
        public void ConectorLigadoERecusado()
        {
            var r = EscolhaDePar.Escolher(Tubo(0, 0, 1500, 0, ligadoNoFim: true), Tubo(2000, 0, 3500, 0), 10, true);
            Assert.Equal(0, r.Par.Fixo.OrigemMm.X, 3);
            Assert.Equal(3500, r.Par.Movel.OrigemMm.X, 3);
            Assert.True(r.Recusas[MotivoSemPar.SemConectorLivre] >= 2);
        }

        [Fact]
        public void DominioDiferenteERecusado()
        {
            var r = EscolhaDePar.Escolher(Tubo(0, 0, 1500, 0), Tubo(2000, 0, 3500, 0, dominio: "Hvac"), 10, true);
            Assert.Null(r.Par);
            Assert.Equal(MotivoSemPar.DominioOuFormaDiferente, r.Motivo);
        }

        [Fact]
        public void MesmoElementoComoFixoEMovelERecusado()
        {
            Assert.Equal("Escolha dois elementos diferentes.", ValidacaoDeEscolha.DoisElementos(7, 7));
            Assert.Null(ValidacaoDeEscolha.DoisElementos(7, 8));
        }

        [Fact]
        public void GirarPorRodriguesLevaXEmYNoQuartoDeVolta()
        {
            var v = Vetor.Girar(new Ponto(2, 0, 0), new Ponto(0, 0, 1), Math.PI / 2);
            Assert.Equal(0, v.X, 9);
            Assert.Equal(2, v.Y, 9);
            Assert.Equal(0, v.Z, 9);
        }
    }
}
