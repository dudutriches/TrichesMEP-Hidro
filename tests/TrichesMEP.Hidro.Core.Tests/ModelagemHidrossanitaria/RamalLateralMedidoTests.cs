using System;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;
using static TrichesMEP.Hidro.Core.FerramentasMep.Vetor;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    // A junção de catálogo medida no modelo recebe a caixa pela boca lateral. O comprimento do tubo da caixa e a inclinação da boca precisam
    // fechar a queda e o encaixe ao mesmo tempo, e a faixa em que isso acontece pode ser estreita. Os números esperados saíram de uma malha
    // de 0,0005 DN por 0,01%, com a geometria escrita à parte.
    public class RamalLateralMedidoTests
    {
        // Banheiros sintéticos, com a caixa na origem saindo no X, paralela ao coletor. O perfil de DN 50 é o de DestinosSanitariosTests.
        private static (PecaSanitaria Caixa, PecaSanitaria Bacia, DestinoSanitario Destino) Banheiro(double xBoca, double yBoca, double zBoca,
            double xBacia, double yBacia, double zBacia, int dnDaCaixa = 50)
        {
            double n = Math.Sqrt(1.0001);
            return (new PecaSanitaria(1, TipoPecaSanitaria.CaixaSifonada, new Ponto(0, 0, 0), dnDaCaixa) { DirecaoSaida = new Ponto(1, 0, 0) },
                new PecaSanitaria(2, TipoPecaSanitaria.Bacia, new Ponto(xBacia, yBacia, zBacia), 100) { DirecaoSaida = new Ponto(0, 0, -1) },
                new DestinoSanitario(3, 0, TipoTrechoSanitario.Esgoto, new Ponto(xBoca, yBoca, zBoca), new Ponto(-1 / n, 0, .01 / n), 100)
                {
                    RecuoCurva45Mm = 28.53,
                    PerfilLateral = dnDaCaixa == 50 ?
                        new PerfilJuncaoLateral { DnTronco = 100, DnLateral = 50, ComprimentoTronco = 141.29, ComprimentoTomada = 113.3,
                            FaceLateral = new Ponto(121.919, 70.324, 0), CossenoLateral = .7027675 } :
                        new PerfilJuncaoLateral { DnTronco = 100, DnLateral = 100, ComprimentoTronco = 210, ComprimentoTomada = 170,
                            FaceLateral = new Ponto(170, 95, 0), CossenoLateral = Math.Sqrt(.5) }
                });
        }

        private static AlternativaSanitaria ComJuncaoMedida((PecaSanitaria Caixa, PecaSanitaria Bacia, DestinoSanitario Destino) banheiro) =>
            PlanejadorSanitario.Gerar(new[] { banheiro.Bacia, banheiro.Caixa }, new[] { banheiro.Destino })
                .SingleOrDefault(o => o.Trechos.Any(t => t.JuncaoMedida != null));

        private static PlanoDaJuncaoLateral Plano(AlternativaSanitaria opcao) => opcao.Trechos.Single(t => t.JuncaoMedida != null).JuncaoMedida;

        [Theory]
        // Nenhuma das 8 sobras e das 13 inclinações da amostra antiga serve, e outra entre elas serve.
        [InlineData(910, 280, -11, 470, -260, 610)]
        [InlineData(870, 500, -12, 470, -210, 450)]
        [InlineData(1350, 650, -17, 450, -70, 590)]
        // Só serve uma inclinação, e nela uma faixa de 0,02 mm de tubo.
        [InlineData(890, 120, -9.999, -230, -330, 650)]
        // A de maior sobra se choca com o ramal da bacia, e uma sobra menor passa.
        [InlineData(880, 480, -12, 0, -20, 400)]
        [InlineData(790, 190, -10, -240, 160, 630)]
        // Os extremos de cada faixa se chocam e só o meio passa. No outro, só passa o extremo de baixo.
        [InlineData(960, 470, -14, 390, 30, 360)]
        [InlineData(1500, 480, -24, 210, -280, 360)]
        public void AJuncaoMedidaNaoDependeDaAmostra(double xBoca, double yBoca, double zBoca, double xBacia, double yBacia, double zBacia)
        {
            var opcao = ComJuncaoMedida(Banheiro(xBoca, yBoca, zBoca, xBacia, yBacia, zBacia));
            Assert.NotNull(opcao);
            Assert.Null(PlanejadorSanitario.ConferirTomadas(opcao.Trechos));
            var plano = Plano(opcao);
            Assert.InRange(plano.DesvioGraus, 0, 1.2);
            double quedaPercentual = -100 * plano.FaceLateral.Z / plano.FaceLateral.X;
            Assert.True(quedaPercentual >= 2.002 - 1e-9, $"{quedaPercentual}% da caixa à face");
        }

        [Theory]
        [InlineData("queda de 2%", 650, 130, -9, 320, 60, 650, 292.183)]
        [InlineData("0,4 DN de tubo no eixo do coletor", 1240, 840, -19, 350, 150, 470, 232.026)]
        [InlineData("distância da bacia ao pé da descida", 910, 270, -12, 380, -90, 540, 247.713)]
        // O pé da descida passa ao lado da bacia: com o tubo mais comprido ele entra na distância mínima e depois sai dela.
        [InlineData("primeira vez que o pé chega à distância mínima", 1750, 190, -20, 180, 36, 470, 193.013)]
        public void OTuboDaCaixaVaiAteUmDecimoAntesDoLimite(string limite, double xBoca, double yBoca, double zBoca, double xBacia, double yBacia,
            double zBacia, double maiorTuboMm)
        {
            double folga = maiorTuboMm - Plano(ComJuncaoMedida(Banheiro(xBoca, yBoca, zBoca, xBacia, yBacia, zBacia))).FaceLateral.X;
            Assert.True(folga > .09 && folga < .11, $"{limite}: {folga} mm antes do limite");
        }

        [Theory]
        // A queda mínima é 2% em DN 50 e 1% em DN 100: no DN 100 a boca de menor desvio não é a mais inclinada.
        [InlineData(630, 100, -12, 440, 0, 640, 50, 313.3, .6845)]
        [InlineData(1480, 300, -18, 920, 0, 630, 100, 570, .0031)]
        // A de 4 DN se choca com o ramal da bacia. A 0,1 mm dela, a mesma sobra passa em várias inclinações.
        [InlineData(600, 110, -11, 187.97, 120, 570, 50, 313.2, .5727)]
        public void NoTetoDeQuatroDnFicaAMaisAlinhada(double xBoca, double yBoca, double zBoca, double xBacia, double yBacia, double zBacia,
            int dnDaCaixa, double tuboMm, double desvioGraus)
        {
            var plano = Plano(ComJuncaoMedida(Banheiro(xBoca, yBoca, zBoca, xBacia, yBacia, zBacia, dnDaCaixa)));
            Assert.Equal(tuboMm, plano.FaceLateral.X, 6);
            Assert.Equal(desvioGraus, plano.DesvioGraus, 4);
        }

        [Theory]
        // 1 mm em planta tira 1,41 mm da perna a 45°, que precisa de 50 mm de tubo: sobram 51,4 ou faltam 0,01.
        [InlineData(93, true)]
        [InlineData(92, false)]
        public void APernaPrecisaDeMeioDnDeTubo(double yBoca, bool cabe) =>
            Assert.Equal(cabe, ComJuncaoMedida(Banheiro(630, yBoca, -12, 440, 0, 640)) != null);

        [Theory]
        // Na primeira, a bacia fica a 1327 mm do pé da descida em planta e só 650 mm acima dele: a 45° ela não chega. Sem essa exigência, a rede
        // sairia com o tubo subindo 723 mm.
        [InlineData(1220, 240, -21, 980, 1010, 640)]
        [InlineData(1000, 590, -17, 450, 450, 380)]
        public void ABaciaLongeEBaixaNaoRecebeAJuncaoMedida(double xBoca, double yBoca, double zBoca, double xBacia, double yBacia, double zBacia) =>
            Assert.Null(ComJuncaoMedida(Banheiro(xBoca, yBoca, zBoca, xBacia, yBacia, zBacia)));

        [Fact]
        public void ABaciaAbaixoDoColetorNaoRecebeAJuncaoMedida() =>
            // A descida compara quadrados e não vê o sinal. A saída da bacia fica 80 mm abaixo da boca do coletor, e sem a altura a rede sairia
            // com o tubo subindo 374 mm.
            Assert.Contains("cm de queda neste traçado", Assert.Throws<ArgumentException>(() =>
                ComJuncaoMedida(Banheiro(1610, 410, -20, -10, -220, -100))).Message);

        [Fact]
        public void ASobraMinimaE065Dn()
        {
            // O tubo da caixa passa pelo ramal da bacia até a sobra de 0,657 DN.
            var banheiro = Banheiro(840, 450, -12, -70, -10, 400);
            banheiro.Destino.PerfilLateral.ComprimentoTomada = 151.5;
            Assert.NotNull(ComJuncaoMedida(banheiro));
            // Com 0,5 mm a mais de tomada, passa só até 0,647 DN.
            banheiro.Destino.PerfilLateral.ComprimentoTomada = 152;
            Assert.Throws<ArgumentException>(() => ComJuncaoMedida(banheiro));
        }

        [Fact]
        public void NaJuncaoDeDnIgualAGeratrizDeBaixoDaBocaNaoPassaDaDoTronco()
        {
            var plano = Plano(ComJuncaoMedida(Banheiro(1640, 690, -18, 600, -140, 440, dnDaCaixa: 100)));
            Assert.InRange(plano.FaceLateral.Z - plano.Saida.Z, 0, .05);
        }

        [Fact]
        public void ACaixaSaiAteUmGrauForaDoParaleloAoColetor()
        {
            var banheiro = Banheiro(680, 200, -9, 520, 80, 560);
            Ponto Saida(double graus) => new Ponto(Math.Cos(graus * Math.PI / 180), Math.Sin(graus * Math.PI / 180), 0);
            banheiro.Caixa.DirecaoSaida = Saida(-.9);
            Assert.NotNull(ComJuncaoMedida(banheiro));
            banheiro.Caixa.DirecaoSaida = Saida(-1.1);
            Assert.Throws<ArgumentException>(() => ComJuncaoMedida(banheiro));
        }

        [Theory]
        [InlineData(1250, 180, -14, 160, 70, 350, "Peça 2: a tomada de ventilação fica a 183,15 mm da saída")]
        // Aqui a de maior sobra falha na tomada, mas há as que atendem à tomada e só se chocam: a melhor é uma delas, e o aviso não fala da tomada.
        [InlineData(980, 240, -12, 390, -110, 360, null)]
        public void SemPosicaoQuePasseARecusaDizOMotivoDaMelhor(double xBoca, double yBoca, double zBoca, double xBacia, double yBacia,
            double zBacia, string daTomada)
        {
            string aviso = Assert.Throws<ArgumentException>(() => ComJuncaoMedida(Banheiro(xBoca, yBoca, zBoca, xBacia, yBacia, zBacia))).Message;
            if (daTomada == null) Assert.DoesNotContain("tomada de ventilação", aviso);
            else Assert.Contains(daTomada, aviso);
        }

        [Theory]
        [InlineData(37, 1)]
        [InlineData(-128, 1)]
        [InlineData(90, -1)]
        public void GirarMoverOuEspelharOBanheiroNaoMudaARota(double graus, int lado)
        {
            Ponto Direcao(Ponto v) => Girar(new Ponto(v.X, lado * v.Y, v.Z), new Ponto(0, 0, 1), graus * Math.PI / 180);
            Ponto Lugar(Ponto p) => Somar(Direcao(p), new Ponto(41250.5, -18300.25, 5720.125));
            PecaSanitaria Peca(PecaSanitaria p) => new PecaSanitaria(p.Id, p.Tipo, Lugar(p.SaidaMm), p.DnMm) { DirecaoSaida = Direcao(p.DirecaoSaida.Value) };
            var parado = Banheiro(870, 500, -12, 470, -210, 450);
            var destino = new DestinoSanitario(3, 0, parado.Destino.Rede, Lugar(parado.Destino.PontoMm), Direcao(parado.Destino.DirecaoExterna), 100)
                { RecuoCurva45Mm = parado.Destino.RecuoCurva45Mm, PerfilLateral = parado.Destino.PerfilLateral };

            var esperados = ComJuncaoMedida(parado).Trechos.SelectMany(t => new[] { Lugar(t.InicioMm), Lugar(t.FimMm) }).ToArray();
            var obtidos = ComJuncaoMedida((Peca(parado.Caixa), Peca(parado.Bacia), destino)).Trechos.SelectMany(t => new[] { t.InicioMm, t.FimMm }).ToArray();
            Assert.Equal(esperados.Length, obtidos.Length);
            for (int i = 0; i < esperados.Length; i++) Assert.InRange(Norma(Subtrair(esperados[i], obtidos[i])), 0, 1e-6);
        }
    }
}
