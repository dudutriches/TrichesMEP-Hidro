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
    /// <summary>Uma leitura em andamento: o que cada pavimento tem e o que ficou por conferir em cada fonte.</summary>
    internal sealed class LeitorDoPavimento : IDisposable
    {
        private const double SemLimitePes = 1e6;
        private const double EspessuraDoForroMm = 50; // do forro sem espessura
        private const double PeitorilMm = 100; // a parede que acaba pouco abaixo da janela ainda é a dela
        private const double PertoDoVaoMm = 1000; // mais longe que isto, a parede não tem este vão e só gastaria tempo
        private const string SeForObstaculo = "Se ele é obstáculo, marque a área dele em Sem shaft e sem tubo.";
        internal const string SoAPrimaria =
            "a análise lê só a opção primária. Se a secundária é a que vale, torne-a primária no modelo de origem.";

        private readonly List<PavimentoEmLeitura> _pavimentos;
        private readonly CancellationToken _cancelar;
        private readonly Options _opcoes = new Options { DetailLevel = ViewDetailLevel.Fine };
        private readonly LeitorDePecas _pecas = new LeitorDePecas();
        private readonly List<(Origem Origem, Element Elemento, IReadOnlyList<PavimentoEmLeitura> Onde)> _vaos =
            new List<(Origem, Element, IReadOnlyList<PavimentoEmLeitura>)>();
        private readonly List<(string Fonte, ElementId Id, PecaLida Peca)> _ignoradas = new List<(string, ElementId, PecaLida)>();
        // Os pavimentos do elemento em leitura, para as notas dele. Nulo antes de a caixa dizer quais são: aí a nota vale para todos.
        private List<int> _tocados;

        /// <param name="pavimentos">Um ou mais.</param>
        internal LeitorDoPavimento(IEnumerable<(double NivelMm, double AcimaMm)> pavimentos, CancellationToken cancelar)
        {
            _pavimentos = pavimentos.Select(cotas => new PavimentoEmLeitura(cotas.NivelMm, cotas.AcimaMm)).ToList();
            _cancelar = cancelar;
        }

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
            /// <summary>Como a referência de cada peça o traz: nulo no projeto aberto.</summary>
            internal string Vinculo => Fonte.Pai == null ? null : Nome;
            internal ICollection<ElementId> PaineisDeCortina { get; }
        }

        /// <summary>O que cruza a faixa dos pavimentos, menos as portas e janelas, que ficam para <see cref="LerVaos"/>.</summary>
        internal void Ler(FonteDoModelo fonte, PapelDaFonte papel, string nome)
        {
            if (fonte.FaseIncerta)
                Pendencias.Somar($"{nome}: fase não identificada, e os elementos de todas as fases foram lidos. Mapeie a fase da vista " +
                    "nas propriedades de tipo do vínculo e analise de novo.");
            ConferirConjuntosDeTrabalho(fonte.Documento, nome);
            var origem = new Origem(fonte, papel, nome, ElementoDoModelo.PaineisDeCortina(fonte.Documento));
            foreach (Element elemento in NaFaixa(fonte, papel)) Tentar(origem, elemento, LerElemento);
        }

        /// <summary>As louças da fonte em Ignorar. Nenhuma entra na análise: servem ao aviso do que só ela tem.</summary>
        internal void VerLoucas(FonteDoModelo fonte, string nome)
        {
            var origem = new Origem(fonte, PapelDaFonte.Arq, nome, Array.Empty<ElementId>());
            var pecas = new LeitorDePecas();
            foreach (Element elemento in NaFaixa(fonte, PapelDaFonte.Ignorar))
            {
                _cancelar.ThrowIfCancellationRequested();
                try { VerLouca(origem, elemento, pecas); }
                catch (Exception ex) when (VigasDaPrevia.FalhaGeometrica(ex)) { Registrar(origem, elemento, ex); }
            }
        }

        private void VerLouca(Origem origem, Element elemento, LeitorDePecas pecas)
        {
            if (!LeituraDeVinculos.NaFase(elemento, origem.Fonte.Fase) || ElementoDoModelo.EhShaft(elemento) ||
                ElementoDoModelo.EmOpcaoSecundaria(elemento)) return;
            TipoDePeca tipo = pecas.Reconhecer(elemento, origem.Papel,
                ElementoDoModelo.DaCategoria(elemento, origem.PaineisDeCortina), ElementoDoModelo.ClasseIfc(elemento));
            if (tipo != TipoDePeca.Nenhuma &&
                pecas.Ler(elemento, tipo, PartesOuCaixa(origem, elemento), origem.Vinculo, origem.Fonte.ParaHost))
                _ignoradas.Add((origem.Nome, elemento.Id, pecas.Lidas.Last()));
        }

        private IEnumerable<Element> NaFaixa(FonteDoModelo fonte, PapelDaFonte papel)
        {
            using (Outline faixa = Faixa(fonte.ParaHost.Inverse))
            using (var naFaixa = new BoundingBoxIntersectsFilter(faixa))
            using (var dasCategorias = new ElementMulticategoryFilter(ElementoDoModelo.Categorias(papel)))
            using (var busca = new FilteredElementCollector(fonte.Documento))
                foreach (Element elemento in busca.WhereElementIsNotElementType().WherePasses(dasCategorias).WherePasses(naFaixa))
                {
                    ElementosVistos++;
                    yield return elemento;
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
            // As de cada pavimento: a janela que passa por dois andares é medida, em cada um, na parede dele.
            Dictionary<PavimentoEmLeitura, List<Prisma>> paredes = _pavimentos.ToDictionary(pavimento => pavimento,
                pavimento => pavimento.Prismas.Where(prisma => prisma.Categoria is CategoriaDoPrisma.ParedeLeve or
                    CategoriaDoPrisma.ParedeEstrutural).ToList());
            foreach (var (origem, elemento, onde) in _vaos) Tentar(origem, elemento, (o, e) => LerVao(o, e, onde, paredes));
        }

        /// <summary>Os pavimentos, na ordem pedida, com tudo o que foi lido.</summary>
        internal IReadOnlyList<LeituraDoPavimento> Concluir() => _pavimentos.Select((pavimento, posicao) =>
        {
            _cancelar.ThrowIfCancellationRequested();
            LeituraDoPavimento lido = pavimento.Concluir(_pecas.Lidas);
            var faltam = RegrasDaLeitura.LoucasQueFaltam(
                PecaLida.DoPavimento(_ignoradas.Select(i => i.Peca), pavimento.NivelMm, pavimento.AcimaMm), lido.Pecas);
            foreach (var (fonte, id, _) in _ignoradas.Where(i => faltam.Contains(i.Peca)))
                Avisos.Somar(RegrasDaLeitura.LoucasEmIgnorar(fonte), id, new[] { posicao });
            return lido;
        }).ToList();

        // Do mais baixo ao mais alto dos pavimentos, para a posição da fonte. Vão os oito cantos, porque a caixa do filtro não gira.
        private Outline Faixa(Transform paraFonte)
        {
            double dePes = _pavimentos.Min(pavimento => pavimento.DeMm) / Medida.MmPorPe;
            double atePes = _pavimentos.Max(pavimento => pavimento.AteMm) / Medida.MmPorPe;
            XYZ[] cantos = VigasDaPrevia.Cantos(new XYZ(-SemLimitePes, -SemLimitePes, dePes),
                new XYZ(SemLimitePes, SemLimitePes, atePes)).Select(paraFonte.OfPoint).ToArray();
            return new Outline(VigasDaPrevia.Minimo(cantos), VigasDaPrevia.Maximo(cantos));
        }

        // Os pavimentos que a caixa do elemento toca. O que a busca devolve sem ter caixa vai para todos.
        private IReadOnlyList<PavimentoEmLeitura> Onde(Origem origem, Element elemento)
        {
            using (BoundingBoxXYZ caixa = elemento.get_BoundingBox(null))
            {
                if (caixa == null) return _pavimentos;
                List<double> cotasMm = VigasDaPrevia.Cantos(caixa.Min, caixa.Max)
                    .Select(canto => origem.Fonte.ParaHost.OfPoint(canto).EmMm().Z).ToList();
                double fundoMm = cotasMm.Min(), topoMm = cotasMm.Max();
                return _pavimentos.Where(pavimento => pavimento.Toca(fundoMm, topoMm)).ToList();
            }
        }

        private List<int> Posicoes(IReadOnlyList<PavimentoEmLeitura> onde) =>
            onde.Select(pavimento => _pavimentos.IndexOf(pavimento)).ToList();

        /// <summary>O elemento que o Revit ou o Core recusa vira pendência, e a leitura continua.</summary>
        private void Tentar(Origem origem, Element elemento, Action<Origem, Element> ler)
        {
            _cancelar.ThrowIfCancellationRequested();
            _tocados = null;
            try { ler(origem, elemento); }
            catch (Exception ex) when (VigasDaPrevia.FalhaGeometrica(ex))
            {
                Pendencias.Somar($"{origem.Nome}: elemento {elemento.Id} não lido. {SeForObstaculo}", null, _tocados);
                Registrar(origem, elemento, ex);
            }
        }

        private static void Registrar(Origem origem, Element elemento, Exception falha)
        {
            string motivo = TextoDeShafts.PrimeiraLinha(falha);
            // A do Core traz a referência do elemento, com o nome do vínculo, que o log não leva.
            Log.Info($"Analisar Shafts: elemento {elemento.Id} não lido: " + motivo.Replace($" ({origem.Nome})", ""));
        }

        private void LerElemento(Origem origem, Element elemento)
        {
            if (!LeituraDeVinculos.NaFase(elemento, origem.Fonte.Fase) || ElementoDoModelo.EhShaft(elemento)) return;
            TipoLido? daCategoria = ElementoDoModelo.DaCategoria(elemento, origem.PaineisDeCortina);
            string classe = ElementoDoModelo.ClasseIfc(elemento);
            TipoLido? tipo = ElementoDoModelo.Tipo(daCategoria, classe);
            // Na estrutura, o modelo genérico é obstáculo com qualquer nome. Fora dela, a vaga continua vaga: "Vaga box 12" não é vidro.
            if (tipo == TipoLido.Generico && origem.Papel != PapelDaFonte.Est && ElementoDoModelo.TemNomeDeVaga(elemento))
                daCategoria = tipo = TipoLido.Vaga;
            TipoDePeca peca = _pecas.Reconhecer(elemento, origem.Papel, daCategoria, classe);
            bool ehPeca = peca != TipoDePeca.Nenhuma;

            string naoLido = tipo.HasValue ? RegrasDaLeitura.NaoLido(origem.Papel, tipo.Value) : null;
            bool ehVaga = tipo == TipoLido.Vaga && origem.Papel != PapelDaFonte.Est;
            bool ehLido = tipo.HasValue && RegrasDaLeitura.Le(origem.Papel, tipo.Value);
            if (!ehPeca && naoLido == null && !ehVaga && !ehLido) return;
            IReadOnlyList<PavimentoEmLeitura> onde = Onde(origem, elemento);
            if (onde.Count == 0) return;
            _tocados = Posicoes(onde);

            if (ElementoDoModelo.EmOpcaoSecundaria(elemento))
                Avisos.Somar($"{origem.Nome}: {SoAPrimaria} Elementos não lidos", elemento.Id, _tocados);
            else if (ehPeca) LerPeca(origem, elemento, peca);
            else if (naoLido != null) Avisos.Somar($"{origem.Nome}: {naoLido}", elemento.Id, _tocados);
            else if (ehVaga) LerVaga(origem, elemento, onde);
            else if (tipo == TipoLido.Vao) _vaos.Add((origem, elemento, onde));
            else LerCorpo(origem, elemento, tipo.Value, onde);
        }

        // Nem a falha vira pendência: a peça não é obstáculo da rota.
        private void LerPeca(Origem origem, Element elemento, TipoDePeca tipo)
        {
            bool lida = false;
            try { lida = _pecas.Ler(elemento, tipo, PartesOuCaixa(origem, elemento), origem.Vinculo, origem.Fonte.ParaHost); }
            catch (Exception ex) when (VigasDaPrevia.FalhaGeometrica(ex)) { Registrar(origem, elemento, ex); }
            if (!lida && !ElementoDoModelo.PodeNaoTerCorpo(elemento))
                Avisos.Somar($"{origem.Nome}: peças sem geometria, não lidas", elemento.Id, _tocados);
        }

        private void LerCorpo(Origem origem, Element elemento, TipoLido tipo, IReadOnlyList<PavimentoEmLeitura> onde)
        {
            bool escada = tipo == TipoLido.Escada;
            IReadOnlyList<Bloco> blocos =
                Blocos(origem, elemento, escada ? PrismaDoElemento.PelaEnvoltoria : PrismaDoElemento.PelasFaces);
            if (blocos.Count == 0) { SemGeometria(origem, elemento); return; }
            // O lance é um bloco só. A escada inteira, a nativa ou a do IFC, fica em partes: em volta de todas, a envoltória
            // cobriria o poço.
            if (escada && !ElementoDoModelo.PodeNaoTerCorpo(elemento)) blocos = new[] { PrismaDoElemento.Juntar(blocos) };
            if (tipo == TipoLido.Parede) blocos = PrismaDoElemento.JuntarCamadas(blocos);
            bool precisaDizer = origem.Papel == PapelDaFonte.ArqEEst && (tipo == TipoLido.Piso || tipo == TipoLido.Parede);
            bool? estrutural = precisaDizer ? ElementoDoModelo.Estrutural(elemento, tipo) : null;
            double espessuraMm = blocos.Max(bloco => bloco.TopoMm) - blocos.Min(bloco => bloco.FundoMm);
            List<Prisma> prismas =
                Prismas(origem, elemento, RegrasDaLeitura.Categorias(origem.Papel, tipo, estrutural, espessuraMm), blocos);
            foreach (PavimentoEmLeitura pavimento in onde) pavimento.Prismas.AddRange(prismas);
            if (tipo == TipoLido.Generico)
                Pendencias.Somar($"{origem.Nome}: modelos genéricos sem classe IFC conhecida, lidos como obstáculo. Se algum é laje, " +
                    "viga, pilar ou parede, dê a ele a classe IFC certa no modelo de origem. Lidos assim", elemento.Id, _tocados);
            // O piso que não diz fica para a análise: só ela sabe se alguma laje o cobre.
            if (tipo == TipoLido.Parede && precisaDizer && estrutural == null)
                Pendencias.Somar($"{origem.Nome}: paredes que não dizem se são estruturais, lidas como leves. Marque as estruturais no " +
                    "modelo de origem. Sem essa informação", elemento.Id, _tocados);
            if (!escada && blocos.Any(bloco => bloco.Aproximado))
                Avisos.Somar($"{origem.Nome}: elementos inclinados ou curvos, lidos por aproximação. Confira o shaft e a rota perto " +
                    "deles. Lidos assim", elemento.Id, _tocados);
        }

        private void LerVao(Origem origem, Element elemento, IReadOnlyList<PavimentoEmLeitura> onde,
            IReadOnlyDictionary<PavimentoEmLeitura, List<Prisma>> paredes)
        {
            _tocados = Posicoes(onde);
            IReadOnlyList<Bloco> partes = PartesOuCaixa(origem, elemento);
            if (partes.Count == 0) { SemGeometria(origem, elemento); return; }
            Bloco inteiro = PrismaDoElemento.Juntar(partes);
            List<IReadOnlyList<Ponto>> contornos = partes.Select(parte => parte.Regiao.Contorno).ToList();
            bool ehPainel = ElementoDoModelo.EhPainel(elemento);
            foreach (PavimentoEmLeitura pavimento in onde)
            {
                IEnumerable<RegiaoEmPlanta> daqui = paredes[pavimento].Where(parede =>
                    parede.FundoMm < inteiro.TopoMm && parede.TopoMm > inteiro.FundoMm - PeitorilMm &&
                    inteiro.Regiao.Contorno.Any(canto => parede.Regiao.Cobre(canto, PertoDoVaoMm))).Select(parede => parede.Regiao);
                RegiaoEmPlanta vao = ContornosEmPlanta.Vao(contornos, daqui);
                Prisma prisma = Prismas(origem, elemento, new[] { CategoriaDoPrisma.PortaOuJanela },
                    new[] { new Bloco(vao, inteiro.FundoMm, inteiro.TopoMm, false) }).Single();
                pavimento.Prismas.Add(prisma);
                if (ehPainel) pavimento.Paineis.Add(prisma.Referencia);
            }
        }

        private void LerVaga(Origem origem, Element elemento, IReadOnlyList<PavimentoEmLeitura> onde)
        {
            IReadOnlyList<Bloco> partes = PartesOuCaixa(origem, elemento);
            if (partes.Count == 0) { SemGeometria(origem, elemento); return; }
            List<IReadOnlyList<Ponto>> noFundo = partes.Select(parte => parte.NoFundo()).ToList();
            foreach (PavimentoEmLeitura pavimento in onde)
                // Nula na placa e na vaga de outro pavimento.
                if (RegrasDaLeitura.AreaDaVaga(noFundo, pavimento.NivelMm) is RegiaoEmPlanta vaga) pavimento.Vagas.Add(vaga);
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
            Pendencias.Somar($"{origem.Nome}: elemento {elemento.Id} sem geometria. {SeForObstaculo}", null, _tocados);
        }

        /// <summary>Todos os do elemento. Quando o Core recusa um, não sai nenhum.</summary>
        private static List<Prisma> Prismas(Origem origem, Element elemento, IReadOnlyList<CategoriaDoPrisma> categorias,
            IReadOnlyList<Bloco> blocos)
        {
            var prismas = new List<Prisma>();
            foreach (CategoriaDoPrisma categoria in categorias)
                foreach (Bloco bloco in blocos)
                {
                    string referencia =
                        RegrasDaLeitura.Referencia(categoria, elemento.Id.ToString(), prismas.Count + 1, origem.Vinculo);
                    double topoMm = categoria == CategoriaDoPrisma.Forro
                        ? Math.Max(bloco.TopoMm, bloco.FundoMm + EspessuraDoForroMm) : bloco.TopoMm;
                    prismas.Add(new Prisma(referencia, categoria, bloco.Regiao, bloco.FundoMm, topoMm));
                }
            return prismas;
        }
    }
}
