using System.Collections.Generic;
using TrichesMEP.Hidro.Core.Shafts;

namespace TrichesMEP.Hidro.Janelas
{
    /// <summary>O que a janela do Analisar Shafts tem escolhido, já validado: só números e ids. O que vem da vista fica com a
    /// sessão.</summary>
    internal sealed class EscolhasDoUsuario
    {
        internal EscolhasDoUsuario(int analisado, int acima, int? abaixo, SaidaDoEsgoto saida, IReadOnlyList<int> conferidos,
            int? pavimentoDaSaida, IReadOnlyDictionary<string, PapelDaFonte> papeis, RedeDaPrumada redeDoPonto, double dnDoPontoMm,
            double? declividadePercentual, AlturasInformadas alturasDoAnalisado, AlturasInformadas alturasDoAbaixo,
            DimensoesDoShaft dimensoes, double descidaDaCurvaMm, TipoDeAparelho tipoDoAparelho, int tubosDeEsgoto,
            int tubosDePluvial, double? larguraDigitadaMm, double? profundidadeDigitadaMm)
        {
            Analisado = analisado; Acima = acima; Abaixo = abaixo; Papeis = papeis;
            Saida = saida; Conferidos = conferidos; PavimentoDaSaida = pavimentoDaSaida;
            RedeDoPonto = redeDoPonto; DnDoPontoMm = dnDoPontoMm; DeclividadePercentual = declividadePercentual;
            AlturasDoAnalisado = alturasDoAnalisado; AlturasDoAbaixo = alturasDoAbaixo;
            Dimensoes = dimensoes; DescidaDaCurvaMm = descidaDaCurvaMm;
            TipoDoAparelho = tipoDoAparelho; TubosDeEsgoto = tubosDeEsgoto; TubosDePluvial = tubosDePluvial;
            LarguraDigitadaMm = larguraDigitadaMm; ProfundidadeDigitadaMm = profundidadeDigitadaMm;
        }

        internal int Analisado { get; }
        internal int Acima { get; }
        internal int? Abaixo { get; }
        /// <summary>Nula: não informada.</summary>
        internal SaidaDoEsgoto Saida { get; }
        /// <summary>Os níveis dos pavimentos que a descida confere, de cima para baixo. Nenhum sem a saída.</summary>
        internal IReadOnlyList<int> Conferidos { get; }
        /// <summary>O nível do pavimento que tem o esgoto no teto, e não é conferido. Nulo com ele no solo e sem a saída.</summary>
        internal int? PavimentoDaSaida { get; }
        /// <summary>Pelo id da fonte.</summary>
        internal IReadOnlyDictionary<string, PapelDaFonte> Papeis { get; }
        /// <summary>A rede e o DN da prumada que o próximo clique marca.</summary>
        internal RedeDaPrumada RedeDoPonto { get; }
        internal double DnDoPontoMm { get; }
        /// <summary>Uma para todas as prumadas. Nula: a mínima de cada DN.</summary>
        internal double? DeclividadePercentual { get; }
        internal AlturasInformadas AlturasDoAnalisado { get; }
        /// <summary>Nenhuma, sem destino.</summary>
        internal AlturasInformadas AlturasDoAbaixo { get; }
        /// <summary>Nulas só enquanto não há prumada e o tamanho não foi digitado inteiro: aí não há o que sugerir.</summary>
        internal DimensoesDoShaft Dimensoes { get; }
        internal double DescidaDaCurvaMm { get; }
        internal TipoDeAparelho TipoDoAparelho { get; }
        internal int TubosDeEsgoto { get; }
        internal int TubosDePluvial { get; }
        internal double? LarguraDigitadaMm { get; }
        internal double? ProfundidadeDigitadaMm { get; }
    }
}
