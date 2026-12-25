using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Caminho de um tubo pelo entreforro, na ordem do escoamento.</summary>
    public sealed class Rota
    {
        public Rota(IReadOnlyList<Ponto> pontos, double comprimentoMm, double sobraMm, IReadOnlyList<string> vigas,
            IReadOnlyList<string> paredesAtravessadas)
        {
            Pontos = pontos.ToList().AsReadOnly(); ComprimentoMm = comprimentoMm; SobraMm = sobraMm;
            Vigas = vigas.ToList().AsReadOnly(); ParedesAtravessadas = paredesAtravessadas.ToList().AsReadOnly();
        }

        /// <summary>Vértices com a cota do eixo do tubo em Z, sem os pontos alinhados em planta e na mesma queda.</summary>
        public IReadOnlyList<Ponto> Pontos { get; }
        /// <summary>Em planta, até o centro da última célula: falta o que vai dela ao tubo no shaft ou à borda do destino.</summary>
        public double ComprimentoMm { get; }
        /// <summary>Menor distância do eixo ao mínimo, como em <see cref="PerfilDaRota.SobraMm"/>, até o fim do tubo. Negativa na rota
        /// que só passa com o forro mais baixo: é quanto ele teria de baixar.</summary>
        public double SobraMm { get; }
        /// <summary>Estrutura sob a qual a rota passa, na ordem e sem repetir.</summary>
        public IReadOnlyList<string> Vigas { get; }
        public IReadOnlyList<string> ParedesAtravessadas { get; }
    }

    public enum SituacaoDaBusca { ComRota, SemRota, SemQueda }

    public sealed class ResultadoDaBusca
    {
        internal ResultadoDaBusca(SituacaoDaBusca situacao, Rota rota) { Situacao = situacao; Rota = rota; }

        public SituacaoDaBusca Situacao { get; }
        /// <summary>Nula sem rota e sem queda.</summary>
        public Rota Rota { get; }
    }
}
