using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Core.Geometria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.FerramentasMep
{
    public sealed class EscolhaDeParTests
    {
        private static int _proximoId;

        // Os dois conectores de ponta de um tubo horizontal em z = 0, direção para fora.
        private static IReadOnlyList<ConectorMep> Tubo(double x0, double y0, double x1, double y1, bool ligadoNoFim = false,
            string dominio = "Piping", bool ligadoNoInicio = false, double dn = 100)
        {
            double dx = x1 - x0, dy = y1 - y0, n = Math.Sqrt(dx * dx + dy * dy);
            return new[]
            {
                new ConectorMep(++_proximoId, new Ponto(x0, y0, 0), new Ponto(-dx / n, -dy / n, 0), dn, ligadoNoInicio, dominio, "Round"),
                new ConectorMep(++_proximoId, new Ponto(x1, y1, 0), new Ponto(dx / n, dy / n, 0), dn, ligadoNoFim, dominio, "Round"),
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
        public void DesalinhamentoViraPerguntaComOGiroDoMovel()
        {
            var fixo = Tubo(0, 0, 1500, 0);
            var emL = Tubo(2000, 500, 2000, 2000);
            Assert.Equal("Os conectores não estão alinhados. Girar o elemento móvel em 90° para alinhar e conectar?",
                EscolhaDePar.PerguntaDeGiro(fixo, emL));
            // DN diferente com 12°, que a redução não aceita.
            Assert.Contains("em 12° para", EscolhaDePar.PerguntaDeGiro(fixo, Tubo(2000, 300, 3369, 591, dn: 75)));

            var ligada = new[] { emL[0], new ConectorMep(9, emL[1].OrigemMm, emL[1].Direcao, emL[1].DnMm, true, emL[1].Dominio, emL[1].Forma) };
            Assert.EndsWith("Ele já está ligado a outras peças, e o giro pode deslocá-las.", EscolhaDePar.PerguntaDeGiro(fixo, ligada));
        }

        [Fact]
        public void SoODesalinhamentoViraPergunta()
        {
            var fixo = Tubo(0, 0, 1500, 0);
            Assert.Null(EscolhaDePar.PerguntaDeGiro(fixo, Tubo(2000, 0, 3500, 0)));
            var semBocaLivre = Tubo(2000, 500, 2000, 2000)
                .Select(c => new ConectorMep(c.Id, c.OrigemMm, c.Direcao, c.DnMm, true, c.Dominio, c.Forma)).ToArray();
            Assert.Null(EscolhaDePar.PerguntaDeGiro(fixo, semBocaLivre));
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
        public void ConectarUsaOLimiteFixoDoPluginDeReferencia() // C88 a C91
        {
            double limite = EscolhaDePar.ToleranciaDoConectarGraus;
            Assert.Equal(18.195, limite, 3); // acos(0,95)
            var fixo = Tubo(0, 0, 1500, 0);
            var oito = EscolhaDePar.Escolher(fixo, Tubo(2000, 300, 3386, 495), limite, true);
            var doze = EscolhaDePar.Escolher(fixo, Tubo(2000, 300, 3369, 591), limite, true);
            var dezessete = EscolhaDePar.Escolher(fixo, Tubo(2000, 300, 3339, 709), limite, true);
            var vinte = EscolhaDePar.Escolher(fixo, Tubo(2000, 300, 3316, 779), limite, true);
            Assert.NotNull(oito.Par);
            Assert.NotNull(doze.Par);
            Assert.NotNull(dezessete.Par);
            Assert.Null(vinte.Par);
            Assert.Equal(MotivoSemPar.MauAlinhamento, vinte.Motivo);
            // Com a tolerância de 10° do modelo da bancada, os 12° não ligavam.
            Assert.Null(EscolhaDePar.Escolher(fixo, Tubo(2000, 300, 3369, 591), 10, true).Par);
        }

        [Fact]
        public void DnDiferenteSoValeComAsBocasAlinhadas() // C62 e C79
        {
            double limite = EscolhaDePar.ToleranciaDoConectarGraus;
            var fixo = Tubo(0, 0, 1500, 0);
            Assert.NotNull(EscolhaDePar.Escolher(fixo, Tubo(2000, 0, 3500, 0, dn: 75), limite, true).Par);
            // Desvio de 1% (0,57°) cabe no limite da luva; o de 2% (1,15°) não.
            Assert.NotNull(EscolhaDePar.Escolher(fixo, Tubo(2000, 0, 3500, 15, dn: 75), limite, true).Par);
            Assert.Null(EscolhaDePar.Escolher(fixo, Tubo(2000, 0, 3500, 30, dn: 75), limite, true).Par);
            var doze = Tubo(2000, 300, 3369, 591, dn: 75);
            Assert.Equal(MotivoSemPar.MauAlinhamento, EscolhaDePar.Escolher(fixo, doze, limite, true).Motivo);
            Assert.NotNull(EscolhaDePar.Escolher(fixo, doze, limite, false).Par); // Conectar e Alinhar gira antes

            // Redução solta a 3°, com a boca DN 75 virada para o fixo: recusa, em vez de levar a boca DN 100 à outra ponta.
            var reducao = new[]
            {
                new ConectorMep(1, new Ponto(2000, 0, 0), new Ponto(-0.99863, -0.05234, 0), 75, false, "Piping", "Round"),
                new ConectorMep(2, new Ponto(2060, 3, 0), new Ponto(0.99863, 0.05234, 0), 100, false, "Piping", "Round"),
            };
            Assert.Equal(MotivoSemPar.MauAlinhamento, EscolhaDePar.Escolher(fixo, reducao, limite, true).Motivo);

            // Na cadeia, só o desviado fica de fora.
            var passos = CadeiaMep.Planejar(new ElementoMep(1, fixo),
                new[] { new ElementoMep(2, Tubo(1600, 0, 3100, 0)), new ElementoMep(3, doze) }, limite, alinhar: false);
            Assert.Equal(2, Assert.Single(passos).IdElemento);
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
