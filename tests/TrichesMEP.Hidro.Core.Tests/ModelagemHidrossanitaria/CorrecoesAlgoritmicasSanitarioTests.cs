using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public sealed class CorrecoesAlgoritmicasSanitarioTests
    {
        private static Ponto P(double x, double y, double z = 0) => new Ponto(x, y, z);

        private static T Criar<T>(params object[] valores) =>
            (T)typeof(T).GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance).Single().Invoke(valores);

        [Fact]
        public void MetodosDeVentilacaoMantemRecusaDeListaNula()
        {
            Assert.Throws<ArgumentNullException>(() => PlanejadorSanitario.ConferirTomadas(null));
            Assert.Throws<ArgumentNullException>(() => PlanejadorSanitario.AoLongoDoRamal(null, 1, default, out _));
        }

        [Fact]
        public void RaloOuCaixaDn100NaoImpedeBaciaVentiladaPelaCaixaMasSegundaBaciaImpede()
        {
            TrechoSanitario Esgoto(Ponto a, Ponto b, double dn, int? id) =>
                Criar<TrechoSanitario>(a, b, dn, 8.0, TipoTrechoSanitario.Esgoto, id);
            TrechoSanitario Ar(Ponto a, int id) =>
                Criar<TrechoSanitario>(a, P(a.X, a.Y, a.Z + 300), 50.0, 8.0, TipoTrechoSanitario.Ventilacao, id);

            var caixa = new PecaSanitaria(1, TipoPecaSanitaria.CaixaSifonada, P(200, 300), 50);
            var bacia = new PecaSanitaria(2, TipoPecaSanitaria.Bacia, P(0, 0, 300), 100);
            var boca = P(700, -300);
            var teCaixa = P(350, 150);
            var teTerceira = P(850, -150);
            var compartilhada = Ar(teCaixa, caixa.Id);
            typeof(TrechoSanitario).GetProperty(nameof(TrechoSanitario.VentilaPecaId)).SetValue(compartilhada, bacia.Id);
            var rede = new List<TrechoSanitario>
            {
                Esgoto(bacia.SaidaMm, P(0, 0), 100, 2), Esgoto(P(0, 0), P(500, 0), 100, 2),
                Esgoto(caixa.SaidaMm, teCaixa, 50, 1), Esgoto(teCaixa, P(500, 0), 50, 1), compartilhada,
                Esgoto(P(500, 0), P(1000, 0), 100, null),
                Esgoto(boca, teTerceira, 100, 3), Esgoto(teTerceira, P(1000, 0), 100, 3), Ar(teTerceira, 3),
                Esgoto(P(1000, 0), P(1500, 0), 100, null)
            };
            var alternativa = Criar<AlternativaSanitaria>("Tê compartilhado", rede, new List<string>());
            string Conferir(TipoPecaSanitaria tipo) => new RetratoAlternativaSanitaria(alternativa,
                new[] { caixa, bacia, new PecaSanitaria(3, tipo, boca, 100) }).ConferenciaDasTomadas;

            Assert.Null(Conferir(TipoPecaSanitaria.RaloSifonado));
            Assert.Null(Conferir(TipoPecaSanitaria.CaixaSifonada));
            string recusa = PlanejadorSanitario.ConferirTomadas(rede);
            Assert.Contains("4.3.19", recusa);
            Assert.Equal(recusa, Conferir(TipoPecaSanitaria.Bacia));
            Assert.Equal(recusa, new RetratoAlternativaSanitaria(alternativa, new[] { caixa, bacia }).ConferenciaDasTomadas);
        }
    }
}
