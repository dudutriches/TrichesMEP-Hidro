using System.Linq;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class PecaPeloNomeTests
    {
        /// <param name="exemplos">Só o nome ou "nome|tipo".</param>
        private static void AssertPecas(TipoDePeca esperada, string[] exemplos) =>
            Assert.Equal(exemplos.Select(exemplo => (exemplo, esperada)), exemplos.Select(exemplo =>
            {
                string[] partes = exemplo.Split('|');
                return (exemplo, PecaPeloNome.De(partes[0], partes.ElementAtOrDefault(1)));
            }));

        [Theory]
        [InlineData(TipoDePeca.Nenhuma, "Assento para bacia", "Porta-toalha para lavatório",
            "Caixa acoplada para bacia sanitária com saída dual", "Coluna para lavatório", "Válvula de descarga",
            "Toilet grab rail", "Cama box", "Contrapiso 5 cm (box)", "Reservatório de água|Tanque de água", "Ralo linear",
            "Ducha_higiênica com registro", "Monocomando para chuveiro", "Torneira para jardim e tanque", "Mictório",
            "Cabine de sanitário", "Vaso de planta", "Lavadora de louças", "Lava-louças", "Escorredor de louça",
            "Sifão para lavatório", "Válvula para pia", "Cooktop 5 bocas", "Sprinkler shower", "Mesa")]
        [InlineData(TipoDePeca.Chuveiro, "Chuveiro elétrico", "Ducha", "Chuveiro com monocomando",
            "Ducha com monocomando para banho", "Chuveiro de parede com registro de pressão", "M_Shower head")]
        [InlineData(TipoDePeca.Box, "Parede cortina|Box de vidro", "Leiaute|Porta de chuveiro")]
        [InlineData(TipoDePeca.Bacia, "Bacia sanitária para caixa acoplada", "Bacia com caixa acoplada",
            "Bacia com caixa acoplada com saída dual", "Bacia sanitária convencional com assento", "Família 12|Bacia com assento",
            "Bacia convencional com barras", "Vaso sanitário")]
        [InlineData(TipoDePeca.Lavadora, "Lavadora de roupas", "Máquina lava e seca")]
        [InlineData(TipoDePeca.Tanque, "Tanque de lavar", "Tanque de louça 40 L")]
        [InlineData(TipoDePeca.Pia, "Pia de cozinha", "Pia de cozinha com válvula", "Pia lava-louça", "Cuba de cozinha|inox",
            "Kitchen sink")]
        [InlineData(TipoDePeca.Lavatorio, "Lavatório de coluna", "Pia de canto", "Pia de banheiro", "Cuba para louça",
            "Cuba com válvula", "Lavatório de louça com coluna", "Lavatório suspenso com sifão",
            "Cuba moldada na bancada com torneira", "Bancada retangular com duas cubas")]
        [InlineData(TipoDePeca.Banheira, "Banheira de hidromassagem")]
        [InlineData(TipoDePeca.Bancada, "Bancada em granito", "Topo da bancada1", "Cozinha completa com fogão")]
        [InlineData(TipoDePeca.Armario, "ARMÁRIO_INFERIOR", "Móvel|Roupeiro", "Guarda-roupa", "M_Base Cabinet", "Wardrobe")]
        [InlineData(TipoDePeca.Nenhuma, "Armário aéreo", "Armário|Suspenso", "Armário de hidrante", "Puxador de armário",
            "Armário elétrico", "Armário técnico", "Porta de armário", "Wall cabinet", "Medicine cabinet", "Cabinet door",
            "Fire hose cabinet", "Prateleira de roupeiro", "Marcenaria", "Gabinete de rede")]
        [InlineData(TipoDePeca.Bancada, "Bancada com armário")]
        [InlineData(TipoDePeca.Pia, "Pia de cozinha com armário")]
        public void UmExemploPorLinha(TipoDePeca esperada, params string[] exemplos) => AssertPecas(esperada, exemplos);

        /// <summary>As palavras, as exceções e a ordem que os exemplos de cima não provam. Sem uma delas, um destes nomes muda de
        /// peça.</summary>
        [Theory]
        [InlineData(TipoDePeca.Nenhuma, "Caixa para bacia", "Caixa acoplada com bacia", "Cx. acoplada da bacia",
            "Coluna suspensa do lavatório", "Papeleira do vaso", "Toilet paper holder", "Barra de apoio do vaso",
            "Registro do chuveiro", "Hose bibb for sink", "Ponto de água do tanque", "Tirante do box", "Abrigo do tanque",
            "Toilet seat|Round seat")]
        [InlineData(TipoDePeca.Nenhuma, "Food box", "Foodbox 2 L", "Hobby box", "H. box", "Pingadeira da bancada",
            "Montante do box", "Viga do box", "Moldura do box", "Reservatório do vaso", "Caixa d'água|Tanque",
            "Tanque de água", "Ralo do box")]
        [InlineData(TipoDePeca.Nenhuma, "Monocomando de banho da banheira", "Misturador de banho da banheira",
            "Termostato do chuveiro", "Monocomando de chuveiro comum", "Automatic shower", "Misturador da pia",
            "Monocomando do lavatório", "Sink faucet", "Bica do tanque", "Mictório tipo bacia", "Cabine com vaso", "Vaso cachepô",
            "Vaso de flores", "Vaso decorativo")]
        [InlineData(TipoDePeca.Nenhuma, "Washing machine or dishwasher", "Dishwasher|Bancada", "Lavadora de louças na bancada",
            "Lavar louças na bancada", "Fogão na bancada", "Cooktop na bancada", "Hob|Bancada", "Geladeira na bancada",
            "Refrigerador na bancada", "Frigobar na bancada", "Cervejeira na bancada", "Lava-louças ao lado do tanque")]
        [InlineData(TipoDePeca.Chuveiro, "Banheira com chuveiro", "Ducha com registro de pressão",
            "Monocomando e chuveiro com desviador")]
        [InlineData(TipoDePeca.Box, "Cabine de chuveiro", "Box com ducha higiênica")]
        [InlineData(TipoDePeca.Bacia, "Conjunto de bacia com caixa acoplada com assento",
            "Conjunto de vaso com caixa acoplada com assento", "Vaso com assento", "Toilet", "Privada",
            "Conjunto de bacia com barras de apoio", "Vaso sanitário e lavadora")]
        [InlineData(TipoDePeca.Lavadora, "Lava-roupas", "Máquina de lavar", "Máquina lavar 10 kg", "Lava e seca",
            "Washing machine", "Washingmachine 10 kg")]
        [InlineData(TipoDePeca.Tanque, "Tanque com torneira", "Tanque com pia", "Tanque com válvula")]
        [InlineData(TipoDePeca.Pia, "Cuba de cozinha", "Cuba de cozinha para lavar louça", "Cuba|Coz.", "Cuba de embutir",
            "Cuba inox", "Cuba stainless", "Cuba de aço", "Cozinha com cuba", "Coz. com cuba", "Sink|Kitchen")]
        [InlineData(TipoDePeca.Lavatorio, "Cuba com misturador", "Lavatório e torneira", "Lavatório ou pia", "Lavabo mural",
            "Minicuba-oval", "Sink", "Washbasin", "Pia banheiro", "Pia de parede", "LavatórioComBarras",
            "Cuba ao lado do cooktop")]
        [InlineData(TipoDePeca.Banheira, "Banheira com misturador", "Banheira com válvula", "Jacuzzi", "Whirlpool", "Bath tub")]
        [InlineData(TipoDePeca.Bancada, "Leiaute cozinha", "Bancadas de granito")]
        public void CadaPalavraDaTabelaConta(TipoDePeca esperada, params string[] exemplos) => AssertPecas(esperada, exemplos);

        [Fact]
        public void PedacoDeOutraPalavraNaoConta() =>
            AssertPecas(TipoDePeca.Nenhuma, new[] { "Cópia de mesa", "Piano de cauda", "Luminária estanque", "Bathroom mirror" });

        [Theory]
        [InlineData(null, null)]
        [InlineData("", "")]
        [InlineData("   ", "   ")]
        [InlineData(null, "")]
        [InlineData("", null)]
        public void NomeVazioNaoEPeca(string nome, string tipo) => Assert.Equal(TipoDePeca.Nenhuma, PecaPeloNome.De(nome, tipo));

        [Theory]
        [InlineData("123456")]
        [InlineData(null)]
        public void NomeSoNoTipoVale(string nome) => Assert.Equal(TipoDePeca.Chuveiro, PecaPeloNome.De(nome, "Chuveiro"));

        /// <summary>Contado de novo, o tipo faria do assento uma bacia: o texto teria uma parte que começa por ela. Maiúscula
        /// não muda isso, no nome nem no tipo.</summary>
        [Theory]
        [InlineData("bacia")]
        [InlineData("BACIA")]
        public void TipoQueJaEstaNoNomeNaoContaDeNovo(string tipo) =>
            Assert.Equal(TipoDePeca.Nenhuma, PecaPeloNome.De("Assento para Bacia", tipo));

        [Theory]
        [InlineData("BACIA_SANITÁRIA", TipoDePeca.Bacia)]
        [InlineData("BACIA_\r\nSANITÁRIA", TipoDePeca.Bacia)]
        [InlineData("_VASO_COM_ASSENTO", TipoDePeca.Bacia)]
        [InlineData("LAVATÓRIO", TipoDePeca.Lavatorio)]
        [InlineData("LAVATO\u0301RIO", TipoDePeca.Lavatorio)] // o acento vem separado da letra
        [InlineData("PORTA_DE \r\n CHUVEIRO", TipoDePeca.Box)]
        public void AcentoCaixaESublinhadoNaoMudam(string nome, TipoDePeca esperada) =>
            Assert.Equal(esperada, PecaPeloNome.De(nome, null));
    }
}
