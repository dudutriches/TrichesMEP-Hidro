using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Por que um local não serve, na ordem em que as regras valem.</summary>
    public enum MotivoDeDescarte { Nenhum, ForaDaLaje, AreaSemShaft, Obstruido, PortaOuJanela, VigaDoPiso, EstruturaAbaixo, SemRota, SemQueda }

    public enum SituacaoDoShaft { Sugerido, Aprovado, Descartado }

    /// <summary>Shaft já inserido no pavimento por uma análise anterior.</summary>
    public sealed class ShaftExistente
    {
        public ShaftExistente(string codigo, SituacaoDoShaft situacao, IReadOnlyList<Ponto> retangulo)
        {
            Codigo = codigo; Situacao = situacao; Retangulo = retangulo.ToList().AsReadOnly();
        }

        public string Codigo { get; }
        public SituacaoDoShaft Situacao { get; }
        public IReadOnlyList<Ponto> Retangulo { get; }
    }

    public sealed class VerificacaoDoLocal
    {
        public VerificacaoDoLocal(MotivoDeDescarte motivo, string referencia, string jaInserido, IReadOnlyList<string> avisos)
        {
            Motivo = motivo; Referencia = referencia; JaInserido = jaInserido; Avisos = avisos;
        }

        public MotivoDeDescarte Motivo { get; }
        /// <summary>O que causou o descarte: elemento, código do shaft, prumada ou "destino". Nulo quando não há um só
        /// causador, como fora da laje ou em área marcada pelo usuário.</summary>
        public string Referencia { get; }
        /// <summary>Código do shaft sugerido que já ocupa o lugar.</summary>
        public string JaInserido { get; }
        public IReadOnlyList<string> Avisos { get; }
    }
}
