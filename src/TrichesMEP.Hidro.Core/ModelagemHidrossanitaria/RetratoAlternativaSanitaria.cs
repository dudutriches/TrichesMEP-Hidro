using System;
using System.Collections.Generic;
using System.Linq;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    /// <summary>Um trecho da alternativa, na mesma instância, com a peça que é dona dele.</summary>
    public sealed class TrechoRetratado
    {
        internal TrechoRetratado(TrechoSanitario trecho) { Trecho = trecho; PecaDona = trecho.PecaId; }
        public TrechoSanitario Trecho { get; }
        public int? PecaDona { get; }
    }

    /// <summary>Leitura de uma alternativa para as redes de regressão (tests/regressao), que compilam em C# 5:
    /// a superfície não tem tupla nem membro interno, e as redes deixam de ler o Core por reflexão.</summary>
    public sealed class RetratoAlternativaSanitaria
    {
        public RetratoAlternativaSanitaria(AlternativaSanitaria alternativa, IReadOnlyList<PecaSanitaria> pecas)
        {
            if (alternativa == null) throw new ArgumentNullException(nameof(alternativa));
            if (pecas == null) throw new ArgumentNullException(nameof(pecas));
            Nome = alternativa.Nome;
            Trechos = alternativa.Trechos.Select(t => new TrechoRetratado(t)).ToList().AsReadOnly();
            // Uma só análise sobre as instâncias da alternativa: as redes ligam segmento a trecho por referência.
            var topologia = TopologiaConexoesSanitarias.Analisar(alternativa.Trechos);
            Nos = topologia.Nos;
            Segmentos = topologia.Segmentos;
            PendenciasDaTopologia = topologia.Pendencias;
            PendenciasDaAlternativa = alternativa.Pendencias;
            var custo = PlanejadorSanitario.CustoDeRota(alternativa.Trechos, pecas);
            Desvios = custo.Desvios;
            CurvasCaixa = custo.CurvasCaixa;
            CurvasTotais = custo.CurvasTotais;
            ComprimentoMm = custo.Comprimento;
            DeficitBolsasMm = alternativa.DeficitBolsasMm;
            ConferenciaDasTomadas = PlanejadorSanitario.ConferirTomadas(alternativa.Trechos, pecas);
        }

        public string Nome { get; }
        public IReadOnlyList<TrechoRetratado> Trechos { get; }
        public IReadOnlyList<NoConexaoSanitaria> Nos { get; }
        public IReadOnlyList<SegmentoConexaoSanitaria> Segmentos { get; }
        public IReadOnlyList<string> PendenciasDaTopologia { get; }
        public IReadOnlyList<string> PendenciasDaAlternativa { get; }
        public int Desvios { get; }
        public int CurvasCaixa { get; }
        public int CurvasTotais { get; }
        public double ComprimentoMm { get; }
        public double DeficitBolsasMm { get; }
        /// <summary>Null quando as tomadas individuais cabem na regra; senão, o motivo da recusa.</summary>
        public string ConferenciaDasTomadas { get; }
    }
}
