using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Textos da descida: as duas colunas da lista, a observação do shaft inserido e os detalhes da linha.</summary>
    public static class TextoDaDescida
    {
        /// <summary>"teto: Subsolo" ou "solo, sob Subsolo", na lista de saídas.</summary>
        public static string DaSaida(SaidaDoEsgoto saida) => saida.NoSolo ? $"solo, sob {saida.Pavimento}" : $"teto: {saida.Pavimento}";

        /// <summary>Até onde os tubos descem retos.</summary>
        public static string Valor(DescidaReta descida) => descida.Situacao switch
        {
            SituacaoDaDescida.Para => $"teto: {descida.Pavimento}",
            SituacaoDaDescida.NaoDesce => "não desce",
            SituacaoDaDescida.NaoConferida => "não conferida",
            _ => descida.Caminho.Saida.NoSolo ? "saída: solo" : $"saída: teto {descida.Caminho.Saida.Pavimento}",
        };

        /// <summary>O que os para ou, em quem chega, o que conferir. O tubo que não coube vem antes.</summary>
        /// <param name="avisoDoLugar">Em quem chega, toma o lugar dos avisos da descida.</param>
        public static string Motivo(DescidaReta descida, string avisoDoLugar = null)
        {
            bool deFora = descida.DeFora.Count > 0;
            // Com tubo de fora, o texto já começa por "confira: ".
            string resto = descida.ChegaAoFim
                ? avisoDoLugar ?? Avisos(descida, comTudo: false).Select(aviso => (deFora ? "" : "confira: ") + aviso).FirstOrDefault()
                : DaParada(descida, comTudo: false);
            if (!deFora) return resto ?? "chega reto";
            return "confira: " + DosDeFora(descida) + (resto == null ? "" : "; " + resto);
        }

        /// <summary>A coluna Motivo da lista do tipo, uma coisa por linha: a classe, o shaft que já existe, o que decidiu a classe ou,
        /// antes dela, o que para a prumada, e o desvio. O pior fato fica inteiro: ao passar do limite, do desvio só fica o percurso.</summary>
        public static string MotivoNaLista(LocalAnalisado local, ResultadoDaAnalise resultado)
        {
            const int limite = 120; // sete linhas na coluna mais estreita
            var classe = resultado.Classificacao(local);
            string inserido = local.Verificacao.JaInserido == null ? null : TextoDeShafts.DoJaInserido(local);
            string fato = classe?.Fato ?? (!local.Viavel ? TextoDeShafts.DoMotivo(local)
                : inserido == null && local.Descida != null ? Motivo(local.Descida, local.Avisos.FirstOrDefault()) : null);
            var partes = new[] { inserido, fato }.Where(p => p != null).ToList();
            if (resultado.Plano?.Para(local) is OpcaoDeTransicao opcao)
            {
                string desvio = Desvio(opcao);
                if (partes.Count > 0 && partes.Sum(p => p.Length) + desvio.Length > limite) desvio = Percurso(opcao);
                if (desvio != null) partes.Add(desvio);
            }
            if (classe != null) partes.Insert(0, classe.Titulo);
            return partes.Count == 0 ? null : string.Join("\n", partes);
        }

        private static string Percurso(OpcaoDeTransicao opcao) =>
            opcao.SemRota ? null : $"Desvio de {Numero(opcao.PercursoMm / 1000, "0.00")} m";

        private static string Desvio(OpcaoDeTransicao opcao) =>
            $"{Percurso(opcao) ?? "Desvio"} em {opcao.Local.Descida.Caminho.Analisado.Nome}" +
                (opcao.NoModelo ? ", reserva " + TextoDosInseridos.Codigo(opcao) : "");

        /// <summary>Até onde os tubos descem e, quando algum não coube, qual. Vai para o parâmetro do shaft inserido.</summary>
        public static string Observacao(DescidaReta descida) => Frase(descida, comTudo: false);

        /// <summary>Uma linha para cada coisa: a observação com a peça inteira, cada aviso, a posição dos tubos, a ventilação e o
        /// comprimento em que cabem todos.</summary>
        public static IReadOnlyList<string> Detalhes(DescidaReta descida, LocalDeShaft shaft)
        {
            var frases = new List<string> { Frase(descida, comTudo: true) };
            frases.AddRange(Avisos(descida, comTudo: true).Select(aviso => Maiuscula(aviso) + "."));
            frases.AddRange(AvancosNaBancada(descida, shaft));
            // A direção do shaft vai da esquerda para a direita de quem olha para a parede.
            double DaPontaMm(TuboDaDescida tubo) =>
                Medida.SemRuido(shaft.Dimensoes.LarguraMm / 2 + Dot(Vetor(shaft.Centro, tubo.Centro), shaft.Direcao));
            List<string> tubos = descida.Tubos.OrderBy(DaPontaMm)
                .Select(t => $"{Nome(t.Rede)} a {Numero(DaPontaMm(t) / 1000, "0.00")} m").ToList();
            if (tubos.Count == 1) frases.Add($"Tubo: {tubos[0]} da ponta esquerda de quem olha para a parede.");
            else if (tubos.Count > 1) frases.Add($"Tubos, da esquerda de quem olha para a parede: {Lista(tubos)} da ponta.");
            double paraFrenteMm = descida.Tubos.Count == 0 ? 0 : PosicoesNaLaje.ParaFrenteMm(shaft, descida.Tubos[0]);
            if (paraFrenteMm != 0)
                frases.Add($"Eixo a {Numero((shaft.Dimensoes.ProfundidadeMm / 2 + paraFrenteMm) / 1000, "0.00")} m da parede do fundo, " +
                    "fora do meio da profundidade.");
            if (descida.VentilacaoAte == 0)
                frases.Add("Ventilação fora da conta: nenhum aparelho a até 3 m embaixo. Reserve o lugar dela no shaft.");
            else if (descida.Tubos.Any(t => t.Rede == RedeDaPrumada.Ventilacao))
                frases.Add($"Ventilação até {descida.Caminho.Pavimentos[descida.VentilacaoAte - 1].Nome}.");
            if (descida.DeFora.Count > 0)
            {
                // Para cima: no shaft com o comprimento escrito, todos entram.
                double centimetros = Math.Ceiling(Medida.SemRuido(descida.ComprimentoParaTodosMm / 10));
                frases.Add($"Com {Numero(centimetros / 100, "0.00")} m de comprimento, cabem todos.");
            }
            return frases;
        }

        // A leitura de mobiliário dá um contorno em planta. A confirmação do corte depende dos sólidos da arquitetura.
        private static IEnumerable<string> AvancosNaBancada(DescidaReta descida, LocalDeShaft shaft)
        {
            if (!descida.Avisos.Any(a => a.Motivo == MotivoDaDescida.Bancada)) yield break;
            for (int i = 0; i < descida.Caminho.Pavimentos.Count; i++)
            {
                var nivel = descida.Caminho.Pavimentos[i];
                var aviso = descida.Avisos.FirstOrDefault(a => a.Motivo == MotivoDaDescida.Bancada && a.Pavimento == nivel.Nome);
                if (string.IsNullOrEmpty(aviso?.Peca)) continue;
                var corpo = nivel.Pecas.FirstOrDefault(p => p.Tipo == TipoDePeca.Bancada &&
                    string.Equals(p.Referencia, aviso.Peca, StringComparison.OrdinalIgnoreCase))?.Corpo;
                if (corpo == null || corpo.Contorno.Count != 4 || corpo.Furos.Count != 0 || !corpo.Sobrepoe(shaft.Retangulo)) continue;
                var frente = LocalDeShaft.Frente(shaft.Direcao);
                // Só há uma profundidade de sobreposição bem definida para retângulos alinhados.
                if (corpo.Lados.Any(l => Math.Abs(Dot(Vetor(l.De, l.Ate), shaft.Direcao)) > Medida.Epsilon &&
                    Math.Abs(Dot(Vetor(l.De, l.Ate), frente)) > Medida.Epsilon)) continue;
                double Avanco(Ponto eixo, double tamanho)
                {
                    var cotas = corpo.Contorno.Select(p => Dot(Vetor(shaft.Centro, p), eixo)).ToList();
                    return tamanho / 2 + Math.Min(cotas.Max(), -cotas.Min());
                }
                double reserva = Math.Min(Avanco(shaft.Direcao, shaft.Dimensoes.LarguraMm), Avanco(frente, shaft.Dimensoes.ProfundidadeMm));
                if (reserva <= Medida.Epsilon) continue;
                double tubo = descida.Tubos.Where(t => t.Rede != RedeDaPrumada.Ventilacao || i < descida.VentilacaoAte)
                    .Select(t => t.ExternoMm / 2 - corpo.DistanciaComSinalMm(t.Centro)).DefaultIfEmpty(0).Max();
                string Mm(double mm) => Numero(Math.Ceiling(Medida.SemRuido(mm * 10)) / 10, "0.#") + " mm";
                string tubos = tubo > Medida.Epsilon ? $" e de até {Mm(tubo)} nos tubos" : "";
                yield return $"Bancada em {nivel.Nome}. Avanço em planta de {Mm(reserva)} na reserva{tubos}. Confira o tampo em corte.";
            }
        }

        private static string Frase(DescidaReta descida, bool comTudo)
        {
            string parada = descida.ChegaAoFim ? null : DaParada(descida, comTudo);
            string frase = descida.Situacao switch
            {
                SituacaoDaDescida.Para => $"Reto até o {Valor(descida)} ({parada}).",
                SituacaoDaDescida.NaoDesce => $"Não desce: {parada}.",
                SituacaoDaDescida.NaoConferida => parada == null ? "Descida não conferida." : $"Descida não conferida: {parada}.",
                _ => $"Reto até a {Valor(descida)}.",
            };
            return descida.DeFora.Count == 0 ? frase : $"{frase} {Maiuscula(DosDeFora(descida))}.";
        }

        /// <summary>Por que os tubos não chegam ao fim.</summary>
        /// <param name="comTudo">Nos detalhes: a peça com a fonte dela e o nome de cada pavimento.</param>
        internal static string DaParada(DescidaReta descida, bool comTudo)
        {
            // Sem pavimento, nenhum tubo entrou na conta: ou só havia ventilação, ou nenhum coube, e a frase dos de fora já diz.
            if (descida.Situacao == SituacaoDaDescida.NaoConferida)
                return descida.Pavimento != null ? $"arquitetura não lida em {descida.Pavimento}"
                    : descida.DeFora.Count == 0 ? "ventilação sem aparelho embaixo" : null;
            string peca = Peca(descida.Obstaculo, comTudo);
            return descida.Obstaculo.Motivo switch
            {
                MotivoDaDescida.AreaMarcada => "área marcada",
                MotivoDaDescida.Vaga => "vaga",
                MotivoDaDescida.LongeDaParede => "longe de parede",
                MotivoDaDescida.Porta or MotivoDaDescida.Janela => $"{peca} na frente",
                _ => peca,
            };
        }

        private static IEnumerable<string> Avisos(DescidaReta descida, bool comTudo) =>
            Avisos(descida.Avisos, comTudo);

        internal static IEnumerable<string> Avisos(IEnumerable<ObstaculoDaDescida> avisos, bool comTudo) =>
            avisos.GroupBy(a => a.Motivo, (motivo, iguais) => Aviso(motivo, iguais.ToList(), comTudo));

        /// <summary>Um texto para todos os tubos e pavimentos com o mesmo motivo, com a pior medida.</summary>
        private static string Aviso(MotivoDaDescida motivo, IReadOnlyList<ObstaculoDaDescida> iguais, bool comTudo)
        {
            // A menor folga, para baixo; o quanto o tubo mais entra, para cima.
            bool folga = motivo == MotivoDaDescida.PoucaFolga;
            ObstaculoDaDescida pior = iguais.OrderBy(a => folga ? a.MedidaMm : -a.MedidaMm).First();
            double medidaMm = Medida.SemRuido(pior.MedidaMm ?? 0);
            string medida = Centimetros(folga ? Math.Floor(medidaMm) : Math.Ceiling(medidaMm), "0.#"), peca = Peca(pior, comTudo);
            if (folga && medidaMm > 0 && medidaMm < 1)
                medida = medidaMm < 0.1 ? "menos de 0,1 mm" : Numero(Math.Floor(Medida.SemRuido(medidaMm * 10)) / 10, "0.0") + " mm";
            List<string> pavimentos = iguais.Select(a => a.Pavimento).Distinct().ToList();
            bool varios = pavimentos.Count > 1;
            string onde = varios && !comTudo ? $"{pavimentos.Count} pavimentos" : Lista(pavimentos);
            return motivo switch
            {
                MotivoDaDescida.PoucaFolga when varios => $"folga de {medida} ou mais até a estrutura ({onde})",
                MotivoDaDescida.PoucaFolga => $"folga de {medida} até {peca} ({onde})",
                MotivoDaDescida.DentroDaParede when varios => $"até {medida} em parede ({onde})",
                MotivoDaDescida.DentroDaParede => $"{medida} em {peca} ({onde})",
                MotivoDaDescida.VidroDeBox => $"{(varios ? "vidro de box" : peca)} ({onde})",
                MotivoDaDescida.Bancada => $"{(varios ? "bancada" : peca)} ({onde})",
                MotivoDaDescida.ForaDaLaje => $"fora da laje ({onde})",
                MotivoDaDescida.VigaNoSolo => $"{peca} no piso de {onde}: o tubo entra {medida} nela",
                MotivoDaDescida.EstruturaNaoLida => $"estrutura não lida em {onde}",
                _ => throw new ArgumentOutOfRangeException(nameof(motivo), motivo, null),
            };
        }

        /// <summary>"cabe 1 de 3 tubos; ficaram de fora a ventilação e o pluvial".</summary>
        internal static string DosDeFora(DescidaReta descida)
        {
            int cabem = descida.Tubos.Count, deFora = descida.DeFora.Count;
            return $"{(cabem > 1 ? "cabem" : "cabe")} {cabem} de {cabem + deFora} {(cabem + deFora > 1 ? "tubos" : "tubo")}; " +
                $"{(deFora > 1 ? "ficaram" : "ficou")} de fora " + Lista(descida.DeFora.GroupBy(t => t.Rede).Select(daRede =>
                    daRede.Count() > 1 ? $"{daRede.Count()} de {Nome(daRede.Key)}"
                    : (daRede.Key is RedeDaPrumada.Gordura or RedeDaPrumada.Ventilacao ? "a " : "o ") + Nome(daRede.Key)));
        }

        private static string Nome(RedeDaPrumada rede) => TextoDeShafts.DaRede(rede).ToLowerInvariant();

        // "viga 7 (EST)" vira "viga 7". Sem peça, sai o nome do motivo.
        private static string Peca(ObstaculoDaDescida obstaculo, bool comTudo)
        {
            if (!string.IsNullOrWhiteSpace(obstaculo.Peca))
                return comTudo ? obstaculo.Peca : obstaculo.Peca.Split(new[] { " (" }, StringSplitOptions.None)[0];
            return obstaculo.Motivo switch
            {
                MotivoDaDescida.Escada => "escada",
                MotivoDaDescida.Porta => "porta",
                MotivoDaDescida.Janela => "janela",
                MotivoDaDescida.Louca => "louça",
                MotivoDaDescida.DentroDaParede => "parede",
                MotivoDaDescida.VidroDeBox => "vidro de box",
                MotivoDaDescida.Bancada => "bancada",
                MotivoDaDescida.VigaNoSolo => "viga",
                _ => "estrutura",
            };
        }

        private static string Maiuscula(string texto) => char.ToUpperInvariant(texto[0]) + texto.Substring(1);

        /// <summary>"Tipo 2, Primeiro e Térreo".</summary>
        internal static string Lista(IEnumerable<string> itens)
        {
            List<string> todos = itens.ToList();
            string ultimo = todos.Last();
            return todos.Count == 1 ? ultimo : string.Join(", ", todos.Take(todos.Count - 1)) + " e " + ultimo;
        }
    }
}
