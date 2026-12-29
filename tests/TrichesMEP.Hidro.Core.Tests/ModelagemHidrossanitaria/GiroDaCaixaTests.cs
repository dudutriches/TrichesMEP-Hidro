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

        // Banheiro de 1,80 m de largura, com o lavatório na parede da esquerda. A caixa sai para a direita e tem as entradas atrás e dos lados.
        private static IReadOnlyList<ImplantacaoSanitaria> Banheiro(double comprimento, Ponto bacia, Ponto caixa, int entradas, double cotaDoLavatorio,
            Ponto destino)
        {
            var contorno = new[] { P(0, 0), P(1800, 0), P(1800, comprimento), P(0, comprimento) };
            var paredes = contorno.Select((v, i) => new ParedeImplantacao(900 + i, v, contorno[(i + 1) % 4])).ToArray();
            Ponto[] Retangulo(double x0, double y0, double x1, double y1) => new[] { P(x0, y0), P(x1, y0), P(x1, y1), P(x0, y1) };
            GeometriaPecaImplantacao Corpo(int id, TipoPecaSanitaria tipo, Ponto centro) =>
                new GeometriaPecaImplantacao(id, tipo, centro) { AmbienteId = "banheiro" };
            var vaso = Corpo(1, TipoPecaSanitaria.Bacia, P(bacia.X, 380));
            vaso.Frente = P(0, 1);
            vaso.ContornoMm = Retangulo(bacia.X - 190, 55, bacia.X + 190, 705);
            var ralo = Corpo(2, TipoPecaSanitaria.CaixaSifonada, caixa);
            ralo.RaioMm = 75;
            var cuba = Corpo(3, TipoPecaSanitaria.Lavatorio, P(60, 900));
            cuba.ContornoMm = Retangulo(0, 700, 300, 1100);
            var pecas = new[]
            {
                new PecaSanitaria(1, TipoPecaSanitaria.Bacia, bacia, 100) { DirecaoSaida = P(0, 0, -1) },
                new PecaSanitaria(2, TipoPecaSanitaria.CaixaSifonada, P(caixa.X + 75, caixa.Y, caixa.Z), 50)
                {
                    DirecaoSaida = P(1, 0), DiametroCorpoMm = 150, FechoHidricoMm = 50,
                    Entradas = new[] { P(0, 1), P(-1, 0), P(0, -1) }.Take(entradas).Select(d => new EntradaCaixaSanitaria(
                        P(caixa.X + 75 * d.X, caixa.Y + 75 * d.Y, -120), 40) { Direcao = d }).ToArray()
                },
                new PecaSanitaria(3, TipoPecaSanitaria.Lavatorio, P(60, 900, cotaDoLavatorio), 40) { DirecaoSaida = P(1, 0) }
            };
            return GeradorImplantacoes.Gerar(pecas, new ContextoImplantacao
            {
                Ambientes = new[] { new AmbienteImplantacao("banheiro", new[] { contorno }, paredes) }, Geometrias = new[] { vaso, ralo, cuba },
                Destinos = new[] { new DestinoSanitario(50, 1, TipoTrechoSanitario.Esgoto, destino, P(destino.X < 0 ? 1 : -1, 0), 100) }
            });
        }

        private static IReadOnlyList<ImplantacaoSanitaria> Curto(double cotaDoLavatorio) =>
            Banheiro(2200, P(1000, 300), P(800, 1100, -200), 2, cotaDoLavatorio, P(-500, 800, -350));

        private static IReadOnlyList<ImplantacaoSanitaria> Comprido(double cotaDoLavatorio) =>
            Banheiro(2400, P(900, 300), P(700, 1100, -200), 3, cotaDoLavatorio, P(2300, 1000, -350));

        [Fact]
        public void SubirAPecaQuantoOAvisoDizTiraOTuboIngremeDaOpcao() => ConferirAMedida(Curto(-55), "Suba a saída da peça 7 mm", Curto(-48));

        [Fact]
        public void BaixarAPecaQuantoOAvisoDizTiraOTuboIngremeDaOpcao() => ConferirAMedida(Comprido(-75), "ou baixe 7 mm", Comprido(-82));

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
            var opcao = Comprido(-75).Single(o => o.Nome == "Caixa à esquerda da bacia · Ramal comum pelo lado A");
            Assert.Equal(0, opcao.Posicoes.Single(p => p.Id == 2).RotacaoGraus);
            Assert.Single(opcao.Rede.AvisosDeTuboIngreme);
        }
    }
}
