using System.Collections.Generic;
using TrichesMEP.Hidro.Core.Shafts;

namespace TrichesMEP.Hidro.Janelas
{
    /// <summary>O que a janela do Analisar Shafts tem escolhido, já validado: só números e ids. O que vem da vista fica com a
    /// sessão.</summary>
    internal sealed class EscolhasDoUsuario
    {
        internal EscolhasDoUsuario(int analisado, int acima, int? abaixo, IReadOnlyDictionary<string, PapelDaFonte> papeis,
            RedeDaPrumada redeDoPonto, double dnDoPontoMm, double? declividadePercentual, AlturasInformadas alturasDoAnalisado,
            AlturasInformadas alturasDoAbaixo, DimensoesDoShaft dimensoes, double descidaDaCurvaMm)
        {
            Analisado = analisado; Acima = acima; Abaixo = abaixo; Papeis = papeis;
            RedeDoPonto = redeDoPonto; DnDoPontoMm = dnDoPontoMm; DeclividadePercentual = declividadePercentual;
            AlturasDoAnalisado = alturasDoAnalisado; AlturasDoAbaixo = alturasDoAbaixo;
            Dimensoes = dimensoes; DescidaDaCurvaMm = descidaDaCurvaMm;
        }

        internal int Analisado { get; }
        internal int Acima { get; }
        internal int? Abaixo { get; }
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
    }
}
