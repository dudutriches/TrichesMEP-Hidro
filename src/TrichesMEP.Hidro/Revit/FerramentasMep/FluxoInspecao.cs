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
            AplicarNoPeDaColuna(coluna, coletor, mantida, escolherComprimento);
        }

        internal static void AplicarSelecaoHorizontal(Pipe coletor, XYZ cliqueColetor, Pipe ramal, XYZ cliqueRamal,
            Func<double, bool, double> escolherComprimento) =>
            AplicarSelecaoHorizontalComElevacao(coletor, cliqueColetor, ramal, cliqueRamal, escolherComprimento, null);

        internal static void AplicarSelecaoHorizontalComElevacao(Pipe coletor, XYZ cliqueColetor, Pipe ramal, XYZ cliqueRamal,
            Func<double, bool, double> escolherComprimento, Func<double, string, bool> confirmarElevacao)
        {
            ValidarTubos(ramal, coletor);
            double minimo = MinimoMm(coletor.Document);
            var eixoP = Eixo(coletor);
            var eixoR = Eixo(ramal);
            var p0 = eixoP.GetEndPoint(0).EmMm();
            var p1 = eixoP.GetEndPoint(1).EmMm();
            var r0 = eixoR.GetEndPoint(0).EmMm();
            var r1 = eixoR.GetEndPoint(1).EmMm();
            var cliqueP = cliqueColetor?.EmMm();
            var cliqueR = cliqueRamal?.EmMm();
            PlanoJuncaoOrtogonal PlanejarHorizontal(Ponto? medidaMm) => confirmarElevacao == null
                ? PlanoJuncaoOrtogonal.CalcularInspecaoHorizontal(p0, p1, r0, r1, cliqueP, cliqueR, medidaMm, minimo)
                : PlanoJuncaoOrtogonal.ProporElevacaoInspecaoHorizontal(p0, p1, r0, r1, cliqueP, cliqueR, medidaMm, minimo);

            var direcoes = PlanejarHorizontal(null);
            Log.Info(FormattableString.Invariant($"Inspeção horizontal: coletor {coletor.Id.IntegerValue}, ramal {ramal.Id.IntegerValue}, desnível ramal−coletor no cruzamento {direcoes.DesnivelNoCruzamentoMm:R} mm."));
            XYZ rumoAcesso = -direcoes.DirecaoJusantePrincipal.EmPes().Normalize();
            XYZ rumoRamal = direcoes.DirecaoRamal.EmPes().Normalize();
            XYZ braco = direcoes.DirecaoBraco.EmPes().Normalize();
            PosicaoDeEncaixe Posicionar()
            {
                var medida = MedirEncaixes(ramal, coletor, direcoes.CentroJuncao.EmPes(), rumoAcesso, braco, rumoRamal);
                var final = PlanejarHorizontal(medida.DeslocamentoBocaMm);
                var centro = final.CentroJuncao.EmPes();
                return new PosicaoDeEncaixe(centro, centro + braco, rumoAcesso, rumoRamal, final.BocaNoRamal.EmPes(),
                    final.ElevacaoRamalMm);
            }

            Criar(ramal, coletor, direcoes.IndiceMantidoRamal, direcoes.IndiceMantidoPrincipal, escolherComprimento,
                "Criar inspeção horizontal", Posicionar, confirmarElevacao);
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

        internal static void Aplicar(Pipe coluna, Pipe coletor, int indiceMantidoColetor, double comprimentoInspecaoMm) =>
            AplicarNoPeDaColuna(coluna, coletor, indiceMantidoColetor, (minimo, substituir) => comprimentoInspecaoMm);

        private static void AplicarNoPeDaColuna(Pipe coluna, Pipe coletor, int indiceMantidoColetor,
            Func<double, bool, double> escolherComprimento)
        {
            ValidarTubos(coluna, coletor);
            double minimo = MinimoMm(coluna.Document);
            var direcoes = Planejar(coluna, coletor, indiceMantidoColetor, 2 * minimo);
            PosicaoDeEncaixe Posicionar()
            {
                XYZ centro = direcoes.CentroJuncao.EmPes();
                XYZ vertice = direcoes.VerticeJoelho.EmPes();
                XYZ rumoAcesso = direcoes.DirecaoInspecao.EmPes().Normalize();
                XYZ braco = (vertice - centro).Normalize();
                XYZ topo = Eixo(coluna).GetEndPoint(direcoes.IndiceMantidoColuna);
                var medida = MedirEncaixes(coluna, coletor, centro, rumoAcesso, braco, (topo - vertice).Normalize());
                var plano = Planejar(coluna, coletor, indiceMantidoColetor, medida.DistanciaMm);
                vertice = plano.VerticeJoelho.EmPes();
                return new PosicaoDeEncaixe(plano.CentroJuncao.EmPes(), vertice, rumoAcesso, (topo - vertice).Normalize());
            }

            Criar(coluna, coletor, direcoes.IndiceMantidoColuna, indiceMantidoColetor, escolherComprimento,
                "Criar inspeção no pé da coluna", Posicionar);
        }

        // Na montagem horizontal, a boca medida fica no eixo original do ramal.
        // No pé da coluna, o encaixe usa a boca física do joelho já posicionado.
        private sealed class PosicaoDeEncaixe
        {
            internal PosicaoDeEncaixe(XYZ centro, XYZ vertice, XYZ rumoAcesso, XYZ rumoChegada, XYZ bocaNoEixo = null,
                double elevacaoRamalMm = 0)
            {
                Centro = centro;
                VerticeJoelho = vertice;
                RumoAcesso = rumoAcesso;
                RumoChegada = rumoChegada;
                BocaNoEixo = bocaNoEixo;
                ElevacaoRamalMm = elevacaoRamalMm;
            }

            internal XYZ Centro { get; }
            internal XYZ VerticeJoelho { get; }
            internal XYZ RumoAcesso { get; }
            internal XYZ RumoChegada { get; }
            internal XYZ BocaNoEixo { get; }
            internal double ElevacaoRamalMm { get; }
        }

        private static void Criar(Pipe chegada, Pipe coletor, int indiceMantidoChegada, int indiceMantidoColetor,
            Func<double, bool, double> escolherComprimento, string titulo, Func<PosicaoDeEncaixe> posicionar,
            Func<double, string, bool> confirmarElevacao = null)
        {
            var doc = coletor.Document;
            double minimo = MinimoMm(doc);
            var existente = JoelhoExistente(chegada, coletor, indiceMantidoChegada, indiceMantidoColetor);
            double comprimentoInspecaoMm = escolherComprimento(minimo, existente != null);
            if (!Medida.Positivo(comprimentoInspecaoMm) || comprimentoInspecaoMm <= minimo)
                throw new InvalidOperationException("O comprimento A é insuficiente para criar o tubo de inspeção.");
            Log.Info(FormattableString.Invariant($"{titulo}: chegada {chegada.Id.IntegerValue}, coletor {coletor.Id.IntegerValue}, A={comprimentoInspecaoMm:R} mm."));
            var ajustes = PipeSettings.GetPipeSettings(doc);
            if (ajustes.FittingAngleUsage == FittingAngleUsage.UseSpecificAngles && !ajustes.GetSpecificFittingAngleStatus(45))
                throw new InvalidOperationException("Habilite 45° nas configurações de tubulação do projeto.");

            var sistemaChegada = TipoDeSistema(chegada);
            XYZ direcaoChegada = Eixo(chegada).Direction, direcaoColetor = Eixo(coletor).Direction;
            var sistemaColetor = TipoDeSistema(coletor);
            var idChegada = chegada.Id;
            var idColetor = coletor.Id;
            var idJoelho = existente?.Id;
            var pontaMantida = Eixo(chegada).GetEndPoint(indiceMantidoChegada);
            PosicaoDeEncaixe posicao = null;
            string alcance = null;

            // A montagem completa testa as ligações e o tampão. Se precisar subir o ramal,
            // desfazemos inclusive a troca do joelho antes de oferecer a alteração ao usuário.
            ExecutarMontagem(autorizada: false);
            if (posicao.ElevacaoRamalMm == 0) return;
            if (confirmarElevacao == null || !confirmarElevacao(posicao.ElevacaoRamalMm, alcance))
                throw new OperationCanceledException();

            // Referências a peças removidas no ensaio podem ter sido invalidadas pelo Revit.
            chegada = (Pipe)doc.GetElement(idChegada);
            coletor = (Pipe)doc.GetElement(idColetor);
            if (idJoelho != null) existente = (FamilyInstance)doc.GetElement(idJoelho);
            ExecutarMontagem(autorizada: true);
            Log.Info(FormattableString.Invariant($"{titulo}: coletor {idColetor.IntegerValue}, ramal {idChegada.IntegerValue}, subida aplicada {posicao.ElevacaoRamalMm:R} mm."));

            void ExecutarMontagem(bool autorizada)
            {
                using var grupo = new TransactionGroup(doc, titulo);
                if (grupo.Start() != TransactionStatus.Started)
                    throw new InvalidOperationException("O Revit não iniciou a montagem da inspeção.");
                Action conferir = null;
                OperacoesMep.EmTransacao(doc, "Montar junção, joelho e tampão", () => conferir = Montar());
                // A atribuição dos sistemas pode mudar ao confirmar a transação. O grupo permite desfazer a montagem inteira.
                conferir();
                if (!autorizada && posicao.ElevacaoRamalMm > 0)
                {
                    if (grupo.RollBack() != TransactionStatus.RolledBack)
                        throw new InvalidOperationException("O Revit não conseguiu desfazer o ensaio da inspeção horizontal.");
                    return;
                }
                if (grupo.Assimilate() != TransactionStatus.Committed)
                    throw new InvalidOperationException("O Revit não confirmou a inspeção.");
            }

            Action Montar()
            {
                posicao ??= posicionar();
                XYZ centro = posicao.Centro, rumo = posicao.RumoAcesso;
                var selecoes = new Dictionary<ElementId, HashSet<ElementId>>();
                if (existente != null)
                {
                    foreach (SelectionFilterElement filtro in new FilteredElementCollector(doc).OfClass(typeof(SelectionFilterElement)))
                    {
                        var membros = new HashSet<ElementId>(filtro.GetElementIds());
                        if (!membros.Remove(existente.Id)) continue;
                        selecoes.Add(filtro.Id, membros);
                        // Mantém a seleção com um membro válido durante a troca do seu único elemento.
                        if (membros.Count == 0) filtro.SetElementIds(new[] { chegada.Id });
                    }
                    RemoverJoelho(existente);
                    doc.Regenerate();
                }
                ElevacaoDaChegada elevacao = null;
                if (posicao.ElevacaoRamalMm > 0)
                {
                    elevacao = ElevacaoDaChegada.Preparar(chegada, coletor, indiceMantidoChegada, posicao.ElevacaoRamalMm);
                    alcance = elevacao.Alcance;
                    elevacao.Elevar();
                    var prevista = pontaMantida + XYZ.BasisZ * (posicao.ElevacaoRamalMm / Mm);
                    if (Eixo(chegada).GetEndPoint(indiceMantidoChegada).DistanceTo(prevista) > 1e-6)
                        throw new InvalidOperationException("O ramal não atingiu a elevação calculada na ponta mantida.");
                }
                var tronco = ParaEncaixe(coletor, indiceMantidoColetor, centro);
                var trechoChegada = ParaEncaixe(chegada, indiceMantidoChegada, posicao.BocaNoEixo ?? posicao.VerticeJoelho);
                tronco.Ajustar();
                trechoChegada.Ajustar();
                var acesso = Tubo(coletor, centro, centro + rumo * (comprimentoInspecaoMm / Mm + FolgaDeEnsaio(coletor)));
                doc.Regenerate();
                var encaixe = EncaixeDiretoDaInspecao.Preparar(chegada, coletor, acesso, centro, posicao.VerticeJoelho, posicao.RumoChegada);
                encaixe.Ligar(chegada, indiceMantidoChegada, posicao.BocaNoEixo);
                var tampa = Tampar(acesso, rumo, comprimentoInspecaoMm / Mm);
                foreach (var selecao in selecoes)
                {
                    selecao.Value.Add(encaixe.Joelho.Id);
                    var filtro = (SelectionFilterElement)doc.GetElement(selecao.Key);
                    filtro.SetElementIds(selecao.Value);
                }
                foreach (int id in encaixe.Conferir(chegada, coletor, acesso))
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
                    var atualChegada = TipoDeSistema(chegada);
                    var atualColetor = TipoDeSistema(coletor);
                    bool DaMontagem(ElementId id) => id == sistemaChegada || id == sistemaColetor;
                    if (!DaMontagem(atualChegada) || !DaMontagem(atualColetor) || TipoDeSistema(acesso) != atualColetor)
                        throw new InvalidOperationException("O Revit não conciliou os tipos de sistema da montagem com o coletor.");
                    tronco.Conferir(conferirSistema: false);
                    trechoChegada.Conferir(conferirSistema: false);
                    elevacao?.Conferir();
                    if (posicao.BocaNoEixo != null)
                    {
                        TrechoParaEncaixe.ConferirDirecao(chegada, direcaoChegada);
                        TrechoParaEncaixe.ConferirDirecao(coletor, direcaoColetor);
                    }
                    encaixe.Conferir(chegada, coletor, acesso);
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

        private static void ValidarTubos(Pipe chegada, Pipe coletor)
        {
            if (!chegada.Document.Equals(coletor.Document) || chegada.Id == coletor.Id)
                throw new InvalidOperationException("Escolha dois tubos diferentes do mesmo modelo.");
            if (new[] { chegada, coletor }.Any(p => p.IsPlaceholder || p.Pinned || p.GroupId != ElementId.InvalidElementId ||
                p.ReferenceLevel == null))
                throw new InvalidOperationException("Escolha tubos físicos com nível de referência, editáveis e fora de grupos.");
            if (chegada.Diameter > coletor.Diameter + Tolerancia)
                throw new InvalidOperationException("O DN do coletor deve comportar o DN do tubo de chegada.");
        }

        private static PlanoInspecao Planejar(Pipe coluna, Pipe coletor, int mantida, double distanciaMm)
        {
            var v = Eixo(coluna);
            var h = Eixo(coletor);
            return PlanoInspecao.Calcular(v.GetEndPoint(0).EmMm(), v.GetEndPoint(1).EmMm(), h.GetEndPoint(0).EmMm(),
                h.GetEndPoint(1).EmMm(), mantida, distanciaMm, MinimoMm(coluna.Document));
        }

        private static FamilyInstance JoelhoExistente(Pipe chegada, Pipe coletor, int mantidaChegada, int mantidaColetor)
        {
            var pe = ConexoesDaPrevia.Ponta(chegada, Eixo(chegada).GetEndPoint(1 - mantidaChegada));
            var entrada = ConexoesDaPrevia.Ponta(coletor, Eixo(coletor).GetEndPoint(1 - mantidaColetor));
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

        // O catálogo determina o recuo das bolsas. A medição ocorre em tubos provisórios fora da montagem.
        private static (double DistanciaMm, Ponto DeslocamentoBocaMm) MedirEncaixes(Pipe chegada, Pipe coletor,
            XYZ centroPlanejado, XYZ rumoAcesso, XYZ braco, XYZ rumoChegada)
        {
            var doc = chegada.Document;
            using (var sonda = new SubTransaction(doc))
            {
                if (sonda.Start() != TransactionStatus.Started) throw new InvalidOperationException("O Revit não iniciou a medição das bolsas.");
                double livre = FolgaDeEnsaio(coletor);
                XYZ centro = centroPlanejado + 4 * livre * rumoChegada.CrossProduct(braco).Normalize();
                XYZ vertice = centro + livre * braco;
                var saida = Tubo(coletor, centro, centro - livre * rumoAcesso);
                var acesso = Tubo(coletor, centro, centro + livre * rumoAcesso);
                doc.Regenerate();
                var encaixe = EncaixeDiretoDaInspecao.Preparar(chegada, saida, acesso, centro, vertice, rumoChegada);
                var medida = (encaixe.DistanciaMm, encaixe.DeslocamentoBoca(centro).EmMm());
                if (sonda.RollBack() != TransactionStatus.RolledBack)
                    throw new InvalidOperationException("O Revit não desfez a montagem de medição.");
                return medida;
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
