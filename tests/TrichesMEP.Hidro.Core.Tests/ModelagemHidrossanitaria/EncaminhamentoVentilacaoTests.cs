using System;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class EncaminhamentoVentilacaoTests
    {
        private static AlternativaSanitaria Configuracao() => PlanejadorSanitario.Gerar(new[] {
            new PecaSanitaria(1, TipoPecaSanitaria.Bacia, new Ponto(0, 0, 0), 100),
            new PecaSanitaria(2, TipoPecaSanitaria.CaixaSifonada, new Ponto(2000, 0, 0), 50)
        }).First();

        [Fact]
        public void ColunaRealRecebeAcliveEJuncaoA45AcimaDasPecas()
        {
            var baseProjeto = Configuracao();
            var coluna = new ColunaVentilacao(87, new Ponto(3500, 2300, -1500), 4200, 100);
            var proposta = EncaminhamentoVentilacao.Propor(baseProjeto, 1350, new[] { coluna });
            var extras = proposta.Trechos.Skip(baseProjeto.Trechos.Count).ToArray();
            Assert.NotEmpty(extras);
            Assert.All(extras, t =>
            {
                Assert.Equal(TipoTrechoSanitario.Ventilacao, t.Tipo);
                Assert.True(t.FimMm.Z > t.InicioMm.Z);
                if (t.DeclividadePercentual.HasValue)
                {
                    Assert.True(t.InicioMm.Z >= 1500 - Medida.Epsilon);
                    Assert.True(t.DeclividadePercentual >= 1 - Medida.Epsilon);
                }
            });
            var entradas = extras.Where(t => t.FimMm.X == coluna.BaseMm.X && t.FimMm.Y == coluna.BaseMm.Y)
                .OrderBy(t => t.FimMm.Z).ToList();
            Assert.Equal(2, entradas.Count);
            Assert.All(entradas, t => Assert.Equal(100, t.DeclividadePercentual.Value, 6));
            Assert.True(entradas[1].FimMm.Z - entradas[0].FimMm.Z >= 3 * coluna.DnMm - Medida.Epsilon);
            Assert.Contains(proposta.Pendencias, p => p.Contains("87"));
        }

        [Theory]
        [InlineData(3000, 10, 4200, 1350d)]  // coluna com DN insuficiente
        [InlineData(3000, 100, 1400, 1350d)] // coluna termina abaixo da ligação
        [InlineData(30000, 100, 4200, 1350d)] // fora do alcance local
        [InlineData(3000, 100, 4200, null)]  // cota incerta
        public void ColunaInviavelPreservaEsperasERegistraPendencia(double x, double dn, double topo, double? aparelho)
        {
            var original = Configuracao();
            var proposta = EncaminhamentoVentilacao.Propor(original, aparelho,
                new[] { new ColunaVentilacao(87, new Ponto(x, 2300, -1500), topo, dn) });
            Assert.Equal(original.Trechos.ToArray(), proposta.Trechos.ToArray());
            Assert.True(proposta.Pendencias.Count > original.Pendencias.Count);
        }
    }
}
