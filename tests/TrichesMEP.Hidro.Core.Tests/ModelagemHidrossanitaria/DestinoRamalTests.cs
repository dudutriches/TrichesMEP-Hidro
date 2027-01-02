using System;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria.ApoioRamal;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class DestinoRamalTests
    {
        private const string Ensaio = "A montagem de ensaio falhou com este tipo de tubo: sem curva.";

        private static DestinoRamal Avaliar(double x, double y, PontaLivreRamal ponta = null, bool capturar = true, string soRetoPorque = null) =>
            DestinoRamal.Avaliar(Saida(), ponta == null ? new PontaLivreRamal[0] : new[] { ponta }, new Ponto(x, y, 0), 40, capturar, soRetoPorque);

        [Fact]
        public void CapturaNoCruzamentoDistinguePontaCorpoEPontoLivre()
        {
            var cursor = new Ponto(2000, 0, 0);
            // A componente X da principal compensa a queda dos dois tubos para o tê fazer 90° no espaço.
            var principal = new TrechoPrincipalRamal(15, new Ponto(2000.1, -1000, 990), new Ponto(1999.9, 1000, 970), 100, Sistema);
            DestinoRamal Apontar(bool permitir, params PontaLivreRamal[] pontas) =>
                DestinoRamal.AvaliarComPrincipais(Saida(), pontas, new[] { principal }, cursor, 40, permitir, null, 1);

            var ponta = Ponta(2000, 0, 980);
            Assert.Same(ponta, Apontar(true, ponta).Captura.Ponta);
            Assert.Null(Apontar(true, ponta).Principal);
            var corpo = Apontar(true);
            Assert.Null(corpo.Captura);
            Assert.Equal(15, corpo.Principal.Derivacao.TuboId);
            var reta = Assert.Single(corpo.Alternativas.Where(a => a.EhReta));
            Assert.Contains("90°", corpo.AvisoPara(reta, null));
            var livre = Apontar(false, ponta);
            Assert.Null(livre.Principal);
            Assert.Null(livre.Captura);
            Assert.NotEmpty(livre.Alternativas);
        }

        private static TrechoPrincipalRamal PrincipalDoTe(int id = 15, double dn = 100) =>
            new TrechoPrincipalRamal(id, new Ponto(2000.1, -1000, 990), new Ponto(1999.9, 1000, 970), dn, Sistema);

        [Theory]
        [InlineData(75)]
        [InlineData(100)]
        public void PontaMaiorTemPreferenciaSobreOCorpoEAvisaATransicaoSemMudarORamal(int dnPonta)
        {
            var saida = new SaidaRamal(new Ponto(0, 0, 1000), 1, 0, Sistema, 50, 1, 100);
            var ponta = Ponta(2015, 0, 979.85, dn: dnPonta);
            var destino = DestinoRamal.AvaliarComPrincipais(saida, new[] { ponta }, new[] { PrincipalDoTe() },
                new Ponto(2000, 0, 0), 40, true, null, 1);
            Assert.Null(destino.SemRota);
            Assert.Same(ponta, destino.PontaApontada);
            Assert.Null(destino.CorpoApontado);
            var alternativa = Assert.Single(destino.Alternativas);
            Assert.Equal(50, alternativa.Rota.DiametroMm);
            Assert.Equal(ponta.PosicaoMm.X, alternativa.Rota.PontosMm.Last().X, 7);
            string aviso = destino.AvisoPara(alternativa, null);
            Assert.Contains("transição", aviso, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("DN 50", aviso);
            Assert.Contains($"DN {dnPonta}", aviso);
        }

        [Fact]
        public void NoCorpoMaisProximoAPontaIncompativelCedeMasAPontaLigavelTemPreferencia()
        {
            var cursor = new Ponto(2000, 0, 0);
            var principal = PrincipalDoTe();
            DestinoRamal Apontar(PontaLivreRamal ponta, bool capturar) =>
                DestinoRamal.AvaliarComPrincipais(Saida(), new[] { ponta }, new[] { principal }, cursor, 40, capturar, null, 1);
            var isca = Ponta(2015, 0, 979.85, dn: 50);
            var corpo = Apontar(isca, true);
            Assert.Equal(15, corpo.CorpoApontado.TuboId);
            Assert.Null(corpo.PontaApontada);
            Assert.NotEmpty(corpo.Alternativas);
            var aceita = Ponta(2015, 0, 979.85);
            Assert.Same(aceita, Apontar(aceita, true).PontaApontada);
            var livre = Apontar(isca, false);
            Assert.Null(livre.CorpoApontado);
            Assert.Null(livre.PontaApontada);
            Assert.NotEmpty(livre.Alternativas);
        }

        [Fact]
        public void PontaNoCursorEmpateCorpoProprioOuPrincipalInviavelMantemAMesmaRecusa()
        {
            var principal = PrincipalDoTe();
            var cursor = new Ponto(2000, 0, 0);
            void Conferir(Ponto p, PontaLivreRamal ponta, params TrechoPrincipalRamal[] tubos)
            {
                var d = DestinoRamal.AvaliarComPrincipais(Saida(), new[] { ponta }, tubos, p, 40, true, null, 1);
                Assert.Same(ponta, d.PontaApontada);
                Assert.Null(d.CorpoApontado);
                Assert.Empty(d.Alternativas);
                Assert.Equal(CapturaRamal.Avaliar(Saida(), ponta).Recusa, d.SemRota);
            }
            var isca = Ponta(2015, 0, 979.85, dn: 50);
            Conferir(isca.PosicaoMm, isca, principal);
            var fora = new Ponto(2008, 0, 0);
            var empate = principal.Projetar(fora.X, fora.Y, 0).PontoMm;
            Conferir(fora, Ponta(empate.X, empate.Y, empate.Z, dn: 50), principal);
            Conferir(cursor, isca, PrincipalDoTe(isca.TuboId));
            var proprio = new TrechoPrincipalRamal(isca.TuboId, new Ponto(1000, 0, 990), isca.PosicaoMm, 50, Sistema);
            Conferir(cursor, isca, principal, proprio);
            Conferir(cursor, isca, PrincipalDoTe(dn: 40));
        }

        [Fact]
        public void PontaSoCedeSeOReaproveitamentoFecharComAsPecasDisponiveis()
        {
            var principal = new TrechoPrincipalRamal(75, new Ponto(-2000, 0, 1040), new Ponto(2000, 0, 960), 75, Sistema);
            var corte = principal.Projetar(0, 0, 100);
            var eixo = corte.SaidaPara(0, 100, 2, 100, 45);
            Ponto Em(double distancia) => new Ponto(-distancia * eixo.DirecaoX, -distancia * eixo.DirecaoY, 1109.44 + .02 * distancia);
            var ultimo = new UltimoTrechoRamal(50, 1, Em(1120.33), Em(38.43), new Ponto(eixo.DirecaoX, eixo.DirecaoY, -.02), 50, Sistema, 100, 88, 3);
            var saida = new SaidaRamal(ultimo.LivreMm, eixo.DirecaoX, eixo.DirecaoY, Sistema, 50, 2, 100);
            var isca = Ponta(0, 15, 1000, dn: 75);
            DestinoRamal Apontar(string filtro) => DestinoRamal.AvaliarComPrincipais(saida, new[] { isca }, new[] { principal },
                corte.PontoMm, 40, true, filtro, 2);
            var recusada = Apontar(null);
            Assert.Same(isca, recusada.PontaApontada);
            var corpo = recusada.ComReaproveitamento(ultimo, 2, null);
            Assert.Null(corpo.PontaApontada);
            Assert.Equal(75, corpo.CorpoApontado.TuboId);
            Assert.Equal(50, corpo.Reaproveitamento.Tubo.TuboId);
            Assert.Equal(ReaproveitamentoRamal.IdDesvioVertical, Assert.Single(corpo.Alternativas).Id);
            var soReta = Apontar(Ensaio).ComReaproveitamento(ultimo, 2, Ensaio);
            Assert.Same(isca, soReta.PontaApontada);
            Assert.Null(soReta.CorpoApontado);
            Assert.Equal(recusada.SemRota, soReta.SemRota);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void SaidaPeloCorpoAceitaAPrincipalMaisProximaNosDoisSentidos(bool contra)
        {
            TrechoPrincipalRamal Principal(int id, Ponto centro) => new TrechoPrincipalRamal(id,
                new Ponto(centro.X - 2000, centro.Y, centro.Z + 20), new Ponto(centro.X + 2000, centro.Y, centro.Z - 20), 75, Sistema);
            var origem = Principal(17, new Ponto(0, 0, 1000)).Projetar(0, 0, 100);
            var eixo = origem.SaidaPara(0, 100, 2, 100, 45);
            double h = contra ? -1000 : 1000;
            var p = new Ponto(h * eixo.DirecaoX, h * eixo.DirecaoY, 1000 - h * .02);
            var tubos = new[] { Principal(18, p) };
            var iscas = new[] { Ponta(p.X, p.Y + 15, p.Z, dn: 100) };
            var d = contra
                ? DestinoRamal.DoContraEscoamento(TracadoContraEscoamento.DaPrincipal(origem, 2, 50, 100, iscas, tubos, p, 40, true, null))
                : DestinoRamal.AvaliarSaidaLateral(origem, 2, 100, iscas, tubos, p, 40, true, null, 50);
            Assert.NotEmpty(d.Alternativas);
            Assert.Null(d.PontaApontada);
            Assert.Equal(18, d.CorpoApontado.TuboId);
            Assert.Equal(45, d.AnguloNaOrigem);
        }

        [Fact]
        public void NoContrafluxoAPontaQueFechaAposAjustarAInclinacaoConservaAPreferencia()
        {
            TrechoPrincipalRamal Principal(int id, Ponto centro) => new TrechoPrincipalRamal(id,
                new Ponto(centro.X - 2000, centro.Y, centro.Z + 20), new Ponto(centro.X + 2000, centro.Y, centro.Z - 20), 75, Sistema);
            var origem = Principal(17, new Ponto(0, 0, 1000)).Projetar(0, 0, 100);
            var eixo = origem.SaidaPara(0, 100, 2.5, 100, 45);
            var alta = new Ponto(-1000 * eixo.DirecaoX, -1000 * eixo.DirecaoY, 1025);
            var ponta = new PontaLivreRamal(81, 1, alta, new Ponto(eixo.DirecaoX, eixo.DirecaoY, -.02), 50, Sistema);
            var nominal = origem.SaidaPara(0, 100, 2, 100, 45);
            var cursor = new Ponto(-1015 * nominal.DirecaoX, -1015 * nominal.DirecaoY, 1020.3);
            var corpos = new[] { Principal(18, cursor) };
            TracadoContraEscoamento Apontar(params PontaLivreRamal[] pontas) =>
                TracadoContraEscoamento.DaPrincipal(origem, 2, 50, 100, pontas, corpos, cursor, 40, true, null);
            var semPonta = Apontar();
            Assert.Equal(18, semPonta.DerivacaoApontada.TuboId);
            Assert.NotEmpty(semPonta.Alternativas);
            var recuperada = Apontar(ponta);
            Assert.Equal(81, recuperada.PontaApontada.TuboId);
            Assert.Null(recuperada.DerivacaoApontada);
            Assert.Equal(2.5, Assert.Single(recuperada.Alternativas).Rota.DeclividadePercentual, 7);
        }

        [Theory]
        [InlineData(45, -1)]
        [InlineData(45, 1)]
        [InlineData(90, -1)]
        [InlineData(90, 1)]
        public void SaidaLateralEscolheAPecaQueSegueEmLinhaNaDirecaoDoCursor(double angulo, int lado)
        {
            var principal = new TrechoPrincipalRamal(18, new Ponto(-2000, 0, 1020), new Ponto(2000, 0, 980), 100, Sistema);
            DerivacaoRamal origem = principal.Projetar(0, 0, 200);
            SaidaRamal direcao = origem.SaidaPara(0, lado, 1, 200, angulo);
            var cursor = new Ponto(2000 * direcao.DirecaoX, 2000 * direcao.DirecaoY, 0);
            DestinoRamal destino = DestinoRamal.AvaliarSaidaLateral(origem, 1, 200, Array.Empty<PontaLivreRamal>(),
                Array.Empty<TrechoPrincipalRamal>(), cursor, 100, false, null);
            Assert.Equal(angulo, destino.AnguloNaOrigem);
            Assert.Equal(lado, Math.Sign(destino.SaidaLateral.DirecaoY));
            Assert.True(Assert.Single(destino.Alternativas).EhReta);
            Assert.Contains($"{angulo:0}°", destino.AvisoPara(destino.Alternativas[0], 18));
        }

        [Fact]
        public void SemPontaNoAlcanceODestinoEOPontoComAsRotasLivres()
        {
            DestinoRamal destino = Avaliar(3000, 500, Ponta(5000, 0, 950));
            Assert.Null(destino.Captura);
            Assert.Equal(3000, destino.PontoMm.X);
            Assert.Equal(500, destino.PontoMm.Y);
            Assert.Equal(new[] { "45-final", "45-inicio", "45-central" }, destino.Alternativas.Select(a => a.Id));
            Assert.Null(destino.Aviso);
        }

        [Fact]
        public void PontaNoAlcanceViraODestinoComAsRotasQueChegamNela()
        {
            var ponta = Ponta(2000, 0, 980);
            DestinoRamal destino = Avaliar(2010, 15, ponta);
            Assert.Same(ponta, destino.Captura.Ponta);
            Assert.Equal(2000, destino.PontoMm.X);
            Assert.Equal(0, destino.PontoMm.Y);
            Assert.Equal(980, destino.PontoMm.Z);
            Assert.Equal(new[] { "reta" }, destino.Alternativas.Select(a => a.Id));
        }

        [Fact]
        public void CapturaDesligadaMantemOPontoLivreSobOCursor()
        {
            DestinoRamal destino = Avaliar(2010, 15, Ponta(2000, 0, 980), capturar: false);
            Assert.Null(destino.Captura);
            Assert.Equal(2010, destino.PontoMm.X);
            // A 15 mm do eixo o ponto livre é projetado na reta da saída.
            Assert.Equal(new[] { "reta" }, destino.Alternativas.Select(a => a.Id));
        }

        [Fact]
        public void SemRotaOMotivoEODaPontaRecusadaOuODoPontoLivre()
        {
            DestinoRamal recusada = Avaliar(2000, 0, Ponta(2000, 0, 960));
            Assert.Empty(recusada.Alternativas);
            Assert.Contains("2 cm acima", recusada.SemRota);

            DestinoRamal livre = Avaliar(150, 0);
            Assert.Empty(livre.Alternativas);
            Assert.Contains("Trecho reto de 15 cm", livre.SemRota);
        }

        [Fact]
        public void ComRotaNaoHaMotivoDeSemRota()
        {
            DestinoRamal livre = Avaliar(3000, 500);
            Assert.NotEmpty(livre.Alternativas);
            Assert.Null(livre.SemRota);

            DestinoRamal capturada = Avaliar(2000, 0, Ponta(2000, 0, 980));
            Assert.NotEmpty(capturada.Alternativas);
            Assert.Null(capturada.SemRota);

            DestinoRamal soReto = Avaliar(3000, 0, soRetoPorque: Ensaio);
            Assert.Equal(new[] { "reta" }, soReto.Alternativas.Select(a => a.Id));
            Assert.Null(soReto.SemRota);
        }

        [Fact]
        public void AvisoDaCapturaAcompanhaAsRotas()
        {
            // Ponta em linha, 0,4 mm abaixo da cota da declividade: liga, e o aviso diz com quanto o último trecho chega.
            DestinoRamal destino = Avaliar(200, 0, Ponta(200, 0, 1000 - 200 * .01 - .4));
            Assert.NotEmpty(destino.Alternativas);
            Assert.Contains("o ramal chega a", destino.Aviso);
        }

        [Fact]
        public void SoComRamalRetoNaoCitaODesvioQueNaoOferece()
        {
            // Ensaio da curva reprovado: no eixo da saída o motivo é o da reta, com a medida; atrás dela, o de sempre;
            // fora do eixo, o do ensaio.
            string Motivo(double x, double y)
            {
                DestinoRamal destino = Avaliar(x, y, soRetoPorque: Ensaio);
                Assert.Empty(destino.Alternativas);
                return destino.SemRota;
            }
            string soReto = Ensaio + " Só o ramal reto fica disponível.";
            Assert.Contains("atrás", Motivo(-500, 0));
            Assert.Contains("atrás", Motivo(-500, 300));
            Assert.Contains("15 cm", Motivo(150, 0));
            Assert.Equal(soReto, Motivo(3000, 100));
            Assert.Equal(soReto, Motivo(600, 500));
            Assert.Equal(soReto, Motivo(3000, 500)); // o desvio a 45° caberia, mas a sessão não o oferece

            DestinoRamal reta = Avaliar(3000, 20, soRetoPorque: Ensaio);
            Assert.Equal(new[] { "reta" }, reta.Alternativas.Select(a => a.Id));
            Assert.Equal(Ensaio, reta.Aviso);
        }

        [Fact]
        public void SoComRamalRetoTiraDaPontaCapturadaAsRotasComCurva()
        {
            // Ponta paralela e deslocada: só rotas com duas curvas chegam nela. A ponta é aceita, as rotas saem e o
            // motivo é o do ensaio, não uma recusa da ponta.
            double comprimento = 2500 + 500 * Math.Sqrt(2);
            var ponta = Ponta(3000, 500, 1000 - comprimento / 100);
            Assert.NotEmpty(Avaliar(3000, 500, ponta).Alternativas);

            DestinoRamal destino = Avaliar(3000, 500, ponta, soRetoPorque: Ensaio);
            Assert.Null(destino.Captura.Recusa);
            Assert.Empty(destino.Alternativas);
            Assert.Equal(Ensaio + " Só o ramal reto fica disponível.", destino.SemRota);

            // Em linha com a saída a reta continua valendo, com o aviso do ensaio.
            DestinoRamal emLinha = Avaliar(2000, 0, Ponta(2000, 0, 980), soRetoPorque: Ensaio);
            Assert.Equal(new[] { "reta" }, emLinha.Alternativas.Select(a => a.Id));
            Assert.Equal(Ensaio, emLinha.Aviso);
        }
    }
}
