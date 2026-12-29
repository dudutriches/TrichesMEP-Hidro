using System.Collections.Generic;
using System.Linq;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>O que a análise diz dos shafts que já estão no modelo e de quem eles atendem.</summary>
    internal static class TextoDosInseridos
    {
        // O código pode estar vazio na família.
        internal static string Codigo(ShaftExistente shaft) =>
            string.IsNullOrEmpty(shaft.Codigo) ? "SH sem código" : shaft.Codigo;

        internal static string Ausentes(ShaftExistente shaft, IReadOnlyList<TipoDeAparelho> tipos)
        {
            string quais = string.Join(", ", tipos.Select(t => t == TipoDeAparelho.Servico ? "serviço" : t.ToString().ToLowerInvariant()));
            string perto = $"a menos de {Numero(AparelhosDoPavimento.RepetidoMm / 1000, "0.00")} m de onde";
            return (tipos.Count == 1 ? $"O aparelho de {Codigo(shaft)} ({quais}) não foi encontrado {perto} estava. "
                    : $"Os aparelhos de {Codigo(shaft)} ({quais}) não foram encontrados {perto} estavam. ") +
                "Confira a arquitetura e o shaft. Se ele não vale mais, marque-o como Descartado. " +
                "Aparelho clicado precisa ser clicado de novo.";
        }

        internal static string Repetidos(Aparelho aparelho, IReadOnlyList<ShaftExistente> shafts) =>
            $"{aparelho.Nome} tem mais de um shaft no modelo: {TextoDaDescida.Lista(shafts.Select(Codigo))}. " +
            "Fique com um só e marque o que sobra como Descartado.";

        internal static string MarcadoDuasVezes(LocalAnalisado um, LocalAnalisado outro) =>
            $"{TextoDeShafts.DoLocal(um)} e {TextoDeShafts.DoLocal(outro)} atendem o mesmo aparelho. Desmarque um dos dois.";

        internal static string SegundoShaft(ShaftAInserir novo, ShaftExistente existente)
        {
            string codigo = Codigo(existente);
            return novo.Analisado.Lugar == null
                ? $"Esta descida já tem a reserva {codigo}. Para trocar de lugar, marque {codigo} como Descartado e analise de novo."
                : $"{TextoDeShafts.DoLocal(novo.Analisado)}: o aparelho já tem o shaft {codigo}. Para trocar de lugar, marque {codigo} " +
                    "como Descartado e analise de novo. Para um shaft a mais, use Meu ponto.";
        }

        internal static string SoParte(ShaftExistente shaft, IEnumerable<Aparelho> com, IEnumerable<Aparelho> sem) =>
            $"{Codigo(shaft)} foi inserido só para {TextoDaDescida.Lista(com.Select(a => a.Nome))}. " +
            $"Confira se ele comporta também {TextoDaDescida.Lista(sem.Select(a => a.Nome))}.";
    }
}
