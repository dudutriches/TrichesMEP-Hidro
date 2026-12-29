using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.Shafts;

namespace TrichesMEP.Hidro.Revit.Shafts
{
    /// <summary>Um pavimento como o cálculo o recebe.</summary>
    internal sealed class LeituraDoPavimento
    {
        internal LeituraDoPavimento(PavimentoLido pavimento, IReadOnlyList<RegiaoEmPlanta> vagas, IReadOnlyList<PecaLida> pecas,
            IReadOnlyList<string> paineis)
        {
            Pavimento = pavimento; Vagas = vagas; Pecas = pecas; Paineis = paineis;
        }

        internal PavimentoLido Pavimento { get; }
        /// <summary>As vagas de garagem do pavimento, já recuadas: áreas sem shaft.</summary>
        internal IReadOnlyList<RegiaoEmPlanta> Vagas { get; }
        /// <summary>As louças, os aparelhos, as bancadas e os vidros de box do pavimento.</summary>
        internal IReadOnlyList<PecaLida> Pecas { get; }
        /// <summary>As referências dos painéis e das paredes cortina sem "box" no nome, lidos como porta ou janela. O que é vidro de um
        /// chuveiro o <see cref="ColetorDoPavimento"/> passa de <see cref="Pavimento"/> para <see cref="Pecas"/>.</summary>
        internal IReadOnlyList<string> Paineis { get; }
    }

    /// <summary>Os pavimentos de uma leitura, na ordem pedida, com as pendências e os avisos de todos juntos ou só de alguns.</summary>
    internal sealed class LeituraDosPavimentos
    {
        private readonly NotasDaLeitura _pendencias, _avisos;

        internal LeituraDosPavimentos(IReadOnlyList<LeituraDoPavimento> pavimentos, NotasDaLeitura pendencias, NotasDaLeitura avisos)
        {
            Pavimentos = pavimentos; _pendencias = pendencias; _avisos = avisos;
        }

        internal IReadOnlyList<LeituraDoPavimento> Pavimentos { get; }
        /// <summary>Deixam o resultado não conferido.</summary>
        internal IReadOnlyList<string> Pendencias => _pendencias.Textos();
        /// <summary>Não marcam o resultado.</summary>
        internal IReadOnlyList<string> Avisos => _avisos.Textos();

        /// <param name="posicoes">As dos pavimentos pedidos, em <see cref="Pavimentos"/>.</param>
        internal IReadOnlyList<string> PendenciasDos(ICollection<int> posicoes) => _pendencias.TextosDos(posicoes);
        internal IReadOnlyList<string> AvisosDos(ICollection<int> posicoes) => _avisos.TextosDos(posicoes);
    }

    /// <summary>Um dos pavimentos pedidos, com o que a leitura em andamento já achou nele.</summary>
    internal sealed class PavimentoEmLeitura
    {
        private const double FaixaMm = 600; // abaixo do nível e acima do nível de cima

        internal PavimentoEmLeitura(double nivelMm, double acimaMm) { NivelMm = nivelMm; AcimaMm = acimaMm; }

        internal double NivelMm { get; }
        internal double AcimaMm { get; }
        /// <summary>Daqui a <see cref="AteMm"/>, tudo o que há é lido.</summary>
        internal double DeMm => NivelMm - FaixaMm;
        internal double AteMm => AcimaMm + FaixaMm;
        internal List<Prisma> Prismas { get; } = new List<Prisma>();
        internal List<RegiaoEmPlanta> Vagas { get; } = new List<RegiaoEmPlanta>();
        internal List<string> Paineis { get; } = new List<string>();

        /// <summary>Encostar conta, como na busca do Revit, e o ruído da conversão de pés não decide.</summary>
        internal bool Toca(double fundoMm, double topoMm) =>
            topoMm >= DeMm - Medida.Epsilon && fundoMm <= AteMm + Medida.Epsilon;

        /// <param name="pecas">As de toda a leitura. Ficam as que são deste pavimento.</param>
        internal LeituraDoPavimento Concluir(IEnumerable<PecaLida> pecas) => new LeituraDoPavimento(
            new PavimentoLido(NivelMm, AcimaMm, Prismas), Vagas, PecaLida.DoPavimento(pecas, NivelMm, AcimaMm), Paineis);
    }

    /// <summary>Lê do projeto aberto e dos vínculos os pavimentos e o que há em cada um. Não guarda nada entre chamadas.
    /// </summary>
    internal static class ColetorDoPavimento
    {
        private const double Mm2PorM2 = 1e6;

        // Onde pode haver piso ou laje: a de fundação fica na categoria dela, e a do IFC, às vezes, em modelo genérico.
        private static readonly BuiltInCategory[] CategoriasDePiso =
            { BuiltInCategory.OST_Floors, BuiltInCategory.OST_StructuralFoundation, BuiltInCategory.OST_GenericModel };

        /// <summary>Lê os pisos de todas as fontes, também das que estão em Ignorar, e devolve a conta que diz quem é pavimento com cada
        /// escolha de papéis, sem voltar ao Revit: os ids dos níveis com piso nas fontes não ignoradas e, sempre, o da vista, de baixo
        /// para cima.</summary>
        internal static Func<IReadOnlyDictionary<string, PapelDaFonte>, IReadOnlyCollection<int>> Pavimentos(
            IReadOnlyList<FonteDoModelo> fontes, ViewPlan vista)
        {
            Level daVista = vista.GenLevel ??
                throw new InvalidOperationException("A vista ativa não tem nível. Abra uma planta de piso e tente de novo.");
            double daVistaMm = CotaMm(daVista);
            List<(int Id, double NivelMm)> niveis;
            using (var busca = new FilteredElementCollector(vista.Document))
                niveis = busca.OfClass(typeof(Level)).Cast<Level>().OrderByDescending(nivel => nivel.Id == daVista.Id)
                    .ThenBy(nivel => nivel.Id.IntegerValue).Select(nivel => (nivel.Id.IntegerValue, CotaMm(nivel))).ToList();
            ILookup<string, (double TopoMm, double AreaM2)> pisos = fontes.Where(PodeSerLida)
                .SelectMany(fonte => Pisos(fonte).Select(piso => (fonte.Id, Piso: piso))).ToLookup(par => par.Id, par => par.Piso);
            return papeis => Contados(niveis, daVistaMm, pisos, papeis);
        }

        /// <param name="niveis">O da vista primeiro: de dois na mesma cota, fica ele.</param>
        /// <param name="pisos">Pelo id da fonte, como os papéis.</param>
        private static IReadOnlyList<int> Contados(IReadOnlyList<(int Id, double NivelMm)> niveis, double daVistaMm,
            ILookup<string, (double TopoMm, double AreaM2)> pisos, IReadOnlyDictionary<string, PapelDaFonte> papeis)
        {
            var lidos = papeis.Where(par => par.Value != PapelDaFonte.Ignorar).SelectMany(par => pisos[par.Key]).ToList();
            // As cotas voltam como foram.
            return RegrasDaLeitura.Pavimentos(niveis.Select(nivel => nivel.NivelMm), lidos, daVistaMm)
                .Select(cotaMm => niveis.First(nivel => nivel.NivelMm == cotaMm).Id).ToList();
        }

        /// <summary>Tudo o que cruza a altura de cada pavimento, numa passada por fonte. Cancelada, lança a
        /// <see cref="OperationCanceledException"/> do .NET.</summary>
        /// <param name="pavimentos">Um ou mais.</param>
        /// <param name="informar">Recebe o progresso, um texto por fonte e um para as portas e janelas. Pode ser nulo.</param>
        internal static LeituraDosPavimentos Ler(IReadOnlyList<(FonteDoModelo Fonte, PapelDaFonte Papel)> fontes,
            IReadOnlyList<(Level Nivel, Level Acima)> pavimentos, Action<string> informar, CancellationToken cancelar)
        {
            cancelar.ThrowIfCancellationRequested();
            var total = Stopwatch.StartNew();
            var tempos = new List<string>();
            IReadOnlyList<string> nomes = FontesDoModelo.Nomes(fontes.Select(par => par.Fonte).ToList());
            int lidas = 0, paraLer = fontes.Count(par => SeraLida(par.Fonte, par.Papel));
            using (var leitor = new LeitorDoPavimento(pavimentos.Select(par => (CotaMm(par.Nivel), CotaMm(par.Acima))), cancelar))
            {
                if (!fontes.Any(par => !par.Fonte.EmOpcaoSecundaria && par.Papel is PapelDaFonte.Est or PapelDaFonte.ArqEEst))
                    leitor.Pendencias.Somar("Nenhuma fonte tem o papel EST nem ARQ e EST: a estrutura não foi lida. Escolha um deles " +
                        "para a fonte que tem a estrutura.");
                for (int i = 0; i < fontes.Count; i++)
                {
                    var (fonte, papel) = fontes[i];
                    AvisarOpcaoSecundaria(fonte, nomes[i], leitor.Avisos);
                    if (!fonte.Carregada && !fonte.EmOpcaoSecundaria && papel != PapelDaFonte.Ignorar)
                        leitor.Pendencias.Somar(
                            $"{nomes[i]}: vínculo descarregado, não lido. Recarregue-o no Revit ou escolha Ignorar.");
                    if (!PodeSerLida(fonte)) continue;
                    var daFonte = Stopwatch.StartNew();
                    if (papel == PapelDaFonte.Ignorar) leitor.VerLoucas(fonte, nomes[i]);
                    else
                    {
                        informar?.Invoke($"Lendo {nomes[i]} ({++lidas} de {paraLer})…");
                        leitor.Ler(fonte, papel, nomes[i]);
                    }
                    tempos.Add($"fonte {i + 1}, {papel}: {daFonte.ElapsedMilliseconds} ms");
                }
                informar?.Invoke("Lendo portas e janelas…");
                var dosVaos = Stopwatch.StartNew();
                leitor.LerVaos();
                tempos.Add($"portas e janelas: {dosVaos.ElapsedMilliseconds} ms");
                var dosVidros = Stopwatch.StartNew();
                List<LeituraDoPavimento> lidos = leitor.Concluir().Select(lido => SemVidroDeBox(lido, cancelar)).ToList();
                tempos.Add($"vidros de box: {dosVidros.ElapsedMilliseconds} ms");
                var leitura = new LeituraDosPavimentos(lidos, leitor.Pendencias, leitor.Avisos);
                Log.Info($"Analisar Shafts: leitura de {lidos.Count} pavimentos em {total.ElapsedMilliseconds} ms " +
                    $"({string.Join("; ", tempos)}). {leitor.ElementosVistos} elementos vistos, " +
                    $"{lidos.Sum(lido => lido.Pavimento.Elementos.Count)} prismas, {lidos.Sum(lido => lido.Vagas.Count)} vagas, " +
                    $"{PorTipo(lidos.SelectMany(lido => lido.Pecas))}, {leitura.Pendencias.Count} pendências e " +
                    $"{leitura.Avisos.Count} avisos.");
                return leitura;
            }
        }

        // O painel que é vidro de um chuveiro sai das portas e janelas e entra nas peças.
        private static LeituraDoPavimento SemVidroDeBox(LeituraDoPavimento lido, CancellationToken cancelar)
        {
            var (pavimento, pecas) = VidroDeBox.Separar(lido.Pavimento, lido.Paineis, lido.Pecas, cancelar);
            return new LeituraDoPavimento(pavimento, lido.Vagas, pecas, lido.Paineis);
        }

        private static string PorTipo(IEnumerable<PecaLida> pecas)
        {
            List<string> tipos = pecas.GroupBy(peca => peca.Tipo).OrderBy(iguais => iguais.Key)
                .Select(iguais => $"{iguais.Key} {iguais.Count()}").ToList();
            return tipos.Count == 0 ? "nenhuma peça" : $"peças ({string.Join(", ", tipos)})";
        }

        private static bool SeraLida(FonteDoModelo fonte, PapelDaFonte papel) => PodeSerLida(fonte) && papel != PapelDaFonte.Ignorar;

        private static bool PodeSerLida(FonteDoModelo fonte) => fonte.Carregada && !fonte.EmOpcaoSecundaria;

        /// <summary>A referência de altura da análise é a do projeto, e não a base que o tipo do nível mostra.</summary>
        internal static double CotaMm(Level nivel) => nivel.ProjectElevation * Medida.MmPorPe;

        private static List<(double TopoMm, double AreaM2)> Pisos(FonteDoModelo fonte)
        {
            var pisos = new List<(double, double)>();
            using (var dasCategorias = new ElementMulticategoryFilter(CategoriasDePiso))
            using (var busca = new FilteredElementCollector(fonte.Documento))
                foreach (Element elemento in busca.WhereElementIsNotElementType().WherePasses(dasCategorias))
                {
                    if (!LeituraDeVinculos.NaFase(elemento, fonte.Fase) || ElementoDoModelo.EmOpcaoSecundaria(elemento)) continue;
                    TipoLido? daCategoria = ElementoDoModelo.DaCategoria(elemento, Array.Empty<ElementId>());
                    if (ElementoDoModelo.Tipo(daCategoria, ElementoDoModelo.ClasseIfc(elemento)) != TipoLido.Piso) continue;
                    using (BoundingBoxXYZ caixa = elemento.get_BoundingBox(null))
                    {
                        if (caixa == null) continue;
                        // A área sai nos eixos da fonte: a caixa de um vínculo girado, levada ao projeto, cresceria.
                        Ponto minimo = caixa.Min.EmMm(), maximo = caixa.Max.EmMm();
                        pisos.Add((fonte.ParaHost.OfPoint(caixa.Max).EmMm().Z,
                            (maximo.X - minimo.X) * (maximo.Y - minimo.Y) / Mm2PorM2));
                    }
                }
            return pisos;
        }

        // O percurso pula o vínculo em opção secundária do projeto aberto: quem o conta é o próprio projeto.
        private static void AvisarOpcaoSecundaria(FonteDoModelo fonte, string nome, NotasDaLeitura avisos)
        {
            if (fonte.EmOpcaoSecundaria)
                avisos.Somar($"{nome}: vínculo em opção secundária, não lido. Se ela é a que vale, torne-a primária no modelo de origem.");
            if (fonte.Pai != null) return;
            using (var busca = new FilteredElementCollector(fonte.Documento))
                foreach (Element vinculo in busca.OfClass(typeof(RevitLinkInstance)).Where(ElementoDoModelo.EmOpcaoSecundaria))
                    if (LeituraDeVinculos.NaFase(vinculo, fonte.Fase))
                        avisos.Somar($"{nome}: {LeitorDoPavimento.SoAPrimaria} Vínculos não lidos", vinculo.Id);
        }
    }
}
