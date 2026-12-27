using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;
using static TrichesMEP.Hidro.Core.Shafts.TuboPedido;

namespace TrichesMEP.Hidro.Core.Shafts
{
    public sealed class PedidoPorAparelho
    {
        private const double FundoMm = 120;

        public PedidoPorAparelho(CaminhoDaDescida caminho, IReadOnlyList<(TipoDeAparelho Tipo, Ponto Ponto)> clicados,
            double? larguraMm, double? profundidadeMm, int tubosDeEsgoto, int tubosDePluvial, IReadOnlyList<ShaftExistente> existentes,
            IReadOnlyList<Ponto> pontosDoUsuario, AlturasInformadas alturas, IReadOnlyList<string> pendenciasDaLeitura,
            IReadOnlyList<string> avisosDaLeitura)
        {
            Caminho = caminho ?? throw new ArgumentNullException(nameof(caminho));
            if (tubosDeEsgoto < 1 || tubosDeEsgoto > 4) throw new ArgumentOutOfRangeException(nameof(tubosDeEsgoto));
            if (tubosDePluvial < 0 || tubosDePluvial > 4) throw new ArgumentOutOfRangeException(nameof(tubosDePluvial));
            if (clicados.Any(c => !Medida.Finito(c.Ponto) || !Enum.IsDefined(typeof(TipoDeAparelho), c.Tipo)) ||
                pontosDoUsuario.Any(p => !Medida.Finito(p))) throw new ArgumentException("Confira os pontos e os tipos dos aparelhos.");
            Clicados = clicados.ToList().AsReadOnly();
            LarguraMm = larguraMm; ProfundidadeMm = profundidadeMm;
            TubosDeEsgoto = tubosDeEsgoto; TubosDePluvial = tubosDePluvial;
            Existentes = existentes.ToList().AsReadOnly();
            PontosDoUsuario = pontosDoUsuario.ToList().AsReadOnly();
            Alturas = alturas ?? AlturasInformadas.Nenhuma;
            PendenciasDaLeitura = pendenciasDaLeitura.ToList().AsReadOnly();
            AvisosDaLeitura = avisosDaLeitura.ToList().AsReadOnly();

            int tubos = tubosDeEsgoto + tubosDePluvial;
            MinimoMm = DescidaReta.ComprimentoMm(Enumerable.Repeat(ExternoDoDn100Mm, tubos));
            if (caminho.Pavimentos.Any(p => p.Pecas.Any(peca => peca.EhAparelho))) tubos++;
            _comVentilacaoMm = Math.Ceiling(DescidaReta.ComprimentoMm(Enumerable.Repeat(ExternoDoDn100Mm, tubos)) / 10) * 10;
            var tamanho = Dimensoes(TipoDeAparelho.Chuveiro);
            if (tamanho.LarguraMm < MinimoMm - Medida.Epsilon || tamanho.ProfundidadeMm < ExternoDoDn100Mm - Medida.Epsilon)
                throw new ArgumentException($"Os tubos não cabem no shaft de {Numero(tamanho.LarguraMm)} × {Numero(tamanho.ProfundidadeMm)} mm. " +
                    $"O mínimo é {Numero(MinimoMm)} × {Numero(ExternoDoDn100Mm)} mm.");
        }

        public CaminhoDaDescida Caminho { get; }
        public IReadOnlyList<(TipoDeAparelho Tipo, Ponto Ponto)> Clicados { get; }
        public double? LarguraMm { get; }
        public double? ProfundidadeMm { get; }
        public int TubosDeEsgoto { get; }
        public int TubosDePluvial { get; }
        public IReadOnlyList<ShaftExistente> Existentes { get; }
        public IReadOnlyList<Ponto> PontosDoUsuario { get; }
        public AlturasInformadas Alturas { get; }
        public IReadOnlyList<string> PendenciasDaLeitura { get; }
        public IReadOnlyList<string> AvisosDaLeitura { get; }
        private readonly double _comVentilacaoMm;
        internal double MinimoMm { get; }

        internal DimensoesDoShaft Dimensoes(TipoDeAparelho tipo) =>
            new DimensoesDoShaft(LarguraMm ?? Math.Max(tipo == TipoDeAparelho.Chuveiro ? 750 : 450, _comVentilacaoMm),
                ProfundidadeMm ?? FundoMm);
    }
}
