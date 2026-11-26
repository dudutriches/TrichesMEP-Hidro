using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal static class DestinosVentilacao
    {
        internal static IReadOnlyList<AlternativaSanitaria> NoModelo(Document doc, IReadOnlyList<PecaSanitaria> pecas)
            => Ventilar(doc, pecas.Select(p => p.Id), PlanejadorSanitario.Gerar(pecas)).SelectMany(redes => redes).ToArray();

        internal static IReadOnlyList<ImplantacaoSanitaria> NoModelo(Document doc, IReadOnlyList<PecaSanitaria> pecas,
            ContextoImplantacao contexto)
        {
            var cenarios = GeradorImplantacoes.Gerar(pecas, contexto);
            var redes = Ventilar(doc, pecas.Select(p => p.Id), cenarios.Select(c => c.Rede).ToList());
            return GeradorImplantacoes.OrdenarParaPrevia(cenarios.SelectMany((c, i) => redes[i].Select(c.ComRede)));
        }

        private static IReadOnlyList<IReadOnlyList<AlternativaSanitaria>> Ventilar(Document doc, IEnumerable<int> ids,
            IReadOnlyList<AlternativaSanitaria> alternativas)
        {
            var elementos = ids.Select(id => doc.GetElement(new ElementId(id))).ToList();
            var opcoes = elementos.Where(e => e.DesignOption != null).Select(e => e.DesignOption.Id.IntegerValue).Distinct().ToArray();
            if (opcoes.Length > 1) throw new ArgumentException("Selecione peças da mesma opção de projeto.");
            ElementId fase = doc.ActiveView?.get_Parameter(BuiltInParameter.VIEW_PHASE)?.AsElementId();
            bool ExisteNaFase(Element e)
            {
                if (fase == null || fase == ElementId.InvalidElementId || !e.HasPhases()) return true;
                var estado = e.GetPhaseStatus(fase);
                return estado == ElementOnPhaseStatus.New || estado == ElementOnPhaseStatus.Existing;
            }
            if (elementos.Any(e => !ExisteNaFase(e))) throw new ArgumentException("Há peças fora da fase da vista ativa.");
            var niveis = elementos.OfType<FamilyInstance>().Select(e => e.LevelId).Where(id => id != ElementId.InvalidElementId).Distinct().ToList();
            if (niveis.Count > 1) throw new ArgumentException("Selecione para cada configuração as peças de um mesmo pavimento.");
            var caixas = elementos.Select(e => e.get_BoundingBox(null)).ToList();
            double? cota = caixas.All(c => c != null) ? (double?)(caixas.Max(c => c.Max.Z) * Medida.MmPorPe) : null;
            var terminais = alternativas.SelectMany(a => a.Trechos).Where(t => t.Tipo == TipoTrechoSanitario.Ventilacao)
                .Select(t => t.FimMm).ToList();
            if (terminais.Count == 0) return alternativas.Select(a => (IReadOnlyList<AlternativaSanitaria>)new[] { a }).ToArray();
            double alcance = EncaminhamentoVentilacao.AlcanceMm;
            var minimo = new Ponto(terminais.Min(p => p.X) - alcance, terminais.Min(p => p.Y) - alcance, terminais.Min(p => p.Z) - alcance);
            var maximo = new Ponto(terminais.Max(p => p.X) + alcance, terminais.Max(p => p.Y) + alcance,
                Math.Max(cota ?? 0, terminais.Max(p => p.Z)) + alcance);
            var colunas = new List<ColunaVentilacao>();
            var sistemasComClasseSanitaria = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            var tiposVerificados = new Dictionary<ElementId,bool>();
            using (var envelope = new Outline(minimo.EmPes(), maximo.EmPes()))
            using (var filtro = new BoundingBoxIntersectsFilter(envelope))
            using (var coletor = new FilteredElementCollector(doc))
            {
                foreach (var tubo in coletor.OfClass(typeof(Pipe)).WherePasses(filtro).Cast<Pipe>())
                {
                    var sistema = MontadorRamal.Sistema(tubo);
                    if (sistema == null) continue;
                    bool classeVent = sistema.SystemClassification == MEPSystemClassification.Vent;
                    if (!classeVent)
                    {
                        if (!tiposVerificados.TryGetValue(sistema.Id,out bool nomeVent))
                            tiposVerificados[sistema.Id] = nomeVent = VentilacaoExistente.NomeDeVentilacaoComClasseSanitaria(sistema);
                        if (!nomeVent) continue;
                    }
                    if (!ExisteNaFase(tubo) || (tubo.DesignOption != null && !opcoes.Contains(tubo.DesignOption.Id.IntegerValue))) continue;
                    if (!((tubo.Location as LocationCurve)?.Curve is Line linha)) continue;
                    var a = linha.GetEndPoint(0).EmMm();
                    var b = linha.GetEndPoint(1).EmMm();
                    if (Math.Abs(a.X - b.X) > Medida.Epsilon || Math.Abs(a.Y - b.Y) > Medida.Epsilon) continue;
                    if (!classeVent) { sistemasComClasseSanitaria.Add(sistema.Name); continue; }
                    var baseMm = a.Z < b.Z ? a : b;
                    colunas.Add(new ColunaVentilacao(tubo.Id.IntegerValue, baseMm, Math.Max(a.Z, b.Z), tubo.Diameter * Medida.MmPorPe));
                }
            }
            string nomes = string.Join(", ", sistemasComClasseSanitaria.Select(s => "“" + s + "”"));
            return EncaminhamentoVentilacao.ProporParaImplantacoes(alternativas, cota, colunas, nomes);
        }
    }
}
