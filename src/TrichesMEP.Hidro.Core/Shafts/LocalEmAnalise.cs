using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Um local enquanto as buscas passam por ele.</summary>
    internal sealed class LocalEmAnalise
    {
        internal const double SobraQueAvisaMm = 20;

        private readonly LocalDeShaft _local;
        private readonly IReadOnlyList<PrumadaDeEntrada> _prumadas;
        private readonly List<Rota> _trecho1 = new List<Rota>();
        private readonly List<FatoDoShaft> _daPartida = new List<FatoDoShaft>();
        private VerificacaoDoLocal _verificacao;
        private Rota _trecho2;
        private DescidaReta _descida;

        /// <param name="prumadas">Todas as que descem no shaft.</param>
        public LocalEmAnalise(LocalDeShaft local, VerificacaoDoLocal verificacao, IReadOnlyList<PrumadaDeEntrada> prumadas)
        {
            _local = local; _verificacao = verificacao; _prumadas = prumadas;
        }

        /// <summary>O local reprovado não vai às buscas seguintes.</summary>
        public bool Viavel => _verificacao.Motivo == MotivoDeDescarte.Nenhum;

        public SituacaoDaBusca RotearTrecho1(BuscaDeRotas daPrumada) => RotearTrecho1(daPrumada, null);

        /// <param name="avisoDaPartida">Só no plano, que escolhe entre propostas: o aviso segue com cada uma e conta na escolha.</param>
        internal SituacaoDaBusca RotearTrecho1(BuscaDeRotas daPrumada, PrumadaDeEntrada prumada, string avisoDaPartida = null)
        {
            Ponto alvo = prumada == null ? _local.Centro : PareamentoDePrumadas.AlvoNoShaft(_local, _prumadas, prumada);
            ResultadoDaBusca resultado = daPrumada.Ate(_local, _prumadas, alvo);
            if (resultado.Situacao == SituacaoDaBusca.ComRota)
            {
                _trecho1.Add(resultado.Rota);
                if (avisoDaPartida != null) _daPartida.Add(new FatoDoShaft(MotivoDoFato.PrumadaNaPeca, avisoDaPartida));
            }
            return resultado.Situacao;
        }

        public void RotearTrecho2(BuscaDeRotas doDestino)
        {
            ResultadoDaBusca resultado = doDestino.Ate(_local, _prumadas);
            _trecho2 = resultado.Rota;
            if (resultado.Situacao != SituacaoDaBusca.ComRota)
                Reprovar(resultado.Situacao, AnaliseDeShafts.Destino, doDestino.PassagemGarantidaMm);
        }

        /// <summary>Sem aparelho de que ficar perto, os tubos ficam no meio do shaft.</summary>
        public void Descer(IReadOnlyList<TuboPedido> tubos, CaminhoDaDescida caminho) =>
            UsarDescida(DescidaReta.NaMelhorPosicao(_local, tubos, _local.Centro, caminho));

        internal void UsarDescida(DescidaReta descida) =>
            _descida = PareamentoDePrumadas.AlinharChegadas(_local, descida, _prumadas, _trecho1);

        /// <summary>Fica a referência de quem não tem rota até o local, que perde as rotas que já tinha.</summary>
        public void Reprovar(SituacaoDaBusca situacao, string referencia, double passagemGarantidaMm)
        {
            _verificacao = new VerificacaoDoLocal(situacao == SituacaoDaBusca.SemRota
                ? MotivoDeDescarte.SemRota : MotivoDeDescarte.SemQueda, referencia, _verificacao.JaInserido, _verificacao.Fatos,
                passagemGarantidaMm, comOutraPrumada: _prumadas.Count(p => p.TemRota) > 1);
            _trecho1.Clear();
            _daPartida.Clear();
        }

        /// <summary>A mesma posição, com outras rotas para as prumadas dela.</summary>
        internal static LocalAnalisado ComRotas(LocalAnalisado antes, IReadOnlyList<PrumadaDeEntrada> prumadas, IReadOnlyList<Rota> rotas,
            int redes)
        {
            var local = new LocalEmAnalise(antes.Local, antes.Verificacao, prumadas);
            local._trecho1.AddRange(rotas);
            local._daPartida.AddRange(antes.FatosDaPartida);
            local.UsarDescida(antes.Descida);
            return local.Fechar(redes);
        }

        public LocalAnalisado Fechar(int redes)
            => Fechar(_local, _verificacao, _trecho1, _trecho2, redes, _descida, _daPartida);

        internal static LocalAnalisado Fechar(LocalDeShaft local, VerificacaoDoLocal verificacao,
            IReadOnlyList<Rota> trecho1, Rota trecho2, int redes, DescidaReta descida, IReadOnlyList<FatoDoShaft> daPartida = null)
        {
            var fatos = verificacao.Fatos.Concat(daPartida ?? Array.Empty<FatoDoShaft>()).ToList();
            void Avisar(string texto) => fatos.Add(new FatoDoShaft(MotivoDoFato.QuedaDaRota, texto));
            double? sobraMm = trecho1.Append(trecho2).Min(r => r?.SobraMm);
            // O rebaixo sai arredondado para cima, para não faltar queda depois de baixar o forro. A sobra traz o ruído da
            // conta: 20 mm exatos não avisam. O texto dela trunca, para 19,97 não aparecer como 20.
            if (sobraMm < 0)
                Avisar($"O forro teria de baixar {Numero(Math.Ceiling(Medida.SemRuido(-sobraMm.Value)))} mm.");
            else if (sobraMm < SobraQueAvisaMm - Medida.Epsilon)
                Avisar($"Sobra de queda de só {Numero(Math.Floor(Medida.SemRuido(sobraMm.Value * 10)) / 10, "0.#")} mm: " +
                    "confira o forro e as vigas no caminho.");
            return new LocalAnalisado(local, verificacao, trecho1, trecho2, fatos, redes, descida)
                { FatosDaPartida = daPartida ?? Array.Empty<FatoDoShaft>() };
        }
    }
}
