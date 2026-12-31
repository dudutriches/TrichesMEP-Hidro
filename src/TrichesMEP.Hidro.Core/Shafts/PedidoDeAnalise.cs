using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Tudo o que uma análise de shafts recebe: o que foi lido do modelo e o que o usuário indicou na janela.</summary>
    public sealed class PedidoDeAnalise
    {
        /// <param name="abaixo">Nulo quando não há pavimento inferior. Sem ele, a análise não aceita destino. Com a descida, só o
        /// destino o usa.</param>
        /// <param name="descida">Parte do pavimento analisado. Nulo quando a saída do esgoto não foi informada.</param>
        public PedidoDeAnalise(PavimentoLido analisado, PavimentoLido abaixo, AlturasInformadas alturasDoAnalisado,
            AlturasInformadas alturasDoAbaixo, IReadOnlyList<PrumadaDeEntrada> prumadas, DimensoesDoShaft dimensoes,
            double descidaDaCurvaMm, IReadOnlyList<RegiaoEmPlanta> areasSemShaft, IReadOnlyList<RegiaoEmPlanta> areasSemTubo,
            IReadOnlyList<RegiaoEmPlanta> destinos, IReadOnlyList<ShaftExistente> existentes, IReadOnlyList<Ponto> pontosDoUsuario,
            IReadOnlyList<string> pendenciasDaLeitura, IReadOnlyList<string> avisosDaLeitura = null,
            CaminhoDaDescida descida = null)
        {
            Analisado = analisado ?? throw new ArgumentNullException(nameof(analisado));
            Abaixo = abaixo;
            AlturasDoAnalisado = alturasDoAnalisado ?? AlturasInformadas.Nenhuma;
            AlturasDoAbaixo = alturasDoAbaixo ?? AlturasInformadas.Nenhuma;
            Dimensoes = dimensoes ?? throw new ArgumentNullException(nameof(dimensoes));
            DescidaDaCurvaMm = descidaDaCurvaMm;
            Prumadas = prumadas.ToList().AsReadOnly();
            AreasSemShaft = areasSemShaft.ToList().AsReadOnly();
            AreasSemTubo = areasSemTubo.ToList().AsReadOnly();
            Destinos = destinos.ToList().AsReadOnly();
            Existentes = existentes.ToList().AsReadOnly();
            PontosDoUsuario = pontosDoUsuario.ToList().AsReadOnly();
            PendenciasDaLeitura = pendenciasDaLeitura.ToList().AsReadOnly();
            AvisosDaLeitura = (avisosDaLeitura ?? new string[0]).ToList().AsReadOnly();
            if (descida != null && descida.Analisado.Pavimento != analisado)
                throw new ArgumentException("A descida precisa partir do pavimento analisado.", nameof(descida));
            Descida = descida?.ComExistentes(Existentes);
            SemTuboNoAnalisado = ShaftExistente.SemTubo(AreasSemTubo, Existentes, Prumadas.Select(p => p.Ponto));
        }

        public PavimentoLido Analisado { get; }
        public PavimentoLido Abaixo { get; }
        public AlturasInformadas AlturasDoAnalisado { get; }
        public AlturasInformadas AlturasDoAbaixo { get; }
        public IReadOnlyList<PrumadaDeEntrada> Prumadas { get; }
        public DimensoesDoShaft Dimensoes { get; }
        /// <summary>Da laje à geratriz superior do tubo. O padrão é <see cref="AnaliseDeShafts.DescidaPadraoMm"/>.</summary>
        public double DescidaDaCurvaMm { get; }
        public IReadOnlyList<RegiaoEmPlanta> AreasSemShaft { get; }
        /// <summary>Sem shaft e sem tubo, nos dois pavimentos.</summary>
        public IReadOnlyList<RegiaoEmPlanta> AreasSemTubo { get; }
        /// <summary>Com os shafts aprovados, que são só do pavimento analisado.</summary>
        internal IReadOnlyList<RegiaoEmPlanta> SemTuboNoAnalisado { get; }
        /// <summary>Aonde o trecho 2 chega, no pavimento de baixo. Vazio: a análise para no shaft.</summary>
        public IReadOnlyList<RegiaoEmPlanta> Destinos { get; }
        public IReadOnlyList<ShaftExistente> Existentes { get; }
        public IReadOnlyList<Ponto> PontosDoUsuario { get; }
        /// <summary>O que a leitura do modelo não conseguiu conferir. Qualquer uma deixa o resultado não conferido.</summary>
        public IReadOnlyList<string> PendenciasDaLeitura { get; }
        /// <summary>O que a leitura só avisa, como o elemento inclinado. O resultado continua conferido.</summary>
        public IReadOnlyList<string> AvisosDaLeitura { get; }
        /// <summary>Por onde a prumada desce até a saída do esgoto. Nulo quando ela não foi informada.</summary>
        public CaminhoDaDescida Descida { get; }
    }
}
