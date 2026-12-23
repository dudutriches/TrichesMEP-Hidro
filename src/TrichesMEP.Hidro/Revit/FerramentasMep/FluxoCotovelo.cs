using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    internal static class FluxoCotovelo
    {
        private const double ToleranciaPes = 0.5 / Medida.MmPorPe;

        internal static void Executar(UIDocument ui, SentidoCotovelo sentido)
        {
            Document doc = ui.Document;
            var pre = ui.Selection.GetElementIds().Select(doc.GetElement).OfType<Pipe>().ToList();
            if (pre.Count == 0) pre.Add((Pipe)SelecaoMep.Pedir(ui, new FiltroDeTubos(), "Escolha o tubo para o cotovelo"));
            // Todos os tubos são conferidos antes da transação: uma recusa não deixa parte dos cotovelos.
            var planos = pre.Select(tubo => Planejar(ui, tubo, sentido, varios: pre.Count > 1)).ToList();
            OperacoesMep.EmTransacao(doc, "Criar cotovelo de 90°", () =>
            {
                foreach (var plano in planos) Montar(plano.Tubo, plano.Ponta, plano.Saida);
            });
        }

        private static (Pipe Tubo, int Ponta, XYZ Saida) Planejar(UIDocument ui, Pipe tubo, SentidoCotovelo sentido, bool varios)
        {
            string qual = varios ? $"O tubo {tubo.Id}" : "O tubo";
            if (!(tubo.Location is LocationCurve local) || !(local.Curve is Line))
                throw new InvalidOperationException("Escolha um trecho reto de tubulação.");
            if (tubo.Pinned)
                throw new InvalidOperationException(qual + " está fixado. Desafixe e tente de novo.");

            var livres = ConectoresRevit.Ler(tubo).Where(c => !c.Ligado).ToArray();
            if (livres.Length == 0) throw new InvalidOperationException(qual + " não tem ponta livre para receber o cotovelo.");
            if (varios && livres.Length > 1)
                throw new InvalidOperationException(qual + " tem as duas pontas livres. Com vários tubos selecionados, cada um precisa ter " +
                    "uma só ponta livre. Selecione só esse tubo para escolher a ponta.");
            var vista = ui.ActiveView;
            int id = livres.Length == 1 ? livres[0].Id : PedirPonta(ui, tubo, livres, vista);
            var boca = livres.Single(c => c.Id == id);
            var saida = CotoveloMep.Direcao(boca.Direcao, sentido, vista.RightDirection.SemUnidade(), vista.UpDirection.SemUnidade());
            ConferirRegra(tubo);
            return (tubo, id, new XYZ(saida.X, saida.Y, saida.Z));
        }

        private static int PedirPonta(UIDocument ui, Pipe tubo, ConectorMep[] livres, View vista)
        {
            const string pedido = "Clique no tubo perto da ponta que vai receber o cotovelo";
            Log.Info("pedido: " + pedido);
            var referencia = ui.Selection.PickObject(ObjectType.PointOnElement, new FiltroDePonta(tubo.Id), pedido);
            XYZ clique = referencia.GlobalPoint;
            if (clique == null) throw new InvalidOperationException("O Revit não informou o ponto clicado no tubo.");
            XYZ raio = vista is View3D v && v.IsPerspective ? clique - v.GetOrientation().EyePosition : vista.ViewDirection;
            return CotoveloMep.EscolherPonta(livres[0], livres[1], clique.EmMm(), raio.SemUnidade());
        }

        private sealed class FiltroDePonta : ISelectionFilter
        {
            private readonly ElementId _tubo;
            internal FiltroDePonta(ElementId tubo) { _tubo = tubo; }
            public bool AllowElement(Element e) => e.Id == _tubo;
            public bool AllowReference(Reference r, XYZ p) => r.ElementId == _tubo;
        }

        private static void ConferirRegra(Pipe tubo)
        {
            var ajustes = PipeSettings.GetPipeSettings(tubo.Document);
            if (ajustes.FittingAngleUsage == FittingAngleUsage.UseSpecificAngles && !ajustes.GetSpecificFittingAngleStatus(90))
                throw new InvalidOperationException("O ângulo de 90° está desabilitado nas configurações de tubulação do projeto.");
            using (var condicoes = new RoutingConditions(RoutingPreferenceErrorLevel.None))
            using (var dn = new RoutingCondition(tubo.Diameter))
            {
                condicoes.AppendCondition(dn);
                var tipo = (PipeType)tubo.Document.GetElement(tubo.GetTypeId());
                var id = tipo.RoutingPreferenceManager.GetMEPPartId(RoutingPreferenceRuleGroupType.Elbows, condicoes);
                if (id == null || id == ElementId.InvalidElementId)
                    throw new InvalidOperationException($"O tipo {tipo.Name} não tem regra de cotovelo para DN {tubo.Diameter * Medida.MmPorPe:0.#}.");
            }
        }

        private static void Montar(Pipe tubo, int idPonta, XYZ direcao)
        {
            var doc = tubo.Document;
            var sistema = LeituraDeTubo.Sistema(tubo) ?? throw new InvalidOperationException("O tubo não tem tipo de sistema de tubulação.");
            var nivel = tubo.ReferenceLevel ?? throw new InvalidOperationException("O tubo não tem nível de referência.");
            var entrada = ConectoresRevit.DoRevit(tubo, idPonta);
            var oposta = LeituraDeTubo.Pontas(tubo).Single(c => c.Id != idPonta);
            int idOposta = oposta.Id;
            XYZ vertice = entrada.Origin, pontaOposta = oposta.Origin, eixo = (vertice - pontaOposta).Normalize();
            var vizinhos = Vizinhos(oposta);
            double dn = tubo.Diameter;
            double comprimento = ComprimentosMep.ExtensaoMm / Medida.MmPorPe;

            // As duas linhas se encontram no vértice. A sobra provisória acomoda a bolsa da família;
            // o comprimento entregue será medido depois que o Revit inserir e recuar o cotovelo.
            double sobra = 10 * dn;
            var novo = Pipe.Create(doc, sistema.Id, tubo.GetTypeId(), nivel.Id, vertice, vertice + direcao * (comprimento + sobra));
            OperacoesMep.AplicarFaseDaVista(doc, novo);
            var diametro = novo.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM);
            if (diametro == null || diametro.IsReadOnly || !diametro.Set(dn))
                throw new InvalidOperationException("O tipo do tubo recusou o diâmetro da extensão.");
            doc.Regenerate();
            var joelho = doc.Create.NewElbowFitting(ConectoresRevit.DoRevit(tubo, idPonta), ConexoesDaPrevia.Ponta(novo, vertice));
            if (!(joelho?.MEPModel is MechanicalFitting f) || f.PartType != PartType.Elbow)
                throw new InvalidOperationException("As preferências de roteamento não produziram um cotovelo.");
            OperacoesMep.AplicarFaseDaVista(doc, joelho);
            doc.Regenerate();

            var local = (LocationCurve)novo.Location;
            var ligado = LeituraDeTubo.Pontas(novo).Single(c => c.IsConnected);
            XYZ inicio = ligado.Origin, fim = inicio + direcao * comprimento;
            bool inicioPrimeiro = local.Curve.GetEndPoint(0).DistanceTo(inicio) <= ToleranciaPes;
            local.Curve = inicioPrimeiro ? Line.CreateBound(inicio, fim) : Line.CreateBound(fim, inicio);
            doc.Regenerate();

            var pontas = LeituraDeTubo.Pontas(novo);
            if (!pontas.Any(c => c.IsConnected && c.Origin.DistanceTo(inicio) <= ToleranciaPes)
                || !pontas.Any(c => !c.IsConnected && c.Origin.DistanceTo(fim) <= ToleranciaPes)
                || Math.Abs(novo.Diameter - dn) > ToleranciaPes || LeituraDeTubo.Sistema(novo)?.Id != sistema.Id)
                throw new InvalidOperationException("A extensão não manteve a boca de saída, o comprimento ou as propriedades do tubo.");
            ConexoesDaPrevia.ConferirAnguloDoJoelho(joelho, 90);
            ConexoesDaPrevia.ConferirLigacoes(joelho, new[] { tubo, novo });
            oposta = ConectoresRevit.DoRevit(tubo, idOposta);
            XYZ recuo = vertice - ConectoresRevit.DoRevit(tubo, idPonta).Origin;
            if (oposta.Origin.DistanceTo(pontaOposta) > ToleranciaPes || !vizinhos.SetEquals(Vizinhos(oposta))
                || recuo.DotProduct(eixo) < -ToleranciaPes || recuo.CrossProduct(eixo).GetLength() > ToleranciaPes)
                throw new InvalidOperationException("O encaixe alterou o eixo ou a extremidade oposta do tubo existente.");
        }

        private static HashSet<(int, int)> Vizinhos(Connector ponta) =>
            new HashSet<(int, int)>(ponta.AllRefs.Cast<Connector>()
                .Where(c => c.ConnectorType == ConnectorType.End && c.Owner.Id != ponta.Owner.Id && ponta.IsConnectedTo(c))
                .Select(c => (c.Owner.Id.IntegerValue, c.Id)));
    }
}
