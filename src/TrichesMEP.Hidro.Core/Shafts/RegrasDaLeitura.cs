using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using TrichesMEP.Hidro.Core.EstudosPreliminares;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>O que a fonte, que é o projeto aberto ou um vínculo, traz para a análise.</summary>
    public enum PapelDaFonte { Arq, Est, ArqEEst, Ignorar }

    /// <summary>O que o elemento é no modelo, antes do papel da fonte. Barra é o <c>IfcMember</c>: viga na estrutura e montante
    /// de esquadria na arquitetura. Telhado reúne também a borda de laje e a massa: a análise não lê nenhum dos três.</summary>
    public enum TipoLido
    {
        Piso, Viga, PilarEstrutural, PilarArquitetonico, Parede, Vao, Forro, Escada, Rampa, Fundacao, Barra, Vaga, Generico, Telhado
    }

    /// <summary>As regras da leitura do modelo que não dependem do Revit: o que cada elemento é, o que o papel da fonte lê dele,
    /// a área da vaga, o papel que a janela sugere e os níveis que são pavimento.</summary>
    public static class RegrasDaLeitura
    {
        private const string PrefixoDeVazioIfc = "IfcOpening", PrefixoDeRedeIfc = "IfcDistribution";
        internal const double LajeMinimaMm = 70; // a menor laje maciça da NBR 6118 (13.2.4.1)
        private const double RecuoDaVagaMm = 20, LadoMinimoDaVagaMm = 800; // menor que isto é placa de sinalização
        private const double FaixaDoNivelMm = 500; // vaga e piso até esta distância são do nível
        private const double AreaMinimaDoPavimentoM2 = 10;
        private const double MesmaLoucaMm = 1000; // a arquitetura e a hidráulica nem sempre põem a peça no mesmo ponto
        internal const double EntrePavimentosMm = 1500; // mais perto que isto, dois níveis são o mesmo pavimento

        // O tipo e as variantes do IFC4 são a mesma classe.
        private static readonly Regex SufixoIfc =
            new Regex("(Type|StandardCase|ElementedCase)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex ParteDaReferencia = new Regex(@"^(\D+\d+), parte \d+");

        // Nem letra nem algarismo encostado: "Garagem_vaga_dupla" tem a palavra, e "PlacaVagaExclusiva", não.
        private static readonly Regex PalavraVaga =
            new Regex(@"(?<![\p{L}\p{N}])vaga(?![\p{L}\p{N}])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly IReadOnlyDictionary<string, TipoLido> PelaClasse =
            new Dictionary<string, TipoLido>(StringComparer.OrdinalIgnoreCase)
            {
                ["IfcSlab"] = TipoLido.Piso, ["IfcBeam"] = TipoLido.Viga, ["IfcMember"] = TipoLido.Barra,
                ["IfcColumn"] = TipoLido.PilarEstrutural, ["IfcStairFlight"] = TipoLido.Escada,
                ["IfcWall"] = TipoLido.Parede, ["IfcDoor"] = TipoLido.Vao, ["IfcWindow"] = TipoLido.Vao,
                ["IfcPlate"] = TipoLido.Vao, ["IfcCurtainWall"] = TipoLido.Vao,
            };
        private static readonly TipoLido[] CorrigidosPelaClasse = { TipoLido.Generico, TipoLido.Viga, TipoLido.Parede };

        // O tipo que falta na tabela do papel não é lido. Em ArqEEst, quando o piso também é laje quem diz é Categorias. O tubo não
        // passa em escada, venha ela de onde vier.
        private static readonly IReadOnlyDictionary<PapelDaFonte, ILookup<TipoLido, CategoriaDoPrisma>> PeloPapel =
            new Dictionary<PapelDaFonte, ILookup<TipoLido, CategoriaDoPrisma>>
            {
                [PapelDaFonte.Arq] = Tabela(
                    (TipoLido.Piso, CategoriaDoPrisma.Piso), (TipoLido.PilarArquitetonico, CategoriaDoPrisma.Pilar),
                    (TipoLido.Parede, CategoriaDoPrisma.ParedeLeve), (TipoLido.Vao, CategoriaDoPrisma.PortaOuJanela),
                    (TipoLido.Forro, CategoriaDoPrisma.Forro), (TipoLido.Escada, CategoriaDoPrisma.Escada)),
                [PapelDaFonte.Est] = Tabela(
                    (TipoLido.Piso, CategoriaDoPrisma.Laje), (TipoLido.Rampa, CategoriaDoPrisma.Laje),
                    (TipoLido.Viga, CategoriaDoPrisma.Viga), (TipoLido.Barra, CategoriaDoPrisma.Viga),
                    (TipoLido.PilarEstrutural, CategoriaDoPrisma.Pilar), (TipoLido.PilarArquitetonico, CategoriaDoPrisma.Pilar),
                    (TipoLido.Parede, CategoriaDoPrisma.ParedeEstrutural), (TipoLido.Escada, CategoriaDoPrisma.Escada),
                    (TipoLido.Generico, CategoriaDoPrisma.NaoClassificado)),
                [PapelDaFonte.ArqEEst] = Tabela(
                    (TipoLido.Piso, CategoriaDoPrisma.Piso), (TipoLido.Rampa, CategoriaDoPrisma.Laje),
                    (TipoLido.Viga, CategoriaDoPrisma.Viga),
                    (TipoLido.PilarEstrutural, CategoriaDoPrisma.Pilar), (TipoLido.PilarArquitetonico, CategoriaDoPrisma.Pilar),
                    (TipoLido.Parede, CategoriaDoPrisma.ParedeLeve), (TipoLido.Vao, CategoriaDoPrisma.PortaOuJanela),
                    (TipoLido.Forro, CategoriaDoPrisma.Forro), (TipoLido.Escada, CategoriaDoPrisma.Escada)),
                [PapelDaFonte.Ignorar] = Tabela(),
            };

        private static readonly IReadOnlyDictionary<CategoriaDoPrisma, string> NomeNaReferencia =
            new Dictionary<CategoriaDoPrisma, string>
            {
                [CategoriaDoPrisma.Laje] = "Laje", [CategoriaDoPrisma.LajeSuposta] = "Laje",
                [CategoriaDoPrisma.Viga] = "Viga", [CategoriaDoPrisma.Pilar] = "Pilar",
                [CategoriaDoPrisma.ParedeEstrutural] = "Parede", [CategoriaDoPrisma.ParedeLeve] = "Parede",
                [CategoriaDoPrisma.Piso] = "Piso", [CategoriaDoPrisma.Forro] = "Forro",
                [CategoriaDoPrisma.PortaOuJanela] = "Porta ou janela", [CategoriaDoPrisma.Escada] = "Escada",
                [CategoriaDoPrisma.NaoClassificado] = "Elemento",
            };

        private static ILookup<TipoLido, CategoriaDoPrisma> Tabela(
            params (TipoLido Tipo, CategoriaDoPrisma Categoria)[] linhas) =>
            linhas.ToLookup(linha => linha.Tipo, linha => linha.Categoria);

        /// <summary>A classe IFC da instância; sem ela, a do tipo. <c>IfcSlabType</c> e <c>IfcSlabStandardCase</c> viram
        /// <c>IfcSlab</c>. Nulo quando nenhuma das duas traz classe.</summary>
        public static string Classe(string daInstancia, string doTipo)
        {
            string classe = LeituraDaArquitetura.ClassesIfc(daInstancia).Concat(LeituraDaArquitetura.ClassesIfc(doTipo))
                .FirstOrDefault();
            return classe == null ? null : SufixoIfc.Replace(classe, "");
        }

        /// <summary>A classe IFC vale onde a categoria do Revit é vaga demais. Nulo é o que não ocupa o pavimento: vazio,
        /// ambiente, peça de rede e fundação que não é laje.</summary>
        public static TipoLido? Tipo(TipoLido daCategoria, string classe)
        {
            if (NaoOcupaOPavimento(classe ?? "")) return null;
            bool temTipo = PelaClasse.TryGetValue(classe ?? "", out TipoLido daClasse);
            if (daCategoria == TipoLido.Fundacao) return temTipo && daClasse == TipoLido.Piso ? daClasse : (TipoLido?)null;
            return temTipo && CorrigidosPelaClasse.Contains(daCategoria) ? daClasse : daCategoria;
        }

        private static bool NaoOcupaOPavimento(string classe) =>
            classe.StartsWith(PrefixoDeVazioIfc, StringComparison.OrdinalIgnoreCase) ||
            classe.Equals(LeituraDaArquitetura.EspacoIfc, StringComparison.OrdinalIgnoreCase) || EhDeRede(classe);

        private static bool EhDeRede(string classe) => classe.StartsWith(PrefixoDeRedeIfc, StringComparison.OrdinalIgnoreCase);

        /// <summary>A peça que o elemento é, pelo nome, na fonte que tem arquitetura. A porta, a janela e a parede só podem ser box, e
        /// quem é piso, estrutura, forro, escada, telhado ou vaga não é peça.</summary>
        /// <param name="daCategoria">Nulo na categoria que a análise não lê, como a da louça.</param>
        public static TipoDePeca Peca(PapelDaFonte papel, TipoLido? daCategoria, string classe, string nome, string tipo)
        {
            if (!(papel is PapelDaFonte.Arq or PapelDaFonte.ArqEEst)) return TipoDePeca.Nenhuma;
            // A classe de rede não impede: há lavatório e tanque com ela.
            TipoLido? elemento = Tipo(daCategoria ?? TipoLido.Generico, EhDeRede(classe ?? "") ? null : classe);
            bool soBox = elemento is TipoLido.Vao or TipoLido.Parede;
            if (!soBox && elemento != TipoLido.Generico) return TipoDePeca.Nenhuma;
            TipoDePeca peca = PecaPeloNome.De(nome, tipo);
            if (peca == TipoDePeca.Armario && EhDeRede(classe ?? "")) return TipoDePeca.Nenhuma;
            return soBox && peca != TipoDePeca.Box ? TipoDePeca.Nenhuma : peca;
        }

        /// <summary>Das peças de um pavimento numa fonte em Ignorar, as louças que nenhuma fonte lida tem por perto.</summary>
        public static IReadOnlyList<PecaLida> LoucasQueFaltam(IEnumerable<PecaLida> ignoradas, IReadOnlyList<PecaLida> lidas) =>
            ignoradas.Where(peca => peca.EhAparelho && !lidas.Any(lida => lida.Tipo == peca.Tipo && Medida.SemRuido(Medida.Horizontal(
                AparelhosDoPavimento.Centro(lida), AparelhosDoPavimento.Centro(peca))) <= MesmaLoucaMm)).ToList().AsReadOnly();

        /// <summary>O aviso delas. Quem lê acrescenta a quantidade.</summary>
        public static string LoucasEmIgnorar(string fonte) => $"{fonte}: está em Ignorar e tem louças que nenhuma outra fonte trouxe. " +
            "Para a análise contar com elas, troque para ARQ em Fontes. Louças não lidas";

        /// <summary>Os nomes com que o vínculo IFC guarda se o elemento é estrutural: o do importador do Revit 2023 e o do IFC for
        /// Revit, da versão 23.1 em diante. O conjunto é o da classe do elemento. Vale o primeiro preenchido, e os da instância vêm
        /// antes dos do tipo. Vazio no tipo que não precisa dizer.</summary>
        public static IReadOnlyList<(string Nome, bool DoTipo)> ParametrosEstruturais(TipoLido tipo)
        {
            string conjunto = tipo == TipoLido.Piso ? "Pset_SlabCommon" : tipo == TipoLido.Parede ? "Pset_WallCommon" : null;
            return conjunto == null ? Array.Empty<(string, bool)>() : new[]
            {
                ($"LoadBearing({conjunto})", false), ($"{conjunto}.LoadBearing", false),
                ($"LoadBearing({conjunto} Type)", true), ($"{conjunto}.LoadBearing Type", true),
            };
        }

        /// <summary>O papel lê esse tipo. Dispensa medir o elemento, que é o que demora.</summary>
        public static bool Le(PapelDaFonte papel, TipoLido tipo) => PeloPapel[papel].Contains(tipo);

        /// <summary>Com que categorias o elemento entra na análise. Vazio quando o papel não o lê.</summary>
        /// <param name="estrutural">Nulo quando o modelo não diz.</param>
        /// <param name="espessuraMm">Do ponto mais baixo ao mais alto do elemento.</param>
        public static IReadOnlyList<CategoriaDoPrisma> Categorias(PapelDaFonte papel, TipoLido tipo, bool? estrutural,
            double espessuraMm)
        {
            // Com as duas disciplinas na mesma fonte, a parede estrutural é só da estrutura. O piso é laje quando o modelo o diz
            // estrutural e ele tem espessura para isso; com só um dos dois, é laje suposta. O "não" vale como quem não diz: o Revit
            // exporta assim todo piso de arquitetura, a laje também.
            if (papel == PapelDaFonte.ArqEEst && tipo == TipoLido.Parede && estrutural == true) papel = PapelDaFonte.Est;
            List<CategoriaDoPrisma> lidas = PeloPapel[papel][tipo].ToList();
            bool declarado = estrutural == true, grosso = Medida.SemRuido(espessuraMm) >= LajeMinimaMm;
            if (papel == PapelDaFonte.ArqEEst && tipo == TipoLido.Piso && (declarado || grosso))
                lidas.Insert(0, declarado && grosso ? CategoriaDoPrisma.Laje : CategoriaDoPrisma.LajeSuposta);
            return lidas.AsReadOnly();
        }

        /// <summary>O aviso do elemento que pode ser estrutura e que o papel não lê, com a causa e o que fazer. Quem lê acrescenta a
        /// quantidade. Nulo no que o papel lê e no que é da outra disciplina.</summary>
        public static string NaoLido(PapelDaFonte papel, TipoLido tipo) => (papel, tipo) switch
        {
            (PapelDaFonte.ArqEEst, TipoLido.Generico) =>
                "o papel ARQ e EST não lê modelo genérico sem classe IFC conhecida. Se algum é obstáculo, marque a área dele em Sem " +
                "shaft e sem tubo. Não lidos",
            (PapelDaFonte.Arq, TipoLido.Viga or TipoLido.PilarEstrutural or TipoLido.Rampa) =>
                "o papel ARQ não lê viga, pilar estrutural nem rampa. Se eles são a estrutura do prédio, escolha ARQ e EST. Não lidos",
            (PapelDaFonte.Est or PapelDaFonte.ArqEEst, TipoLido.Telhado) =>
                "a análise não lê telhado, borda de laje nem massa. Se algum cobre o pavimento, confira ali a altura e o contorno. " +
                "Não lidos",
            _ => null,
        };

        /// <summary>Como a janela e a família inserida chamam o prisma: "Pilar 1234, parte 2 (Estrutura)".</summary>
        /// <param name="parte">A ordem do prisma no elemento. A primeira, 1, não aparece.</param>
        /// <param name="fonte">O nome do vínculo; nulo no modelo aberto.</param>
        public static string Referencia(CategoriaDoPrisma categoria, string id, int parte, string fonte) =>
            Referencia(NomeNaReferencia[categoria], id + (parte > 1 ? $", parte {parte}" : ""), fonte);

        /// <summary>A da peça: "Lavatório 1234 (ARQ)", "Vidro de box 9".</summary>
        public static string Referencia(TipoDePeca peca, string id, string fonte) => Referencia(
            peca == TipoDePeca.Lavatorio ? "Lavatório" : peca == TipoDePeca.Box ? "Vidro de box" :
                peca == TipoDePeca.Armario ? "Armário" : peca.ToString(), id, fonte);

        private static string Referencia(string nome, string id, string fonte) =>
            $"{nome} {id}{(fonte == null ? "" : $" ({fonte})")}";

        /// <summary>A referência do elemento inteiro: "Pilar 1234 (Estrutura)".</summary>
        public static string SemParte(string referencia) => ParteDaReferencia.Replace(referencia, "$1");

        /// <summary>A palavra "vaga" inteira no nome da família, que é a parte antes dos dois-pontos.</summary>
        public static bool EhVaga(string nomeIfc) => nomeIfc != null && PalavraVaga.IsMatch(nomeIfc.Split(':')[0]);

        /// <summary>O menor retângulo em volta da vaga, recuado de cada lado. Nulo para a vaga pintada em outro pavimento, que a
        /// leitura também alcança, e para a placa de sinalização. Quem separa a placa é o lado menor, e não a altura: a família
        /// da vaga pode trazer o carro.</summary>
        /// <param name="partes">Pontos com a cota em Z.</param>
        public static RegiaoEmPlanta AreaDaVaga(IReadOnlyList<IReadOnlyList<Ponto>> partes, double nivelMm)
        {
            RegiaoEmPlanta vaga = ContornosEmPlanta.MenorRetangulo(partes);
            if (vaga == null) return null;
            double baseMm = partes.SelectMany(parte => parte).Min(ponto => ponto.Z);
            double ladoMenorMm = Medida.SemRuido(Math.Min(Medida.Horizontal(vaga.Contorno[0], vaga.Contorno[1]),
                Medida.Horizontal(vaga.Contorno[1], vaga.Contorno[2])));
            return DistanciaMm(baseMm, nivelMm) > FaixaDoNivelMm || ladoMenorMm < LadoMinimoDaVagaMm ? null
                : ContornosEmPlanta.MenorRetangulo(new[] { vaga.Contorno }, RecuoDaVagaMm);
        }

        /// <summary>O papel que a janela sugere para cada fonte, na mesma ordem.</summary>
        /// <param name="contagens">Quantos elementos de cada tipo a fonte tem. Nulo é vínculo descarregado: fica com as duas
        /// disciplinas, e com a pendência, até o usuário ignorar o vínculo.</param>
        public static IReadOnlyList<PapelDaFonte> Papeis(IReadOnlyList<IReadOnlyDictionary<TipoLido, int>> contagens)
        {
            bool temEstrutura = contagens.Any(SoEstrutura);
            return contagens.Select(contagem =>
                contagem == null ? PapelDaFonte.ArqEEst
                : !TemPredio(contagem) ? PapelDaFonte.Ignorar
                : SoEstrutura(contagem) ? PapelDaFonte.Est
                : temEstrutura ? PapelDaFonte.Arq : PapelDaFonte.ArqEEst).ToList().AsReadOnly();
        }

        private static bool TemPredio(IReadOnlyDictionary<TipoLido, int> contagem) => Tem(contagem, TipoLido.Piso, TipoLido.Viga,
            TipoLido.PilarEstrutural, TipoLido.PilarArquitetonico, TipoLido.Parede, TipoLido.Vao, TipoLido.Forro, TipoLido.Escada,
            TipoLido.Rampa);

        private static bool SoEstrutura(IReadOnlyDictionary<TipoLido, int> contagem) =>
            Tem(contagem, TipoLido.Viga, TipoLido.PilarEstrutural) && !Tem(contagem, TipoLido.Vao, TipoLido.Forro);

        private static bool Tem(IReadOnlyDictionary<TipoLido, int> contagem, params TipoLido[] tipos) =>
            contagem != null && tipos.Any(tipo => contagem.TryGetValue(tipo, out int quantos) && quantos > 0);

        /// <summary>Os níveis que são pavimento, em ordem crescente: os que têm piso ou laje bastante, um só a cada 1,5 m, e
        /// sempre o da vista. Marca de acabamento, patamar e nível de calçada não são.</summary>
        public static IReadOnlyList<double> Pavimentos(IEnumerable<double> niveisMm,
            IReadOnlyList<(double TopoMm, double AreaM2)> pisos, double daVistaMm)
        {
            List<double> niveis = niveisMm.Append(daVistaMm).OrderBy(nivelMm => nivelMm).ToList();
            double MaisProximo(double topoMm) => niveis.OrderBy(nivelMm => DistanciaMm(nivelMm, topoMm)).First();
            var comPiso = pisos.Select(piso => (NivelMm: MaisProximo(piso.TopoMm), piso.TopoMm, piso.AreaM2))
                .Where(piso => DistanciaMm(piso.NivelMm, piso.TopoMm) <= FaixaDoNivelMm)
                .GroupBy(piso => piso.NivelMm, piso => piso.AreaM2)
                .Select(areas => (NivelMm: areas.Key, AreaM2: Medida.SemRuido(areas.Sum())))
                .Where(nivel => nivel.AreaM2 >= AreaMinimaDoPavimentoM2);

            // Entre os que têm piso, do maior para o menor: perto demais de um que já ficou, o nível sai. Só então o da vista
            // toma o lugar dos que ficaram perto dele: quem perdeu para um vizinho que ela tira não volta.
            var pavimentos = new List<double>();
            foreach (var (nivelMm, _) in comPiso.OrderByDescending(nivel => nivel.AreaM2).ThenBy(nivel => nivel.NivelMm))
                if (pavimentos.All(ficouMm => DistanciaMm(ficouMm, nivelMm) >= EntrePavimentosMm)) pavimentos.Add(nivelMm);
            pavimentos.RemoveAll(ficouMm => DistanciaMm(ficouMm, daVistaMm) < EntrePavimentosMm);
            pavimentos.Add(daVistaMm);
            return pavimentos.OrderBy(nivelMm => nivelMm).ToList().AsReadOnly();
        }

        /// <summary>De que pavimento é um nível: a cota do mais perto, a menos de 1,5 m, como a do acabado para o osso do mesmo piso. No
        /// empate, a primeira da lista. Nula quando o nível não é de pavimento nenhum.</summary>
        public static double? PavimentoDoNivel(double nivelMm, IEnumerable<double> pavimentosMm) => pavimentosMm
            .Where(pavimentoMm => DistanciaMm(pavimentoMm, nivelMm) < EntrePavimentosMm)
            .OrderBy(pavimentoMm => DistanciaMm(pavimentoMm, nivelMm)).Select(pavimentoMm => (double?)pavimentoMm).FirstOrDefault();

        /// <summary>Entre duas cotas, sem o ruído da conversão de pés, que não pode decidir um limite.</summary>
        private static double DistanciaMm(double cotaMm, double outraMm) => Medida.SemRuido(Math.Abs(cotaMm - outraMm));
    }
}
