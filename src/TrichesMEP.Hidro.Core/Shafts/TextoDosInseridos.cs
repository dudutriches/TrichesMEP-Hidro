using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>O que a análise diz dos shafts que já estão no modelo e de quem eles atendem.</summary>
    internal static class TextoDosInseridos
    {
        // O código pode estar vazio na família.
        internal static string Codigo(string codigo) => string.IsNullOrEmpty(codigo) ? "SH sem código" : codigo;

        internal static string Codigo(OpcaoDeTransicao pronta) => Codigo(pronta.Local.Verificacao.JaInserido);

        internal static string Codigo(ShaftExistente shaft) => Codigo(shaft.Codigo);

        internal static string Ausentes(ShaftExistente shaft, IReadOnlyList<TipoDeAparelho> tipos)
        {
            string quais = string.Join(", ", tipos.Select(t => t == TipoDeAparelho.Servico ? "serviço" : t.ToString().ToLowerInvariant()));
            string perto = $"a menos de {Numero(AparelhosDoPavimento.RepetidoMm / 1000, "0.00")} m de onde";
            return (tipos.Count == 1 ? $"O aparelho de {Codigo(shaft)} ({quais}) não foi encontrado {perto} estava. "
                    : $"Os aparelhos de {Codigo(shaft)} ({quais}) não foram encontrados {perto} estavam. ") +
                "Confira a arquitetura e o shaft. Se ele não vale mais, marque-o como Descartado. " +
                "Aparelho clicado precisa ser clicado de novo.";
        }

        internal static string Repetidos(Aparelho aparelho, IReadOnlyList<ShaftExistente> shafts)
        {
            bool mesmoCodigo = shafts.Select(Codigo).Distinct().Count() < shafts.Count;
            return Repetidos(aparelho.Nome, shafts[0].Identidade.Transicao == 0 ? "um shaft" : "uma reserva de transição",
                shafts.Select(s => Codigo(s) + (mesmoCodigo && s.Id != null ? $" (id {s.Id})" : "")));
        }

        internal static string Repetidas(string nomes, IEnumerable<string> codigos) => Repetidos(nomes, "uma reserva de transição", codigos);

        private static string Repetidos(string nomes, string um, IEnumerable<string> shafts) =>
            $"{nomes} tem mais de {um} no modelo: {TextoDaDescida.Lista(shafts)}. Fique com um só e marque o que sobra como Descartado.";

        /// <summary>Por que a origem ficou sem a proposta que tinha.</summary>
        /// <param name="comum">A proposta era uma reserva só para as duas origens.</param>
        internal static string TirouAProposta(string codigo, string nomes, bool comum) =>
            (comum ? $"A reserva seria comum com {nomes}, que ficou com {codigo}." : $"A reserva {codigo}, de {nomes}, entrou no lugar ou no caminho desta.") +
            " Analise de novo para procurar outra.";

        internal static string MarcadoDuasVezes(LocalAnalisado um, LocalAnalisado outro) =>
            $"{TextoDeShafts.DoLocal(um)} e {TextoDeShafts.DoLocal(outro)} atendem o mesmo aparelho. Desmarque um dos dois.";

        internal static string SegundoShaft(ShaftAInserir novo, ShaftExistente existente)
        {
            string codigo = Codigo(existente);
            return novo.Analisado.Lugar == null
                ? JaTemReserva(codigo)
                : $"{TextoDeShafts.DoLocal(novo.Analisado)}: o aparelho já tem o shaft {codigo}. Para trocar de lugar, marque {codigo} " +
                    "como Descartado e analise de novo. Para um shaft a mais, use Meu ponto.";
        }

        internal static string JaTemReserva(string codigo) =>
            $"Esta descida já tem a reserva {codigo}. Para trocar de lugar, marque {codigo} como Descartado e analise de novo.";

        internal static string SoParte(ShaftExistente shaft, IEnumerable<Aparelho> com, IEnumerable<Aparelho> sem) =>
            $"{Codigo(shaft)} foi inserido só para {TextoDaDescida.Lista(com.Select(a => a.Nome))}. " +
            $"Confira se ele comporta também {TextoDaDescida.Lista(sem.Select(a => a.Nome))}.";

        internal static string DeOutroAparelho(ShaftExistente shaft, LocalAnalisado linha) =>
            $"{Codigo(shaft)} ocupa o lugar de {linha.Lugar.Nome}, mas não foi inserido para esta descida. Confira se ele a atende.";

        internal static string ForaDoLugar(ShaftExistente shaft, LocalAnalisado linha) =>
            $"{Codigo(shaft)} ocupa só parte do lugar de {linha.Lugar.Nome}, e os tubos da proposta ficam fora dele. Confira se ele a atende.";

        /// <summary>O desvio que montaria com o shaft no lugar proposto.</summary>
        internal static FatoDoShaft SemMontagem(ShaftExistente shaft, LocalAnalisado linha)
        {
            double afastadoMm = Math.Round(Medida.Horizontal(LocalDeShaft.De(shaft.Retangulo).Centro, linha.Local.Centro));
            return new FatoDoShaft(MotivoDoFato.SemMontagem,
                $"Sem montagem com curvas de 45° e 90° dentro de {Codigo(shaft)}, que ocupa só parte do lugar proposto.",
                $"Ajuste {Codigo(shaft)} ao lugar proposto e analise de novo, ou refaça o traçado deste desvio.",
                afastadoMm == 0 ? null : $"O centro dele está a {Numero(afastadoMm)} mm do centro do lugar proposto.");
        }

        /// <summary>Uma frase por andar. Das reservas de outro andar do tipo já fala <see cref="DeOutroPavimento"/>.</summary>
        internal static IEnumerable<string> SemDado(IEnumerable<(int Indice, ShaftExistente Shaft)> semDono, CaminhoDaDescida caminho) =>
            semDono.Where(s => s.Shaft.Identidade == null).GroupBy(s => s.Indice, s => Codigo(s.Shaft)).Select(g =>
                $"{caminho.Pavimentos[g.Key].Nome} · {PodeSerReserva(g.ToList())}, mas não " +
                (g.Count() == 1 ? "guarda quem atende. Se for, não insira outra. Se não vale mais, marque-o como Descartado."
                    : "guardam quem atendem. Se forem, não insira outras. Se não valem mais, marque-os como Descartado."));

        internal static string PodeSerReserva(IReadOnlyList<string> codigos) =>
            TextoDaDescida.Lista(codigos) + (codigos.Count == 1 ? " pode já ser a reserva de uma destas prumadas" : " podem já ser as reservas destas prumadas");

        /// <param name="nome">Nulo quando o pavimento está fora da descida analisada.</param>
        internal static string DeOutroPavimento(string nome, IEnumerable<ShaftExistente> reservas) =>
            $"Já há reservas feitas a partir {(nome == null ? "de outro pavimento" : "do pavimento " + nome)} para aparelhos que estão no " +
            $"mesmo lugar em planta: {TextoDaDescida.Lista(reservas.Select(Codigo))}. Se as prumadas são as mesmas, analise a partir dele " +
            "ou marque essas reservas como Descartado antes de inserir outras.";

        /// <summary>A reserva de transição que a descida de hoje não usa.</summary>
        internal static string SemUso(ShaftExistente shaft, string nivel, string nome, DescidaReta descida)
        {
            string reserva = $"A reserva {Codigo(shaft)}, em {nivel}, ";
            if (descida == null || descida.Situacao != SituacaoDaDescida.ChegaAoFim && descida.Situacao != SituacaoDaDescida.Para)
                return reserva + $"ficou fora do plano. Confira a descida de {nome} no tipo.";
            return reserva + (descida.ChegaAoFim ? $"não é mais usada: {nome} desce reto até a saída. "
                    : $"fica abaixo da parada de hoje: {nome} para em {descida.Pavimento}. ") +
                "Se ela não vale mais, marque-a como Descartado.";
        }

        internal static string SemRota(ShaftExistente shaft, string nomes, string motivo) =>
            $"Não encontrei caminho de {nomes} até {Codigo(shaft)}. {motivo} Confira o desvio em corte ou o lugar do shaft.";

        internal static string ParaAntes(string codigo, DescidaReta descida) =>
            $"{Codigo(codigo)}: {char.ToLowerInvariant(TextoDaDescida.Observacao(descida)[0])}{TextoDaDescida.Observacao(descida).Substring(1)} " +
            "Confira se a continuação já está no modelo.";
    }
}
