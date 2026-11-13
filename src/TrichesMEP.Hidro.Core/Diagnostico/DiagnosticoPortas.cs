using System;
using System.Collections.Generic;
using System.Linq;

namespace TrichesMEP.Hidro.Core.Diagnostico
{
    /// <summary>Snapshot de uma porta local. Diâmetro geométrico não representa DN, DE ou DI.</summary>
    public sealed class PortaRede
    {
        public int ElementoId { get; set; }
        public int ConectorId { get; set; }
        public string Dominio { get; set; } = "";
        public string Tipo { get; set; } = "";
        public string Forma { get; set; } = "";
        public string ClassificacaoSistema { get; set; } = "";
        public double[] PosicaoMm { get; set; }
        public double[] Normal { get; set; }
        public double? DiametroGeometricoMm { get; set; }
        public bool? Conectada { get; set; }
        public bool ReferenciasCompletas { get; set; }
        public bool LimiteTravessia { get; set; }
        public IReadOnlyList<ReferenciaPortaRede> Referencias { get; set; } = Array.Empty<ReferenciaPortaRede>();
        public string Observacao { get; set; } = "";
    }

    /// <summary>Outra ponta de um par externo; este snapshot não agenda o proprietário remoto para leitura.</summary>
    public sealed class ReferenciaPortaRede
    {
        public int ElementoId { get; set; }
        public int ConectorId { get; set; }
        public string Dominio { get; set; } = "";
        public string Tipo { get; set; } = "";
        public string Forma { get; set; } = "";
        public double[] PosicaoMm { get; set; }
        public double[] Normal { get; set; }
        public double? DiametroGeometricoMm { get; set; }
        // A.IsConnectedTo(B), B.IsConnectedTo(A) e presença de A em B.AllRefs, respectivamente.
        public bool? Conectada { get; set; }
        public bool? Reciproca { get; set; }
        public bool? ReferenciaReciproca { get; set; }
    }

    public sealed class AchadoDiagnostico
    {
        public string Codigo { get; set; } = "";
        public string Origem { get; set; } = "";
        public string Situacao { get; set; } = "";
        public string Mensagem { get; set; } = "";
        public int? ElementoId { get; set; }
        public int? ConectorId { get; set; }
        public int? ElementoRemotoId { get; set; }
        public int? ConectorRemotoId { get; set; }
        public double? Medicao { get; set; }
        public double? Tolerancia { get; set; }
        public string Unidade { get; set; } = "";
    }

    public static class AnalisadorPortas
    {
        // Tolerâncias técnicas desta versão. Não são limites normativos nem compatibilidade nominal.
        public const double ToleranciaDistanciaMm = 1;
        public const double ToleranciaOposicaoGraus = 5;
        public const double ToleranciaDiametroMm = 0.1;

        public static bool? Abertura(PortaRede porta)
        {
            if (porta == null || !porta.Conectada.HasValue || !porta.ReferenciasCompletas || porta.Referencias == null)
                return null;
            foreach (var par in porta.Referencias)
            {
                if (par == null || !par.Conectada.HasValue || !par.Reciproca.HasValue || !par.ReferenciaReciproca.HasValue
                    || par.Conectada != par.Reciproca || (par.Conectada == true && par.ReferenciaReciproca != true))
                    return null;
            }
            bool conectada = porta.Referencias.Any(r => r.Conectada == true);
            return porta.Conectada.Value == conectada ? (bool?)!conectada : null;
        }

        public static IReadOnlyList<AchadoDiagnostico> Analisar(ResultadoDiagnostico resultado)
        {
            if (resultado == null) throw new ArgumentNullException(nameof(resultado));
            var achados = new Dictionary<string, AchadoDiagnostico>();
            if (resultado.Componentes == null)
            {
                Adicionar(achados, null, null, "LEITURA_PORTA", false, "Componentes indisponíveis; portas não avaliadas.");
                return achados.Values.ToArray();
            }
            foreach (var componente in resultado.Componentes.OrderBy(c => c?.Id))
            {
                if (componente?.Portas == null || (componente.LeituraIncompleta && componente.Portas.Count == 0))
                {
                    achados["inventario:" + componente?.Id] = new AchadoDiagnostico
                    {
                        Codigo = "LEITURA_PORTA", Origem = "Leitura Revit", Situacao = "Não avaliado",
                        ElementoId = componente?.Id, Mensagem = "Inventário de portas indisponível ou incompleto."
                    };
                    continue;
                }
                foreach (var porta in componente.Portas.OrderBy(p => p?.ConectorId))
                {
                    if (porta == null || porta.ElementoId != componente.Id || porta.ElementoId <= 0 || porta.ConectorId < 0)
                    {
                        Adicionar(achados, porta, null, "LEITURA_PORTA", false, "Identidade de porta ausente ou inconsistente.");
                        continue;
                    }
                    bool referenciasLidas = porta.ReferenciasCompletas && porta.Referencias != null && porta.Referencias.All(r => r != null);
                    var referencias = (porta.Referencias ?? Array.Empty<ReferenciaPortaRede>()).Where(r => r != null).ToArray();
                    if (!referenciasLidas || !porta.Conectada.HasValue)
                        Adicionar(achados, porta, null, "LEITURA_PORTA", false, "Estado ou referências de porta incompletos; não presumir ponta aberta.");
                    bool algumPar = referencias.Any(r => r.Conectada == true || r.Reciproca == true);
                    bool paresConhecidos = referencias.All(r => r.Conectada.HasValue && r.Reciproca.HasValue);
                    if (porta.Conectada == false && algumPar)
                        Adicionar(achados, porta, null, "ESTADO_CONEXAO", true, "IsConnected diverge dos pares físicos confirmados.");
                    else if (porta.Conectada.HasValue && referenciasLidas && paresConhecidos && !algumPar)
                    {
                        if (porta.Conectada.Value)
                            Adicionar(achados, porta, null, "ESTADO_CONEXAO", true, "IsConnected diverge dos pares físicos confirmados.");
                        else if (Abertura(porta) == true)
                            Adicionar(achados, porta, null, "PORTA_ABERTA", false,
                                "Porta livre observada. Necessidade de ligação depende da função; entradas opcionais de CS não são erro automático.");
                    }
                    foreach (var referencia in referencias.OrderBy(r => r.ElementoId).ThenBy(r => r.ConectorId))
                    {
                        if (referencia.ElementoId <= 0 || referencia.ConectorId < 0 || referencia.ElementoId == porta.ElementoId)
                        {
                            Adicionar(achados, porta, referencia, "LEITURA_PORTA", false, "Referência externa com identidade inválida.");
                            continue;
                        }
                        if (referencia.Conectada == false && referencia.Reciproca == false) continue;
                        bool contraria = (referencia.Conectada == true && referencia.Reciproca == false)
                            || (referencia.Conectada == false && referencia.Reciproca == true)
                            || (referencia.Conectada == true && referencia.ReferenciaReciproca == false);
                        if (contraria)
                            Adicionar(achados, porta, referencia, "RECIPROCIDADE", true, "Ligação física ou referência não é recíproca entre as portas.");
                        else if (referencia.Conectada != true || !referencia.Reciproca.HasValue || !referencia.ReferenciaReciproca.HasValue)
                            Adicionar(achados, porta, referencia, "RECIPROCIDADE", false, "Ligação física ou leitura reversa não confirmada.");
                        if (referencia.Conectada != true) continue;
                        AvaliarPar(achados, porta, referencia);
                    }
                }
            }
            return achados.Values.OrderBy(a => a.ElementoId).ThenBy(a => a.ConectorId)
                .ThenBy(a => a.ElementoRemotoId).ThenBy(a => a.ConectorRemotoId).ThenBy(a => a.Codigo, StringComparer.Ordinal).ToArray();
        }

        private static void AvaliarPar(Dictionary<string, AchadoDiagnostico> achados, PortaRede p, ReferenciaPortaRede r)
        {
            if (string.IsNullOrWhiteSpace(p.Dominio) || string.IsNullOrWhiteSpace(r.Dominio)
                || p.Dominio == "DomainUndefined" || r.Dominio == "DomainUndefined")
                Adicionar(achados, p, r, "DOMINIO_PORTAS", false, "Domínio de uma das portas indisponível.");
            else if (!string.Equals(p.Dominio, r.Dominio, StringComparison.Ordinal))
                Adicionar(achados, p, r, "DOMINIO_PORTAS", true, "Par físico declarado entre domínios diferentes.");

            double? distancia = null;
            if (VetorFinito(p.PosicaoMm) && VetorFinito(r.PosicaoMm))
            {
                double dx = p.PosicaoMm[0] - r.PosicaoMm[0], dy = p.PosicaoMm[1] - r.PosicaoMm[1], dz = p.PosicaoMm[2] - r.PosicaoMm[2];
                distancia = Valido(Math.Sqrt(dx * dx + dy * dy + dz * dz));
            }
            Medir(achados, p, r, "AFASTAMENTO_PORTAS", distancia, ToleranciaDistanciaMm, "mm",
                "Distância entre portas conectadas excede a tolerância técnica.");

            double? angulo = null;
            var normalA = Normalizar(p.Normal); var normalB = Normalizar(r.Normal);
            if (normalA != null && normalB != null)
            {
                double produto = normalA[0] * normalB[0] + normalA[1] * normalB[1] + normalA[2] * normalB[2];
                angulo = Valido(Math.Acos(Math.Max(-1, Math.Min(1, -produto))) * 180 / Math.PI);
            }
            Medir(achados, p, r, "ORIENTACAO_PORTAS", angulo, ToleranciaOposicaoGraus, "graus",
                "Normais das portas desviam da oposição; isso não determina sentido de escoamento.");

            double? diferenca = p.Forma == "Round" && r.Forma == "Round" &&
                ComponenteRede.Finito(p.DiametroGeometricoMm) && p.DiametroGeometricoMm > 0 &&
                ComponenteRede.Finito(r.DiametroGeometricoMm) && r.DiametroGeometricoMm > 0
                ? Valido(Math.Abs(p.DiametroGeometricoMm.Value - r.DiametroGeometricoMm.Value)) : null;
            Medir(achados, p, r, "DIAMETRO_GEOMETRICO", diferenca, ToleranciaDiametroMm, "mm",
                "Diâmetros geométricos das portas diferem. Conferir peça e interface; não comprova incompatibilidade nominal DN/DE/DI.");
        }

        private static void Medir(Dictionary<string, AchadoDiagnostico> achados, PortaRede p, ReferenciaPortaRede r,
            string codigo, double? valor, double tolerancia, string unidade, string mensagem)
        {
            if (!valor.HasValue)
                Adicionar(achados, p, r, codigo, false, "Dados geométricos ausentes, inválidos ou não comparáveis.", null, tolerancia, unidade);
            // Margem apenas para arredondamento de ponto flutuante exatamente na fronteira.
            else if (valor.Value > tolerancia + 1e-9)
                Adicionar(achados, p, r, codigo, true, mensagem, valor, tolerancia, unidade);
        }

        private static bool VetorFinito(double[] vetor) => vetor != null && vetor.Length == 3 && vetor.All(v => ComponenteRede.Finito(v));
        private static double? Valido(double valor) => ComponenteRede.Finito(valor) ? (double?)valor : null;
        private static double[] Normalizar(double[] vetor)
        {
            if (!VetorFinito(vetor)) return null;
            double escala = vetor.Max(v => Math.Abs(v));
            if (escala <= 0) return null;
            var reduzido = vetor.Select(v => v / escala).ToArray();
            double comprimento = Math.Sqrt(reduzido.Sum(v => v * v));
            return reduzido.Select(v => v / comprimento).ToArray();
        }

        private static void Adicionar(Dictionary<string, AchadoDiagnostico> achados, PortaRede p, ReferenciaPortaRede r,
            string codigo, bool atencao, string mensagem, double? medicao = null, double? tolerancia = null, string unidade = "")
        {
            int? id = p?.ElementoId, conector = p?.ConectorId, remoto = r?.ElementoId, portaRemota = r?.ConectorId;
            if (r != null && p != null && (r.ElementoId < p.ElementoId || (r.ElementoId == p.ElementoId && r.ConectorId < p.ConectorId)))
            { id = r.ElementoId; conector = r.ConectorId; remoto = p.ElementoId; portaRemota = p.ConectorId; }
            string chave = id + ":" + conector + "/" + remoto + ":" + portaRemota + "/" + codigo;
            if (achados.TryGetValue(chave, out var existente) && (existente.Situacao == "Atenção" || !atencao)) return;
            achados[chave] = new AchadoDiagnostico
            {
                Codigo = codigo, Origem = medicao.HasValue || tolerancia.HasValue || codigo == "DOMINIO_PORTAS" ? "Verificação técnica" : "Leitura Revit",
                Situacao = atencao ? "Atenção" : "Não avaliado", Mensagem = mensagem,
                ElementoId = id, ConectorId = conector, ElementoRemotoId = remoto, ConectorRemotoId = portaRemota,
                Medicao = medicao, Tolerancia = tolerancia, Unidade = unidade
            };
        }
    }
}
