using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class TextoTracadoRamalTests
    {
        private static EstadoTracadoRamal Com(double x, double y)
        {
            var estado = new EstadoTracadoRamal();
            estado.AtualizarDestino(new Ponto(x, y, 0),
                TracadoRamal.CalcularAlternativas(new Ponto(0, 0, 1000), 1, 0, x, y, 100, 1, 200));
            return estado;
        }

        [Fact]
        public void CartaoTrazPosicaoNomeEMedidasDaRota()
        {
            string[] linhas = TextoTracadoRamal.Cartao(Com(3000, 500), null, null).Split('\n');
            Assert.Equal(2, linhas.Length);
            Assert.Equal("1/3 · Desvio a 45° no final", linhas[0]);
            Assert.Contains("1% · desce 32 mm · DN 100", linhas[1]);
        }

        [Fact]
        public void CartaoAcrescentaAPontaCapturadaEAMensagem()
        {
            string[] linhas = TextoTracadoRamal.Cartao(Com(3000, 500), "Aviso da ligação.", 123).Split('\n');
            Assert.Equal(new[] { "Prende na ponta livre do tubo 123", "Aviso da ligação." }, new[] { linhas[2], linhas[3] });
            // Sem rota, só o motivo: nunca um cartão vazio quando há o que dizer.
            Assert.Equal("Motivo.", TextoTracadoRamal.Cartao(Com(-500, 0), "Motivo.", 123));
        }

        [Theory]
        [InlineData(false, false, false, "Clique fixa o destino  ·  Botão direito fixa sem prender em ponta  ·  Esc encerra")]
        [InlineData(false, true, false, "Clique fixa o destino  ·  Botão direito fixa sem prender em ponta  ·  Esc encerra")]
        [InlineData(false, false, true, "Clique fixa o destino  ·  Botão direito fixa sem prender em ponta  ·  Espaço troca a rota (1/3)  ·  Esc encerra")]
        [InlineData(false, true, true, "Clique fixa o destino  ·  Botão direito fixa sem prender em ponta  ·  Espaço troca a rota (1/3)  ·  Esc encerra")]
        [InlineData(true, false, false, "Clique ou Enter cria e segue  ·  Esc encerra")]
        [InlineData(true, true, false, "Clique ou Enter liga e encerra  ·  Esc encerra")]
        [InlineData(true, false, true, "Clique ou Enter cria e segue  ·  Espaço troca a rota (1/3)  ·  Esc encerra")]
        [InlineData(true, true, true, "Clique ou Enter liga e encerra  ·  Espaço troca a rota (1/3)  ·  Esc encerra")]
        public void AtalhosCompletosSeguemFixacaoCapturaEAlternativas(bool fixado, bool liga, bool variasRotas, string esperado)
        {
            var estado = Com(3000, variasRotas ? 500 : 0);
            if (fixado) Assert.True(estado.Fixar());
            Assert.Equal(esperado, TextoTracadoRamal.Atalhos(estado, false, liga));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void MontagemOcultaAtalhosComESemPontaCapturada(bool liga)
        {
            var estado = Com(3000, 500);
            Assert.True(estado.Fixar());
            Assert.Equal("Montando o ramal…", TextoTracadoRamal.Atalhos(estado, true, liga));
        }

        [Theory]
        [InlineData(-0.01, 1, true, 1)] // ponta que já desce 1 %
        [InlineData(0, 1, true, 0)] // ponta plana, ramal a 1 %: meio grau
        [InlineData(0, 1.4, true, 0)] // limites medidos no Revit: une a 1,4 %...
        [InlineData(0, 1.6, false, 0)] // ...e recusa a 1,6 %
        [InlineData(0, 2, false, 0)] // ponta plana, ramal a 2 %
        [InlineData(0.01, 1.5, false, -1)] // ponta que sobe no sentido da saída
        public void SaidaSoAceitaRamalAlinhadoComAPontaDeOrigem(double eixoZ, double declividade, bool alinhada, double queda)
        {
            Assert.Equal(alinhada, TracadoRamal.SaidaAlinhada(0.6, 0.8, eixoZ, declividade, out double quedaDaOrigem));
            Assert.Equal(queda, quedaDaOrigem, 6);
        }

        [Fact]
        public void OrigemRecusadaCitaOLimiteQueARecusou()
        {
            // Ponta plana e ramal a 1,5 %: 0,86°, abaixo de 1° e acima dos 0,81° que a luva une. A frase dizia "menos de 1°".
            Assert.False(TracadoRamal.SaidaAlinhada(1, 0, 0, 1.5, out double queda));
            string texto = TextoTracadoRamal.SaidaDesalinhada(queda, 1.5);
            Assert.Contains($"(até {0.81:0.##}°)", texto);
            Assert.DoesNotContain("1°", texto.Replace($"{0.81:0.##}°", ""));
            Assert.StartsWith("A ponta escolhida desce", texto);
            Assert.Contains($"pedida é {1.5:0.##}%", texto);
            Assert.True(TracadoRamal.SaidaAlinhada(1, 0, 0, 1.4, out _));
            Assert.StartsWith("A ponta escolhida sobe 1%", TextoTracadoRamal.SaidaDesalinhada(-1, 1));
        }

        [Theory]
        [InlineData(-500, 0, "atrás")]
        [InlineData(150, 0, "150 mm")] // em linha, curto demais
        [InlineData(3000, 100, "100 mm")] // desvio pequeno demais para a diagonal
        [InlineData(600, 500, "100 mm")] // sem avanço para o trecho reto antes do desvio
        // Junto do limite a medida não pode igualar o limite que ela não atingiu.
        [InlineData(199.7, 0, "Trecho reto de 199 mm")]
        [InlineData(3000, 141, "de 141 mm: até 25 mm o ramal sai reto e a partir de 142 mm")]
        [InlineData(3000, 25.3, "Desvio lateral de 26 mm")]
        [InlineData(700.3, 500.5, "Faltam 1 mm")]
        public void SemRotaOMotivoTrazAMedida(double x, double y, string trecho)
        {
            Assert.Empty(TracadoRamal.CalcularAlternativas(new Ponto(0, 0, 1000), 1, 0, x, y, 100, 1, 200, false, out string motivo));
            Assert.Contains(trecho, motivo);
        }

        [Fact]
        public void MotivoSoExisteSemRotaEVemDeTentarCalcular()
        {
            var origem = new Ponto(0, 0, 1000);
            Assert.NotEmpty(TracadoRamal.CalcularAlternativas(origem, 1, 0, 3000, 500, 100, 1, 200, false, out string motivo));
            Assert.Null(motivo);
            // Sem a projeção de até 25 mm, quem chama TentarCalcular direto recebe o mesmo motivo com a medida.
            Assert.False(TracadoRamal.TentarCalcular(origem, 1, 0, 150, 0, 100, 1, 200, out _, out motivo));
            Assert.Contains("Trecho reto de 150 mm: o mínimo é 200 mm", motivo);
            Assert.False(TracadoRamal.TentarCalcular(origem, 0, 0, 150, 0, 100, 1, 200, out _, out motivo));
            Assert.Empty(TracadoRamal.CalcularAlternativas(origem, 0, 0, 150, 0, 100, 1, 200, false, out string semDirecao));
            Assert.Equal(motivo, semDirecao);
        }

        [Fact]
        public void SessaoSoComRamalRetoNaoCitaODesvioQueNaoOferece()
        {
            // Ensaio da curva reprovado: no eixo da saída o motivo é o da reta, com a medida; atrás dela, o de sempre; fora
            // do eixo não há rota nem motivo próprio.
            string Motivo(double x, double y)
            {
                Assert.Empty(TracadoRamal.CalcularAlternativas(new Ponto(0, 0, 1000), 1, 0, x, y, 100, 1, 200, true, out string motivo));
                return motivo;
            }
            Assert.Contains("atrás", Motivo(-500, 0));
            Assert.Contains("atrás", Motivo(-500, 300));
            Assert.Contains("150 mm", Motivo(150, 0));
            Assert.Null(Motivo(3000, 100));
            Assert.Null(Motivo(600, 500));
            Assert.Null(Motivo(3000, 500)); // o desvio a 45° caberia, mas a sessão não o oferece
            Assert.Equal(new[] { "reta" }, TracadoRamal.CalcularAlternativas(new Ponto(0, 0, 1000), 1, 0, 3000, 20, 100, 1, 200, true,
                out string reta).Select(a => a.Id));
            Assert.Null(reta);
        }

        [Fact]
        public void MotivoSemRotaSegueAViradaDaDeclividade()
        {
            // A 5% a virada em planta é de 45,059°: o destino que não cabe a 1% cabe a 5%, e o motivo acompanha.
            var origem = new Ponto(0, 0, 1000);
            Assert.Empty(TracadoRamal.CalcularAlternativas(origem, 1, 0, 700.3, 500.5, 100, 1, 200));
            Assert.NotEmpty(TracadoRamal.CalcularAlternativas(origem, 1, 0, 700.3, 500.5, 100, 5, 200));
            Assert.Empty(TracadoRamal.CalcularAlternativas(origem, 1, 0, 699.4, 500.5, 100, 5, 200, false, out string motivo));
            Assert.Contains("Faltam 1 mm", motivo);
            // O limite do desvio lateral também segue a virada: 141,5 mm não cabem a 5% (141,57) e cabem a 1% (141,43).
            Assert.Empty(TracadoRamal.CalcularAlternativas(origem, 1, 0, 3000, 141.5, 100, 5, 200, false, out motivo));
            Assert.Contains("Desvio lateral de 141 mm", motivo);
            Assert.NotEmpty(TracadoRamal.CalcularAlternativas(origem, 1, 0, 3000, 141.5, 100, 1, 200));
        }
    }
}
