using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Diagnostico
{
    /// <summary>Snapshot de uma porta local. Diâmetro geométrico não representa DN, DE ou DI.</summary>
    public sealed class PortaRede
    {
        /// <summary>Nome de Autodesk.Revit.DB.Domain.DomainUndefined, como o coletor o grava em Dominio.</summary>
        public const string DominioIndefinido = "DomainUndefined";
        /// <summary>Nome de Autodesk.Revit.DB.ConnectorProfileType.Round, como o coletor o grava em Forma.</summary>
        public const string FormaRedonda = "Round";

        public int ElementoId { get; set; }
        /// <summary>Id do conector no elemento; -1 quando não foi lido, aqui e na referência remota.</summary>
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

    /// <summary>Outra ponta de um par externo; a leitura do proprietário remoto é agendada por ComponenteRede.Vizinhos, não por esta referência.</summary>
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
        public const string Atencao = "Atenção", NaoAvaliado = "Não avaliado", Informacao = "Informação";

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

        private const string LeituraRevit = "Leitura Revit";
        private const string VerificacaoTecnica = "Verificação técnica";

        // A ordem dos membros é a prioridade que Registrar compara.
        private enum Gravidade { NaoAvaliado, Atencao }

        private sealed class Registro
        {
            public readonly Gravidade Gravidade;
            public readonly AchadoDiagnostico Achado;
            public Registro(Gravidade gravidade, AchadoDiagnostico achado) { Gravidade = gravidade; Achado = achado; }
        }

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
            var achados = new Dictionary<string, Registro>();
            foreach (var componente in resultado.Componentes.OrderBy(c => c?.Id))
            {
                if (componente?.Portas == null || (componente.LeituraIncompleta && componente.Portas.Count == 0))
                {
                    Registrar(achados, "inventario:" + componente?.Id, Gravidade.NaoAvaliado, new AchadoDiagnostico
                    {
                        Codigo = "LEITURA_PORTA", Origem = LeituraRevit, ElementoId = componente?.Id,
                        Mensagem = "Inventário de portas indisponível ou incompleto."
                    });
                    continue;
                }
                foreach (var porta in componente.Portas.OrderBy(p => p?.ConectorId))
                {
                    if (porta == null || porta.ElementoId != componente.Id || porta.ElementoId <= 0 || porta.ConectorId < 0)
                    {
                        Adicionar(achados, porta, null, "LEITURA_PORTA", LeituraRevit, Gravidade.NaoAvaliado,
                            "Identidade de porta ausente ou inconsistente.");
                        continue;
                    }
                    bool referenciasLidas = porta.ReferenciasCompletas && porta.Referencias != null && porta.Referencias.All(r => r != null);
                    var referencias = (porta.Referencias ?? Array.Empty<ReferenciaPortaRede>()).Where(r => r != null).ToArray();
                    if (!referenciasLidas || !porta.Conectada.HasValue)
                        Adicionar(achados, porta, null, "LEITURA_PORTA", LeituraRevit, Gravidade.NaoAvaliado,
                            "Estado ou referências de porta incompletos; não presumir ponta aberta.");
                    bool algumPar = referencias.Any(r => r.Conectada == true || r.Reciproca == true);
                    bool paresConhecidos = referencias.All(r => r.Conectada.HasValue && r.Reciproca.HasValue);
                    bool nenhumPar = referenciasLidas && paresConhecidos && !algumPar;
                    if ((porta.Conectada == false && algumPar) || (porta.Conectada == true && nenhumPar))
                        Adicionar(achados, porta, null, "ESTADO_CONEXAO", LeituraRevit, Gravidade.Atencao,
                            "IsConnected diverge dos pares físicos confirmados.");
                    else if (porta.Conectada == false && nenhumPar && Abertura(porta) == true)
                        Adicionar(achados, porta, null, "PORTA_ABERTA", LeituraRevit, Gravidade.NaoAvaliado,
                            "Porta livre observada. Necessidade de ligação depende da função; entradas opcionais de CS não são erro automático.");
                    foreach (var referencia in referencias.OrderBy(r => r.ElementoId).ThenBy(r => r.ConectorId))
                    {
                        if (referencia.ElementoId <= 0 || referencia.ConectorId < 0 || referencia.ElementoId == porta.ElementoId)
                        {
                            Adicionar(achados, porta, referencia, "LEITURA_PORTA", LeituraRevit, Gravidade.NaoAvaliado,
                                "Referência externa com identidade inválida.");
                            continue;
                        }
                        if (referencia.Conectada == false && referencia.Reciproca == false) continue;
                        bool contraria = (referencia.Conectada == true && referencia.Reciproca == false)
                            || (referencia.Conectada == false && referencia.Reciproca == true)
                            || (referencia.Conectada == true && referencia.ReferenciaReciproca == false);
                        if (contraria)
                            Adicionar(achados, porta, referencia, "RECIPROCIDADE", LeituraRevit, Gravidade.Atencao,
                                "Ligação física ou referência não é recíproca entre as portas.");
                        else if (referencia.Conectada != true || !referencia.Reciproca.HasValue || !referencia.ReferenciaReciproca.HasValue)
                            Adicionar(achados, porta, referencia, "RECIPROCIDADE", LeituraRevit, Gravidade.NaoAvaliado,
                                "Ligação física ou leitura reversa não confirmada.");
                        if (referencia.Conectada != true) continue;
                        AvaliarPar(achados, porta, referencia);
                    }
                }
            }
            return achados.Values.Select(r => r.Achado).OrderBy(a => a.ElementoId).ThenBy(a => a.ConectorId)
                .ThenBy(a => a.ElementoRemotoId).ThenBy(a => a.ConectorRemotoId).ThenBy(a => a.Codigo, StringComparer.Ordinal).ToArray();
        }

        private static void AvaliarPar(Dictionary<string, Registro> achados, PortaRede p, ReferenciaPortaRede r)
        {
            if (string.IsNullOrWhiteSpace(p.Dominio) || string.IsNullOrWhiteSpace(r.Dominio)
                || p.Dominio == PortaRede.DominioIndefinido || r.Dominio == PortaRede.DominioIndefinido)
                Adicionar(achados, p, r, "DOMINIO_PORTAS", VerificacaoTecnica, Gravidade.NaoAvaliado, "Domínio de uma das portas indisponível.");
            else if (!string.Equals(p.Dominio, r.Dominio, StringComparison.Ordinal))
                Adicionar(achados, p, r, "DOMINIO_PORTAS", VerificacaoTecnica, Gravidade.Atencao, "Par físico declarado entre domínios diferentes.");

            double? distancia = null;
            if (VetorFinito(p.PosicaoMm) && VetorFinito(r.PosicaoMm))
            {
                double dx = p.PosicaoMm[0] - r.PosicaoMm[0], dy = p.PosicaoMm[1] - r.PosicaoMm[1], dz = p.PosicaoMm[2] - r.PosicaoMm[2];
                distancia = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            }
            Medir(achados, p, r, "AFASTAMENTO_PORTAS", distancia, ToleranciaDistanciaMm, "mm",
                "Distância entre portas conectadas excede a tolerância técnica.");

            double? angulo = null;
            var normalA = Normalizar(p.Normal); var normalB = Normalizar(r.Normal);
            if (normalA != null && normalB != null)
            {
                double produto = normalA[0] * normalB[0] + normalA[1] * normalB[1] + normalA[2] * normalB[2];
                angulo = Math.Acos(Math.Max(-1, Math.Min(1, -produto))) * 180 / Math.PI;
            }
            Medir(achados, p, r, "ORIENTACAO_PORTAS", angulo, ToleranciaOposicaoGraus, "graus",
                "Normais das portas desviam da oposição; isso não determina sentido de escoamento.");

            double? diferenca = p.Forma == PortaRede.FormaRedonda && r.Forma == PortaRede.FormaRedonda &&
                Medida.Finito(p.DiametroGeometricoMm) && p.DiametroGeometricoMm > 0 &&
                Medida.Finito(r.DiametroGeometricoMm) && r.DiametroGeometricoMm > 0
                ? Math.Abs(p.DiametroGeometricoMm.Value - r.DiametroGeometricoMm.Value) : (double?)null;
            Medir(achados, p, r, "DIAMETRO_GEOMETRICO", diferenca, ToleranciaDiametroMm, "mm",
                "Diâmetros geométricos das portas diferem. Conferir peça e interface; não comprova incompatibilidade nominal DN/DE/DI.");
        }

        private static void Medir(Dictionary<string, Registro> achados, PortaRede p, ReferenciaPortaRede r,
            string codigo, double? valor, double tolerancia, string unidade, string mensagem)
        {
            if (!Medida.Finito(valor))
                Adicionar(achados, p, r, codigo, VerificacaoTecnica, Gravidade.NaoAvaliado,
                    "Dados geométricos ausentes, inválidos ou não comparáveis.", null, tolerancia, unidade);
            // Margem apenas para arredondamento de ponto flutuante exatamente na fronteira.
            else if (valor.Value > tolerancia + 1e-9)
                Adicionar(achados, p, r, codigo, VerificacaoTecnica, Gravidade.Atencao, mensagem, valor, tolerancia, unidade);
        }

        private static bool VetorFinito(double[] vetor) => vetor != null && vetor.Length == 3 && vetor.All(v => Medida.Finito(v));
        private static double[] Normalizar(double[] vetor)
        {
            if (!VetorFinito(vetor)) return null;
            double escala = vetor.Max(v => Math.Abs(v));
            if (escala <= 0) return null;
            var reduzido = vetor.Select(v => v / escala).ToArray();
            double comprimento = Math.Sqrt(reduzido.Sum(v => v * v));
            return reduzido.Select(v => v / comprimento).ToArray();
        }

        private static void Adicionar(Dictionary<string, Registro> achados, PortaRede p, ReferenciaPortaRede r, string codigo,
            string origem, Gravidade gravidade, string mensagem, double? medicao = null, double? tolerancia = null, string unidade = "")
        {
            int? id = p?.ElementoId, conector = p?.ConectorId, remoto = r?.ElementoId, portaRemota = r?.ConectorId;
            if (r != null && p != null && (r.ElementoId < p.ElementoId || (r.ElementoId == p.ElementoId && r.ConectorId < p.ConectorId)))
            { id = r.ElementoId; conector = r.ConectorId; remoto = p.ElementoId; portaRemota = p.ConectorId; }
            Registrar(achados, id + ":" + conector + "/" + remoto + ":" + portaRemota + "/" + codigo, gravidade, new AchadoDiagnostico
            {
                Codigo = codigo, Origem = origem, Mensagem = mensagem,
                ElementoId = id, ConectorId = conector, ElementoRemotoId = remoto, ConectorRemotoId = portaRemota,
                Medicao = medicao, Tolerancia = tolerancia, Unidade = unidade
            });
        }

        private static void Registrar(Dictionary<string, Registro> achados, string chave, Gravidade gravidade, AchadoDiagnostico achado)
        {
            if (achados.TryGetValue(chave, out var existente) && existente.Gravidade >= gravidade) return;
            achado.Situacao = gravidade == Gravidade.Atencao ? AchadoDiagnostico.Atencao : AchadoDiagnostico.NaoAvaliado;
            achados[chave] = new Registro(gravidade, achado);
        }
    }
}
