using System;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal static class MontadorRamal
    {
        private const double ToleranciaPes = 1 / Medida.MmPorPe;

        internal static Connector EscolherOrigem(Pipe tubo, XYZ clique)
        {
            if (tubo == null || tubo.Pinned || !((tubo.Location as LocationCurve)?.Curve is Line) ||
                tubo.ReferenceLevel == null || Sistema(tubo)?.SystemClassification != MEPSystemClassification.Sanitary)
                throw new InvalidOperationException("Selecione um tubo rígido e reto do sistema sanitário com nível de referência.");
            Connector[] pontas = Pontas(tubo);
            if (pontas.Length != 2 || clique == null)
                throw new InvalidOperationException("Clique perto de uma das duas extremidades do tubo.");

            // O ponto selecionado em planta pode estar na cota do plano de trabalho, acima do tubo.
            double DistanciaXY(Connector c)
            {
                XYZ d = c.Origin - clique;
                return Math.Sqrt(d.X * d.X + d.Y * d.Y);
            }
            pontas = pontas.OrderBy(DistanciaXY).ToArray();
            if (Math.Abs(DistanciaXY(pontas[1]) - DistanciaXY(pontas[0])) <= ToleranciaPes)
                throw new InvalidOperationException("Clique mais perto da ponta desejada para definir a saída.");
            Connector origem = pontas[0];
            XYZ eixo = origem.CoordinateSystem.BasisZ;
            if (origem.IsConnected || origem.Shape != ConnectorProfileType.Round ||
                Math.Sqrt(eixo.X * eixo.X + eixo.Y * eixo.Y) < 0.95)
                throw new InvalidOperationException("Escolha uma ponta livre, circular e com direção definida em planta.");
            return origem;
        }

        internal static void Montar(Document doc, ElementId tuboId, int conectorId, XYZ[] pontos, RotaRamal rota)
        {
            if (!(doc.GetElement(tuboId) is Pipe tubo) || tubo.Pinned ||
                !(tubo.ConnectorManager.Lookup(conectorId) is Connector origem) || origem.IsConnected ||
                !Perto(origem.Origin, pontos[0]) || !MesmoDn(origem, rota) ||
                Sistema(tubo)?.SystemClassification != MEPSystemClassification.Sanitary)
                throw new InvalidOperationException("A origem mudou. Selecione a ponta novamente.");

            XYZ outraPonta = Pontas(tubo).Single(c => c.Id != conectorId).Origin;
            using (var tx = new Transaction(doc, "Traçar Ramal"))
            {
                if (tx.Start() != TransactionStatus.Started)
                    throw new InvalidOperationException("Não foi possível iniciar a montagem.");
                var falhas = new ErrosMontagem();
                tx.SetFailureHandlingOptions(tx.GetFailureHandlingOptions().SetClearAfterRollback(true)
                    .SetFailuresPreprocessor(falhas).SetForcedModalHandling(true));
                var tubos = new Pipe[pontos.Length - 1];
                var conexoes = new FamilyInstance[tubos.Length];
                try
                {
                    for (int i = 0; i < tubos.Length; i++)
                    {
                        Pipe novo = Pipe.Create(doc, Sistema(tubo).Id, tubo.GetTypeId(), tubo.ReferenceLevel.Id, pontos[i], pontos[i + 1]);
                        Parameter diametro = novo.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM);
                        if (diametro == null || diametro.IsReadOnly || !diametro.Set(rota.DiametroMm / Medida.MmPorPe))
                            throw new InvalidOperationException("O tipo de tubo recusou o DN da origem.");
                        tubos[i] = novo;
                    }
                    doc.Regenerate();
                    // O cotovelo recua as pontas junto ao vértice. A ligação de origem é montada depois.
                    if (tubos.Length == 2)
                    {
                        conexoes[1] = doc.Create.NewElbowFitting(Ponta(tubos[0], pontos[1]), Ponta(tubos[1], pontos[1]));
                        doc.Regenerate();
                    }
                    conexoes[0] = doc.Create.NewUnionFitting(tubo.ConnectorManager.Lookup(conectorId), Ponta(tubos[0], pontos[0]));
                    doc.Regenerate();
                    Conferir(tubo, outraPonta, conectorId, tubos, conexoes, pontos, rota);
                    if (tx.Commit() != TransactionStatus.Committed)
                        throw new InvalidOperationException(falhas.Mensagem ?? "O Revit reverteu a montagem.");
                }
                catch
                {
                    if (tx.GetStatus() == TransactionStatus.Started) tx.RollBack();
                    throw;
                }
            }
        }

        private static void Conferir(Pipe origem, XYZ outraPonta, int idOrigem, Pipe[] tubos, FamilyInstance[] conexoes,
            XYZ[] pontos, RotaRamal rota)
        {
            Connector anterior = origem.ConnectorManager.Lookup(idOrigem);
            Connector[] origemDepois = Pontas(origem);
            XYZ eixoDeOrigem = (pontos[0] - outraPonta).Normalize();
            XYZ recuo = pontos[0] - anterior.Origin;
            // A luva ocupa espaço na ponta escolhida. A ponta oposta e o eixo do tubo existente ficam fixos.
            if (origemDepois.Length != 2 || origemDepois.Any(c => !MesmoDn(c, rota)) ||
                !Perto(origemDepois.Single(c => c.Id != idOrigem).Origin, outraPonta) ||
                DistanciaDoEixo(anterior.Origin, pontos[0], eixoDeOrigem) > ToleranciaPes ||
                recuo.DotProduct(eixoDeOrigem) < -ToleranciaPes ||
                recuo.GetLength() > rota.DiametroMm / Medida.MmPorPe ||
                (anterior.Origin - outraPonta).DotProduct(eixoDeOrigem) <= origem.Document.Application.ShortCurveTolerance)
                throw new InvalidOperationException("A luva alterou o eixo, a ponta oposta ou o DN do tubo de origem.");

            for (int i = 0; i < tubos.Length; i++)
            {
                Connector[] extremidades = Pontas(tubos[i]);
                if (extremidades.Length != 2 || extremidades.Any(p => !MesmoDn(p, rota)))
                    throw new InvalidOperationException("O ramal não manteve o DN previsto.");
                Connector inicio = extremidades.OrderBy(c => c.Origin.DistanceTo(pontos[i])).First();
                Connector fim = extremidades.Single(c => c.Id != inicio.Id);
                XYZ eixo = (pontos[i + 1] - pontos[i]).Normalize();
                XYZ delta = fim.Origin - inicio.Origin;
                if (delta.DotProduct(eixo) <= origem.Document.Application.ShortCurveTolerance ||
                    DistanciaDoEixo(inicio.Origin, pontos[i], eixo) > ToleranciaPes ||
                    DistanciaDoEixo(fim.Origin, pontos[i], eixo) > ToleranciaPes)
                    throw new InvalidOperationException("As conexões alteraram a direção ou a declividade mostrada na prévia.");

                Connector[] portas = conexoes[i]?.MEPModel?.ConnectorManager?.Connectors.Cast<Connector>()
                    .Where(c => c.ConnectorType == ConnectorType.End).ToArray();
                if (portas == null || portas.Length != 2 ||
                    portas.Any(c => !MesmoDn(c, rota)) ||
                    !portas.Any(c => Ligados(c, anterior)) || !portas.Any(c => Ligados(c, inicio)))
                    throw new InvalidOperationException("O Revit não ligou fisicamente as duas pontas à conexão.");
                anterior = fim;
            }
            if (anterior.IsConnected || !Perto(anterior.Origin, pontos.Last()))
                throw new InvalidOperationException("A ponta final não ficou livre no destino mostrado.");
        }

        private static PipingSystemType Sistema(Pipe tubo)
        {
            ElementId id = tubo.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM)?.AsElementId();
            return id == null || id == ElementId.InvalidElementId ? null : tubo.Document.GetElement(id) as PipingSystemType;
        }

        private static bool MesmoDn(Connector c, RotaRamal rota) =>
            c.Shape == ConnectorProfileType.Round && Math.Abs(c.Radius * 2 * Medida.MmPorPe - rota.DiametroMm) <= 0.1;

        private static bool Perto(XYZ a, XYZ b) => a.DistanceTo(b) <= ToleranciaPes;
        private static double DistanciaDoEixo(XYZ p, XYZ inicio, XYZ direcao) => (p - inicio).CrossProduct(direcao).GetLength();
        private static bool Ligados(Connector a, Connector b) =>
            a.IsConnected && b.IsConnected && a.IsConnectedTo(b) && b.IsConnectedTo(a) && Perto(a.Origin, b.Origin) &&
            a.CoordinateSystem.BasisZ.DotProduct(b.CoordinateSystem.BasisZ) <= -Math.Cos(Math.PI / 180);

        private static Connector[] Pontas(Pipe tubo) => tubo.ConnectorManager.Connectors.Cast<Connector>()
            .Where(c => c.Domain == Domain.DomainPiping && c.ConnectorType == ConnectorType.End).ToArray();

        private static Connector Ponta(Pipe tubo, XYZ posicao) =>
            Pontas(tubo).OrderBy(c => c.Origin.DistanceTo(posicao)).First();

        private sealed class ErrosMontagem : IFailuresPreprocessor
        {
            internal string Mensagem { get; private set; }

            public FailureProcessingResult PreprocessFailures(FailuresAccessor accessor)
            {
                var erro = accessor.GetFailureMessages().FirstOrDefault(f => f.GetSeverity() != FailureSeverity.Warning);
                if (erro == null) return FailureProcessingResult.Continue;
                Mensagem = erro.GetDescriptionText();
                return FailureProcessingResult.ProceedWithRollBack;
            }
        }
    }
}
