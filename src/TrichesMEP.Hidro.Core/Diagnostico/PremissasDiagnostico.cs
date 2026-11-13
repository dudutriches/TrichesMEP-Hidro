using System;
using System.Collections.Generic;

namespace TrichesMEP.Hidro.Core.Diagnostico
{
    public enum PadraoImovel { NaoInformado, Economico, Medio, Alto }
    public enum ContextoAguaQuente { NaoInformado, Ausente, Individual, Central }

    /// <summary>Decisões declaradas para este modelo; ausência não é uma escolha automática.</summary>
    public sealed class PremissasDiagnostico
    {
        public PadraoImovel Padrao { get; set; }
        public ContextoAguaQuente AguaQuente { get; set; }
        public string MaterialAF { get; set; } = "";
        public string MaterialAQ { get; set; } = "";
        public bool? Recirculacao { get; set; }

        public IReadOnlyList<string> Validar()
        {
            var erros = new List<string>();
            if (!Enum.IsDefined(typeof(PadraoImovel), Padrao))
                erros.Add("Padrão do imóvel inválido.");
            if (!Enum.IsDefined(typeof(ContextoAguaQuente), AguaQuente))
                erros.Add("Contexto de água quente inválido.");
            if ((MaterialAF?.Length ?? 0) > 120)
                erros.Add("Material de água fria deve ter no máximo 120 caracteres.");
            if ((MaterialAQ?.Length ?? 0) > 120)
                erros.Add("Material de água quente deve ter no máximo 120 caracteres.");
            if (AguaQuente != ContextoAguaQuente.Individual && AguaQuente != ContextoAguaQuente.Central
                && !string.IsNullOrWhiteSpace(MaterialAQ))
                erros.Add("Material de água quente só se aplica à AQ individual ou central.");
            if (AguaQuente != ContextoAguaQuente.Central && Recirculacao.HasValue)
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
            if ((premissas.AguaQuente == ContextoAguaQuente.Individual || premissas.AguaQuente == ContextoAguaQuente.Central)
                && string.IsNullOrWhiteSpace(premissas.MaterialAQ))
                Desconhecido(achados, "PREM_MATERIAL_AQ", "Material de água quente não informado.");
            if (premissas.AguaQuente == ContextoAguaQuente.Central && !premissas.Recirculacao.HasValue)
                Desconhecido(achados, "PREM_RECIRCULACAO", "Recirculação da AQ central não informada; sua necessidade e seu desempenho não foram avaliados.");
            if (premissas.Padrao == PadraoImovel.Alto)
                achados.Add(new AchadoDiagnostico
                {
                    Codigo = "ESG-L32", Origem = "Padrão do escritório", Situacao = "Informação",
                    Mensagem = "Perfil opcional de banheiro de alto padrão: bacia por tê no TQ, caixa sifonada ao lado da bacia, "
                        + "saída da caixa por junção no ramal da bacia e ventilação no braço da caixa. "
                        + "Referência de projeto, sem caráter obrigatório ou validação normativa; aplicação e geometria dependem da análise do projeto."
                });
            return achados.AsReadOnly();
        }

        static void Desconhecido(List<AchadoDiagnostico> achados, string codigo, string mensagem)
        {
            achados.Add(new AchadoDiagnostico
            { Codigo = codigo, Origem = "Premissa de projeto", Situacao = "Não avaliado", Mensagem = mensagem });
        }
    }
}
