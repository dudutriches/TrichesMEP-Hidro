using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Textos do Analisar Shafts.</summary>
    public static class TextoDeShafts
    {
        /// <summary>O motivo da recusa quando o modelo ou uma escolha mudou depois do clique em Inserir.</summary>
        public const string AnaliseDesatualizada = "A análise ficou desatualizada. Analise de novo.";

        /// <summary>Tudo o que a grade de rotas bloqueia.</summary>
        internal const string OQueFechaOCaminho =
            "a laje, o forro, viga, pilar, parede estrutural, modelo genérico, escada, área sem tubo e shaft aprovado";
        private const string EntrePartes = "   ", NenhumServiu = "Nenhum local serviu.";
        // A partir do leste, em sentido anti-horário, a cada 45°.
        private static readonly string[] Faces = { "leste", "nordeste", "norte", "noroeste", "oeste", "sudoeste", "sul", "sudeste" };

        /// <summary>A situação pelo nome escrito na família. Vazia ou desconhecida conta como Sugerido.</summary>
        public static SituacaoDoShaft SituacaoDe(string texto) =>
            // Enum.TryParse leria "1" como Aprovado.
            Enum.GetValues(typeof(SituacaoDoShaft)).Cast<SituacaoDoShaft>()
                .Where(s => string.Equals(s.ToString(), texto?.Trim(), StringComparison.OrdinalIgnoreCase))
                .DefaultIfEmpty(SituacaoDoShaft.Sugerido).First();

        public static string DaRede(RedeDaPrumada rede) => rede switch
        {
            RedeDaPrumada.Servico => "Serviço",
            RedeDaPrumada.Ventilacao => "Ventilação",
            _ => rede.ToString(), // os outros nomes não têm acento
        };

        /// <summary>"0,30 a 0,45 m (lido)". Sem medida, "não lido".</summary>
        public static string DaFaixa(FaixaDeAltura faixa)
        {
            if (faixa == null) return "não lido";
            string minimo = Metros(faixa.MinimoMm, "0.00"), maximo = Metros(faixa.MaximoMm, "0.00");
            return $"{(minimo == maximo ? minimo : $"{minimo} a {maximo}")} m " +
                (faixa.Origem == OrigemDaMedida.Informada ? "(informado)" : "(lido)");
        }

        /// <summary>O que o shaft perde quando um tubo fica perto demais da borda, e o tamanho que resolve. Em metros, como os
        /// campos da janela. Nulo quando há folga.</summary>
        public static string DoTamanhoJusto(DimensoesDoShaft dimensoes, IReadOnlyList<PrumadaDeEntrada> prumadas)
        {
            const double folgaMm = GradeDeRotas.FolgaDeObstaculoMm;
            if (Medida.SemRuido(dimensoes.DoTuboABordaMm(prumadas)) >= folgaMm) return null;
            return $"Shaft justo: há tubo a menos de {Metros(folgaMm, "0.##")} m da borda, e a borda perto do tubo não encosta em viga, " +
                $"pilar nem parede estrutural. Para encostar, use {DoTamanho(DimensoesDoShaft.MenorQueEncosta(prumadas))} ou mais.";
        }

        /// <summary>"0,17 × 0,17 m".</summary>
        private static string DoTamanho(DimensoesDoShaft tamanho) =>
            $"{MetrosParaCima(tamanho.LarguraMm)} × {MetrosParaCima(tamanho.ProfundidadeMm)} m";

        /// <summary>O que as rotas calculadas uma a uma não garantem. Nulo com uma só.</summary>
        internal static string DosTubosLadoALado(IReadOnlyList<PrumadaDeEntrada> comRota)
        {
            if (comRota.Count < 2) return null;
            // A mesma fila do menor shaft que encosta: a folga entre os tubos e nas pontas.
            double livresMm = Math.Ceiling(Medida.SemRuido(DimensoesDoShaft.MenorQueEncosta(comRota).LarguraMm));
            return "Cada prumada tem a rota calculada sozinha, e duas podem passar pelo mesmo lugar: confira onde elas se juntam. " +
                $"Lado a lado, os {comRota.Count} tubos pedem {Numero(livresMm)} mm livres no entreforro.";
        }

        public static string EncontroDasRotas(LocalAnalisado local)
        {
            if (local.Trecho1.Count < 2) return null;
            double maior = TransicaoCompartilhada.MaiorTrechoComumMm(local.Trecho1);
            if (maior > 0)
            {
                string medida = maior < 10 ? "menos de 1 cm" : Metros(maior, "0.00") + " m";
                return $"Eixos coincidem em planta por {medida} no maior trecho. Confira as cotas.";
            }
            return TransicaoCompartilhada.MesmaChegada(local.Trecho1)
                ? "Há rotas com o mesmo ponto de chegada em planta. Confira as conexões." : null;
        }

        public static string Parceira(LocalAnalisado origem, LocalAnalisado outra)
        {
            var tubos = TubosDaTransicao.De(outra).Tubos;
            double distancia = Medida.Horizontal(origem.Local.Centro, outra.Local.Centro);
            string redes = TextoDaDescida.Lista(tubos.Select(t => DaRede(t.Rede)).Distinct());
            return $"{outra.Lugar.Nome} · {Metros(distancia, "0.00")} m entre eixos · {redes}";
        }

        public static string DoLocal(LocalAnalisado local)
        {
            LugarNoTipo lugar = local.Lugar;
            if (lugar == null) return DoLocal(local.Local);
            string nome = Nome(lugar);
            return local.Local.Enchimento == null && local.Local.Recuo == null ? nome : nome + " · " + DoLocal(local.Local);
        }

        internal static string Nome(LugarNoTipo lugar) => lugar.SegundaLinha && lugar.Nome == "outro canto" && lugar.Aparelhos.Count > 0
            ? $"outro canto de {lugar.Aparelhos[0].Nome}" : lugar.Nome;

        /// <summary>O apoio e a face, que é para onde olha a frente do shaft: norte é +Y do modelo, e leste, +X.</summary>
        public static string DoLocal(LocalDeShaft local)
        {
            var enchimento = local.Enchimento;
            if (local.Apoio == null && enchimento == null) return local.DoUsuario ? "Meu ponto, solto" : "Solto no ambiente";
            Ponto frente = enchimento?.Normal ?? LocalDeShaft.Frente(local.Direcao);
            int setor = (int)Math.Round(Math.Atan2(frente.Y, frente.X) * 4 / Math.PI); // de −4 a 4
            string face = Faces[(setor + Faces.Length) % Faces.Length];
            string nome = enchimento != null
                ? $"{enchimento.Pilar ?? "Pilar"}, face {face} · enchimento {(enchimento.Lateral ? "lateral" : "frontal")}"
                : $"{(local.DoUsuario ? "Meu ponto, " : "")}{local.Apoio}, face {face}";
            if (local.Recuo == null) return nome;
            if (local.Recuo.Armario != null) return nome + " · fundo de armário";
            string avanco = local.AvancoMm > 0
                ? $"avança {Numero(Math.Ceiling(local.AvancoMm * 10) / 10, "0.#")} mm" : "sem avanço";
            return $"{nome} · recuo de {Numero(local.Recuo.FundoMm, "0.#")} mm, {avanco}";
        }

        /// <summary>A sobra em milímetros inteiros, para baixo: 19,97 dá 19, e −135,8, −136. É a única conta de arredondamento da
        /// sobra, para a lista e a família inserida dizerem o mesmo. Nula no local reprovado.</summary>
        public static double? SobraInteiraMm(LocalAnalisado local) =>
            local.SobraMm.HasValue ? Math.Floor(Medida.SemRuido(local.SobraMm.Value)) : (double?)null;

        /// <summary>Mostra a opção sem outro desvio ou, quando já chega, a que cabe inteira num recuo.</summary>
        public static string AlternativaDaTransicao(IReadOnlyList<LocalAnalisado> locais)
        {
            var primeira = locais.FirstOrDefault(l => l.Viavel);
            if (primeira?.Descida?.ChegaAoFim == true && primeira.SobraMm.HasValue)
                return AlternativaNoRecuo(primeira, locais);
            if (primeira?.Descida?.Situacao != SituacaoDaDescida.Para || !(primeira.SobraMm >= 0)) return null;
            var direta = locais.FirstOrDefault(l => l.Descida?.ChegaAoFim == true && l.Descida.DeFora.Count == 0);
            if (direta == null || !(SobraInteiraMm(direta) is double sobra && sobra < 0)) return null;
            return $"Com o forro atual, a prumada para em {primeira.Descida.Pavimento}. Para evitar outro desvio, compare " +
                $"{DoLocal(direta)} com rota de {Metros(direta.ComprimentoMm.Value, "0.00")} m e rebaixo de {Numero(-sobra)} mm.";
        }

        private static string AlternativaNoRecuo(LocalAnalisado primeira, IReadOnlyList<LocalAnalisado> locais)
        {
            if (primeira.Local.AvancoMm == 0) return null;
            var opcao = locais.FirstOrDefault(l => l.Viavel && l.Local.Recuo != null && l.Local.Recuo.Armario == null &&
                l.Local.AvancoMm == 0 && l.Descida?.ChegaAoFim == true && l.Descida.DeFora.Count == 0 &&
                l.ComprimentoMm.HasValue && SobraInteiraMm(l) >= -LocalEmAnalise.SobraQueAvisaMm);
            if (opcao == null) return null;
            double sobra = SobraInteiraMm(opcao).Value;
            string forro = sobra < 0 ? $"rebaixo de {Numero(-sobra)} mm" : "forro atual";
            return $"Para aproveitar o recuo, compare {DoLocal(opcao)}. Rota de {Metros(opcao.ComprimentoMm.Value, "0.00")} m, {forro}.";
        }

        /// <summary>"Esgoto 1001, DN 100; Serviço 1002, DN 75". O nome da prumada já traz a rede e o id.</summary>
        public static string DasPrumadas(IReadOnlyList<PrumadaDeEntrada> prumadas) =>
            string.Join("; ", prumadas.Select(p => $"{p.Nome}, DN {Numero(p.DnMm)}"));

        /// <summary>No tipo, só os tubos que entraram no shaft.</summary>
        public static string DasPrumadas(DescidaReta descida) =>
            string.Join("; ", descida.Tubos.Select(t => $"{DaRede(t.Rede)}, DN {Numero(t.DnMm)}"));

        /// <summary>"2: Viga 11; Viga 12" ou "0".</summary>
        public static string DasVigas(LocalAnalisado local) =>
            local.Vigas.Count == 0 ? "0" : $"{local.Vigas.Count}: {string.Join("; ", local.Vigas)}";

        /// <summary>Um texto por linha, sem repetir: até onde a prumada desce, o que falta para o shaft existir, o que não foi conferido, os
        /// avisos do local e os da análise. O da partida vem no fim, tanto da análise como da proposta do plano.</summary>
        public static string DasObservacoes(LocalAnalisado local, ResultadoDaAnalise resultado)
        {
            var daPartida = local.Fatos.Where(f => f.Motivo == MotivoDoFato.PrumadaNaPeca).Select(f => f.Texto).ToList();
            IEnumerable<string> textos = resultado.Pendencias.Select(p => "Não conferido: " + p).Concat(local.Avisos.Except(daPartida))
                .Concat(resultado.Avisos.Where(a => a != TubosDaTransicao.MesmaPosicao)).Concat(daPartida);
            if (resultado.Classificacao(local) is ClassificacaoDeShaft classe)
            {
                if (classe.Leitura is string leitura) textos = textos.Prepend("Não conferido: " + leitura);
                textos = textos.Prepend($"{classe.Titulo}: {classe.Fato}");
            }
            if (local.Descida != null)
            {
                string observacao = TextoDaDescida.Observacao(local.Descida);
                if (local.Lugar != null)
                {
                    string prefixo = local.Lugar.SegundaLinha || local.Lugar.Aparelhos.Count == 0 ? "" : "lugar de ";
                    observacao = $"Sem rota: {prefixo}{DoLocal(local)}. {observacao}";
                }
                textos = textos.Prepend(observacao);
            }
            return string.Join("\r\n", textos.Distinct());
        }

        /// <summary>"12,4 m   0 vigas   sobra 15 cm" ou, no reprovado, o motivo. O já inserido termina com o código.</summary>
        public static string DaLinha(LocalAnalisado local)
        {
            var partes = new List<string>();
            if (local.Viavel)
            {
                double sobraMm = SobraInteiraMm(local) ?? 0;
                partes.Add(Metros(local.ComprimentoMm ?? 0, "0.0") + " m");
                partes.Add(Quantos(local.Vigas.Count, "viga"));
                partes.Add(sobraMm < 0 ? $"forro {Centimetros(-sobraMm, "0.#")} mais baixo" : "sobra " + Centimetros(sobraMm, "0.#"));
            }
            else partes.Add(DoMotivo(local));
            if (local.Verificacao.JaInserido != null) partes.Add(DoJaInserido(local));
            return string.Join(EntrePartes, partes);
        }

        /// <summary>O que o usuário precisa saber antes de marcar: a causa do reprovado e, na linha de baixo, o já inserido, o
        /// forro, o não conferido e a quantidade de avisos. A coluna é estreita, e o que fazer fica para o detalhe. Nulo quando
        /// não há nada a dizer.</summary>
        public static string DaSituacao(LocalAnalisado local, bool conferido)
        {
            var marcas = new List<string>();
            if (local.Verificacao.JaInserido != null) marcas.Add(DoJaInserido(local));
            if (SobraInteiraMm(local) < 0) marcas.Add("forro mais baixo");
            if (!conferido) marcas.Add("não conferido");
            if (local.Avisos.Count > 0) marcas.Add(Quantos(local.Avisos.Count, "aviso"));
            string causa = DaCausa(local.Verificacao);
            if (marcas.Count == 0) return causa;
            return (causa == null ? "" : causa + "\n") + string.Join(", ", marcas);
        }

        /// <summary>Por que o local foi reprovado e, quando há, o que resolve. Nulo no viável.</summary>
        public static string DoMotivo(LocalAnalisado local)
        {
            string causa = DaCausa(local.Verificacao), acao = DaAcao(local.Verificacao);
            return acao == null ? causa : $"{causa} {acao}";
        }

        private static string DaCausa(VerificacaoDoLocal verificacao)
        {
            string referencia = verificacao.Referencia;
            // O código do shaft aprovado pode estar vazio na família.
            bool semReferencia = string.IsNullOrEmpty(referencia), noDestino = referencia == AnaliseDeShafts.Destino;
            string ImpedeADescida(string onde) => $"{referencia}, {onde}, impede a descida.";
            return verificacao.Motivo switch
            {
                MotivoDeDescarte.ForaDaLaje => $"Fora da {referencia ?? "laje"}.",
                MotivoDeDescarte.AreaSemShaft => semReferencia
                    ? "Em área sem shaft, marcada na planta ou vaga do modelo." : $"Sobre {referencia}.",
                MotivoDeDescarte.Obstruido => verificacao.NoMeioDoPavimento ? ImpedeADescida("no meio do pavimento")
                    : $"Ocupado por {(semReferencia ? "um shaft aprovado" : referencia)}.",
                MotivoDeDescarte.PortaOuJanela =>
                    $"Na frente de {referencia}, a menos de {Centimetros(GeradorDeCandidatos.FrenteDoVaoMm)}.",
                MotivoDeDescarte.VigaDoPiso => ImpedeADescida("na laje do pavimento"),
                MotivoDeDescarte.EstruturaAbaixo => ImpedeADescida("no pavimento de baixo"),
                MotivoDeDescarte.SemFolga => $"{referencia} fica a menos de {Centimetros(GradeDeRotas.FolgaDeObstaculoMm)} do tubo.",
                MotivoDeDescarte.SemRota => noDestino
                    ? "Nenhuma rota do shaft até o destino." : $"Nenhuma rota de {referencia} até o shaft.",
                MotivoDeDescarte.SemQueda => noDestino ? "Nenhuma rota com queda encontrada até o destino."
                    : $"Nenhuma rota com queda encontrada para {referencia}, nem com o forro " +
                        $"{Centimetros(AnaliseDeShafts.RebaixoMaximoDoForroMm)} mais baixo.",
                _ => null,
            };
        }

        /// <summary>O que fazer, sem prometer o que a conta não garante. Nulo quando o lugar é que não serve.</summary>
        private static string DaAcao(VerificacaoDoLocal verificacao)
        {
            DimensoesDoShaft queResolve = verificacao.TamanhoQueResolve;
            bool noDestino = verificacao.Referencia == AnaliseDeShafts.Destino;
            if (verificacao.NoMeioDoPavimento || verificacao.Motivo is MotivoDeDescarte.VigaDoPiso or MotivoDeDescarte.EstruturaAbaixo)
                return queResolve == null ? "Mude o shaft de lugar."
                    : $"Mude o shaft de lugar ou aumente a profundidade dele para {MetrosParaCima(queResolve.ProfundidadeMm)} m.";
            return verificacao.Motivo switch
            {
                MotivoDeDescarte.SemFolga when verificacao.BastaAProfundidade =>
                    $"Aumente a profundidade do shaft para {MetrosParaCima(queResolve.ProfundidadeMm)} m.",
                MotivoDeDescarte.SemFolga when queResolve != null => $"Um shaft de {DoTamanho(queResolve)} ou mais guarda essa folga.",
                MotivoDeDescarte.SemRota => $"Confira no caminho{(noDestino ? $", no {AnaliseDeShafts.PavimentoDeBaixo}," : "")} " +
                    $"{OQueFechaOCaminho}.{DaPassagem(verificacao.PassagemGarantidaMm)}",
                // O forro mais alto só tira queda, e a declividade menor pode ferir a norma. Mais perto do destino, o entreforro
                // justo ainda deixa o tubo sem queda: o que sempre resolve é baixar o forro.
                MotivoDeDescarte.SemQueda => noDestino
                    ? $"Baixe o forro do {AnaliseDeShafts.PavimentoDeBaixo} ou tente um lugar mais perto do destino."
                    : $"Escolha um lugar mais perto da prumada{(verificacao.ComOutraPrumada ? " ou analise-a em outro shaft" : "")}.",
                _ => null,
            };
        }

        // Para cima: a passagem com a largura escrita, a busca sempre vê.
        private static string DaPassagem(double? garantidaMm) => garantidaMm.HasValue
            ? $" A busca pode não ver passagem de menos de {Numero(Math.Ceiling(Medida.SemRuido(garantidaMm.Value / 10)))} cm." : "";

        /// <summary>O que dizer no lugar da lista vazia. Conta pelo motivo, e não pela referência; no empate, vale o que a análise
        /// confere primeiro.</summary>
        public static string DoMotivoMaisFrequente(IReadOnlyList<LocalAnalisado> descartados)
        {
            var maior = descartados.GroupBy(l => l.Verificacao.Motivo).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).FirstOrDefault();
            return maior == null ? NenhumServiu
                : $"{NenhumServiu} Motivo mais comum: {NomeCurto(maior.Key)} ({maior.Count()} de {descartados.Count}). Veja cada um em " +
                    "Descartados ou use Meu ponto.";
        }

        /// <summary>Para a vista que não é planta de nenhum dos pavimentos do local. Nulo quando os níveis foram apagados.</summary>
        public static string DasPlantas(IReadOnlyList<string> niveis) =>
            niveis.Count == 0 ? null : $"Abra a planta de {string.Join(" ou de ", niveis)} para ver o local.";

        /// <summary>O mesmo, para o local com descida, que aparece na planta do analisado e na de cada pavimento do caminho.</summary>
        /// <param name="abaixo">Os do caminho, de cima para baixo.</param>
        public static string DasPlantas(string analisado, IReadOnlyList<string> abaixo) => abaixo.Count == 0
            ? DasPlantas(new[] { analisado })
            : $"Abra a planta de {analisado} ou de um pavimento abaixo dele, até {abaixo[abaixo.Count - 1]}, para ver o local.";

        /// <summary>Continua a frase de cima. Vazio sem desvio ou com o nível dele apagado.</summary>
        public static string DoDesvioNaPlanta(string nivel) => nivel == null ? "" : $" O desvio aparece na planta de {nivel}.";

        /// <summary>Depois de aceitar propostas do refinamento ou das alternativas.</summary>
        /// <param name="semMarca">Quantos lugares marcados mudaram de posição.</param>
        public static string DoPlanoAtualizado(int semMarca) => "Plano atualizado. " + semMarca switch
        {
            0 => "",
            1 => "1 lugar marcado mudou de posição e perdeu a marca. ",
            _ => $"{semMarca} lugares marcados mudaram de posição e perderam a marca. "
        } + "Confira a lista antes de inserir.";

        /// <summary>Para a inserção que não mudou o modelo. A recusa já vem escrita para o usuário.</summary>
        public static string DoNaoInserido(Exception falha) => "Nenhum shaft foi inserido, e o modelo não foi alterado. " +
            (falha is InvalidOperationException ? falha.Message : PrimeiraLinha(falha) + " Os detalhes estão no log.");

        /// <summary>A primeira linha da mensagem: a segunda é o nome do parâmetro, que o .NET acrescenta.</summary>
        public static string PrimeiraLinha(Exception falha) => falha.Message.Split('\r', '\n')[0];

        /// <summary>A recusa que diz o local, sem o nome do vínculo: é o do arquivo do usuário, e o log não o leva.</summary>
        public static string ParaOLog(string recusa) => Regex.Replace(recusa, @" \(.*\)(?=, face )", "");

        /// <summary>Para a falha com os shafts já no modelo, que não pode dizer que ele ficou igual.</summary>
        public static string DosInseridosForaDaLista(int quantidade) =>
            (quantidade == 1 ? "O shaft entrou" : $"Os {quantidade} shafts entraram") +
            " no modelo, mas a lista não foi atualizada. Analise de novo. Os detalhes estão no log.";

        internal static string NomeCurto(MotivoDeDescarte motivo) => motivo switch
        {
            MotivoDeDescarte.ForaDaLaje => "fora do contorno da laje",
            MotivoDeDescarte.AreaSemShaft => "em área sem shaft, vaga ou escada",
            MotivoDeDescarte.Obstruido => "ocupado por outro elemento",
            MotivoDeDescarte.PortaOuJanela => "na frente de porta ou janela",
            MotivoDeDescarte.VigaDoPiso => "viga na laje do pavimento",
            MotivoDeDescarte.EstruturaAbaixo => "estrutura no pavimento de baixo",
            MotivoDeDescarte.SemFolga => $"estrutura a menos de {Centimetros(GradeDeRotas.FolgaDeObstaculoMm)} do tubo",
            MotivoDeDescarte.SemRota => "nenhuma rota encontrada",
            MotivoDeDescarte.SemQueda => "nenhuma rota com queda encontrada",
            _ => throw new ArgumentOutOfRangeException(nameof(motivo), motivo, null),
        };

        internal static string DoJaInserido(LocalAnalisado local) =>
            local.Verificacao.JaInserido.Length == 0 ? "já inserido" : "já inserido: " + local.Verificacao.JaInserido;

        private static string Metros(double mm, string formato) => Numero(mm / 1000, formato);

        /// <summary>Ao milímetro: digitada como está escrita, a medida já tem a folga.</summary>
        private static string MetrosParaCima(double mm) => Metros(Math.Ceiling(Medida.SemRuido(mm)), "0.###");

        private static string Quantos(int quantidade, string nome) => $"{quantidade} {nome}{(quantidade == 1 ? "" : "s")}";
    }
}
