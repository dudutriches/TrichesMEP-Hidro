using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    // O giro da caixa sifonada que cada opção mostra, quando o tubo do lavatório chega a ela com mais de 5%.
    public class GiroDaCaixaTests
    {
        private static Ponto P(double x, double y, double z = 0) => new Ponto(x, y, z);
        private static double Comprimento(ImplantacaoSanitaria opcao) => opcao.Rede.Trechos.Sum(t => Math.Sqrt(
            Math.Pow(t.FimMm.X - t.InicioMm.X, 2) + Math.Pow(t.FimMm.Y - t.InicioMm.Y, 2) + Math.Pow(t.FimMm.Z - t.InicioMm.Z, 2)));

        private static Ponto Lado(int quartos) => new[] { P(1, 0), P(0, 1), P(-1, 0), P(0, -1) }[quartos % 4];
        private static Ponto[] Retangulo(double x0, double y0, double x1, double y1) => new[] { P(x0, y0), P(x1, y0), P(x1, y1), P(x0, y1) };
        private static GeometriaPecaImplantacao Corpo(int id, TipoPecaSanitaria tipo, Ponto centro) =>
            new GeometriaPecaImplantacao(id, tipo, centro) { AmbienteId = "banheiro" };

        private static AmbienteImplantacao Ambiente(double largura, double comprimento)
        {
            var contorno = Retangulo(0, 0, largura, comprimento);
            return new AmbienteImplantacao("banheiro", new[] { contorno }, contorno.Select((v, i) => new ParedeImplantacao(900 + i, v, contorno[(i + 1) % 4])).ToArray());
        }

        private static PecaSanitaria Caixa(int id, Ponto centro, int quartosDeVolta, int entradas, double cotaDasEntradas)
        {
            Ponto Boca(int quartos, double z) => P(centro.X + 75 * Lado(quartos).X, centro.Y + 75 * Lado(quartos).Y, z);
            return new PecaSanitaria(id, TipoPecaSanitaria.CaixaSifonada, Boca(quartosDeVolta, centro.Z), 50)
            {
                DirecaoSaida = Lado(quartosDeVolta), DiametroCorpoMm = 150, FechoHidricoMm = 50,
                Entradas = Enumerable.Range(quartosDeVolta + 1, entradas)
                    .Select(q => new EntradaCaixaSanitaria(Boca(q, cotaDasEntradas), 40) { Direcao = Lado(q) }).ToArray()
            };
        }

        // Banheiro com o lavatório na parede da esquerda. A caixa sai para a direita, ou a tantos quartos de volta dela, e tem as entradas atrás e dos lados.
        private static IReadOnlyList<ImplantacaoSanitaria> Banheiro(double comprimento, Ponto bacia, Ponto caixa, int entradas, double cotaDoLavatorio,
            Ponto destino, double largura = 1800, double lavatorio = 900, int quartosDeVolta = 0)
        {
            var vaso = Corpo(1, TipoPecaSanitaria.Bacia, P(bacia.X, 380));
            vaso.Frente = P(0, 1);
            vaso.ContornoMm = Retangulo(bacia.X - 190, 55, bacia.X + 190, 705);
            var ralo = Corpo(2, TipoPecaSanitaria.CaixaSifonada, caixa);
            ralo.RaioMm = 75;
            var cuba = Corpo(3, TipoPecaSanitaria.Lavatorio, P(60, lavatorio));
            cuba.ContornoMm = Retangulo(0, lavatorio - 200, 300, lavatorio + 200);
            var pecas = new[]
            {
                new PecaSanitaria(1, TipoPecaSanitaria.Bacia, bacia, 100) { DirecaoSaida = P(0, 0, -1) },
                Caixa(2, caixa, quartosDeVolta, entradas, -120),
                new PecaSanitaria(3, TipoPecaSanitaria.Lavatorio, P(60, lavatorio, cotaDoLavatorio), 40) { DirecaoSaida = P(1, 0) }
            };
            return GeradorImplantacoes.Gerar(pecas, new ContextoImplantacao
            {
                Ambientes = new[] { Ambiente(largura, comprimento) }, Geometrias = new[] { vaso, ralo, cuba },
                Destinos = new[] { new DestinoSanitario(50, 1, TipoTrechoSanitario.Esgoto, destino, P(destino.X < 0 ? 1 : -1, 0), 100) }
            });
        }

        [Fact]
        public void SubirAPecaQuantoOAvisoDizTiraOTuboIngremeDaOpcao()
        {
            IReadOnlyList<ImplantacaoSanitaria> Com(double cota) => Banheiro(2400, P(900, 300), P(1400, 1700, -200), 2, cota, P(2400, 0, -350), 1900, 1300, 1);
            ConferirAMedida(Com(-50), "Suba a saída da peça 9 mm", Com(-41));
        }

        [Fact]
        public void BaixarAPecaQuantoOAvisoDizTiraOTuboIngremeDaOpcao()
        {
            IReadOnlyList<ImplantacaoSanitaria> Com(double cota) => Banheiro(2400, P(600, 300), P(800, 900, -200), 3, cota, P(2700, 600, -350), 2200, 1600, 2);
            ConferirAMedida(Com(-35), "ou baixe 3 mm", Com(-38));
        }

        // Antes a caixa ia, na cota nova, a outro giro ainda íngreme, e o aviso continuava com outra medida.
        private static void ConferirAMedida(IEnumerable<ImplantacaoSanitaria> antes, string medida, IEnumerable<ImplantacaoSanitaria> depois)
        {
            var avisadas = antes.Where(o => o.Rede.AvisosDeTuboIngreme.Any(a => a.Contains(medida))).Select(o => o.Nome).ToArray();
            Assert.NotEmpty(avisadas);
            var acertadas = depois.Where(o => avisadas.Contains(o.Nome)).ToArray();
            Assert.Equal(avisadas.Length, acertadas.Length);
            Assert.All(acertadas, o => Assert.Empty(o.Rede.AvisosDeTuboIngreme));
        }

        [Fact]
        public void ACaixaNaoGiraParaUmaRotaMuitoMaisLongaSoParaTirarOTuboIngreme()
        {
            // A 135° o tubo chega com menos de 5%, mas a rota passa de 11 para 16 curvas e de 6,2 m para 14,5 m.
            var opcao = Banheiro(2400, P(900, 300), P(700, 1100, -200), 3, -75, P(2300, 1000, -350)).Single(o => o.Nome == "Caixa à esquerda da bacia · Ramal comum pelo lado A");
            Assert.Equal(0, opcao.Posicoes.Single(p => p.Id == 2).RotacaoGraus);
            Assert.Single(opcao.Rede.AvisosDeTuboIngreme);
        }

        [Fact]
        public void OGiroQueTiraOTuboIngremeNaoPassaDoLimiteDeCurvasNoTotal()
        {
            // A 180° o tubo íngreme sai e cada ramal da caixa cabe no limite, mas a rota inteira passa de 9 para 12 curvas.
            var opcao = Banheiro(2200, P(600, 300), P(400, 1000, -200), 3, -50, P(2300, 1800, -350), 1800, 1400, 3).Single(o =>
                o.Nome == "Caixa à direita da bacia · Ramal comum pelo lado B (caixa na lateral, bolsas aproximadas, bacia ventilada pela caixa)");
            Assert.Equal(-90, opcao.Posicoes.Single(p => p.Id == 2).RotacaoGraus, 3);
            Assert.Single(opcao.Rede.AvisosDeTuboIngreme);
        }

        [Fact]
        public void OGiroQueTiraOTuboIngremeNaoInverteMaisUmaJuncao()
        {
            // Duas caixas, cada uma com o seu lavatório, e só o rumo da saída. A 180° o tubo de 5,3% sai e a rota cai de 19 para 15 curvas
            // e de 13,0 m para 11,5 m, mas uma junção a mais fica contra o fluxo.
            var vaso = Corpo(1, TipoPecaSanitaria.Bacia, P(1666, 380));
            vaso.Frente = P(0, 1);
            vaso.ContornoMm = Retangulo(1476, 55, 1856, 705);
            var geometrias = new[]
            {
                vaso, Corpo(2, TipoPecaSanitaria.CaixaSifonada, P(641, 1400, -216)), Corpo(3, TipoPecaSanitaria.Lavatorio, P(60, 1982)),
                Corpo(4, TipoPecaSanitaria.CaixaSifonada, P(2242, 1667, -244)), Corpo(5, TipoPecaSanitaria.Lavatorio, P(2855, 941))
            };
            geometrias[1].RaioMm = geometrias[3].RaioMm = 75;
            geometrias[2].ContornoMm = Retangulo(0, 1782, 300, 2182);
            geometrias[4].ContornoMm = Retangulo(2615, 741, 2915, 1141);
            var pecas = new[]
            {
                new PecaSanitaria(1, TipoPecaSanitaria.Bacia, P(1666, 300), 100) { DirecaoSaida = P(0, 0, -1) },
                Caixa(2, P(641, 1400, -216), 2, 3, -150),
                new PecaSanitaria(3, TipoPecaSanitaria.Lavatorio, P(60, 1982, -66), 40) { DirecaoSaida = P(1, 0) },
                Caixa(4, P(2242, 1667, -244), 1, 1, -169),
                new PecaSanitaria(5, TipoPecaSanitaria.Lavatorio, P(2855, 941, -98), 40) { DirecaoSaida = P(-1, 0) }
            };
            var opcao = GeradorImplantacoes.Gerar(pecas, new ContextoImplantacao
            {
                Ambientes = new[] { Ambiente(2915, 2706) }, Geometrias = geometrias, DirecaoSaidaPreferida = P(1, 0)
            }).Single(o => o.Nome == "Caixa 2 à direita da bacia + Caixa 4 à esquerda da bacia · Ramal comum pelo lado B");
            Assert.All(opcao.Posicoes, p => Assert.Equal(0, p.RotacaoGraus));
            Assert.Single(opcao.Rede.AvisosDeTuboIngreme);
        }

        [Fact]
        public void SemAOpcaoNaCaixaParadaARotaCurtaFicaComOAviso()
        {
            // A caixa sem giro não tem esta opção. A 180° o tubo de 6,2% sai, mas a rota passa de 11 para 13 curvas e de 6,1 m para 14,9 m.
            var opcao = Banheiro(2300, P(700, 300), P(1400, 900, -200), 1, -45, P(-500, 1800, -350), 2200, 1500, 1)
                .Single(o => o.Nome == "Caixa à esquerda da bacia · Ramal comum pelo lado B");
            Assert.Equal(-45, opcao.Posicoes.Single(p => p.Id == 2).RotacaoGraus, 3);
            Assert.InRange(Comprimento(opcao), 0, 6100);
            Assert.Single(opcao.Rede.AvisosDeTuboIngreme);
        }

        [Fact]
        public void ACaixaGiraMesmoQuandoParadaElaNaoTemTuboIngreme()
        {
            // Parada, a caixa não tem tubo íngreme, mas a rota faz 7,4 m. A -90° ela faz 5,5 m com um tubo de 5,1%, e a -135° faz 4,9 m sem ele.
            var opcao = Banheiro(2000, P(800, 300), P(500, 1500, -200), 2, -30, P(-500, 400, -350), 2200, 1700)
                .Single(o => o.Nome == "Caixa à direita da bacia · Ramal comum pelo lado A (caixa na lateral, bolsas aproximadas, bacia ventilada pela caixa)");
            Assert.Equal(-135, opcao.Posicoes.Single(p => p.Id == 2).RotacaoGraus, 3);
            Assert.InRange(Comprimento(opcao), 0, 5000);
            Assert.Empty(opcao.Rede.AvisosDeTuboIngreme);
        }

        // Nestas cenas outro giro tira o tubo íngreme com até dois joelhos e 150 mm a mais no total, mas piora outra parte da rota.
        [Theory]
        // A 180° a rota é 33 cm mais curta, mas a saída da caixa se desvia mais.
        [InlineData(2000, 2200, 900, 300, 1300, 2, 1300, -40, 2500, 1800,
            "Caixa à esquerda da bacia · Ramal comum pelo lado A (caixa em linha, bacia ventilada pela caixa)", -90)]
        // A 135° a rota é 77 cm mais curta, mas faz mais curvas na saída da caixa.
        [InlineData(1800, 2400, 700, 1000, 1700, 0, 1000, -60, -500, 1200,
            "Caixa à direita da bacia · Ramal comum pelo lado B (caixa em linha, bolsas aproximadas)", 90)]
        // A 90° a rota é 10 cm mais curta, mas o ramal do lavatório passa do limite.
        [InlineData(1800, 2400, 900, 300, 1700, 0, 1500, -40, -500, 1400, "Caixa à direita da bacia · Ramal comum pelo lado B", 45)]
        // A 180° a rota é 86 cm mais curta, mas a preferência, que vem antes do custo, piora.
        [InlineData(1900, 2100, 800, 700, 1600, 3, 1400, -60, -500, 1000,
            "Caixa à esquerda da bacia · Ramal comum pelo lado A (caixa em linha, bacia ventilada pela caixa)", 90)]
        public void OGiroQueTiraOTuboIngremeNaoPioraOutraParteDaRota(double largura, double comprimento, double bacia, double caixaX, double caixaY,
            int quartosDeVolta, double lavatorio, double cota, double destinoX, double destinoY, string nome, double giro)
        {
            var opcao = Banheiro(comprimento, P(bacia, 300), P(caixaX, caixaY, -200), 1, cota, P(destinoX, destinoY, -350), largura, lavatorio, quartosDeVolta)
                .Single(o => o.Nome == nome);
            Assert.Equal(giro, opcao.Posicoes.Single(p => p.Id == 2).RotacaoGraus, 3);
            Assert.Single(opcao.Rede.AvisosDeTuboIngreme);
        }

        [Theory]
        // A -135° era a primeira, com 8 curvas e um tubo de 5,3%. Sem giro ela o perde com 9 curvas, e as de mesmo custo não passam à frente.
        [InlineData(1800, 2300, 800, 1000, 900, 3, 2, 1300, -45, 2300, 1800, 0,
            "Caixa à direita da bacia · Ramal comum pelo lado B (caixa na lateral, bacia ventilada pela caixa)", 0)]
        // As vizinhas dela também perdem o tubo íngreme, algumas com preferência melhor, e nem assim a ordem muda.
        [InlineData(2200, 2100, 900, 900, 1700, 1, 0, 1500, -55, -500, 1600, 6, "Caixa à esquerda da bacia · Ramal comum pelo lado B", 90)]
        public void AOpcaoQuePerdeOTuboIngremeGuardaOLugarNaLista(double largura, double comprimento, double bacia, double caixaX, double caixaY, int entradas,
            int quartosDeVolta, double lavatorio, double cota, double destinoX, double destinoY, int lugar, string nome, double giro)
        {
            var opcao = Banheiro(comprimento, P(bacia, 300), P(caixaX, caixaY, -200), entradas, cota, P(destinoX, destinoY, -350), largura, lavatorio,
                quartosDeVolta)[lugar];
            Assert.Equal(nome, opcao.Nome);
            Assert.Equal(giro, opcao.Posicoes.Single(p => p.Id == 2).RotacaoGraus, 3);
            Assert.Empty(opcao.Rede.AvisosDeTuboIngreme);
        }

        [Fact]
        public void ARotaQueApareceriaFicaDeReservaDaQuePerdeuOTuboIngreme()
        {
            // Sem giro a rota faz 7,3 m, com o tubo íngreme. A -45° ela faz 6,1 m sem ele, e a de antes ainda serve se a montagem recusar esta.
            var opcao = Banheiro(2300, P(800, 300), P(900, 900, -200), 2, -45, P(2700, 1000, -350), 2200, 1100, 1)
                .Single(o => o.Nome == "Caixa à esquerda da bacia · Ramal comum pelo lado A");
            Assert.Equal(-45, opcao.Posicoes.Single(p => p.Id == 2).RotacaoGraus, 3);
            Assert.Empty(opcao.Rede.AvisosDeTuboIngreme);
            Assert.Equal(0, opcao.ReservaDeMontagem.Posicoes.Single(p => p.Id == 2).RotacaoGraus);
            Assert.Single(opcao.ReservaDeMontagem.Rede.AvisosDeTuboIngreme);
        }
    }
}
