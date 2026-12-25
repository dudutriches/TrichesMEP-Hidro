using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.Shafts;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.Shafts
{
    /// <summary>Uma leitura em andamento: os prismas, as vagas e o que ficou por conferir em cada fonte.</summary>
    internal sealed class LeitorDoPavimento : IDisposable
    {
        private const double FaixaMm = 600; // abaixo do nível e acima do nível de cima
        private const double SemLimitePes = 1e6;
        private const double EspessuraDoForroMm = 50; // do forro sem espessura
        private const double PeitorilMm = 100; // a parede que acaba pouco abaixo da janela ainda é a dela
        private const double PertoDoVaoMm = 1000; // mais longe que isto, a parede não tem este vão e só gastaria tempo
        private const string SeForObstaculo = "Se ele é obstáculo, marque a área dele em Sem shaft e sem tubo.";
        internal const string SoAPrimaria =
            "a análise lê só a opção primária. Se a secundária é a que vale, torne-a primária no modelo de origem.";

        private readonly double _nivelMm, _acimaMm;
        private readonly CancellationToken _cancelar;
        private readonly Options _opcoes = new Options { DetailLevel = ViewDetailLevel.Fine };
        private readonly List<Prisma> _prismas = new List<Prisma>();
        private readonly List<RegiaoEmPlanta> _vagas = new List<RegiaoEmPlanta>();
        private readonly List<(Origem Origem, Element Elemento)> _vaos = new List<(Origem, Element)>();

        internal LeitorDoPavimento(double nivelMm, double acimaMm, CancellationToken cancelar)
        {
            _nivelMm = nivelMm; _acimaMm = acimaMm; _cancelar = cancelar;
        }

        internal IReadOnlyList<Prisma> Prismas => _prismas;
        internal IReadOnlyList<RegiaoEmPlanta> Vagas => _vagas;
        internal NotasDaLeitura Pendencias { get; } = new NotasDaLeitura();
        internal NotasDaLeitura Avisos { get; } = new NotasDaLeitura();
        internal int ElementosVistos { get; private set; }

        public void Dispose() => _opcoes.Dispose();

        /// <summary>A fonte do elemento, com o que vale para todos os dela.</summary>
        private sealed class Origem
        {
            internal Origem(FonteDoModelo fonte, PapelDaFonte papel, string nome, ICollection<ElementId> paineisDeCortina)
            {
                Fonte = fonte; Papel = papel; Nome = nome; PaineisDeCortina = paineisDeCortina;
            }

            internal FonteDoModelo Fonte { get; }
            internal PapelDaFonte Papel { get; }
            internal string Nome { get; }
            internal ICollection<ElementId> PaineisDeCortina { get; }
        }

        /// <summary>O que cruza a faixa do pavimento, menos as portas e janelas, que ficam para <see cref="LerVaos"/>.</summary>
        internal void Ler(FonteDoModelo fonte, PapelDaFonte papel, string nome)
        {
            if (fonte.FaseIncerta)
                Pendencias.Somar($"{nome}: fase não identificada, e os elementos de todas as fases foram lidos. Mapeie a fase da vista " +
                    "nas propriedades de tipo do vínculo e analise de novo.");
            ConferirConjuntosDeTrabalho(fonte.Documento, nome);
            using (Outline faixa = Faixa(fonte.ParaHost.Inverse))
            using (var naFaixa = new BoundingBoxIntersectsFilter(faixa))
            using (var dasCategorias = new ElementMulticategoryFilter(ElementoDoModelo.TipoPelaCategoria.Keys.ToList()))
            using (var busca = new FilteredElementCollector(fonte.Documento))
            {
                var origem = new Origem(fonte, papel, nome, ElementoDoModelo.PaineisDeCortina(fonte.Documento));
                foreach (Element elemento in busca.WhereElementIsNotElementType().WherePasses(dasCategorias).WherePasses(naFaixa))
                {
                    ElementosVistos++;
                    Tentar(origem, elemento, LerElemento);
                }
            }
        }

        // O Revit não expande o que está em conjunto de trabalho fechado, e a busca pode não o devolver.
        private void ConferirConjuntosDeTrabalho(Document documento, string nome)
        {
            if (!documento.IsWorkshared) return;
            using (var conjuntos = new FilteredWorksetCollector(documento))
            {
                int fechados = conjuntos.OfKind(WorksetKind.UserWorkset).Count(conjunto => !conjunto.IsOpen);
                if (fechados > 0)
                    Pendencias.Somar($"{nome}: conjuntos de trabalho fechados, {fechados}. O que está neles pode não ter sido lido: " +
                        "abra-os no Revit e analise de novo.");
            }
        }

        /// <summary>As portas e janelas de todas as fontes, depois das paredes: a parede de uma pode estar em outra.</summary>
        internal void LerVaos()
        {
            List<Prisma> paredes = _prismas.Where(p => p.Categoria == CategoriaDoPrisma.ParedeLeve ||
                p.Categoria == CategoriaDoPrisma.ParedeEstrutural).ToList();
            foreach (var (origem, elemento) in _vaos) Tentar(origem, elemento, (o, e) => LerVao(o, e, paredes));
        }

        // Do pavimento para a posição da fonte. Vão os oito cantos, porque a caixa do filtro não gira.
        private Outline Faixa(Transform paraFonte)
        {
            XYZ[] cantos = VigasDaPrevia.Cantos(new XYZ(-SemLimitePes, -SemLimitePes, (_nivelMm - FaixaMm) / Medida.MmPorPe),
                new XYZ(SemLimitePes, SemLimitePes, (_acimaMm + FaixaMm) / Medida.MmPorPe)).Select(paraFonte.OfPoint).ToArray();
            return new Outline(VigasDaPrevia.Minimo(cantos), VigasDaPrevia.Maximo(cantos));
        }

        /// <summary>O elemento que o Revit ou o Core recusa vira pendência, e a leitura continua.</summary>
        private void Tentar(Origem origem, Element elemento, Action<Origem, Element> ler)
        {
            _cancelar.ThrowIfCancellationRequested();
            try { ler(origem, elemento); }
            catch (Exception ex) when (VigasDaPrevia.FalhaGeometrica(ex))
            {
                Pendencias.Somar($"{origem.Nome}: elemento {elemento.Id} não lido. {SeForObstaculo}");
                string motivo = ex.Message.Split('\r', '\n')[0]; // a segunda linha é o nome do parâmetro, que o .NET acrescenta
                // A do Core traz a referência do elemento, com o nome do vínculo, que o log não leva.
                Log.Info($"Analisar Shafts: elemento {elemento.Id} não lido: " + motivo.Replace($" ({origem.Nome})", ""));
            }
        }

        private void LerElemento(Origem origem, Element elemento)
        {
            if (!LeituraDeVinculos.NaFase(elemento, origem.Fonte.Fase) || ElementoDoModelo.EhShaft(elemento)) return;
            if (!(ElementoDoModelo.Tipo(elemento, origem.PaineisDeCortina) is TipoLido tipo)) return;
            // Na estrutura, o modelo genérico é obstáculo com qualquer nome.
            if (tipo == TipoLido.Generico && origem.Papel != PapelDaFonte.Est && ElementoDoModelo.TemNomeDeVaga(elemento))
                tipo = TipoLido.Vaga;

            string naoLido = RegrasDaLeitura.NaoLido(origem.Papel, tipo);
            bool ehVaga = tipo == TipoLido.Vaga && origem.Papel != PapelDaFonte.Est;
            if (naoLido == null && !ehVaga && !RegrasDaLeitura.Le(origem.Papel, tipo)) return;

            if (ElementoDoModelo.EmOpcaoSecundaria(elemento))
                Avisos.Somar($"{origem.Nome}: {SoAPrimaria} Elementos não lidos", elemento.Id);
            else if (naoLido != null) Avisos.Somar($"{origem.Nome}: {naoLido}", elemento.Id);
            else if (ehVaga) LerVaga(origem, elemento);
            else if (tipo == TipoLido.Vao) _vaos.Add((origem, elemento));
            else LerCorpo(origem, elemento, tipo);
        }

        private void LerCorpo(Origem origem, Element elemento, TipoLido tipo)
        {
            bool escada = tipo == TipoLido.Escada;
            IReadOnlyList<Bloco> blocos =
                Blocos(origem, elemento, escada ? PrismaDoElemento.PelaEnvoltoria : PrismaDoElemento.PelasFaces);
            if (blocos.Count == 0) { SemGeometria(origem, elemento); return; }
            // O lance é um bloco só. A escada inteira, a nativa ou a do IFC, fica em partes: em volta de todas, a envoltória
            // cobriria o poço.
            if (escada && !ElementoDoModelo.PodeNaoTerCorpo(elemento)) blocos = new[] { PrismaDoElemento.Juntar(blocos) };
            bool precisaDizer = origem.Papel == PapelDaFonte.ArqEEst && (tipo == TipoLido.Piso || tipo == TipoLido.Parede);
            bool? estrutural = precisaDizer ? ElementoDoModelo.Estrutural(elemento, tipo) : null;
            double espessuraMm = blocos.Max(bloco => bloco.TopoMm) - blocos.Min(bloco => bloco.FundoMm);
            Guardar(origem, elemento, RegrasDaLeitura.Categorias(origem.Papel, tipo, estrutural, espessuraMm), blocos);
            if (tipo == TipoLido.Generico)
                Pendencias.Somar($"{origem.Nome}: modelos genéricos sem classe IFC conhecida, lidos como obstáculo. Se algum é laje, " +
                    "viga, pilar ou parede, dê a ele a classe IFC certa no modelo de origem. Lidos assim", elemento.Id);
            // O piso que não diz fica para a análise: só ela sabe se alguma laje o cobre.
            if (tipo == TipoLido.Parede && precisaDizer && estrutural == null)
                Pendencias.Somar($"{origem.Nome}: paredes que não dizem se são estruturais, lidas como leves. Marque as estruturais no " +
                    "modelo de origem. Sem essa informação", elemento.Id);
            if (!escada && blocos.Any(bloco => bloco.Aproximado))
                Avisos.Somar($"{origem.Nome}: elementos inclinados ou curvos, lidos por aproximação. Confira o shaft e a rota perto " +
                    "deles. Lidos assim", elemento.Id);
        }

        private void LerVao(Origem origem, Element elemento, IReadOnlyList<Prisma> paredes)
        {
            IReadOnlyList<Bloco> partes = PartesOuCaixa(origem, elemento);
            if (partes.Count == 0) { SemGeometria(origem, elemento); return; }
            Bloco inteiro = PrismaDoElemento.Juntar(partes);
            IEnumerable<RegiaoEmPlanta> daqui = paredes.Where(parede =>
                parede.FundoMm < inteiro.TopoMm && parede.TopoMm > inteiro.FundoMm - PeitorilMm &&
                inteiro.Regiao.Contorno.Any(canto => parede.Regiao.Cobre(canto, PertoDoVaoMm))).Select(parede => parede.Regiao);
            RegiaoEmPlanta vao = ContornosEmPlanta.Vao(partes.Select(parte => parte.Regiao.Contorno).ToList(), daqui);
            Guardar(origem, elemento, new[] { CategoriaDoPrisma.PortaOuJanela },
                new[] { new Bloco(vao, inteiro.FundoMm, inteiro.TopoMm, false) });
        }

        private void LerVaga(Origem origem, Element elemento)
        {
            IReadOnlyList<Bloco> partes = PartesOuCaixa(origem, elemento);
            if (partes.Count == 0) { SemGeometria(origem, elemento); return; }
            RegiaoEmPlanta vaga = RegrasDaLeitura.AreaDaVaga(partes.Select(parte => parte.NoFundo()).ToList(), _nivelMm);
            if (vaga != null) _vagas.Add(vaga); // nula na placa e na vaga de outro pavimento
        }

        /// <summary>Um bloco por sólido ou, sem nenhum, o da caixa, como na porta sem corpo e na vaga feita só de linhas.
        /// </summary>
        private IReadOnlyList<Bloco> PartesOuCaixa(Origem origem, Element elemento)
        {
            IReadOnlyList<Bloco> partes = Blocos(origem, elemento, PrismaDoElemento.PelaEnvoltoria);
            // A caixa de uma parede cortina em diagonal cobriria a sala.
            return partes.Count > 0 || ElementoDoModelo.PodeNaoTerCorpo(elemento) ? partes
                : PrismaDoElemento.PelaCaixa(elemento, origem.Fonte.ParaHost);
        }

        // A geometria sai da memória a cada elemento: há vínculo com mais de cem mil peças.
        private IReadOnlyList<Bloco> Blocos(Origem origem, Element elemento,
            Func<GeometryElement, Transform, IReadOnlyList<Bloco>> tirar)
        {
            using (GeometryElement geometria = elemento.get_Geometry(_opcoes)) return tirar(geometria, origem.Fonte.ParaHost);
        }

        private void SemGeometria(Origem origem, Element elemento)
        {
            if (ElementoDoModelo.PodeNaoTerCorpo(elemento)) return;
            Pendencias.Somar($"{origem.Nome}: elemento {elemento.Id} sem geometria. {SeForObstaculo}");
        }

        /// <summary>Entram todos os prismas do elemento ou, quando um é recusado, nenhum.</summary>
        private void Guardar(Origem origem, Element elemento, IReadOnlyList<CategoriaDoPrisma> categorias,
            IReadOnlyList<Bloco> blocos)
        {
            string vinculo = origem.Fonte.Pai == null ? null : origem.Nome;
            var prismas = new List<Prisma>();
            foreach (CategoriaDoPrisma categoria in categorias)
                foreach (Bloco bloco in blocos)
                {
                    string referencia = RegrasDaLeitura.Referencia(categoria, elemento.Id.ToString(), prismas.Count + 1, vinculo);
                    double topoMm = categoria == CategoriaDoPrisma.Forro
                        ? Math.Max(bloco.TopoMm, bloco.FundoMm + EspessuraDoForroMm) : bloco.TopoMm;
                    prismas.Add(new Prisma(referencia, categoria, bloco.Regiao, bloco.FundoMm, topoMm));
                }
            _prismas.AddRange(prismas);
        }
    }
}
