using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Onde o esgoto pode sair e que pavimentos a descida confere até lá. O analisado é o Tipo 3. Os pavimentos contados vêm de
    /// 3 em 3 m e fora de ordem, com a cobertura, que nunca entra.</summary>
    public sealed class SaidaDoEsgotoTests
    {
        private static readonly (string Nome, double NivelMm) DaCobertura = ("Cobertura", 12000), DoTipo3 = (Tipo3, 9000),
            DoTipo2 = (Tipo2, 6000), DoPrimeiro = (Primeiro, 3000), DoTerreo = (Terreo, 0), DoSubsolo = (Subsolo, -3000);
        private static readonly (string Nome, double NivelMm)[] Contados =
            { DoPrimeiro, DaCobertura, DoSubsolo, DoTipo2, DoTipo3, DoTerreo };

        private static SaidaDoEsgoto Teto((string Nome, double NivelMm) pavimento) =>
            new SaidaDoEsgoto(pavimento.Nome, pavimento.NivelMm, noSolo: false);

        private static SaidaDoEsgoto Solo((string Nome, double NivelMm) pavimento) =>
            new SaidaDoEsgoto(pavimento.Nome, pavimento.NivelMm, noSolo: true);

        // Pelos membros: a igualdade da saída não olha o nome.
        private static void AssertOpcoes(IReadOnlyList<SaidaDoEsgoto> opcoes, params SaidaDoEsgoto[] esperadas) => Assert.Equal(
            esperadas.Select(e => (e.Pavimento, e.NivelMm, e.NoSolo)), opcoes.Select(o => (o.Pavimento, o.NivelMm, o.NoSolo)));

        [Fact]
        public void OpcoesVaoDeBaixoAteOSolo() => AssertOpcoes(SaidaDoEsgoto.Opcoes(Contados, DoTipo3, DoTipo2),
            Teto(DoTipo2), Teto(DoPrimeiro), Teto(DoTerreo), Teto(DoSubsolo), Solo(DoSubsolo));

        [Fact]
        public void SemPavimentoDeBaixoSoOSolo()
        {
            AssertOpcoes(SaidaDoEsgoto.Opcoes(Contados, DoTipo3, deBaixo: null), Solo(DoTipo3));
            Assert.Empty(Solo(DoTipo3).Conferidos(Contados, deBaixo: null));
        }

        [Theory]
        [InlineData(7500)] // a 1,5 m do Tipo 2 e do Tipo 3
        [InlineData(7499.9999999)] // o mesmo, com o ruído da conta
        public void DeBaixoNaoContadoEntra(double nivelMm)
        {
            (string Nome, double NivelMm) mezanino = ("Mezanino", nivelMm);
            AssertOpcoes(SaidaDoEsgoto.Opcoes(Contados, DoTipo3, mezanino),
                Teto(mezanino), Teto(DoTipo2), Teto(DoPrimeiro), Teto(DoTerreo), Teto(DoSubsolo), Solo(DoSubsolo));
            Assert.Equal(new[] { mezanino, DoTipo2, DoPrimeiro }, Teto(DoTerreo).Conferidos(Contados, mezanino));
        }

        [Theory]
        [InlineData(5900)]
        [InlineData(6100)]
        [InlineData(4500.1)] // a 1499,9 mm do Tipo 2
        [InlineData(7499.9)]
        public void NivelQuaseIgualEOMesmoPavimento(double deBaixoMm)
        {
            (string Nome, double NivelMm) analisado = ("Tipo 3 acabado", 9100), deBaixo = ("Tipo 2 acabado", deBaixoMm);
            AssertOpcoes(SaidaDoEsgoto.Opcoes(Contados, analisado, deBaixo),
                Teto(deBaixo), Teto(DoPrimeiro), Teto(DoTerreo), Teto(DoSubsolo), Solo(DoSubsolo));
            Assert.Equal(new[] { deBaixo, DoPrimeiro }, Teto(DoTerreo).Conferidos(Contados, deBaixo));
            Assert.Null(SaidaDoEsgoto.Pulado(Contados, analisado, deBaixo));
        }

        [Fact]
        public void DoisNiveisDeMesmoNomeSaoDuasSaidas()
        {
            (string Nome, double NivelMm) atico = ("Ático", 18000), deCima = ("Cobertura", 15000), deBaixo = ("Cobertura", 12000);
            (string Nome, double NivelMm)[] contados = { deBaixo, atico, deCima };
            IReadOnlyList<SaidaDoEsgoto> opcoes = SaidaDoEsgoto.Opcoes(contados, atico, deCima);
            AssertOpcoes(opcoes, Teto(deCima), Teto(deBaixo), Solo(deBaixo));
            Assert.NotEqual(opcoes[0], opcoes[1]);
            Assert.Empty(opcoes[0].Conferidos(contados, deCima));
            Assert.Equal(new[] { deCima }, opcoes[1].Conferidos(contados, deCima));
            Assert.Equal(new[] { deCima, deBaixo }, opcoes[2].Conferidos(contados, deCima));
        }

        [Fact]
        public void NomeNovoNoMesmoNivelEAMesmaSaida()
        {
            SaidaDoEsgoto antes = Teto(DoTerreo), depois = Teto(("Pilotis", 0.0000001)); // com o ruído da conta
            Assert.Equal(antes, depois);
            Assert.Equal(antes.GetHashCode(), depois.GetHashCode());
            Assert.NotEqual(antes, Solo(DoTerreo));
        }

        [Fact]
        public void PavimentoPuladoERecusado()
        {
            Assert.Equal("Há pavimento entre Tipo 3 e Primeiro: Tipo 2. Escolha-o em De baixo.",
                SaidaDoEsgoto.Pulado(Contados, DoTipo3, DoPrimeiro));
            Assert.Equal("Há pavimento entre Tipo 3 e Subsolo: Tipo 2, Primeiro, Térreo. Escolha o de cima em De baixo.",
                SaidaDoEsgoto.Pulado(Contados, DoTipo3, DoSubsolo));
            Assert.Null(SaidaDoEsgoto.Pulado(Contados, DoTipo3, DoTipo2));
            // sem o de baixo, a descida não conferiria nenhum
            Assert.Equal("Há pavimento abaixo de Tipo 3: Tipo 2, Primeiro, Térreo, Subsolo. Escolha o de cima em De baixo.",
                SaidaDoEsgoto.Pulado(Contados, DoTipo3, deBaixo: null));
            Assert.Equal("Há pavimento abaixo de Térreo: Subsolo. Escolha-o em De baixo.",
                SaidaDoEsgoto.Pulado(Contados, DoTerreo, deBaixo: null));
            Assert.Null(SaidaDoEsgoto.Pulado(Contados, DoSubsolo, deBaixo: null));
            // a menos de 1500 mm do analisado, o contado é o próprio
            Assert.Null(SaidaDoEsgoto.Pulado(new[] { DaCobertura, DoTipo3 }, ("Tipo 3 acabado", 10499.9), deBaixo: null));
        }

        [Fact]
        public void SaidaDecideQuemEConferido()
        {
            Assert.Equal(new[] { DoTipo2, DoPrimeiro, DoTerreo }, Teto(DoSubsolo).Conferidos(Contados, DoTipo2));
            Assert.Equal(new[] { DoTipo2, DoPrimeiro, DoTerreo, DoSubsolo }, Solo(DoSubsolo).Conferidos(Contados, DoTipo2));
            Assert.Empty(Teto(DoTipo2).Conferidos(Contados, DoTipo2));
            Assert.Empty(Teto((Tipo2, 5999.9999999)).Conferidos(Contados, DoTipo2)); // o mesmo nível, com o ruído da conta
        }
    }
}
