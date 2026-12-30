using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Estudo dos volumes entre os níveis do pavimento, sem criar tubulações no modelo.</summary>
    public sealed class SimulacaoDoDesvio
    {
        private readonly Lazy<IReadOnlyList<TuboNoCaminho>> _noCaminho;

        private SimulacaoDoDesvio(List<EixoDoDesvio> eixos, List<string> avisos, IReadOnlyList<PrumadaDeEntrada> prumadas,
            DescidaReta descida, bool interferencia = false)
        {
            _noCaminho = new Lazy<IReadOnlyList<TuboNoCaminho>>(() => eixos.Count == 0 ? Array.Empty<TuboNoCaminho>()
                : TuboNoCaminho.De(eixos, prumadas, descida.Tubos, null).ToList().AsReadOnly());
            Eixos = eixos.AsReadOnly();
            Avisos = avisos.AsReadOnly();
            TemInterferenciaInterna = interferencia;
            if (eixos.Count == 0) { Resumo = "Sem dados para a simulação 3D."; return; }
            string MedidaDoEixo(EixoDoDesvio e) => $"{e.Prumada.Nome} · DN {Numero(e.Prumada.DnDoDesvioMm)} · " +
                $"cotas {Numero(e.Pontos[0].Z, "0.#")} → {Numero(e.Pontos.Last().Z, "0.#")} mm · " +
                (e.AjustouPontas ? $"ponta ajustada · percurso em planta de {Numero(e.PercursoMm / 1000, "0.00")} m"
                    : $"até o tubo no shaft {Numero(e.ComplementoMm, "0.#")} mm");
            Resumo = "Estudo 3D dos desvios. " + string.Join(". ", eixos.Select(MedidaDoEixo)) +
                ". Raio de curva estimado pela descida informada, no mínimo metade do diâmetro externo. Confira as peças reais.";
        }

        public IReadOnlyList<EixoDoDesvio> Eixos { get; }
        public IReadOnlyList<string> Avisos { get; }
        public bool ComConflito => Avisos.Count > 0;
        public bool TemInterferenciaInterna { get; }
        /// <summary>Todos os tubos chegam ao shaft sem se cruzar.</summary>
        internal bool Monta(LocalAnalisado local) => !TemInterferenciaInterna && Eixos.Count == local.Trecho1.Count;
        public string Resumo { get; }
        /// <summary>O pluvial e a ventilação do próprio shaft por cujo lugar o desvio passa em planta. Fica fora de <see cref="Avisos"/>
        /// para não mudar a escolha das propostas.</summary>
        public IReadOnlyList<TuboNoCaminho> NoCaminho => _noCaminho.Value;
        /// <summary>Quais são esses tubos e o que fazer. Nulo sem nenhum.</summary>
        public string AvisoDoCaminho => TuboNoCaminho.Aviso(NoCaminho);

        public static SimulacaoDoDesvio De(LocalAnalisado local, IReadOnlyList<PrumadaDeEntrada> prumadas,
            double descidaDaCurvaMm = AnaliseDeShafts.DescidaPadraoMm) =>
            Calcular(local, prumadas, descidaDaCurvaMm, null);

        public static SimulacaoDoDesvio De(LocalAnalisado local, IReadOnlyList<PrumadaDeEntrada> prumadas,
            double descidaDaCurvaMm, AlturasDoPavimento alturas, IReadOnlyList<RegiaoEmPlanta> areasSemTubo)
        {
            if (alturas == null || areasSemTubo == null) return De(local, prumadas, descidaDaCurvaMm);
            return Calcular(local, prumadas, descidaDaCurvaMm, diametro =>
                new ObstaculosDoTubo(local.Descida.Caminho.Analisado.Pavimento, alturas, areasSemTubo, diametro, descidaDaCurvaMm, 0));
        }

        internal static SimulacaoDoDesvio ComGrades(LocalAnalisado local, IReadOnlyList<PrumadaDeEntrada> prumadas,
            double descidaDaCurvaMm, IReadOnlyDictionary<double, GradeDeRotas> grades) =>
            Calcular(local, prumadas, descidaDaCurvaMm, diametro => grades[diametro].DoTubo);

        private static SimulacaoDoDesvio Calcular(LocalAnalisado local, IReadOnlyList<PrumadaDeEntrada> prumadas,
            double descidaDaCurvaMm, Func<double, ObstaculosDoTubo> obstaculos)
        {
            if (local == null) throw new ArgumentNullException(nameof(local));
            if (prumadas == null) throw new ArgumentNullException(nameof(prumadas));
            if (!Medida.Finito(descidaDaCurvaMm) || descidaDaCurvaMm < 0)
                throw new ArgumentOutOfRangeException(nameof(descidaDaCurvaMm));
            var eixos = new List<EixoDoDesvio>();
            var avisos = new List<string>();
            // A montagem e a descida preservam a ordem de entrada mesmo quando repetem a rede.
            var entradas = prumadas.Where(p => p.TemRota).ToList();
            var tubos = local.Descida?.Tubos.Where(t => t.Rede != RedeDaPrumada.Pluvial && t.Rede != RedeDaPrumada.Ventilacao).ToList();
            if (local.Descida?.Caminho == null || entradas.Count == 0 || entradas.Count != local.Trecho1.Count ||
                tubos.Count != entradas.Count)
            {
                avisos.Add("Confira as prumadas, as rotas e a posição dos tubos de descida.");
                return new SimulacaoDoDesvio(eixos, avisos, prumadas, null);
            }
            bool interferencia = false;
            for (int i = 0; i < entradas.Count; i++)
            {
                var entrada = entradas[i];
                var tubo = tubos[i];
                var rota = local.Trecho1[i];
                if (rota.Pontos.Count == 0 || !rota.Pontos.All(Medida.Finito) ||
                    Medida.Horizontal(rota.Pontos[0], entrada.Ponto) > Medida.Epsilon ||
                    entrada.Rede != tubo.Rede || Math.Abs(entrada.DnDoDesvioMm - tubo.DnMm) > Medida.Epsilon ||
                    Math.Abs(entrada.DiametroExternoDoDesvioMm - tubo.ExternoMm) > Medida.Epsilon)
                {
                    avisos.Add($"Confira origem e chegada de {entrada.Nome}. Não foi possível identificar o eixo completo.");
                    continue;
                }
                var eixo = new EixoDoDesvio(entrada, rota, tubo, local.Descida.Caminho.Analisado.Pavimento,
                    descidaDaCurvaMm, avisos, obstaculos?.Invoke(entrada.DiametroExternoDoDesvioMm), local.Local, tubos);
                foreach (var outro in eixos)
                    if (eixo.InterfereCom(outro))
                    {
                        interferencia = true;
                        avisos.Add($"Interferência 3D estimada entre {outro.Prumada.Nome} e {entrada.Nome}.");
                    }
                eixos.Add(eixo);
            }
            return new SimulacaoDoDesvio(eixos, avisos, prumadas, local.Descida, interferencia);
        }

        /// <summary>Compara apenas os volumes de dois desvios independentes. Veja também os avisos de cada um.</summary>
        public bool InterfereCom(SimulacaoDoDesvio outra) =>
            Eixos.Any(e => outra.Eixos.Any(e.InterfereCom));
    }
}
