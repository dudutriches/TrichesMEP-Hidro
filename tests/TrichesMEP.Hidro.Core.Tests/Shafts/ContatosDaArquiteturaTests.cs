using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class ContatosDaArquiteturaTests
    {
        private static LocalAnalisado Reta(params PecaLida[] pecas) => Reta(Array.Empty<Prisma>(), pecas);

        private static LocalAnalisado Reta(Prisma[] paredes, params PecaLida[] pecas)
        {
            var nivel = new PavimentoDaDescida("Tipo", new PavimentoLido(0, 3000, paredes),
                Array.Empty<RegiaoEmPlanta>(), Array.Empty<RegiaoEmPlanta>(), pecas);
            var caminho = new CaminhoDaDescida(nivel, Array.Empty<PavimentoDaDescida>(), new SaidaDoEsgoto("Solo", 0, true),
                Array.Empty<RegiaoEmPlanta>());
            var local = new LocalDeShaft(new Ponto(300, 300, 0), new Ponto(1, 0, 0), new DimensoesDoShaft(450, 120), null, -1, false);
            var tubos = new[] { new TuboDaDescida(RedeDaPrumada.Esgoto, 100, 100, local.Centro) };
            var livre = new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, null, Array.Empty<string>());
            return new LocalAnalisado(local, livre, Array.Empty<Rota>(), null, Array.Empty<string>(), 1,
                DescidaReta.Conferir(local, tubos, caminho));
        }

        [Fact]
        public void AvisaDaDivisoriaParcialJuntoAoBanhoSemPresumirOMaterial()
        {
            var paredes = new[]
            {
                Elemento(CategoriaDoPrisma.ParedeLeve, 40, 0, 310, 600, 320, 100, 2100),
                Elemento(CategoriaDoPrisma.ParedeLeve, 41, 0, 320, 600, 330, 0, 3000),
            };
            var aviso = Assert.Single(ContatosDaArquitetura.Descrever(Reta(paredes, Peca(TipoDePeca.Chuveiro, 0, 800, 50, 900))));
            Assert.Contains("Parede 40", aviso);
            Assert.Contains("box", aviso);
            Assert.DoesNotContain("vidro", aviso);
            Assert.Empty(ContatosDaArquitetura.Descrever(Reta(paredes, Peca(TipoDePeca.Chuveiro, 0, 1500, 50, 1600))));
        }

        [Fact]
        public void NaoOcupaAQuinaVaziaDaBancadaNemAPecaForaDoPavimento()
        {
            var bancada = new PecaLida(TipoDePeca.Bancada, Regiao(0, 0, 800, 500), -50, 900, "Bancada", null, new[]
            {
                (Regiao(0, 0, 800, 200), 850d, 900d),
                (Regiao(550, 200, 800, 500), 850d, 900d),
                (Regiao(0, 0, 800, 500), -50d, 0d)
            });
            Assert.Empty(ContatosDaArquitetura.Descrever(Reta(bancada)));
        }

        [Fact]
        public void DuasPartesSobreOMesmoTuboContamUmaVez()
        {
            var corpo = Regiao(0, 0, 800, 500);
            var bancada = new PecaLida(TipoDePeca.Bancada, corpo, 0, 900, "Bancada 7", null,
                new[] { (corpo, 850d, 900d), (Regiao(310, 0, 340, 500), 0d, 850d) });
            var aviso = Assert.Single(ContatosDaArquitetura.Descrever(Reta(bancada)));
            Assert.Contains("Bancada 7 em Tipo", aviso);
            Assert.Contains("reserva e 1 tubo", aviso);
        }

        [Fact]
        public void DistingueOTuboTangenteAoVidroDaReservaQueOIntercepta()
        {
            var aviso = Assert.Single(ContatosDaArquitetura.Descrever(Reta(
                Peca(TipoDePeca.Box, 50, 350, 600, 358),
                Peca(TipoDePeca.Box, 50, 360, 600, 368, 89),
                Peca(TipoDePeca.Chuveiro, 250, 250, 350, 350))));
            Assert.Contains("Vidro de box 88", aviso);
            Assert.Contains("reserva", aviso);
            Assert.DoesNotContain("tubo", aviso);
        }

        [Fact]
        public void ConsideraSoAReservaDeChegadaNoPavimentoDaTransicao()
        {
            var torre = Padrao().Com(Tipo3, Peca(TipoDePeca.Tanque, 1300, 2110, 1500, 2310))
                .Com(Tipo2, Elemento(CategoriaDoPrisma.Viga, 89, 0, 1800, 1900, 2700, -500, 0))
                .Com(Tipo2, Peca(TipoDePeca.Bancada, 0, 1800, 1900, 2700));
            var pedido = new PedidoPorAparelho(torre.Caminho(), Array.Empty<(TipoDeAparelho, Ponto)>(), 450, 120, 1, 1,
                Array.Empty<ShaftExistente>(), Array.Empty<Ponto>(), new AlturasInformadas(2500, null, false, false),
                Array.Empty<string>(), Array.Empty<string>());
            var existentes = pedido.Caminho.Pavimentos.Select(_ =>
                (IReadOnlyList<ShaftExistente>)Array.Empty<ShaftExistente>()).ToArray();
            var plano = new SessaoDeTransicoes().Planejar(pedido, existentes, null, 80, null, default).Plano;
            var opcao = Assert.Single(plano.Escolhidas);
            var bancada = Assert.Single(opcao.Local.Descida.Caminho.Analisado.Pecas);
            Assert.True(bancada.Corpo.Sobrepoe(Assert.Single(opcao.Origens).Local.Retangulo));
            Assert.Empty(ContatosDaArquitetura.Descrever(opcao));
        }

        [Fact]
        public void AReservaQueParaNaVigaNaoChegaABancadaDebaixo()
        {
            var antes = ReservasProntasTests.Planejar(ReservasProntasTests.Pedido(ReservasProntasTests.Torre()));
            var livre = antes.Plano.Para(ReservasProntasTests.Origem(antes, "Chuveiro 2"));
            var c = livre.Local.Local.Centro;
            string andar = livre.Local.Descida.Caminho.Pavimentos[0].Nome;
            var torre = ReservasProntasTests.Torre().Com(andar, Peca(TipoDePeca.Bancada, c.X - 300, c.Y - 300, c.X + 300, c.Y + 300));
            string DaReserva(PredioEmTorre t)
            {
                var r = ReservasProntasTests.Planejar(ReservasProntasTests.Pedido(t), ReservasProntasTests.NoModelo(livre, "SH-10"));
                return string.Join("\n", ContatosDaArquitetura.Descrever(r.Plano.Para(ReservasProntasTests.Origem(r, "Chuveiro 2"))));
            }
            Assert.Contains("Bancada 88 (ARQ) em " + andar, DaReserva(torre));
            Assert.Empty(DaReserva(torre.Com(andar,
                Elemento(CategoriaDoPrisma.Viga, 95, c.X - 400, c.Y - 400, c.X + 400, c.Y + 400, -500, 0))));
        }
    }
}
