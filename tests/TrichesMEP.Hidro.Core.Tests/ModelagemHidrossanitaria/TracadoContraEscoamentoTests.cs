using System;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class TracadoContraEscoamentoTests
    {
        private static readonly DerivacaoRamal Principal = Trecho(7, 0, 0, 1000, 75).Projetar(0, 0, 200);
        private static TrechoPrincipalRamal Trecho(int id, double x, double y, double z, double dn) =>
            new TrechoPrincipalRamal(id, new Ponto(x - 2000, y, z + 20), new Ponto(x + 2000, y, z - 20), dn, 5);

        // A ponta alta fica 1 m a montante da principal. O produto escalar do ramo com o eixo real
        // do coletor : cos(ângulo) = (cos(planta) + s_r*s_t)/(sqrt(1+s_r²)*sqrt(1+s_t²)).
        private static Ponto Alto(double graus, double percentual, double altura)
        {
            double s = percentual / 100, t = .01;
            double c = Math.Cos(graus * Math.PI / 180) * Math.Sqrt((1 + s * s) * (1 + t * t)) - s * t;
            return new Ponto(-1000 * c, -1000 * Math.Sqrt(1 - c * c), 1000 + altura);
        }

        [Theory]
        [InlineData(45)]
        [InlineData(90)]
        public void Principal75RecebeRamal50MesmoComecandoADesenharPeloColetor(double angulo)
        {
            Ponto alto = Alto(angulo, 2, 20);
            var r = TracadoContraEscoamento.DaPrincipal(Principal, 2, 50, 100, null, null, alto, 50, false, null);
            Assert.Null(r.SemRota);
            var a = Assert.Single(r.Alternativas);
            var p = a.Rota.PontosMm;
            Assert.Equal(angulo, r.AnguloNaPrincipal);
            Assert.Equal(50, a.Rota.DiametroMm);
            Assert.Equal(75, Principal.DiametroMm);
            Assert.Equal(50, r.SaidaNoDesenho.DiametroMm);
            Assert.Equal(alto.X, p[0].X, 7);
            Assert.Equal(alto.Y, p[0].Y, 7);
            Assert.Equal(1020, p[0].Z, 7);
            Assert.Equal(Principal.PontoMm.Z, p.Last().Z);
            Assert.Equal(angulo, ApoioRamal.AnguloGraus(p[0], p[1], new Ponto(100, 0, 999)), 7);
            Assert.Contains("Escoamento para o tubo 7", r.AvisoPara(a));
        }

        [Fact]
        public void DerivacaoASeguirOEscoamentoTambemUsaODiametroEscolhido()
        {
            Ponto alto = Alto(45, 2, 20);
            var cursor = new Ponto(-alto.X, -alto.Y, 980);
            var d = DestinoRamal.AvaliarSaidaLateral(Principal, 2, 100, null, null, cursor, 50, false, null, 50);
            Assert.Null(d.SemRota);
            var rota = Assert.Single(d.Alternativas).Rota;
            Assert.Equal(50, rota.DiametroMm);
            Assert.Equal(1000, rota.PontosMm[0].Z);
            Assert.Equal(980, rota.PontosMm.Last().Z, 7);
            Assert.Equal(45, d.AnguloNaOrigem);
        }

        [Fact]
        public void EntreBocaNiveladaEPrincipalAjustaAQuedaSemAplicarOLimiteDaLuva()
        {
            Ponto alto = Alto(45, 2.5, 25);
            var eixo = new Ponto(-alto.X / 1000, -alto.Y / 1000, 0);
            var saida = SaidaRamal.DePeca(alto, eixo.X, eixo.Y, 5, 50, 2, 100);
            var aFavor = CapturaPrincipalRamal.Avaliar(saida, Principal, 0);
            Assert.Equal(2.5, Assert.Single(aFavor.Alternativas).Rota.DeclividadePercentual, 7);
            var tubo = new SaidaRamal(alto, eixo.X, eixo.Y, 5, 50, 2, 100);
            Assert.Contains("luva", CapturaPrincipalRamal.Avaliar(tubo, Principal, 0).Recusa);

            var boca = PontaLivreRamal.DePeca(151, 1, alto, eixo, 50, 5, DirecaoFluxoBoca.Saida);
            var contra = TracadoContraEscoamento.DaPrincipal(Principal, 2, 50, 100, new[] { boca }, null, alto, 50, true, null);
            Assert.Equal(2.5, Assert.Single(contra.Alternativas).Rota.DeclividadePercentual, 7);
            Assert.True(contra.PontaApontada.BocaDePeca);
            Assert.Equal(DirecaoFluxoBoca.Saida, contra.PontaApontada.Fluxo);
        }

        [Fact]
        public void CapturaAPontaAltaComIdConectorDirecaoECotaReais()
        {
            Ponto alto = Alto(45, 2, 20);
            var sentido = new Ponto(-alto.X / 1000, -alto.Y / 1000, -.02);
            var ponta = new PontaLivreRamal(151, 1, alto, sentido, 50, 5);
            var r = TracadoContraEscoamento.DaPrincipal(Principal, 2, 50, 100, new[] { ponta }, null, alto, 50, true, null);
            Assert.Null(r.SemRota);
            Assert.NotEmpty(r.Alternativas);
            Assert.Equal(151, r.PontaApontada.TuboId);
            Assert.Equal(1, r.PontaApontada.ConectorId);
            Assert.Equal(alto.Z, r.PontaApontada.PosicaoMm.Z);
            Assert.Equal(sentido.Z, r.PontaApontada.Direcao.Z);
            Assert.Equal(alto.Z, r.Alternativas[0].Rota.PontosMm[0].Z, 8);
            var destino = DestinoRamal.DoContraEscoamento(r);
            Assert.Equal(151, destino.PontaApontada.TuboId);
            Assert.Equal(1020, destino.PontoMm.Z);
            Assert.Equal(45, destino.AnguloNaOrigem);
            Assert.Same(r.Alternativas[0], destino.Alternativas[0]);
        }

        [Theory]
        [InlineData(15, "Eleve a tubulação afluente em cerca de 0,5 cm.")]
        [InlineData(50, "Baixe a tubulação afluente em cerca de 3 cm ou escolha outro percurso.")]
        public void FaltaOuExcessoDeAlturaSeRefereAPontaAfluenteReal(double altura, string esperado)
        {
            Ponto alto = Alto(45, 2, altura);
            var ponta = new PontaLivreRamal(151, 1, alto, new Ponto(-alto.X / 1000, -alto.Y / 1000, -.02), 50, 5);
            var r = TracadoContraEscoamento.DaPrincipal(Principal, 2, 50, 100, new[] { ponta }, null, alto, 50, true, null);
            Assert.Empty(r.Alternativas);
            Assert.StartsWith(esperado, r.SemRota);
            Assert.Contains("eixo da principal", r.SemRota);
            Assert.Contains("boca da conexão", r.SemRota);
        }

        [Fact]
        public void ContraEscoamentoRefleteACotaMasPreservaOFundoDaPontaMenor()
        {
            var jusante = new SaidaRamal(new Ponto(0, 0, 1000), 1, 0, 5, 100, 2, 200);
            var ponta = new PontaLivreRamal(51, 1, new Ponto(1000, 0, 995), new Ponto(-1, 0, -.02), 50, 5);
            var destino = TracadoContraEscoamento.DaPonta(jusante, -2, new[] { ponta }, null, ponta.PosicaoMm, 50, true, null);
            Assert.Null(destino.SemRota);
            var rota = Assert.Single(destino.Alternativas).Rota;
            Assert.Equal(1020, rota.PontosMm[0].Z, 7);
            Assert.Equal(ponta.PosicaoMm.Z - 25, rota.PontosMm[0].Z - 50, 7);
        }

        [Fact]
        public void EntrePontasDoColetorParaMontanteAceitaAfluenteMenorERecusaMaior()
        {
            var jusante = new SaidaRamal(new Ponto(0, 0, 1000), 1, 0, 5, 100, 2, 200);
            var alto = new Ponto(1000, 0, 1020);
            DestinoRamal Apontar(double dn)
            {
                var ponta = new PontaLivreRamal(51, 1, alto, new Ponto(-1, 0, -.02), dn, 5);
                return DestinoRamal.DoContraEscoamento(TracadoContraEscoamento.DaPonta(
                    jusante, -2, new[] { ponta }, null, alto, 50, true, null));
            }
            var aceita = Apontar(50);
            Assert.Null(aceita.SemRota);
            var alternativa = Assert.Single(aceita.Alternativas);
            Assert.Equal(50, aceita.PontaApontada.DiametroMm);
            Assert.Equal(100, alternativa.Rota.DiametroMm);
            Assert.Equal(alto.Z, alternativa.Rota.PontosMm[0].Z, 7);
            Assert.Equal(1000, alternativa.Rota.PontosMm.Last().Z, 7);
            string aviso = aceita.AvisoPara(alternativa, null);
            Assert.Contains("DN 50", aviso);
            Assert.Contains("DN 100", aviso);

            var recusada = Apontar(150);
            Assert.Empty(recusada.Alternativas);
            Assert.Contains("O traçado não insere redução.", recusada.SemRota);
        }

        [Theory]
        [InlineData(2, 20)]
        [InlineData(2.5, 25)]
        public void DaPrincipalAvisaATransicaoNaPontaAltaMesmoAoAjustarAQueda(double queda, double altura)
        {
            Ponto alto = Alto(45, queda, altura);
            var ponta = new PontaLivreRamal(151, 1, alto, new Ponto(-alto.X / 1000, -alto.Y / 1000, -.02), 50, 5);
            var r = TracadoContraEscoamento.DaPrincipal(Principal, 2, 75, 150, new[] { ponta }, null, alto, 50, true, null);
            Assert.Null(r.SemRota);
            var alternativa = Assert.Single(r.Alternativas);
            Assert.Equal(queda, alternativa.Rota.DeclividadePercentual, 7);
            Assert.Equal(75, alternativa.Rota.DiametroMm);
            Assert.Equal(50, r.PontaApontada.DiametroMm);
            string aviso = r.AvisoPara(alternativa);
            Assert.Contains("transição", aviso, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("DN 50", aviso);
            Assert.Contains("DN 75", aviso);
        }

        [Fact]
        public void EntrePontasNoSentidoInversoSugereElevarSomenteAAfluente()
        {
            var jusante = new SaidaRamal(new Ponto(0, 0, 1000), 1, 0, 5, 50, 2, 100);
            var alta = new PontaLivreRamal(51, 1, new Ponto(1000, 0, 1015), new Ponto(-1, 0, -.02), 50, 5);
            var r = TracadoContraEscoamento.DaPonta(jusante, -2, new[] { alta }, null, alta.PosicaoMm, 50, true, null);
            Assert.Empty(r.Alternativas);
            Assert.Equal("Eleve a tubulação afluente em cerca de 0,5 cm. A estimativa usa as cotas das duas pontas.", r.SemRota);
        }

        [Fact]
        public void AjustaParaDoisEMeioPorCentoAntesDeRecusarAPontaAfluente()
        {
            Ponto alto = Alto(45, 2.5, 25);
            var ponta = new PontaLivreRamal(151, 1, alto, new Ponto(-alto.X / 1000, -alto.Y / 1000, -.02), 50, 5);
            var r = TracadoContraEscoamento.DaPrincipal(Principal, 2, 50, 100, new[] { ponta }, null, alto, 50, true, null);
            Assert.Null(r.SemRota);
            var a = Assert.Single(r.Alternativas);
            Assert.Equal(2.5, a.Rota.DeclividadePercentual, 7);
            Assert.Equal(alto.Z, a.Rota.PontosMm[0].Z, 7);
            Assert.Equal(Principal.PontoMm.Z, a.Rota.PontosMm.Last().Z, 7);
            Assert.Equal(45, r.AnguloNaPrincipal);
            Assert.Contains("giro", r.AvisoPara(a));
        }

        [Fact]
        public void CapturaCorpoAMontanteMantemAMesmaJunçãoDeChegadaEADeclividadeDasPrincipais()
        {
            Ponto alto = Alto(45, 2, 20);
            var outro = Trecho(91, alto.X, alto.Y, alto.Z, 75);
            var r = TracadoContraEscoamento.DaPrincipal(Principal, 2, 50, 100, null, new[] { outro }, alto, 50, true, null);
            Assert.Null(r.SemRota);
            Assert.Equal(91, r.DerivacaoApontada.TuboId);
            Assert.Equal(75, r.DerivacaoApontada.DiametroMm);
            Assert.Equal(outro.InicioMm.Z, r.DerivacaoApontada.Trecho.InicioMm.Z);
            Assert.Equal(alto.Z, r.DerivacaoApontada.PontoMm.Z, 7);
        }

        [Fact]
        public void ContinuacaoAPartirDaPontaAltaAindaSobeENormalizaAsCurvasParaMontagem()
        {
            var saida = new SaidaRamal(new Ponto(800, 0, 1020), 1, 0, 5, 50, 2, 100);
            var r = TracadoContraEscoamento.DaPonta(saida, -2, null, null, new Ponto(2700, 500, 0), 50, false, null);
            Assert.Null(r.SemRota);
            Assert.NotEmpty(r.Alternativas);
            foreach (var a in r.Alternativas)
            {
                var p = a.Rota.PontosMm;
                Assert.Equal(2700, p[0].X, 7);
                Assert.Equal(1020, p.Last().Z, 7);
                for (int i = 1; i < p.Count; i++) Assert.True(p[i - 1].Z > p[i].Z);
                for (int i = 2; i < p.Count; i++) Assert.Equal(45, ApoioRamal.AnguloGraus(p[i - 2], p[i - 1], p[i]), 7);
            }
        }

        [Fact]
        public void DNDoRamalPodeSerMenorEmDerivacaoEAExtensaoPorLuvaPreservaABitola()
        {
            Assert.True(OpcoesTracadoRamal.LerDiametro("", out double? herdado));
            Assert.Null(herdado);
            Assert.True(OpcoesTracadoRamal.LerDiametro("50", out double? dn));
            Assert.Equal(50, dn.Value);
            var o = new OpcoesTracadoRamal(null, dn, true);
            Assert.Null(o.ValidarDiametro(75, true));
            Assert.Contains("corpo", o.ValidarDiametro(75, false));
            Assert.Contains("igual ou maior", o.ValidarDiametro(40, true));
            Assert.False(OpcoesTracadoRamal.LerDiametro("-1", out _));
            Assert.Null(Principal.SaidaPara(-500, 500, 2, 100, 45, 100));
        }

        [Theory]
        [InlineData(0, true)]
        [InlineData(110, true)]
        [InlineData(2000, false)]
        public void SessaoPriorizaOUltimoTuboOuMostraOImpedimentoNoCruzamento(double acrescimo, bool valido)
        {
            Ponto p = Alto(45, 2, 20);
            var eixo = new Ponto(-p.X / 1000, -p.Y / 1000, -.02);
            var fixa = new Ponto(p.X, p.Y, p.Z + acrescimo);
            var livre = new Ponto(p.X * .04, p.Y * .04, 1000 + .8 + acrescimo);
            var ultimo = new UltimoTrechoRamal(5, 1, fixa, livre, eixo, 50, 5, 100, 101, 2);
            var final = new SaidaRamal(livre, eixo.X, eixo.Y, 5, 50, 2, 100);
            var extensao = DestinoRamal.AvaliarComPrincipais(final, Array.Empty<PontaLivreRamal>(),
                new[] { Principal.Trecho }, Principal.PontoMm, 10, true, null, 2);
            Assert.Empty(extensao.Alternativas);
            var d = extensao.ComReaproveitamento(ultimo, 2, null);
            Assert.Equal(5, d.Reaproveitamento.Tubo.TuboId);
            Assert.Equal(7, d.CorpoApontado.TuboId);
            Assert.Equal(valido, d.Alternativas.Any());
            if (valido && acrescimo > 0) Assert.Contains("dois joelhos de 45°", d.Alternativas[0].Nome);
            else if (valido) Assert.Contains("Reaproveita o tubo 5", d.AvisoPara(d.Alternativas[0], null));
            else Assert.Contains("ponta fixa", d.SemRota);
        }
    }
}
