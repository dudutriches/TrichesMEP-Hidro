using System;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace TrichesMEP.Hidro.Core.Diagnostico
{
    /// <summary>Relatório do snapshot e das premissas usadas; não salva fichas nem acessa o modelo.</summary>
    public static class RelatorioCompletoDiagnostico
    {
        public static string ParaJson(string projeto, IdentidadeModelo identidade, ResultadoDiagnostico resultado,
            PremissasDiagnostico premissas, bool premissasSalvas)
        {
            if (identidade == null) throw new ArgumentNullException(nameof(identidade));
            if (resultado == null) throw new ArgumentNullException(nameof(resultado));
            if (premissas == null) throw new ArgumentNullException(nameof(premissas));
            if (premissasSalvas && !identidade.Persistente)
                throw new ArgumentException("Uma ficha temporária não pode ser declarada salva.", nameof(premissasSalvas));
            var avisosPremissas = AnalisadorPremissas.Analisar(premissas);
            var relatorio = new
            {
                Versao = 1,
                Projeto = projeto ?? "",
                GeradoEmUtc = DateTime.UtcNow,
                Identidade = identidade,
                PremissasSalvas = premissasSalvas,
                OrigemPremissas = "Declarado pelo usuário; estado salvo referente à ficha carregada ou salva nesta sessão.",
                Premissas = premissas,
                Rede = resultado,
                ToleranciasTecnicas = new
                {
                    DistanciaMm = AnalisadorPortas.ToleranciaDistanciaMm,
                    DesvioOposicaoGraus = AnalisadorPortas.ToleranciaOposicaoGraus,
                    DiferencaDiametroGeometricoMm = AnalisadorPortas.ToleranciaDiametroMm
                },
                Achados = AnalisadorPortas.Analisar(resultado).Concat(avisosPremissas).ToArray(),
                Limitacoes = "O diagnóstico não comprova conformidade normativa. Tolerâncias são técnicas desta versão. "
                    + "Diâmetro geométrico não é DN, DE ou DI. Normais não indicam sentido hidráulico. "
                    + "Portas de aparelhos e acessórios são inventariadas sem travessia dos circuitos internos. "
                    + "Portas livres não implicam erro sem contrato funcional. Dimensões não finitas são exportadas como null. "
                    + "A análise não dimensiona UHC, ventilação, pressão, vazão ou declividade normativa."
            };
            var settings = new JsonSerializerSettings { Formatting = Formatting.Indented };
            settings.Converters.Add(new StringEnumConverter());
            settings.Converters.Add(new NumeroFinito());
            return JsonConvert.SerializeObject(relatorio, settings);
        }

        sealed class NumeroFinito : JsonConverter
        {
            public override bool CanConvert(Type tipo) => tipo == typeof(double) || tipo == typeof(double?);
            public override bool CanRead => false;
            public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
            {
                if (value == null || double.IsNaN((double)value) || double.IsInfinity((double)value)) writer.WriteNull();
                else writer.WriteValue((double)value);
            }
            public override object ReadJson(JsonReader reader, Type objectType, object existingValue, JsonSerializer serializer)
                => throw new NotSupportedException();
        }
    }
}