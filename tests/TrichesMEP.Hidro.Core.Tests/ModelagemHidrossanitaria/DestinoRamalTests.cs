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
            Assert.Contains("20 mm acima", recusada.SemRota);

            DestinoRamal livre = Avaliar(150, 0);
            Assert.Empty(livre.Alternativas);
            Assert.Contains("Trecho reto de 150 mm", livre.SemRota);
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
            Assert.Contains("150 mm", Motivo(150, 0));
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
