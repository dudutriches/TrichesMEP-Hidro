using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal static class PrumadasDoRamal
    {
        internal static ColunaPrumadaRamal[] Ler(Document doc, ElementId vistaId, ElementId origemId)
        {
            var fase = doc.GetElement(vistaId).get_Parameter(BuiltInParameter.VIEW_PHASE)?.AsElementId();
            var opcao = DesignOption.GetActiveDesignOptionId(doc);
            bool Ativo(Element e) => e.Id != origemId && (e.DesignOption == null || e.DesignOption.Id == opcao) &&
                LeituraDeVinculos.NaFase(e, fase);

            var colunas = new List<ColunaPrumadaRamal>();
            var lidos = new HashSet<int>();
            using (var busca = new FilteredElementCollector(doc, vistaId))
            foreach (var tubo in busca.OfClass(typeof(Pipe)).Cast<Pipe>())
            {
                if (lidos.Contains(tubo.Id.IntegerValue) || !PrumadaDeDescarga.Vertical(tubo) || tubo.IsPlaceholder || !Ativo(tubo)) continue;
                var linha = ((LocationCurve)tubo.Location).Curve;
                if (!PlanoInspecao.EhColuna(linha.GetEndPoint(0).EmMm(), linha.GetEndPoint(1).EmMm())) continue;
                var sistema = LeituraDeTubo.Sistema(tubo);
                if (sistema == null) continue;
                var eixo = linha.Evaluate(0.5, true).EmMm();
                var trechos = LerColuna(tubo, eixo, sistema.Id, Ativo, lidos);
                if (trechos.Count == 0) continue;
                colunas.Add(new ColunaPrumadaRamal(eixo.X, eixo.Y, sistema.Id.IntegerValue,
                    MontadorVentilacaoRamal.EhDeVentilacao(sistema), trechos));
            }
            return colunas.ToArray();
        }

        // Só o trecho de partida precisa estar visível. O corte pode cair abaixo da faixa de vista.
        private static List<TrechoColunaRamal> LerColuna(Pipe tubo, Ponto eixo, ElementId sistema,
            Func<Element, bool> ativo, HashSet<int> lidos)
        {
            bool Segue(Element e, Connector[] axiais)
            {
                if (!ativo(e) || !Colinear(eixo, axiais[0].Origin.EmMm(), axiais[1].Origin.EmMm())) return false;
                if (e is Pipe t) return !lidos.Contains(t.Id.IntegerValue) && !t.IsPlaceholder &&
                    PrumadaDeDescarga.Vertical(t) && LeituraDeTubo.Sistema(t)?.Id == sistema;
                return axiais.All(c => DestinosDeDescarga.Sistema(c)?.Id == sistema);
            }

            var trechos = new List<TrechoColunaRamal>();
            foreach (var (elemento, _, axiais) in LeituraPrumadaVentilacao.Percorrer(tubo, Segue))
            {
                if (!(elemento is Pipe t) || axiais.Length != 2) continue;
                lidos.Add(t.Id.IntegerValue);
                trechos.Add(LerTrecho(t));
            }
            return trechos;
        }

        internal static TrechoColunaRamal LerTrecho(Pipe tubo)
        {
            var linha = ((LocationCurve)tubo.Location).Curve;
            double a = linha.GetEndPoint(0).Z * Medida.MmPorPe, b = linha.GetEndPoint(1).Z * Medida.MmPorPe;
            var tomadas = tubo.ConnectorManager.Connectors.Cast<Connector>()
                .Where(c => c.ConnectorType == ConnectorType.Curve && c.IsConnected)
                .Select(c => c.Origin.Z * Medida.MmPorPe);
            return new TrechoColunaRamal(tubo.Id.IntegerValue, Math.Min(a, b), Math.Max(a, b), tubo.Diameter * Medida.MmPorPe,
                !tubo.Pinned && tubo.GroupId == ElementId.InvalidElementId && tubo.ReferenceLevel != null, tomadas,
                tipoPrumadaId: tubo.GetTypeId().IntegerValue, sistemaId: LeituraDeTubo.Sistema(tubo)?.Id.IntegerValue ?? -1);
        }

        // Compare sempre com o eixo visível para não acumular pequenos deslocamentos ao passar pelas emendas.
        private static bool Colinear(Ponto eixo, Ponto a, Ponto b)
        {
            bool NoEixo(Ponto p) => Math.Pow(p.X - eixo.X, 2) + Math.Pow(p.Y - eixo.Y, 2) <= 0.5 * 0.5;
            // A luva de correr pode ter portas axiais opostas no mesmo ponto, sem trecho entre elas.
            bool coincidem = Math.Abs(a.Z - b.Z) <= Medida.Epsilon &&
                Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2) <= Medida.Epsilon * Medida.Epsilon;
            return NoEixo(a) && NoEixo(b) && (coincidem || PlanoInspecao.EhColuna(a, b));
        }
    }
}
