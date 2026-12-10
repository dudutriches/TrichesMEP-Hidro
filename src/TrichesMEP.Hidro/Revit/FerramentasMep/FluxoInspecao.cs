using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Janelas;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    internal static class FluxoInspecao
    {
        private const double Mm = Medida.MmPorPe;
        private const double Tolerancia = 0.5 / Mm;

        internal static void Executar(UIDocument ui)
        {
            var primeiro = FluxoRamal.Pedir(ui, "Selecione a coluna ou o coletor da inspeção", null, escolherLado: false);
            var segundo = FluxoRamal.Pedir(ui, "Selecione o outro tubo da inspeção", primeiro.Tubo.Id, escolherLado: false);
            AplicarSelecao(primeiro.Tubo, primeiro.Ponto, segundo.Tubo, segundo.Ponto, (minimo, substituir) =>
            {
                if (!JanelaInspecao.Escolher(ui.Application.MainWindowHandle, minimo, substituir, out double comprimento))
                    throw new OperationCanceledException();
                return comprimento;
            });
        }

        internal static void AplicarSelecao(Pipe primeiro, XYZ cliquePrimeiro, Pipe segundo, XYZ cliqueSegundo,
            Func<double, bool, double> escolherComprimento)
        {
            bool Vertical(Pipe tubo)
            {
                var linha = Eixo(tubo);
                return PlanoInspecao.EhColuna(linha.GetEndPoint(0).EmMm(), linha.GetEndPoint(1).EmMm());
            }

            bool primeiraColuna = Vertical(primeiro);
            if (primeiraColuna == Vertical(segundo))
                throw new InvalidOperationException("Selecione uma coluna vertical e um coletor horizontal ou com declividade.");
            var coluna = primeiraColuna ? primeiro : segundo;
            var coletor = primeiraColuna ? segundo : primeiro;
            int mantida = SaidaColetor(coluna, coletor, primeiraColuna ? cliqueSegundo : cliquePrimeiro);
            double minimo = MinimoMm(coluna.Document);
            var plano = Planejar(coluna, coletor, mantida, 2 * minimo);
            bool substituir = JoelhoExistente(coluna, coletor, plano, mantida) != null;
            double comprimentoMm = escolherComprimento(minimo, substituir);
            Log.Info(FormattableString.Invariant($"Criar inspeção: coluna {coluna.Id.IntegerValue}, coletor {coletor.Id.IntegerValue}, A={comprimentoMm:R} mm."));
            Aplicar(coluna, coletor, mantida, comprimentoMm);
        }

        private static int SaidaColetor(Pipe coluna, Pipe coletor, XYZ clique)
        {
            var eixo = Eixo(coletor);
            XYZ a = eixo.GetEndPoint(0), b = eixo.GetEndPoint(1);
            if (Math.Abs(a.Z - b.Z) * Mm > Medida.Epsilon) return a.Z < b.Z ? 0 : 1;

            var pontaA = ConexoesDaPrevia.Ponta(coletor, a);
            var pontaB = ConexoesDaPrevia.Ponta(coletor, b);
            var prumada = Eixo(coluna);
            XYZ v0 = prumada.GetEndPoint(0), v1 = prumada.GetEndPoint(1);
            XYZ pe = v0.Z < v1.Z ? v0 : v1;
            var baseColuna = ConexoesDaPrevia.Ponta(coluna, pe);
            // No coletor nivelado, uma ligação existente indica o lado a preservar.
            // O joelho que já une o par, quando presente, fica no lado a substituir.
            var vizinhosDoPe = baseColuna.AllRefs.Cast<Connector>()
                .Where(c => c.ConnectorType == ConnectorType.End && baseColuna.IsConnectedTo(c))
                .Select(c => c.Owner.Id).ToList();
            bool LigaAoPe(Connector ponta) => ponta.AllRefs.Cast<Connector>().Any(c => c.ConnectorType == ConnectorType.End &&
                ponta.IsConnectedTo(c) && vizinhosDoPe.Contains(c.Owner.Id));
            if (LigaAoPe(pontaA)) return 1;
            if (LigaAoPe(pontaB)) return 0;
            if (pontaA.IsConnected != pontaB.IsConnected) return pontaA.IsConnected ? 0 : 1;

            double diferenca = pe.DistanceTo(a) - pe.DistanceTo(b);
            if (Math.Abs(diferenca) > Tolerancia) return diferenca > 0 ? 0 : 1;
            diferenca = clique.DistanceTo(a) - clique.DistanceTo(b);
            if (Math.Abs(diferenca) > Tolerancia) return diferenca < 0 ? 0 : 1;
            throw new InvalidOperationException("As pontas do coletor nivelado são equidistantes. Clique no lado que deseja manter.");
        }

        internal static void Aplicar(Pipe coluna, Pipe coletor, int indiceMantidoColetor, double comprimentoInspecaoMm)
        {
            var doc = coluna.Document;
            double minimo = MinimoMm(doc);
            if (!Medida.Positivo(comprimentoInspecaoMm) || comprimentoInspecaoMm <= minimo)
                throw new InvalidOperationException("O comprimento A é insuficiente para criar o tubo de inspeção.");
            var direcoes = Planejar(coluna, coletor, indiceMantidoColetor, 2 * minimo);
            var existente = JoelhoExistente(coluna, coletor, direcoes, indiceMantidoColetor);
            var ajustes = PipeSettings.GetPipeSettings(doc);
            if (ajustes.FittingAngleUsage == FittingAngleUsage.UseSpecificAngles && !ajustes.GetSpecificFittingAngleStatus(45))
                throw new InvalidOperationException("Habilite 45° nas configurações de tubulação do projeto.");

            var sistemaColuna = TipoDeSistema(coluna);
            var sistemaColetor = TipoDeSistema(coletor);
            using (var grupo = new TransactionGroup(doc, "Criar inspeção no pé da coluna"))
            {
                if (grupo.Start() != TransactionStatus.Started)
                    throw new InvalidOperationException("O Revit não iniciou a montagem da inspeção.");
                Action conferir = null;
                OperacoesMep.EmTransacao(doc, "Montar junção, joelho e tampão", () => conferir = Montar());
                // A atribuição dos sistemas pode mudar ao confirmar a transação. O grupo permite desfazer a montagem inteira.
                conferir();
                if (grupo.Assimilate() != TransactionStatus.Committed)
                    throw new InvalidOperationException("O Revit não confirmou a inspeção.");
            }

            Action Montar()
            {
                double distancia = MedirEncaixes(coluna, coletor, direcoes);
                var plano = Planejar(coluna, coletor, indiceMantidoColetor, distancia);
                XYZ centro = plano.CentroJuncao.EmPes(), vertice = plano.VerticeJoelho.EmPes();
                XYZ subida = (Eixo(coluna).GetEndPoint(plano.IndiceMantidoColuna) - vertice).Normalize();
                var selecoes = new Dictionary<ElementId, HashSet<ElementId>>();
                if (existente != null)
                {
                    foreach (SelectionFilterElement filtro in new FilteredElementCollector(doc).OfClass(typeof(SelectionFilterElement)))
                    {
                        var membros = new HashSet<ElementId>(filtro.GetElementIds());
                        if (!membros.Remove(existente.Id)) continue;
                        selecoes.Add(filtro.Id, membros);
                        // Mantém a seleção com um membro válido durante a troca do seu único elemento.
                        if (membros.Count == 0) filtro.SetElementIds(new[] { coluna.Id });
                    }
                    RemoverJoelho(existente);
                    doc.Regenerate();
                }
                var tronco = ParaEncaixe(coletor, indiceMantidoColetor, centro);
                var prumada = ParaEncaixe(coluna, plano.IndiceMantidoColuna, vertice);
                tronco.Ajustar();
                prumada.Ajustar();
                XYZ rumo = plano.DirecaoInspecao.EmPes().Normalize();
                var acesso = Tubo(coletor, centro, centro + rumo * (comprimentoInspecaoMm / Mm + FolgaDeEnsaio(coletor)));
                doc.Regenerate();
                var encaixe = EncaixeDiretoDaInspecao.Preparar(coluna, coletor, acesso, centro, vertice, subida);
                encaixe.Ligar(coluna, plano.IndiceMantidoColuna);
                var tampa = Tampar(acesso, rumo, comprimentoInspecaoMm / Mm);
                foreach (var selecao in selecoes)
                {
                    selecao.Value.Add(encaixe.Joelho.Id);
                    var filtro = (SelectionFilterElement)doc.GetElement(selecao.Key);
                    filtro.SetElementIds(selecao.Value);
                }
                foreach (int id in encaixe.Conferir(coluna, coletor, acesso))
                    OperacoesMep.AplicarFaseDaVista(doc, doc.GetElement(new ElementId(id)));
                foreach (var novo in new Element[] { acesso, tampa })
                    OperacoesMep.AplicarFaseDaVista(doc, novo);
                doc.Regenerate();
                return () =>
                {
                    foreach (var selecao in selecoes)
                        if (!(doc.GetElement(selecao.Key) is SelectionFilterElement filtro) ||
                            !selecao.Value.SetEquals(filtro.GetElementIds()))
                            throw new InvalidOperationException("A substituição do joelho alterou os membros de uma seleção salva.");
                    var atualColuna = TipoDeSistema(coluna);
                    var atualColetor = TipoDeSistema(coletor);
                    bool DaMontagem(ElementId id) => id == sistemaColuna || id == sistemaColetor;
                    if (!DaMontagem(atualColuna) || !DaMontagem(atualColetor) || TipoDeSistema(acesso) != atualColetor)
                        throw new InvalidOperationException("O Revit não conciliou os tipos de sistema da montagem com o coletor.");
                    tronco.Conferir(conferirSistema: false);
                    prumada.Conferir(conferirSistema: false);
                    encaixe.Conferir(coluna, coletor, acesso);
                    ConexoesDaPrevia.ConferirLigacoes(tampa, new[] { acesso });
                    if (ReducaoExcentricaDaCaixa.HaSobreposicaoComprovada(tampa, encaixe.Juncao))
                        throw new InvalidOperationException($"Com A de {comprimentoInspecaoMm:G} mm, o corpo do tampão se sobrepõe ao da junção. Aumente o comprimento A.");
                    if (Math.Abs(Eixo(acesso).Length * Mm - comprimentoInspecaoMm) > 0.5)
                        throw new InvalidOperationException("O encaixe do tampão alterou o comprimento A.");
                };
            }
        }

        private static double MinimoMm(Document doc) => Math.Max(2.54, doc.Application.ShortCurveTolerance * Mm);
        internal static double FolgaDeEnsaio(Pipe tubo) => Math.Max(500 / Mm, 12 * tubo.Diameter);

        private static Line Eixo(Pipe tubo) => (tubo.Location as LocationCurve)?.Curve as Line ??
            throw new InvalidOperationException("Escolha dois trechos retos de tubulação.");

        private static TrechoParaEncaixe ParaEncaixe(Pipe tubo, int mantida, XYZ vertice) =>
            new TrechoParaEncaixe(tubo, mantida, Eixo(tubo).GetEndPoint(mantida), vertice, protegerSistemasVizinhos: true);

        private static PlanoInspecao Planejar(Pipe coluna, Pipe coletor, int mantida, double distanciaMm)
        {
            if (!coluna.Document.Equals(coletor.Document) || coluna.Id == coletor.Id)
                throw new InvalidOperationException("Escolha dois tubos diferentes do mesmo modelo.");
            if (new[] { coluna, coletor }.Any(p => p.IsPlaceholder || p.Pinned || p.GroupId != ElementId.InvalidElementId ||
                p.ReferenceLevel == null))
                throw new InvalidOperationException("Escolha tubos físicos com nível de referência, editáveis e fora de grupos.");
            if (coluna.Diameter > coletor.Diameter + Tolerancia)
                throw new InvalidOperationException("O DN do coletor deve comportar o DN da coluna.");
            var v = Eixo(coluna);
            var h = Eixo(coletor);
            return PlanoInspecao.Calcular(v.GetEndPoint(0).EmMm(), v.GetEndPoint(1).EmMm(), h.GetEndPoint(0).EmMm(),
                h.GetEndPoint(1).EmMm(), mantida, distanciaMm, MinimoMm(coluna.Document));
        }

        private static FamilyInstance JoelhoExistente(Pipe coluna, Pipe coletor, PlanoInspecao plano, int mantida)
        {
            var pe = ConexoesDaPrevia.Ponta(coluna, Eixo(coluna).GetEndPoint(1 - plano.IndiceMantidoColuna));
            var entrada = ConexoesDaPrevia.Ponta(coletor, Eixo(coletor).GetEndPoint(1 - mantida));
            if (!pe.IsConnected && !entrada.IsConnected) return null;
            var vizinho = pe.AllRefs.Cast<Connector>().FirstOrDefault(c => c.ConnectorType == ConnectorType.End &&
                c.Owner is FamilyInstance && pe.IsConnectedTo(c))?.Owner as FamilyInstance;
            if (vizinho?.MEPModel is MechanicalFitting f && f.PartType == PartType.Elbow &&
                !vizinho.Pinned && vizinho.GroupId == ElementId.InvalidElementId)
            {
                var portas = ConexoesDaPrevia.PortasFisicas(vizinho).ToArray();
                if (portas.Length == 2 && portas.Any(c => c.IsConnectedTo(entrada))) return vizinho;
            }
            throw new InvalidOperationException("Escolha pontas livres ou dois tubos ligados entre si por um único joelho editável.");
        }

        private static void RemoverJoelho(FamilyInstance joelho)
        {
            // Famílias de catálogo podem conter anéis e luvas aninhados com suas próprias linhas de centro.
            var doc = joelho.Document;
            var proprios = new HashSet<ElementId>();
            using (var linhas = new ElementCategoryFilter(BuiltInCategory.OST_PipeFittingCenterLine))
            {
                void Incluir(FamilyInstance peca)
                {
                    if (!proprios.Add(peca.Id)) return;
                    proprios.UnionWith(peca.GetDependentElements(linhas));
                    foreach (var id in peca.GetSubComponentIds())
                        if (doc.GetElement(id) is FamilyInstance filha) Incluir(filha);
                }
                Incluir(joelho);
            }
            if (doc.Delete(joelho.Id).Any(id => !proprios.Contains(id)))
                throw new InvalidOperationException("A substituição do joelho removeria elementos externos à peça, como etiquetas.");
        }

        // As bolsas de cada família ocupam comprimentos diferentes. Medir a montagem em tubos
        // provisórios permite aproximar as duas peças sem encurtar a coluna por um valor fixo.
        private static double MedirEncaixes(Pipe coluna, Pipe coletor, PlanoInspecao plano)
        {
            var doc = coluna.Document;
            using (var sonda = new SubTransaction(doc))
            {
                if (sonda.Start() != TransactionStatus.Started) throw new InvalidOperationException("O Revit não iniciou a medição das bolsas.");
                double livre = FolgaDeEnsaio(coletor);
                XYZ rumo = plano.DirecaoInspecao.EmPes().Normalize();
                XYZ braco = (plano.VerticeJoelho.EmPes() - plano.CentroJuncao.EmPes()).Normalize();
                XYZ subida = (Eixo(coluna).GetEndPoint(plano.IndiceMantidoColuna) - plano.VerticeJoelho.EmPes()).Normalize();
                XYZ centro = plano.CentroJuncao.EmPes() + 4 * livre * subida.CrossProduct(braco).Normalize();
                XYZ vertice = centro + livre * braco;
                var saida = Tubo(coletor, centro, centro - livre * rumo);
                var acesso = Tubo(coletor, centro, centro + livre * rumo);
                doc.Regenerate();
                double distancia = EncaixeDiretoDaInspecao.Preparar(coluna, saida, acesso, centro, vertice, subida).DistanciaMm;
                if (sonda.RollBack() != TransactionStatus.RolledBack)
                    throw new InvalidOperationException("O Revit não desfez a montagem de medição.");
                return distancia;
            }
        }

        private static ElementId TipoDeSistema(Pipe tubo) => MontadorRamal.Sistema(tubo)?.Id ?? tubo.MEPSystem?.GetTypeId() ??
            throw new InvalidOperationException("O Revit precisa de um tipo de sistema de tubulação para criar os trechos da inspeção.");

        internal static Pipe Tubo(Pipe referencia, XYZ inicio, XYZ fim)
        {
            var tubo = Pipe.Create(referencia.Document, TipoDeSistema(referencia), referencia.GetTypeId(),
                referencia.ReferenceLevel.Id, inicio, fim);
            if (!tubo.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM).Set(referencia.Diameter))
                throw new InvalidOperationException("O tipo de tubo recusou o DN da montagem.");
            return tubo;
        }

        internal static FamilyInstance Joelho(Pipe coluna, Pipe diagonal, XYZ vertice, double anguloGraus = 45)
        {
            var doc = coluna.Document;
            FamilyInstance joelho;
            try { joelho = doc.Create.NewElbowFitting(ConexoesDaPrevia.Ponta(coluna, vertice), ConexoesDaPrevia.Ponta(diagonal, vertice)); }
            catch (Autodesk.Revit.Exceptions.InvalidOperationException ex)
            { throw new InvalidOperationException($"A regra de cotovelos do tubo não conseguiu inserir um joelho de {anguloGraus:0.#}° para este DN.", ex); }
            doc.Regenerate();
            if (!(joelho?.MEPModel is MechanicalFitting f) || f.PartType != PartType.Elbow)
                throw new InvalidOperationException($"O tipo do tubo precisa de um joelho de {anguloGraus:0.#}° compatível.");
            ConexoesDaPrevia.ConferirLigacoes(joelho, new[] { coluna, diagonal });
            ConexoesDaPrevia.ConferirAnguloDoJoelho(joelho, anguloGraus, PlanoInspecao.ToleranciaAngularGraus);
            return joelho;
        }

        private static FamilyInstance Tampar(Pipe acesso, XYZ rumo, double comprimento)
        {
            var doc = acesso.Document;
            var portas = ConectoresRevit.Pontas(acesso).ToArray();
            XYZ inicio = portas.Single(c => c.IsConnected).Origin;
            int pontaLivre = portas.Single(c => !c.IsConnected).Id;
            XYZ fim = inicio + comprimento * rumo;
            var local = (LocationCurve)acesso.Location;
            bool inicioNaJuncao = local.Curve.GetEndPoint(0).DistanceTo(inicio) < Tolerancia;
            var tampa = ColocarTampao(acesso, pontaLivre);
            Connector BocaTampa() => ConexoesDaPrevia.PortasFisicas(tampa).Single();
            Connector BocaTubo() => ConectoresRevit.DoRevit(acesso, pontaLivre);

            // Certas famílias alongam o tubo quando o Revit insere o tampão. Usamos a boca física
            // da peça já dimensionada para obter A, inclusive quando A é menor que esse alongamento.
            BocaTubo().DisconnectFrom(BocaTampa());
            doc.Regenerate();
            local.Curve = inicioNaJuncao ? Line.CreateBound(inicio, fim) : Line.CreateBound(fim, inicio);
            XYZ deslocamento = fim - BocaTampa().Origin;
            if (!deslocamento.IsZeroLength()) ElementTransformUtils.MoveElement(doc, tampa.Id, deslocamento);
            doc.Regenerate();
            if (BocaTubo().Origin.DistanceTo(fim) > Tolerancia || BocaTampa().Origin.DistanceTo(fim) > Tolerancia)
                throw new InvalidOperationException("O tubo ou o tampão não alcançou a posição indicada pelo comprimento A.");
            BocaTubo().ConnectTo(BocaTampa());
            doc.Regenerate();
            var naJuncao = ConexoesDaPrevia.Ponta(acesso, inicio);
            if (!naJuncao.IsConnected || naJuncao.Origin.DistanceTo(inicio) > Tolerancia ||
                !BocaTubo().IsConnectedTo(BocaTampa()) || BocaTampa().Origin.DistanceTo(fim) > Tolerancia)
                throw new InvalidOperationException("O Revit não manteve a extensão ligada à junção e ao tampão no comprimento A.");
            return tampa;
        }

        private static FamilyInstance ColocarTampao(Pipe acesso, int idPonta)
        {
            var doc = acesso.Document;
            try { PlumbingUtils.PlaceCapOnOpenEnds(doc, acesso.Id, acesso.GetTypeId()); }
            catch (Autodesk.Revit.Exceptions.InvalidOperationException ex)
            { throw new InvalidOperationException("Configure um tampão compatível com o DN nas preferências de roteamento do coletor.", ex); }
            doc.Regenerate();
            var ponta = ConectoresRevit.DoRevit(acesso, idPonta);
            var tampa = ponta.AllRefs.Cast<Connector>().FirstOrDefault(c => c.ConnectorType == ConnectorType.End &&
                c.Owner is FamilyInstance && ponta.IsConnectedTo(c))?.Owner as FamilyInstance;
            if (!(tampa?.MEPModel is MechanicalFitting f) || (f.PartType != PartType.Cap && f.PartType != PartType.EndCap) ||
                ConexoesDaPrevia.PortasFisicas(tampa).Count() != 1)
                throw new InvalidOperationException("A regra de tampões do coletor não produziu um tampão de uma boca para a inspeção.");
            return tampa;
        }
    }
}
