using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace TrichesMEP.Hidro.Core.Diagnostico
{
    /// <summary>Dados em mm, sem dependência da API Revit. Comprimento só em tubos rígidos.</summary>
    public sealed class ComponenteRede
    {
        public int Id { get; set; }
        public string Categoria { get; set; } = "";
        public string Tipo { get; set; } = "";
        public string Sistema { get; set; } = "";
        public double? DiametroMm { get; set; }
        public double? ComprimentoMm { get; set; }
        public double? CotaInicialMm { get; set; }
        public double? CotaFinalMm { get; set; }
        // Nulo em eixos curvos ou sem geometria reta legível.
        public double? ProjecaoHorizontalMm { get; set; }
        public int? PontasAbertas { get; set; }
        public IReadOnlyList<int> Vizinhos { get; set; } = Array.Empty<int>();
        public IReadOnlyList<PortaRede> Portas { get; set; } = Array.Empty<PortaRede>();
        public string Observacao { get; set; } = "";
        public bool LeituraIncompleta { get; set; }

        public double? DesnivelMm => Finito(CotaInicialMm) && Finito(CotaFinalMm)
            ? ValorFinito(Math.Abs(CotaFinalMm.Value - CotaInicialMm.Value)) : null;

        public double? DeclividadePercentual => Finito(ProjecaoHorizontalMm) && ProjecaoHorizontalMm > 0.001 && DesnivelMm.HasValue
            ? ValorFinito(100 * (DesnivelMm.Value / ProjecaoHorizontalMm.Value)) : null;

        internal static bool Finito(double? valor) => valor.HasValue && !double.IsNaN(valor.Value) && !double.IsInfinity(valor.Value);
        private static double? ValorFinito(double valor) => Finito(valor) ? (double?)valor : null;
    }

    public sealed class ResultadoDiagnostico
    {
        public IReadOnlyList<int> Inicios { get; set; } = Array.Empty<int>();
        public IReadOnlyList<ComponenteRede> Componentes { get; set; } = Array.Empty<ComponenteRede>();
        public IReadOnlyList<string> Avisos { get; set; } = Array.Empty<string>();
        public bool LimiteExcedido { get; set; }
        public bool Parcial { get; set; }
        public double ComprimentoTotalMm { get; set; }
        public int PontasAbertasConhecidas { get; set; }
    }

    public static class AnalisadorRede
    {
        public static ResultadoDiagnostico Analisar(IEnumerable<int> sementes, Func<int, ComponenteRede> ler,
            int limite = 5000, CancellationToken cancelamento = default)
        {
            if (sementes == null) throw new ArgumentNullException(nameof(sementes));
            if (ler == null) throw new ArgumentNullException(nameof(ler));
            if (limite <= 0) throw new ArgumentOutOfRangeException(nameof(limite));
            cancelamento.ThrowIfCancellationRequested();
            var inicios = sementes.Distinct().OrderBy(id => id).ToArray();
            if (inicios.Any(id => id <= 0)) throw new ArgumentOutOfRangeException(nameof(sementes), "IDs devem ser positivos.");
            var fila = new Queue<int>(inicios);
            var agendados = new HashSet<int>(inicios);
            var componentes = new List<ComponenteRede>();
            var avisos = new List<string>();
            int leituras = 0, pontas = 0;
            double comprimento = 0;
            bool excedido = false;
            while (fila.Count > 0)
            {
                cancelamento.ThrowIfCancellationRequested();
                if (leituras >= limite)
                {
                    excedido = true;
                    avisos.Add($"Limite de {limite} elementos atingido; rede parcialmente lida.");
                    break;
                }
                int id = fila.Dequeue();
                leituras++;
                // Falhas globais do leitor propagam: só dados explicitamente incompletos viram parcial.
                var no = ler(id);
                cancelamento.ThrowIfCancellationRequested();
                if (no == null)
                {
                    avisos.Add($"Elemento {id} ausente; leitura parcial.");
                    continue;
                }
                if (no.Id != id)
                {
                    avisos.Add($"Elemento solicitado {id} retornou ID inconsistente {no.Id}; descartado.");
                    continue;
                }
                componentes.Add(no);
                if (no.LeituraIncompleta) avisos.Add($"Elemento {id}: leitura incompleta. {no.Observacao}".TrimEnd());
                if (DadosInvalidos(no)) avisos.Add($"Elemento {id}: dados numéricos inválidos ou não finitos; valores inválidos não entram nos totais.");
                if (ComponenteRede.Finito(no.ComprimentoMm) && no.ComprimentoMm >= 0)
                {
                    double soma = comprimento + no.ComprimentoMm.Value;
                    if (ComponenteRede.Finito(soma)) comprimento = soma;
                    else avisos.Add($"Elemento {id}: soma de comprimentos excedeu o intervalo numérico; total parcial.");
                }
                if (no.PontasAbertas >= 0)
                {
                    long soma = (long)pontas + no.PontasAbertas.Value;
                    if (soma <= int.MaxValue) pontas = (int)soma;
                    else avisos.Add($"Elemento {id}: soma de pontas excedeu o intervalo numérico; total parcial.");
                }
                if (no.Vizinhos == null)
                {
                    avisos.Add($"Elemento {id}: lista de vizinhos ausente; leitura parcial.");
                    continue;
                }
                foreach (int vizinho in no.Vizinhos.Distinct().OrderBy(v => v))
                {
                    if (vizinho <= 0) avisos.Add($"Elemento {id}: vizinho inválido {vizinho}; leitura parcial.");
                    else if (agendados.Add(vizinho)) fila.Enqueue(vizinho);
                }
            }
            cancelamento.ThrowIfCancellationRequested();
            return new ResultadoDiagnostico
            {
                Inicios = Array.AsReadOnly(inicios),
                Componentes = componentes.OrderBy(c => c.Id).ToList().AsReadOnly(),
                Avisos = avisos.AsReadOnly(),
                LimiteExcedido = excedido,
                Parcial = avisos.Count > 0,
                ComprimentoTotalMm = comprimento,
                PontasAbertasConhecidas = pontas
            };
        }

        private static bool DadosInvalidos(ComponenteRede no)
        {
            double?[] valores = { no.DiametroMm, no.ComprimentoMm, no.CotaInicialMm, no.CotaFinalMm, no.ProjecaoHorizontalMm };
            return valores.Any(v => v.HasValue && !ComponenteRede.Finito(v))
                || no.DiametroMm < 0 || no.ComprimentoMm < 0 || no.ProjecaoHorizontalMm < 0 || no.PontasAbertas < 0
                || (ComponenteRede.Finito(no.CotaInicialMm) && ComponenteRede.Finito(no.CotaFinalMm) && !no.DesnivelMm.HasValue)
                || (no.DesnivelMm.HasValue && ComponenteRede.Finito(no.ProjecaoHorizontalMm) && no.ProjecaoHorizontalMm > 0.001 && !no.DeclividadePercentual.HasValue);
        }
    }
}
