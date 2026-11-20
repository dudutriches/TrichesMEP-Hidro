using System;
using System.Collections.Generic;

namespace TrichesMEP.Hidro.Core.Diagnostico
{
    // As fichas salvas guardam estes números: o de um membro existente não muda e um membro novo recebe um número novo.
    public enum PadraoImovel { NaoInformado = 0, Economico = 1, Medio = 2, Alto = 3 }
    public enum ContextoAguaQuente { NaoInformado = 0, Ausente = 1, Individual = 2, Central = 3 }

    /// <summary>Decisões declaradas para este modelo; ausência não é uma escolha automática.</summary>
    public sealed class PremissasDiagnostico
    {
        public const int MaximoCaracteresMaterial = 120;

        public PadraoImovel Padrao { get; set; }
        public ContextoAguaQuente AguaQuente { get; set; }
        public string MaterialAF { get; set; } = "";
        public string MaterialAQ { get; set; } = "";
        public bool? Recirculacao { get; set; }

        // Cada regra de aplicabilidade vem com o enunciado que a janela mostra no rótulo do campo.
        public const string CondicaoMaterialAQ = "apenas com aquecimento definido";
        public static bool AdmiteMaterialAQ(ContextoAguaQuente aguaQuente) =>
            aguaQuente == ContextoAguaQuente.Individual || aguaQuente == ContextoAguaQuente.Central;

        public const string CondicaoRecirculacao = "apenas aquecimento central";
        public static bool AdmiteRecirculacao(ContextoAguaQuente aguaQuente) => aguaQuente == ContextoAguaQuente.Central;

        public IReadOnlyList<string> Validar()
        {
            var erros = new List<string>();
            if (!Enum.IsDefined(typeof(PadraoImovel), Padrao))
                erros.Add("Padrão do imóvel inválido.");
            if (!Enum.IsDefined(typeof(ContextoAguaQuente), AguaQuente))
                erros.Add("Contexto de água quente inválido.");
            if ((MaterialAF?.Length ?? 0) > MaximoCaracteresMaterial)
                erros.Add("Material de água fria deve ter no máximo " + MaximoCaracteresMaterial + " caracteres.");
            if ((MaterialAQ?.Length ?? 0) > MaximoCaracteresMaterial)
                erros.Add("Material de água quente deve ter no máximo " + MaximoCaracteresMaterial + " caracteres.");
            if (!AdmiteMaterialAQ(AguaQuente) && !string.IsNullOrWhiteSpace(MaterialAQ))
                erros.Add("Material de água quente só se aplica à AQ individual ou central.");
            if (!AdmiteRecirculacao(AguaQuente) && Recirculacao.HasValue)
                erros.Add("A premissa de recirculação só se aplica à AQ central neste diagnóstico.");
            return erros.AsReadOnly();
        }
    }

    public static class AnalisadorPremissas
    {
        public static IReadOnlyList<AchadoDiagnostico> Analisar(PremissasDiagnostico premissas)
        {
            if (premissas == null) throw new ArgumentNullException(nameof(premissas));
            var erros = premissas.Validar();
            if (erros.Count > 0) throw new ArgumentException(string.Join(" ", erros), nameof(premissas));
            var achados = new List<AchadoDiagnostico>();
            if (premissas.Padrao == PadraoImovel.NaoInformado)
                Desconhecido(achados, "PREM_PADRAO", "Padrão do imóvel não informado; critérios dependentes do padrão não avaliados.");
            if (premissas.AguaQuente == ContextoAguaQuente.NaoInformado)
                Desconhecido(achados, "PREM_AQ", "Disponibilidade e modalidade de água quente não informadas; material e recirculação de AQ não avaliados.");
            if (string.IsNullOrWhiteSpace(premissas.MaterialAF))
                Desconhecido(achados, "PREM_MATERIAL_AF", "Material de água fria não informado; não foi inferido pelo nome da família.");
            if (PremissasDiagnostico.AdmiteMaterialAQ(premissas.AguaQuente) && string.IsNullOrWhiteSpace(premissas.MaterialAQ))
                Desconhecido(achados, "PREM_MATERIAL_AQ", "Material de água quente não informado.");
            if (PremissasDiagnostico.AdmiteRecirculacao(premissas.AguaQuente) && !premissas.Recirculacao.HasValue)
                Desconhecido(achados, "PREM_RECIRCULACAO", "Recirculação da AQ central não informada; sua necessidade e seu desempenho não foram avaliados.");
            if (premissas.Padrao == PadraoImovel.Alto)
                achados.Add(new AchadoDiagnostico
                {
                    Codigo = "ESG-L32", Origem = "Padrão do escritório", Situacao = AchadoDiagnostico.Informacao,
                    Mensagem = "Perfil opcional de banheiro de alto padrão: bacia por tê no TQ, caixa sifonada ao lado da bacia, "
                        + "saída da caixa por junção no ramal da bacia e ventilação no braço da caixa. "
                        + "Referência de projeto, sem caráter obrigatório ou validação normativa; aplicação e geometria dependem da análise do projeto."
                });
            return achados.AsReadOnly();
        }

        static void Desconhecido(List<AchadoDiagnostico> achados, string codigo, string mensagem)
        {
            achados.Add(new AchadoDiagnostico
            { Codigo = codigo, Origem = "Premissa de projeto", Situacao = AchadoDiagnostico.NaoAvaliado, Mensagem = mensagem });
        }
    }
}
