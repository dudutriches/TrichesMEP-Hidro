using System;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Shafts.FaseDaAnalise;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class EstadoDeShaftsTests
    {
        private static EstadoDeShafts Em(FaseDaAnalise fase)
        {
            var estado = new EstadoDeShafts();
            if (fase == Encerrada) estado.Encerrar();
            if (fase == SemResultado || fase == Encerrada) return estado;
            estado.Iniciar();
            if (fase == Cancelando) estado.Cancelar();
            if (fase == ComResultado || fase == Desatualizada) estado.Terminar(comResultado: true);
            if (fase == Desatualizada) estado.Mudou();
            Assert.Equal(fase, estado.Fase);
            return estado;
        }

        private static FaseDaAnalise Depois(FaseDaAnalise de, Action<EstadoDeShafts> fato)
        {
            EstadoDeShafts estado = Em(de);
            fato(estado);
            return estado.Fase;
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public void RefinarMantemOPlanoMasNuncaRevalidaUmaLeituraAntiga(bool cancelar, bool mudou)
        {
            Assert.False(Em(SemResultado).IniciarRefinamento());
            Assert.False(Em(Desatualizada).IniciarRefinamento());
            var estado = Em(ComResultado);
            Assert.True(estado.IniciarRefinamento());
            Assert.True(estado.Refinando);
            Assert.False(estado.PodeInserir);
            Assert.False(estado.IniciarRefinamento());
            if (cancelar) Assert.True(estado.Cancelar());
            if (mudou) estado.Mudou();
            estado.Terminar(!cancelar);
            Assert.False(estado.Refinando);
            Assert.Equal(mudou ? Desatualizada : ComResultado, estado.Fase);
        }

        [Theory]
        [InlineData(SemResultado, SemResultado)]
        [InlineData(ComResultado, SemResultado)]
        [InlineData(Desatualizada, SemResultado)]
        [InlineData(Calculando, Calculando)]
        [InlineData(Cancelando, Cancelando)]
        [InlineData(Encerrada, Encerrada)]
        public void TransicaoSoEsqueceOResultadoComASessaoLivre(FaseDaAnalise de, FaseDaAnalise para) =>
            Assert.Equal(para, Depois(de, e => e.EsquecerResultado()));

        // Colunas: Iniciar, Cancelar, Mudou, Terminar com resultado, Terminar sem resultado.
        [Theory]
        [InlineData(SemResultado, Calculando, SemResultado, SemResultado, SemResultado, SemResultado)]
        [InlineData(Calculando, Calculando, Cancelando, Calculando, ComResultado, SemResultado)]
        [InlineData(Cancelando, Cancelando, Cancelando, Cancelando, SemResultado, SemResultado)]
        [InlineData(ComResultado, Calculando, ComResultado, Desatualizada, ComResultado, ComResultado)]
        [InlineData(Desatualizada, Calculando, Desatualizada, Desatualizada, Desatualizada, Desatualizada)]
        [InlineData(Encerrada, Encerrada, Encerrada, Encerrada, Encerrada, Encerrada)]
        public void CadaFatoLevaAFaseDaTabela(FaseDaAnalise de, FaseDaAnalise aoIniciar, FaseDaAnalise aoCancelar,
            FaseDaAnalise aoMudar, FaseDaAnalise aoTerminarCom, FaseDaAnalise aoTerminarSem)
        {
            Assert.Equal(aoIniciar, Depois(de, e => e.Iniciar()));
            Assert.Equal(aoCancelar, Depois(de, e => e.Cancelar()));
            Assert.Equal(aoMudar, Depois(de, e => e.Mudou()));
            Assert.Equal(aoTerminarCom, Depois(de, e => e.Terminar(comResultado: true)));
            Assert.Equal(aoTerminarSem, Depois(de, e => e.Terminar(comResultado: false)));
            Assert.Equal(Encerrada, Depois(de, e => e.Encerrar()));
        }

        [Theory]
        [InlineData(SemResultado, true, false, false)]
        [InlineData(Calculando, false, true, false)]
        [InlineData(Cancelando, false, false, false)]
        [InlineData(ComResultado, true, false, true)]
        [InlineData(Desatualizada, true, false, false)]
        [InlineData(Encerrada, false, false, false)]
        public void CadaFaseDizOQueAceita(FaseDaAnalise fase, bool analisar, bool cancelar, bool inserir)
        {
            Assert.Equal(analisar, Em(fase).PodeAnalisar);
            Assert.Equal(analisar, Em(fase).Iniciar());
            Assert.Equal(cancelar, Em(fase).Cancelar());
            Assert.Equal(inserir, Em(fase).PodeInserir);
        }

        [Fact]
        public void MudancaNoMeioDoCalculoDeixaOResultadoDesatualizado()
        {
            EstadoDeShafts estado = Em(Calculando);
            estado.Mudou();
            estado.Terminar(comResultado: true);
            Assert.Equal(Desatualizada, estado.Fase);
        }

        [Fact]
        public void MudancaAntesDeAnalisarNaoDesatualizaOResultado()
        {
            EstadoDeShafts estado = Em(Desatualizada);
            estado.Mudou();
            estado.Iniciar();
            estado.Terminar(comResultado: true);
            Assert.Equal(ComResultado, estado.Fase);
        }

        [Fact]
        public void MudancaDeUmCalculoNaoDesatualizaOSeguinte()
        {
            EstadoDeShafts estado = Em(Calculando);
            estado.Mudou();
            estado.Terminar(comResultado: true);
            estado.Iniciar();
            estado.Terminar(comResultado: true);
            Assert.Equal(ComResultado, estado.Fase);
        }

        /// <summary>O pedido cancelado não tira a lista que já valia. Se o modelo mudou no meio, ela volta desatualizada.</summary>
        [Theory]
        [InlineData(SemResultado, false, SemResultado)]
        [InlineData(SemResultado, true, SemResultado)]
        [InlineData(ComResultado, false, ComResultado)]
        [InlineData(ComResultado, true, Desatualizada)]
        [InlineData(Desatualizada, false, Desatualizada)]
        [InlineData(Desatualizada, true, Desatualizada)]
        public void CancelarDevolveAFaseDeAntes(FaseDaAnalise antes, bool mudou, FaseDaAnalise depois)
        {
            foreach (bool depoisDoPedido in new[] { false, true })
            {
                EstadoDeShafts estado = Em(antes);
                estado.Iniciar();
                if (mudou && !depoisDoPedido) estado.Mudou();
                estado.Cancelar();
                if (mudou && depoisDoPedido) estado.Mudou(); // o cálculo ainda roda
                estado.Terminar(comResultado: true);
                Assert.Equal(depois, estado.Fase);
            }
        }

        [Theory]
        [InlineData(ComResultado)]
        [InlineData(Desatualizada)]
        public void ARecusaNaoDevolveAListaDeAntes(FaseDaAnalise antes)
        {
            EstadoDeShafts estado = Em(antes);
            estado.Iniciar();
            estado.Terminar(comResultado: false);
            Assert.Equal(SemResultado, estado.Fase);
        }

        [Theory]
        [InlineData(SemResultado, true, ComResultado)]
        [InlineData(ComResultado, true, ComResultado)]
        [InlineData(Desatualizada, true, ComResultado)]
        [InlineData(SemResultado, false, Desatualizada)]
        [InlineData(ComResultado, false, Desatualizada)]
        [InlineData(Calculando, true, Calculando)]
        [InlineData(Encerrada, true, Encerrada)]
        public void OResultadoGuardadoVoltaValendoOuDesatualizado(FaseDaAnalise antes, bool atual, FaseDaAnalise depois)
        {
            EstadoDeShafts estado = Em(antes);
            estado.Retomar(atual);
            Assert.Equal(depois, estado.Fase);
        }

        [Fact]
        public void CancelarVenceOResultadoQueChegaDepois()
        {
            EstadoDeShafts estado = Em(Calculando);
            estado.Mudou();
            estado.Cancelar();
            estado.Terminar(comResultado: true);
            Assert.Equal(SemResultado, estado.Fase);
        }
    }
}
