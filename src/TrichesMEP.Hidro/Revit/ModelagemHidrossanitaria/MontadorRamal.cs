using System;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal sealed class ResultadoMontagemRamal
    {
        internal ResultadoMontagemRamal(ElementId tuboFinalId, int conectorFinalId, ElementId[] conexoesIds, bool conectado)
        {
            TuboFinalId = tuboFinalId;
            ConectorFinalId = conectorFinalId;
            ConexoesIds = conexoesIds;
            Conectado = conectado;
        }

        internal ElementId TuboFinalId { get; }
        internal int ConectorFinalId { get; }
        /// <summary>Luva na origem em [0] e a curva de cada vértice em [i].</summary>
        internal ElementId[] ConexoesIds { get; }
        /// <summary>A ponta final foi ligada à ponta de destino e conferida: não há ponta livre para continuar.</summary>
        internal bool Conectado { get; }
    }

    internal static class MontadorRamal
    {
        private const double ToleranciaPes = 1 / Medida.MmPorPe;
        // Meio centésimo de grau: o Revit ainda mostra a peça com 45,00°. A luva com comprimento leva a ponta do tubo
        // ligado a ela para o próprio conector, e isso gira o tubo, e a curva vizinha, em milésimos de grau.
        private const double ToleranciaDeAngulo = 0.005 * Math.PI / 180;

        internal static Connector EscolherOrigem(Pipe tubo, XYZ clique)
        {
            if (tubo == null || tubo.Pinned || !((tubo.Location as LocationCurve)?.Curve is Line) ||
                tubo.ReferenceLevel == null || Sistema(tubo)?.SystemClassification != MEPSystemClassification.Sanitary)
                throw new InvalidOperationException("Selecione um tubo rígido e reto do sistema sanitário com nível de referência.");
            Connector[] pontas = Pontas(tubo);
            if (pontas.Length != 2 || !Finito(clique))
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

        /// <summary>Com <paramref name="alvo"/>, a ponta final é ligada por luva à ponta livre capturada. A ligação só é
        /// declarada depois de conferir os conectores reais; qualquer divergência reverte a montagem inteira.</summary>
        internal static ResultadoMontagemRamal Montar(Document doc, ElementId tuboId, int conectorId, XYZ[] pontos, RotaRamal rota,
            PontaLivreRamal alvo = null)
        {
            ValidarRota(doc, pontos, rota);
            pontos = (XYZ[])pontos.Clone();
            if (tuboId == null || !(doc.GetElement(tuboId) is Pipe tubo) || tubo.Pinned || tubo.ReferenceLevel == null ||
                !((tubo.Location as LocationCurve)?.Curve is Line) ||
                !(tubo.ConnectorManager.Lookup(conectorId) is Connector origem) || origem.IsConnected ||
                origem.Domain != Domain.DomainPiping || origem.ConnectorType != ConnectorType.End ||
                !Perto(origem.Origin, pontos[0]) || !MesmoDn(origem, rota) ||
                Sistema(tubo)?.SystemClassification != MEPSystemClassification.Sanitary)
                throw new InvalidOperationException("A origem mudou. Selecione a ponta novamente.");

            Connector[] pontasOrigem = Pontas(tubo);
            if (pontasOrigem.Length != 2 || pontasOrigem.All(c => c.Id != conectorId))
                throw new InvalidOperationException("A origem mudou. Selecione a ponta novamente.");
            XYZ outraPonta = pontasOrigem.Single(c => c.Id != conectorId).Origin;
            Pipe tuboAlvo = null;
            XYZ pontaAlvo = null, outraPontaAlvo = null;
            if (alvo != null)
            {
                // Reobtida por IDs: a captura visual guardou apenas números.
                tuboAlvo = doc.GetElement(new ElementId(alvo.TuboId)) as Pipe;
                Connector destino = tuboAlvo?.ConnectorManager.Lookup(alvo.ConectorId);
                Connector[] pontasAlvo = tuboAlvo == null ? new Connector[0] : Pontas(tuboAlvo);
                if (destino == null || tuboAlvo.Id == tuboId || tuboAlvo.Pinned || pontasAlvo.Length != 2 ||
                    !((tuboAlvo.Location as LocationCurve)?.Curve is Line) || destino.IsConnected ||
                    destino.Domain != Domain.DomainPiping || destino.ConnectorType != ConnectorType.End ||
                    !Perto(destino.Origin, pontos.Last()) || !MesmoDn(destino, rota) || Sistema(tuboAlvo)?.Id != Sistema(tubo).Id)
                    throw new InvalidOperationException("A ponta de destino mudou. Capture-a novamente.");
                pontaAlvo = destino.Origin;
                outraPontaAlvo = pontasAlvo.Single(c => c.Id != alvo.ConectorId).Origin;
            }
            using (var grupo = new TransactionGroup(doc, "Traçar Ramal"))
            {
                if (grupo.Start() != TransactionStatus.Started)
                    throw new InvalidOperationException("Não foi possível iniciar a montagem.");
                try
                {
                    ElementId tuboFinalId;
                    int conectorFinalId;
                    ElementId[] conexoesIds;
                    ElementId luvaAlvoId = null;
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
                            // Cada cotovelo recua as pontas junto ao vértice. A origem é ligada depois.
                            for (int i = 1; i < tubos.Length; i++)
                            {
                                conexoes[i] = doc.Create.NewElbowFitting(Ponta(tubos[i - 1], pontos[i]), Ponta(tubos[i], pontos[i]));
                                doc.Regenerate();
                            }
                            conexoes[0] = doc.Create.NewUnionFitting(tubo.ConnectorManager.Lookup(conectorId), Ponta(tubos[0], pontos[0]));
                            doc.Regenerate();
                            FamilyInstance luvaAlvo = null;
                            if (tuboAlvo != null)
                            {
                                luvaAlvo = doc.Create.NewUnionFitting(Ponta(tubos.Last(), pontos.Last()),
                                    tuboAlvo.ConnectorManager.Lookup(alvo.ConectorId));
                                doc.Regenerate();
                                luvaAlvoId = luvaAlvo.Id;
                            }
                            Connector fim = Conferir(tubo, outraPonta, conectorId, tubos, conexoes, pontos, rota);
                            if (tuboAlvo == null)
                            {
                                if (fim.IsConnected || !Perto(fim.Origin, pontos.Last()))
                                    throw new InvalidOperationException("A ponta final não ficou livre no destino mostrado.");
                            }
                            else
                            {
                                ConferirExistente(tuboAlvo, alvo.ConectorId, outraPontaAlvo, pontaAlvo, rota, "destino");
                                if (!LigadaEntre(luvaAlvo, fim, tuboAlvo.ConnectorManager.Lookup(alvo.ConectorId), rota))
                                    throw new InvalidOperationException("O Revit não ligou fisicamente o ramal à ponta de destino.");
                            }
                            tuboFinalId = tubos.Last().Id;
                            conectorFinalId = Ponta(tubos.Last(), pontos.Last()).Id;
                            conexoesIds = conexoes.Select(c => c.Id).ToArray();
                            if (tx.Commit() != TransactionStatus.Committed)
                                throw new InvalidOperationException(falhas.Mensagem ?? "O Revit reverteu a montagem.");
                        }
                        catch
                        {
                            if (tx.GetStatus() == TransactionStatus.Started) tx.RollBack();
                            throw;
                        }
                    }
                    // O grupo permite desfazer tudo se a ponta real não sobreviver ao commit.
                    Pipe tuboFinal = doc.GetElement(tuboFinalId) as Pipe;
                    Connector pontaFinal = tuboFinal?.ConnectorManager.Lookup(conectorFinalId);
                    if (pontaFinal == null || pontaFinal.Domain != Domain.DomainPiping ||
                        pontaFinal.ConnectorType != ConnectorType.End || !MesmoDn(pontaFinal, rota) ||
                        (alvo == null && (pontaFinal.IsConnected || !Perto(pontaFinal.Origin, pontos.Last()))))
                        throw new InvalidOperationException("A ponta final mudou após a montagem. O ramal foi revertido.");
                    // Depois do commit, tudo reobtido por IDs: a ligação só vale se os conectores reais a confirmarem.
                    if (alvo != null && !LigadaEntre(doc.GetElement(luvaAlvoId) as FamilyInstance, pontaFinal,
                        (doc.GetElement(new ElementId(alvo.TuboId)) as Pipe)?.ConnectorManager.Lookup(alvo.ConectorId), rota))
                        throw new InvalidOperationException("A ligação à ponta de destino não se manteve após a montagem. O ramal foi revertido.");
                    var resultado = new ResultadoMontagemRamal(tuboFinal.Id, pontaFinal.Id, conexoesIds, alvo != null);
                    if (grupo.Assimilate() != TransactionStatus.Committed)
                        throw new InvalidOperationException("O Revit não confirmou a montagem do ramal.");
                    return resultado;
                }
                catch
                {
                    if (grupo.GetStatus() == TransactionStatus.Started) grupo.RollBack();
                    throw;
                }
            }
        }

        /// <summary>Monta de verdade, deixa <paramref name="ler"/> examinar as peças criadas e reverte tudo.
        /// Serve para a prévia conhecer a conexão real do tipo de tubo sem alterar o modelo.</summary>
        internal static void Ensaiar(Document doc, ElementId tuboId, int conectorId, XYZ[] pontos, RotaRamal rota,
            Action<ResultadoMontagemRamal> ler)
        {
            using (var ensaio = new TransactionGroup(doc, "Prévia do ramal"))
            {
                if (ensaio.Start() != TransactionStatus.Started)
                    throw new InvalidOperationException("Não foi possível ensaiar a montagem.");
                try { ler(Montar(doc, tuboId, conectorId, pontos, rota)); }
                finally { if (ensaio.GetStatus() == TransactionStatus.Started) ensaio.RollBack(); }
            }
        }

        private static void ValidarRota(Document doc, XYZ[] pontos, RotaRamal rota)
        {
            if (doc == null || !doc.IsValidObject || doc.IsFamilyDocument || doc.IsReadOnly || rota == null ||
                pontos == null || pontos.Length < 2 || pontos.Length > 4 || pontos.Any(p => !Finito(p)) ||
                rota.PontosMm == null || rota.PontosMm.Count != pontos.Length || !Positivo(rota.DiametroMm) ||
                !Positivo(rota.DeclividadePercentual) || !Positivo(rota.ComprimentoHorizontalMm) || !Positivo(rota.QuedaMm))
                throw new ArgumentException("Informe um traçado válido de um a três trechos, com DN e declividade positivos.");
            double horizontalTotal = 0;
            for (int i = 0; i < pontos.Length; i++)
            {
                var esperado = rota.PontosMm[i];
                if (!Finito(esperado.X) || !Finito(esperado.Y) || !Finito(esperado.Z) ||
                    !Perto(pontos[i], new XYZ(esperado.X / Medida.MmPorPe, esperado.Y / Medida.MmPorPe, esperado.Z / Medida.MmPorPe)))
                    throw new ArgumentException("Os pontos não correspondem à rota calculada.");
                if (i == 0) continue;
                XYZ delta = pontos[i] - pontos[i - 1];
                double horizontal = Math.Sqrt(delta.X * delta.X + delta.Y * delta.Y);
                if (!Finito(delta) || !Positivo(horizontal) || horizontal <= doc.Application.ShortCurveTolerance ||
                    delta.Z >= 0 || Math.Abs(delta.Z + horizontal * rota.DeclividadePercentual / 100) > ToleranciaPes)
                    throw new ArgumentException("Cada trecho precisa ter extensão e manter a declividade calculada.");
                horizontalTotal += horizontal;
            }
            if (!Finito(horizontalTotal) || Math.Abs(horizontalTotal * Medida.MmPorPe - rota.ComprimentoHorizontalMm) > 1 ||
                Math.Abs((pontos[0].Z - pontos.Last().Z) * Medida.MmPorPe - rota.QuedaMm) > 1)
                throw new ArgumentException("O comprimento ou a queda não corresponde à rota calculada.");
        }

        /// <summary>A luva ocupa espaço na ponta ligada de um tubo existente. A ponta oposta, o eixo e o DN ficam fixos.</summary>
        private static void ConferirExistente(Pipe tubo, int idPonta, XYZ outraPonta, XYZ pontaAntes, RotaRamal rota, string papel)
        {
            Connector ponta = tubo.ConnectorManager.Lookup(idPonta);
            Connector[] depois = Pontas(tubo);
            XYZ eixo = (pontaAntes - outraPonta).Normalize();
            XYZ recuo = pontaAntes - ponta.Origin;
            if (depois.Length != 2 || depois.Any(c => !MesmoDn(c, rota)) ||
                !Perto(depois.Single(c => c.Id != idPonta).Origin, outraPonta) ||
                DistanciaDoEixo(ponta.Origin, pontaAntes, eixo) > ToleranciaPes ||
                recuo.DotProduct(eixo) < -ToleranciaPes ||
                recuo.GetLength() > rota.DiametroMm / Medida.MmPorPe ||
                (ponta.Origin - outraPonta).DotProduct(eixo) <= tubo.Document.Application.ShortCurveTolerance)
                throw new InvalidOperationException("A luva alterou o eixo, a ponta oposta ou o DN do tubo de " + papel + ".");
        }

        private static bool LigadaEntre(FamilyInstance conexao, Connector a, Connector b, RotaRamal rota)
        {
            Connector[] portas = conexao?.MEPModel?.ConnectorManager?.Connectors.Cast<Connector>()
                .Where(c => c.ConnectorType == ConnectorType.End).ToArray();
            return a != null && b != null && portas != null && portas.Length == 2 && portas.All(c => MesmoDn(c, rota)) &&
                portas.Any(c => Ligados(c, a)) && portas.Any(c => Ligados(c, b));
        }

        /// <summary>Confere a origem, cada tubo novo e cada conexão. Devolve a ponta final do último tubo.</summary>
        private static Connector Conferir(Pipe origem, XYZ outraPonta, int idOrigem, Pipe[] tubos, FamilyInstance[] conexoes,
            XYZ[] pontos, RotaRamal rota)
        {
            ConferirExistente(origem, idOrigem, outraPonta, pontos[0], rota, "origem");
            Connector anterior = origem.ConnectorManager.Lookup(idOrigem);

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

                if (!LigadaEntre(conexoes[i], anterior, inicio, rota))
                    throw new InvalidOperationException("O Revit não ligou fisicamente as duas pontas à conexão.");
                // Curva com ângulo fora do nominal não existe no catálogo: a montagem não a deixa no modelo.
                if (i > 0 && !(Math.Abs(Dobra(conexoes[i]) - Math.PI / 4) <= ToleranciaDeAngulo))
                    throw new InvalidOperationException(
                        $"A curva criada ficou com {Dobra(conexoes[i]) * 180 / Math.PI:0.###}°, e não com 45°: essa peça não existe no catálogo.");
                anterior = fim;
            }
            return anterior;
        }

        internal static PipingSystemType Sistema(Pipe tubo)
        {
            ElementId id = tubo.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM)?.AsElementId();
            return id == null || id == ElementId.InvalidElementId ? null : tubo.Document.GetElement(id) as PipingSystemType;
        }

        private static bool MesmoDn(Connector c, RotaRamal rota) =>
            c.Shape == ConnectorProfileType.Round && Math.Abs(c.Radius * 2 * Medida.MmPorPe - rota.DiametroMm) <= 0.1;

        private static bool Finito(double valor) => !double.IsNaN(valor) && !double.IsInfinity(valor);
        private static bool Finito(XYZ ponto) => ponto != null && Finito(ponto.X) && Finito(ponto.Y) && Finito(ponto.Z);
        private static bool Positivo(double valor) => Finito(valor) && valor > 0;

        // Ângulo da curva pelos conectores, que apontam para fora da peça: zero numa peça reta.
        private static double Dobra(FamilyInstance conexao)
        {
            Connector[] portas = conexao.MEPModel.ConnectorManager.Connectors.Cast<Connector>()
                .Where(c => c.ConnectorType == ConnectorType.End).ToArray();
            return Math.PI - portas[0].CoordinateSystem.BasisZ.AngleTo(portas[1].CoordinateSystem.BasisZ);
        }

        private static bool Perto(XYZ a, XYZ b) => a.DistanceTo(b) <= ToleranciaPes;
        private static double DistanciaDoEixo(XYZ p, XYZ inicio, XYZ direcao) => (p - inicio).CrossProduct(direcao).GetLength();
        // Opostos até 1°, pelos conectores reais. Não é o limite da rota (TracadoRamal.LimiteDeAlinhamentoGraus, 0,81°):
        // a luva com comprimento fica no eixo do tubo existente e leva a ponta do tubo novo ao conector dela, o que
        // aumenta a quebra entre os dois na razão L/(L - c), com L o tubo e c o recuo da luva (pela conta, 0,80° vira
        // 0,92° com 200 e 26 mm). Apertar para 0,81° reverteria ligações que hoje se montam.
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
