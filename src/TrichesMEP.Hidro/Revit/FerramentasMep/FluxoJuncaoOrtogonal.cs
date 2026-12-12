using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    internal static class FluxoJuncaoOrtogonal
    {
        private const string Titulo = "Junção ortogonal a 45°";
        private const double Mm = Medida.MmPorPe;

        internal static void Aplicar(Pipe principal, XYZ cliquePrincipal, Pipe ramal, XYZ cliqueRamal) =>
            AplicarComElevacao(principal, cliquePrincipal, ramal, cliqueRamal, null);

        internal static void AplicarComElevacao(Pipe principal, XYZ cliquePrincipal, Pipe ramal, XYZ cliqueRamal,
            Func<double, string, bool> confirmarElevacao)
        {
            ValidarTubos(principal, ramal);
            var doc = principal.Document;
            Line eixoP = Eixo(principal), eixoR = Eixo(ramal);
            XYZ direcaoOriginalP = eixoP.Direction, direcaoOriginalR = eixoR.Direction;
            var p0 = eixoP.GetEndPoint(0).EmMm();
            var p1 = eixoP.GetEndPoint(1).EmMm();
            var r0 = eixoR.GetEndPoint(0).EmMm();
            var r1 = eixoR.GetEndPoint(1).EmMm();
            var idP = principal.Id;
            var idR = ramal.Id;
            var redePrincipal = principal.MEPSystem?.Id;
            var sistemaP = MontadorRamal.Sistema(principal).Id;
            var sistemaR = MontadorRamal.Sistema(ramal).Id;
            double minimo = Math.Max(2.54, doc.Application.ShortCurveTolerance * Mm);
            var cliqueP = cliquePrincipal?.EmMm();
            var cliqueR = cliqueRamal?.EmMm();
            PlanoJuncaoOrtogonal Calcular(bool elevada, Ponto? medida = null, bool prolongar = false, bool admitirSubida = false) =>
                admitirSubida
                    ? PlanoJuncaoOrtogonal.ProporElevacaoPorSelecao(p0, p1, r0, r1, cliqueP, cliqueR, elevada, medida.Value, minimo)
                    : PlanoJuncaoOrtogonal.CalcularPorSelecao(p0, p1, r0, r1, cliqueP, cliqueR, elevada, medida, minimo, prolongar);
            var planta = Calcular(false);
            Log.Info(FormattableString.Invariant($"Junção ortogonal a 45°: coletor {idP.IntegerValue} clique {FormatarClique(cliqueP)}, ramal {idR.IntegerValue} clique {FormatarClique(cliqueR)}, desnível ramal−coletor no cruzamento {planta.DesnivelNoCruzamentoMm:R} mm."));
            var pontaOriginalMantida = eixoR.GetEndPoint(planta.IndiceMantidoRamal);
            var ponta = ConexoesDaPrevia.Ponta(ramal, eixoR.GetEndPoint(1 - planta.IndiceMantidoRamal));
            if (ponta.IsConnected) throw new InvalidOperationException("A ponta do ramal voltada à junção precisa estar livre.");

            // A medição usa as regras e os DNs do projeto. Toda sondagem roda dentro de uma
            // subtransação revertida antes de dividir o coletor ou alterar o ramal existente.
            using (var grupo = new TransactionGroup(doc, Titulo))
            {
                if (grupo.Start() != TransactionStatus.Started) throw new InvalidOperationException("O Revit não iniciou a junção ortogonal.");
                var candidatos = new List<(PlanoJuncaoOrtogonal Plano, bool Elevada)>();
                var erros = new List<string>();
                OperacoesMep.EmTransacao(doc, "Medir as bocas da junção e do joelho", () =>
                {
                    bool preferirElevada = planta.DesnivelNoCruzamentoMm > 0.5;
                    foreach (bool elevada in new[] { preferirElevada, !preferirElevada })
                    {
                        var rumo = elevada ? Calcular(true) : planta;
                        foreach (bool prolongar in elevada ? new[] { false, true } : new[] { false })
                        {
                            try
                            {
                                var deslocamento = Medir((Pipe)doc.GetElement(idP), (Pipe)doc.GetElement(idR), rumo, elevada, prolongar);
                                var candidato = Calcular(elevada, deslocamento, prolongar, confirmarElevacao != null && !prolongar);
                                candidatos.Add((candidato, elevada));
                            }
                            catch (Exception ex) when (FalhaDeEncaixe(ex))
                            {
                                erros.Add(ex.Message);
                            }
                        }
                    }
                });

                // OrderBy é estável: nas cotas originais, preserva a preferência entre os modos.
                // A medição em tubos de ensaio só estima a montagem. Testar o corte, as peças e
                // as ligações reais impede pedir autorização para uma subida que não cabe.
                foreach (var candidato in candidatos.OrderBy(c => c.Plano.ElevacaoRamalMm))
                {
                    var plano = candidato.Plano;
                    if (!TentarEncaixe(doc, plano, candidato.Elevada, Montar, confirmarElevacao, erros)) continue;
                    if (grupo.Assimilate() != TransactionStatus.Committed)
                        throw new InvalidOperationException("O Revit não confirmou a junção ortogonal.");
                    string montagem = !candidato.Elevada ? "em planta" : plano.ComprimentoDiagonalMm == 0 ? "elevada direta" : "elevada com trecho inclinado";
                    Log.Info(FormattableString.Invariant($"Junção ortogonal a 45° {montagem}, coletor {idP.IntegerValue}, ramal {idR.IntegerValue}, trecho entre peças {plano.ComprimentoDiagonalMm:0.###} mm, elevação do ramal {plano.ElevacaoRamalMm / 10.0:R} cm."));
                    return;
                }
                throw new InvalidOperationException("A junção e o joelho não alcançam o ramal nos eixos existentes. " +
                    string.Join(" ", erros.Distinct()));
            }

            string Montar(PlanoJuncaoOrtogonal plano, bool usarElevada)
            {
                var chegada = plano.ElevacaoRamalMm == 0 ? null : ElevacaoDaChegada.Preparar(
                    (Pipe)doc.GetElement(idR), (Pipe)doc.GetElement(idP), plano.IndiceMantidoRamal, plano.ElevacaoRamalMm);
                XYZ fixo = pontaOriginalMantida + XYZ.BasisZ * (plano.ElevacaoRamalMm / Mm);
                XYZ centro = plano.CentroJuncao.EmPes(), braco = plano.DirecaoBraco.EmPes().Normalize();
                var divisao = new MontadorRamal.PrincipalDividida((Pipe)doc.GetElement(idP), centro,
                    centro + braco, 45, PlanoInspecao.ToleranciaAngularGraus);
                var documentos = new DocumentacaoDasTomadas(doc, divisao.Tomadas);
                if (!MontarDivisao(false) && !MontarDivisao(true))
                    throw new InvalidOperationException("A divisão do coletor alteraria uma tomada ou sua documentação.");
                return chegada?.Alcance;

                bool MontarDivisao(bool manterHospedeiro)
                {
                    using (var tentativa = new TransactionGroup(doc, Titulo))
                    {
                        if (tentativa.Start() != TransactionStatus.Started) throw new InvalidOperationException("O Revit não iniciou a divisão.");
                        var tuboP = (Pipe)doc.GetElement(idP);
                        var tuboR = (Pipe)doc.GetElement(idR);
                        TrechoParaEncaixe trecho = null;
                        EncaixeDiretoDaInspecao encaixe = null;
                        try
                        {
                            OperacoesMep.EmTransacao(doc, "Unir o ramal ao coletor", () =>
                            {
                                if (chegada != null)
                                {
                                    chegada.Elevar();
                                    doc.Regenerate();
                                    tuboR = (Pipe)doc.GetElement(idR);
                                    if (Eixo(tuboR).GetEndPoint(plano.IndiceMantidoRamal).DistanceTo(fixo) > 1e-6)
                                        throw new InvalidOperationException("O ramal não alcançou a elevação autorizada na sua ponta mantida.");
                                }
                                trecho = new TrechoParaEncaixe(tuboR, plano.IndiceMantidoRamal, fixo, plano.BocaNoRamal.EmPes(), true);
                                divisao.Dividir(manterHospedeiro);
                                // Reproduzir a ordem das portas da sondagem independentemente da orientação original da linha.
                                XYZ jusante = plano.DirecaoJusantePrincipal.EmPes().Normalize();
                                bool primeiraAJusante = (Eixo(tuboP).Evaluate(0.5, true) - centro).DotProduct(jusante) > 0;
                                encaixe = Preparar(tuboR, primeiraAJusante ? tuboP : divisao.NovaMetade,
                                    primeiraAJusante ? divisao.NovaMetade : tuboP, centro, plano, usarElevada, plano.ComprimentoDiagonalMm > 0);
                                divisao.RegistrarJuncao(encaixe.Juncao);
                                encaixe.Ligar(tuboR, plano.IndiceMantidoRamal, plano.BocaNoRamal.EmPes(), plano.ComprimentoDiagonalMm / Mm);
                                foreach (int id in encaixe.Conferir(tuboR, tuboP, divisao.NovaMetade))
                                    OperacoesMep.AplicarFaseDaVista(doc, doc.GetElement(new ElementId(id)));
                                if (encaixe.TuboEntrePecas != null) OperacoesMep.AplicarFaseDaVista(doc, encaixe.TuboEntrePecas);
                                doc.Regenerate();
                            });
                        }
                        catch (MontadorRamal.TomadaPerdidaNoCorte) when (!manterHospedeiro)
                        {
                            return Reverter(tentativa);
                        }
                        if (!documentos.Preservada(doc)) return Reverter(tentativa);
                        if (redePrincipal != null) FluxoTe.PreservarRede(doc, idP, redePrincipal, divisao, documentos, Titulo);
                        divisao.Conferir(encaixe.PortaDoRamo);
                        // O Revit pode atribuir o sistema do coletor ao ramal quando os tipos são
                        // conciliáveis. Os vizinhos existentes continuam protegidos pelo trecho.
                        var atualR = MontadorRamal.Sistema(tuboR)?.Id;
                        if (atualR != sistemaR && atualR != sistemaP)
                            throw new InvalidOperationException("A união atribuiu ao ramal um sistema alheio aos tubos selecionados.");
                        trecho.Conferir(conferirSistema: false);
                        encaixe.Conferir(tuboR, tuboP, divisao.NovaMetade);
                        TrechoParaEncaixe.ConferirDirecao(tuboP, direcaoOriginalP);
                        TrechoParaEncaixe.ConferirDirecao(divisao.NovaMetade, direcaoOriginalP);
                        TrechoParaEncaixe.ConferirDirecao(tuboR, direcaoOriginalR);
                        chegada?.Conferir();
                        if (tentativa.Assimilate() != TransactionStatus.Committed) throw new InvalidOperationException("O Revit não confirmou o encaixe.");
                        return true;
                    }
                }
            }
        }

        private static void ValidarTubos(Pipe principal, Pipe ramal)
        {
            if (!principal.Document.Equals(ramal.Document) || principal.Id == ramal.Id)
                throw new InvalidOperationException("Selecione dois tubos diferentes do mesmo modelo.");
            if (new[] { principal, ramal }.Any(p => p.IsPlaceholder || p.Pinned || p.GroupId != ElementId.InvalidElementId ||
                p.ReferenceLevel == null || MontadorRamal.Sistema(p) == null))
                throw new InvalidOperationException("Selecione tubos físicos editáveis, com nível e sistema de tubulação.");
            if (ramal.Diameter > principal.Diameter + 0.5 / Mm)
                throw new InvalidOperationException("O DN do coletor deve comportar o DN do ramal.");
        }

        private static bool TentarEncaixe(Document doc, PlanoJuncaoOrtogonal plano, bool elevada,
            Func<PlanoJuncaoOrtogonal, bool, string> montar, Func<double, string, bool> confirmarElevacao,
            ICollection<string> erros)
        {
            bool pedirSubida = plano.ElevacaoRamalMm > 0;
            string alcance;
            using (var ensaio = new TransactionGroup(doc, Titulo))
            {
                if (ensaio.Start() != TransactionStatus.Started)
                    throw new InvalidOperationException("O Revit não iniciou o ensaio de encaixe.");
                try { alcance = montar(plano, elevada); }
                catch (Exception ex) when (FalhaDeEncaixe(ex))
                {
                    Reverter(ensaio);
                    erros.Add(ex.Message);
                    return false;
                }
                if (pedirSubida) Reverter(ensaio);
                else if (ensaio.Assimilate() != TransactionStatus.Committed)
                    throw new InvalidOperationException("O Revit não confirmou o encaixe.");
            }

            // A confirmação ocorre com o ensaio desfeito. Cancelar encerra a operação inteira.
            if (pedirSubida)
            {
                if (!confirmarElevacao(plano.ElevacaoRamalMm, alcance)) throw new OperationCanceledException();
                montar(plano, elevada);
            }
            return true;
        }

        private static string FormatarClique(Ponto? clique) => clique is Ponto p
            ? FormattableString.Invariant($"({p.X:R},{p.Y:R},{p.Z:R}) mm")
            : "sem direção na vista";

        private static bool FalhaDeEncaixe(Exception ex) => ex is InvalidOperationException ||
            ex is Autodesk.Revit.Exceptions.InvalidOperationException || ex is Autodesk.Revit.Exceptions.ArgumentException;

        private static Ponto Medir(Pipe principal, Pipe ramal, PlanoJuncaoOrtogonal plano, bool elevada, bool prolongar)
        {
            var doc = principal.Document;
            using (var sonda = new SubTransaction(doc))
            {
                if (sonda.Start() != TransactionStatus.Started) throw new InvalidOperationException("O Revit não iniciou a medição das peças.");
                double folga = FluxoInspecao.FolgaDeEnsaio(principal);
                XYZ centro = plano.CentroJuncao.EmPes() + XYZ.BasisZ * (5 * folga);
                XYZ jusante = plano.DirecaoJusantePrincipal.EmPes().Normalize();
                var saida = FluxoInspecao.Tubo(principal, centro, centro + folga * jusante);
                var entrada = FluxoInspecao.Tubo(principal, centro - folga * jusante, centro);
                doc.Regenerate();
                var encaixe = Preparar(ramal, saida, entrada, centro, plano, elevada, prolongar);
                var medida = encaixe.DeslocamentoBoca(centro).EmMm();
                if (sonda.RollBack() != TransactionStatus.RolledBack) throw new InvalidOperationException("O Revit não desfez a medição das peças.");
                return medida;
            }
        }

        private static EncaixeDiretoDaInspecao Preparar(Pipe ramal, Pipe saida, Pipe entrada, XYZ centro,
            PlanoJuncaoOrtogonal plano, bool elevada, bool prolongar)
        {
            XYZ braco = plano.DirecaoBraco.EmPes().Normalize();
            XYZ rumoRamal = plano.DirecaoRamal.EmPes().Normalize();
            return EncaixeDiretoDaInspecao.Preparar(ramal, saida, entrada, centro, centro + braco, rumoRamal,
                elevada ? 90 : 45, inverterLuva: elevada, ligacaoDireta: !prolongar);
        }

        private static bool Reverter(TransactionGroup tentativa)
        {
            if (tentativa.RollBack() != TransactionStatus.RolledBack)
                throw new InvalidOperationException("O Revit não conseguiu reverter a tentativa de corte.");
            return false;
        }

        private static Line Eixo(Pipe tubo) => (tubo.Location as LocationCurve)?.Curve as Line ??
            throw new InvalidOperationException("Selecione dois trechos retos de tubulação.");
    }
}
