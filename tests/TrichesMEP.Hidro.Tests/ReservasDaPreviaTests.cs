using System;
using System.Collections.Generic;
using System.Reflection;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    public sealed class ReservasDaPreviaTests
    {
        private const BindingFlags Construtor = BindingFlags.Instance | BindingFlags.NonPublic;
        private const string NomeDoRamal = "Ramal comum pelo lado A";

        [Fact]
        public void VentilacaoAssociaReservaSomenteAFormaCorrespondente()
        {
            var redeBase = Rede(NomeDoRamal);
            var reserva = Implantacao(redeBase, new Ponto(200, 0, 0));
            var principal = Implantacao(redeBase, new Ponto(100, 0, 0)).ComReservaDeMontagem(reserva);
            var redeTopo = Rede(NomeDoRamal + " · Alça pelo topo");
            var redeInclinada = Rede(NomeDoRamal + " · Alça com tê inclinado + joelho de 45°");
            var reservaTopo = Rede(redeTopo.Nome);
            var tipo = Repositorio.Produto("TrichesMEP.Hidro").GetType("TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.DestinosVentilacao", true);
            var combinar = tipo.GetMethod("CombinarCenariosVentilados", BindingFlags.Static | BindingFlags.NonPublic);

            var opcoes = (IReadOnlyList<ImplantacaoSanitaria>)combinar.Invoke(null, new object[]
            {
                new[] { principal }, new[] { reserva },
                new IReadOnlyList<AlternativaSanitaria>[] { new[] { redeTopo, redeInclinada }, new[] { reservaTopo } }
            });

            Assert.Collection(opcoes, topo =>
            {
                Assert.Same(redeTopo, topo.Rede);
                Assert.NotNull(topo.ReservaDeMontagem);
                Assert.Equal(topo.Nome, topo.ReservaDeMontagem.Nome);
                Assert.Same(reservaTopo, topo.ReservaDeMontagem.Rede);
                Assert.Same(reserva.Pecas, topo.ReservaDeMontagem.Pecas);
            }, inclinada =>
            {
                Assert.Same(redeInclinada, inclinada.Rede);
                Assert.Null(inclinada.ReservaDeMontagem);
            });
        }

        private static AlternativaSanitaria Rede(string nome) => (AlternativaSanitaria)Activator.CreateInstance(
            typeof(AlternativaSanitaria), Construtor, null,
            new object[] { nome, new List<TrechoSanitario>(), new List<string>() }, null);

        private static ImplantacaoSanitaria Implantacao(AlternativaSanitaria rede, Ponto saida) =>
            (ImplantacaoSanitaria)Activator.CreateInstance(typeof(ImplantacaoSanitaria), Construtor, null,
                new object[] { "Caixa à direita da bacia · " + rede.Nome, rede,
                    new[] { new PecaSanitaria(1, TipoPecaSanitaria.CaixaSifonada, saida, 50) },
                    Array.Empty<PosicaoPecaImplantacao>(), Array.Empty<string>() }, null);
    }
}
