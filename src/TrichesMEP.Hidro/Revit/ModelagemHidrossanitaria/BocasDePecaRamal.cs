using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal static partial class MontadorRamal
    {
        private static readonly BuiltInCategory[] CategoriasDePeca =
            { BuiltInCategory.OST_PipeFitting, BuiltInCategory.OST_PlumbingFixtures, BuiltInCategory.OST_PipeAccessory };

        internal static bool PecaElegivel(FamilyInstance peca) =>
            peca?.Category != null && CategoriasDePeca.Contains((BuiltInCategory)peca.Category.Id.IntegerValue) &&
            !peca.Pinned && peca.MEPModel?.ConnectorManager != null;

        private static bool BocaCandidata(Connector boca)
        {
            try
            {
                return boca != null && DestinosDeDescarga.PortaRedonda(boca) && PontaDeSaida(boca) &&
                    Medida.Positivo(boca.Radius) && boca.Origin.Finito();
            }
            catch (Autodesk.Revit.Exceptions.InvalidOperationException ex)
            {
                Log.Info("Traçar Ramal: conector sem geometria disponível. " + ex.Message);
                return false;
            }
        }

        private static bool ClasseGenerica(MEPSystemClassification classe) =>
            classe is MEPSystemClassification.Fitting or MEPSystemClassification.Global or MEPSystemClassification.UndefinedSystemClassification;

        internal static DirecaoFluxoBoca Fluxo(Connector boca)
        {
            try
            {
                return boca.AssignedFlowDirection switch
                {
                    FlowDirectionType.In => DirecaoFluxoBoca.Entrada,
                    FlowDirectionType.Out => DirecaoFluxoBoca.Saida,
                    _ => DirecaoFluxoBoca.Indefinida
                };
            }
            catch (Autodesk.Revit.Exceptions.InvalidOperationException ex)
            {
                // Algumas conexões genéricas não expõem sentido atribuído. Um aparelho com classe específica exige leitura.
                if (ClasseGenerica((MEPSystemClassification)ColetorPecasSanitarias.ClasseTubulacao(boca)))
                    return DirecaoFluxoBoca.Indefinida;
                throw new OrigemRecusada("Não foi possível identificar o sentido da boca. " + ex.Message);
            }
        }

        internal static Connector BocaPreSelecionada(FamilyInstance peca, out PerfilRamal perfil)
        {
            perfil = null;
            if (!PecaElegivel(peca)) return null;
            var catalogo = new CatalogoDeBocas(peca.Document);
            Connector unica = null;
            foreach (Connector boca in Portas(peca))
            {
                if (!BocaCandidata(boca)) continue;
                var candidato = catalogo.Perfil(peca, boca, out _);
                if (candidato == null) continue;
                if (unica != null) { perfil = null; return null; }
                unica = boca;
                perfil = candidato;
            }
            return unica;
        }

        internal static Connector EscolherBoca(FamilyInstance peca, XYZ clique)
        {
            if (!PecaElegivel(peca))
                throw new OrigemRecusada("Selecione uma conexão ou aparelho sem fixação e com conectores de tubulação.");
            // No clique, valide o sistema da boca apontada sem saltar para outra mais distante.
            var candidatas = Portas(peca).Where(BocaCandidata).ToArray();
            if (candidatas.Length == 0) throw new OrigemRecusada("A peça não tem boca circular livre com direção definida em planta.");
            if (candidatas.Length == 1) return candidatas[0];
            if (!clique.Finito()) throw new OrigemRecusada("Clique perto da boca desejada na planta.");
            int? indice = IndiceDaBocaMaisProxima(candidatas.Select(c => DistanciaXY(c.Origin, clique)).ToArray());
            return indice.HasValue ? candidatas[indice.Value] :
                throw new OrigemRecusada("Duas bocas livres estão à mesma distância em planta. Clique mais perto de uma delas.");
        }

        private static double DistanciaXY(XYZ origem, XYZ clique)
        {
            XYZ d = origem - clique;
            return Math.Sqrt(d.X * d.X + d.Y * d.Y);
        }

        private static int? IndiceDaBocaMaisProxima(double[] distanciasPes)
        {
            var ordem = Enumerable.Range(0, distanciasPes.Length).OrderBy(i => distanciasPes[i]).Take(2).ToArray();
            if (ordem.Length == 0 || ordem.Length == 2 && distanciasPes[ordem[1]] - distanciasPes[ordem[0]] <= ToleranciaPes)
                return null;
            return ordem[0];
        }

        internal static PerfilRamal ResolverOrigem(FamilyInstance peca, Connector boca)
        {
            if (!PecaElegivel(peca) || !BocaCandidata(boca) || boca.Owner.Id != peca.Id)
                throw new OrigemRecusada(OrigemMudou);
            return new CatalogoDeBocas(peca.Document).Perfil(peca, boca, out string motivo) ?? throw new OrigemRecusada(motivo);
        }

        private static IEnumerable<PontaLivreRamal> BocasLivres(Document doc, ElementId vistaId, ElementId origemId)
        {
            var catalogo = new CatalogoDeBocas(doc);
            using var filtro = new ElementMulticategoryFilter(CategoriasDePeca);
            using var visiveis = new FilteredElementCollector(doc, vistaId);
            foreach (var peca in visiveis.WherePasses(filtro).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>())
            {
                if (peca.Id == origemId || !PecaElegivel(peca)) continue;
                foreach (Connector boca in Portas(peca))
                    if (BocaCandidata(boca) && catalogo.Destino(peca, boca) is PontaLivreRamal ponta) yield return ponta;
            }
        }

        private static PontaLivreRamal BocaLivre(FamilyInstance peca, Connector boca) =>
            PecaElegivel(peca) && BocaCandidata(boca) && boca.Owner.Id == peca.Id
                ? new CatalogoDeBocas(peca.Document).Destino(peca, boca) : null;

        private static IEnumerable<Pipe> TubosDaPeca(FamilyInstance peca) =>
            Portas(peca).Where(c => DestinosDeDescarga.PortaRedonda(c) && c.IsConnected)
                .SelectMany(VizinhasFisicas).Where(c => c.ConnectorType == ConnectorType.End).Select(c => c.Owner).OfType<Pipe>();

        // As referências do Revit só valem nesta leitura. As bocas visíveis compartilham uma única consulta aos tubos.
        private sealed class CatalogoDeBocas
        {
            private readonly Document _doc;
            private ILookup<int, Pipe> _tubos;
            private PipingSystemType[] _sistemas;
            private readonly Dictionary<(int, MEPSystemClassification), PipingSystemType> _soltas =
                new Dictionary<(int, MEPSystemClassification), PipingSystemType>();
            private readonly Dictionary<(int, double), PipeType> _tipos = new Dictionary<(int, double), PipeType>();

            internal CatalogoDeBocas(Document doc) => _doc = doc;

            private ILookup<int, Pipe> Tubos => _tubos ??=
                new FilteredElementCollector(_doc).OfClass(typeof(Pipe)).Cast<Pipe>().ToLookup(SistemaId);

            internal PontaLivreRamal Destino(FamilyInstance peca, Connector boca)
            {
                try
                {
                    var sistema = SistemaDaBoca(peca, boca);
                    return sistema == null ? null : PontaLivreRamal.DePeca(peca.Id.IntegerValue, boca.Id, boca.Origin.EmMm(),
                        boca.CoordinateSystem.BasisZ.SemUnidade(), Unidades.DnMm(boca), sistema.Id.IntegerValue, Fluxo(boca));
                }
                catch (Exception ex) when (ex is Autodesk.Revit.Exceptions.InvalidOperationException || ex is OrigemRecusada)
                {
                    Log.Info($"Traçar Ramal: boca {peca.Id}:{boca.Id} indisponível para captura. {ex.Message}");
                    return null;
                }
            }

            internal PerfilRamal Perfil(FamilyInstance peca, Connector boca, out string motivo)
            {
                try
                {
                    motivo = "Não foi possível identificar um único sistema de esgoto, águas pluviais ou ventilação para a boca.";
                    var sistema = SistemaDaBoca(peca, boca);
                    if (sistema == null) return null;
                    Fluxo(boca);
                    var tipo = TipoPara(peca, boca, sistema);
                    motivo = $"Nenhum tipo de tubo de referência ou padrão atende ao DN {Numero(Unidades.DnMm(boca))} da boca.";
                    if (tipo == null) return null;
                    var nivel = ColetorLayoutSanitario.NivelDaPeca(peca) ?? _doc.ActiveView?.GenLevel ??
                        _doc.GetElement(Level.GetNearestLevelId(_doc, boca.Origin.Z)) as Level;
                    motivo = "Não foi possível identificar o nível da boca.";
                    if (nivel == null) return null;
                    motivo = null;
                    return new PerfilRamal(sistema, tipo.Id, nivel);
                }
                catch (Exception ex) when (ex is Autodesk.Revit.Exceptions.InvalidOperationException || ex is OrigemRecusada)
                {
                    motivo = "O Revit não conseguiu ler a boca da peça. " + ex.Message;
                    return null;
                }
            }

            private PipingSystemType SistemaDaBoca(FamilyInstance peca, Connector boca)
            {
                // PipeSystemType pode estar indefinido na porta solta. A classe atribuída é da boca, não do aparelho inteiro.
                var classe = (MEPSystemClassification)ColetorPecasSanitarias.ClasseTubulacao(boca);
                bool generica = ClasseGenerica(classe);
                if (!generica && !SistemaSuportado(classe)) return null;
                var existente = DestinosDeDescarga.Sistema(boca);
                if (generica || existente?.SystemClassification == classe)
                    return SistemaSuportado(existente?.SystemClassification) ? existente : null;
                if (boca.MEPSystem != null) return null;

                // Em aparelhos com água e esgoto, só os vizinhos da mesma classificação servem de referência.
                var ligados = TubosDaPeca(peca).Select(LeituraDeTubo.Sistema).Where(s => s?.SystemClassification == classe)
                    .GroupBy(s => s.Id.IntegerValue).Take(2).ToArray();
                if (ligados.Length != 0) return ligados.Length == 1 ? ligados[0].First() : null;
                var chave = (peca.GetTypeId().IntegerValue, classe);
                if (_soltas.TryGetValue(chave, out var sistema)) return sistema;
                return _soltas[chave] = SistemaDaPecaSolta(peca, boca, classe);
            }

            private PipingSystemType SistemaDaPecaSolta(FamilyInstance peca, Connector boca, MEPSystemClassification classe)
            {
                _sistemas ??= new FilteredElementCollector(_doc).OfClass(typeof(PipingSystemType)).Cast<PipingSystemType>().ToArray();
                var candidatos = _sistemas.Where(s => s.SystemClassification == classe).ToArray();
                if (candidatos.Length == 0) return null;
                bool[] usados = candidatos.Select(s => candidatos.Length > 1 && Tubos.Contains(s.Id.IntegerValue)).ToArray();
                if (classe != MEPSystemClassification.Sanitary)
                    return candidatos.Length == 1 ? candidatos[0] : usados.Count(u => u) == 1 ? candidatos[Array.IndexOf(usados, true)] : null;
                var uso = ColetorPecasSanitarias.UsoNaInstancia(peca);
                var aparelho = new PecaSanitaria(peca.Id.IntegerValue, uso, boca.Origin.EmMm(), Unidades.DnMm(boca));
                bool pluvial = ColetorPecasSanitarias.NomeDeSistemaPluvial(ColetorPecasSanitarias.Nome(peca));
                var indice = IndiceSanitario(candidatos.Select(s => s.Name).ToArray(), usados, PlanejadorSanitario.Rede(aparelho), pluvial);
                return indice.HasValue ? candidatos[indice.Value] : null;
            }

            private PipeType TipoPara(FamilyInstance peca, Connector boca, PipingSystemType sistema)
            {
                double dn = Unidades.DnMm(boca);
                var ligado = TubosDaPeca(peca).Where(t => LeituraDeTubo.Sistema(t)?.Id == sistema.Id)
                    .OrderBy(t => t.Id.IntegerValue).Select(t => TipoCompativel(t.GetTypeId(), dn)).FirstOrDefault(t => t != null);
                if (ligado != null) return ligado;
                var tipos = Tubos[sistema.Id.IntegerValue].Where(t => t.Location is LocationCurve).GroupBy(t => t.GetTypeId())
                    .Where(g => TipoCompativel(g.Key, dn) != null).ToArray();
                if (tipos.Length == 0) return TipoCompativel(_doc.GetDefaultElementTypeId(ElementTypeGroup.PipeType), dn);
                if (tipos.Length == 1) return TipoCompativel(tipos[0].Key, dn);
                var ponto = boca.Origin;
                var proximo = tipos.SelectMany(g => g).OrderBy(t => ((LocationCurve)t.Location).Curve.Distance(ponto))
                    .ThenBy(t => t.Id.IntegerValue).First();
                return TipoCompativel(proximo.GetTypeId(), dn);
            }

            private PipeType TipoCompativel(ElementId id, double dn)
            {
                var chave = (id.IntegerValue, dn);
                if (_tipos.TryGetValue(chave, out var tipo)) return tipo;
                tipo = _doc.GetElement(id) as PipeType;
                return _tipos[chave] = tipo != null && TiposDeTuboDaPrevia.SegmentoAceita(tipo, dn, TracadoRamal.ToleranciaDeDnMm)
                    ? tipo : null;
            }
        }

        private static int? IndiceSanitario(string[] nomes, bool[] usados, TipoTrechoSanitario rede, bool pluvial)
        {
            var compativeis = Enumerable.Range(0, nomes.Length).Select(i => (Indice: i,
                Rede: TiposDeTuboDaPrevia.RedeDoSistema(MEPSystemClassification.Sanitary, nomes[i])))
                .Where(s => pluvial ? ColetorPecasSanitarias.NomeDeSistemaPluvial(nomes[s.Indice])
                    : s.Rede == rede || s.Rede == TipoTrechoSanitario.Esgoto);
            var melhores = compativeis.GroupBy(s => (usados[s.Indice], s.Rede == rede))
                .OrderByDescending(g => g.Key).FirstOrDefault();
            return melhores?.Count() == 1 ? melhores.First().Indice : (int?)null;
        }
    }
}
