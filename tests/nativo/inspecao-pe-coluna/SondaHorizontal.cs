using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;

public static partial class TaskCommand
{
    delegate void AplicarHorizontal(Pipe coletor, XYZ cliqueColetor, Pipe ramal, XYZ cliqueRamal,
        Func<double, bool, double> escolherComprimento);
    delegate void AplicarHorizontalComElevacao(Pipe coletor, XYZ cliqueColetor, Pipe ramal, XYZ cliqueRamal,
        Func<double, bool, double> escolherComprimento, Func<double, string, bool> confirmarElevacao);

    enum Subida { SemConfirmacao, Aceitar, Recusar, PrumadaFixada, PrumadaMovel, EmNivel, RamalAcima }

    static IEnumerable<Dictionary<string, object>> CasosHorizontais(Document doc, Type fluxo, PipeType tipo,
        PipingSystemType sistema, Level nivel)
    {
        var metodo = fluxo.GetMethod("AplicarSelecaoHorizontal", BindingFlags.NonPublic | BindingFlags.Static);
        if (metodo == null) throw new MissingMethodException(fluxo.FullName, "AplicarSelecaoHorizontal");
        var aplicar = (AplicarHorizontal)Delegate.CreateDelegate(typeof(AplicarHorizontal), metodo);
        yield return CasoHorizontal(doc, tipo, sistema, nivel, aplicar, "L nivelado DN 100", 150);
        yield return CasoHorizontal(doc, tipo, sistema, nivel, aplicar, "eixos invertidos, acesso de 22 cm", 220,
            inverter: true);
        yield return CasoHorizontal(doc, tipo, sistema, nivel, aplicar, "cruzamento interno", 150, cruzamento: true);
        yield return CasoHorizontal(doc, tipo, sistema, nivel, aplicar, "joelho e seleção salva", 150, existente: true);
        yield return CasoHorizontal(doc, tipo, sistema, nivel, aplicar, "sistemas distintos", 150, misto: true);
        yield return CasoHorizontal(doc, tipo, sistema, nivel, aplicar, "coletor a 1% e ramal a 2%", 150,
            decliveColetor: 0.01, decliveRamal: 0.02);
        yield return CasoHorizontal(doc, tipo, sistema, nivel, aplicar, "cruzamento em cotas diferentes", 150,
            desnivel: 120);
        yield return CasoHorizontal(doc, tipo, sistema, nivel, aplicar, "prumada de 3 m com deriva lateral de 2 mm", 150,
            prumada: true);
        yield return CasoHorizontal(doc, tipo, sistema, nivel, aplicar, "ponta descartada com tampão conectado", 150,
            bloquearPonta: true);
        yield return CasoHorizontal(doc, tipo, sistema, nivel, aplicar, "tampão interfere na junção", 2.6);
        yield return CasoHorizontal(doc, tipo, sistema, nivel, aplicar, "cancelar antes de substituir joelho", 150,
            existente: true, cancelar: true);

        var novo = fluxo.GetMethod("AplicarSelecaoHorizontalComElevacao", BindingFlags.NonPublic | BindingFlags.Static);
        if (novo == null) throw new MissingMethodException(fluxo.FullName, "AplicarSelecaoHorizontalComElevacao");
        var elevar = (AplicarHorizontalComElevacao)Delegate.CreateDelegate(typeof(AplicarHorizontalComElevacao), novo);
        foreach (Subida caso in Enum.GetValues(typeof(Subida)))
            yield return CasoSubida(doc, tipo, sistema, nivel, elevar, caso);
    }

    static Dictionary<string, object> CasoSubida(Document doc, PipeType tipo, PipingSystemType sistema, Level nivel,
        AplicarHorizontalComElevacao aplicar, Subida caso)
    {
        // Reprodução do encontro do journal. O desnível dos eixos não é a medida de encaixe das peças.
        bool emNivel = caso == Subida.EmNivel;
        double desnivel = emNivel ? 0 : caso == Subida.RamalAcima ? 7.934 : -7.934;
        var r = new Dictionary<string, object> { { "caso", "Elevação horizontal: " + caso },
            { "desnivelNoCruzamentoMm", desnivel }, { "aprovado", false } };
        using (var grupo = new TransactionGroup(doc, "QA elevação da inspeção horizontal"))
        {
            grupo.Start();
            try
            {
                var centro = new XYZ(500, 500, nivel.Elevation + 1000 / Mm);
                var chegada = centro + desnivel / Mm * XYZ.BasisZ;
                var saida = centro + new XYZ(3000, 0, emNivel ? 0 : -30) / Mm;
                var ponta = chegada + new XYZ(0, 2500, emNivel ? 0 : 2500 * 0.0071925) / Mm;
                Pipe coletor, ramal;
                ElementId idPrumada = null, idCurva = null;
                var topo = ponta + 3000 / Mm * XYZ.BasisZ;
                using (var t = new Transaction(doc, "Tubos de ensaio da elevação"))
                {
                    t.Start();
                    coletor = NovoTubo(doc, sistema, tipo, nivel, centro, saida);
                    ramal = NovoTubo(doc, sistema, tipo, nivel, ponta, chegada);
                    if (caso == Subida.PrumadaFixada || caso == Subida.PrumadaMovel)
                    {
                        var prumada = NovoTubo(doc, sistema, tipo, nivel, ponta, topo);
                        doc.Regenerate();
                        idCurva = doc.Create.NewElbowFitting(Portas(ramal).OrderBy(p => p.Origin.DistanceTo(ponta)).First(),
                            Portas(prumada).OrderBy(p => p.Origin.DistanceTo(ponta)).First()).Id;
                        doc.Regenerate();
                        if (caso == Subida.PrumadaFixada) prumada.Pinned = true;
                        idPrumada = prumada.Id;
                    }
                    if (t.Commit() != TransactionStatus.Committed) throw new InvalidOperationException("Falha ao preparar a chegada.");
                }

                var idC = coletor.Id;
                var idR = ramal.Id;
                var ids = idPrumada == null ? new[] { idC, idR } : new[] { idC, idR, idPrumada };
                var mantida = Portas(ramal).OrderBy(p => p.Origin.DistanceTo(ponta)).First().Origin;
                var direcao = ((Line)((LocationCurve)ramal.Location).Curve).Direction;
                Func<string[]> bocas = () => Extremidades(ids.Select(id => (Pipe)doc.GetElement(id)).ToArray());
                var antes = Elementos(doc);
                var originais = bocas();
                Func<bool> intacto = () => !doc.IsModifiable && antes.SetEquals(Elementos(doc)) &&
                    originais.SequenceEqual(bocas()) && (idPrumada == null ||
                        doc.GetElement(idPrumada).Pinned == (caso == Subida.PrumadaFixada));
                int ofertas = 0, pedidos = 0;
                double subida = 0;
                bool intactoAoPerguntar = true;
                Func<double, string, bool> confirmar = (mm, alcance) =>
                {
                    ofertas++;
                    subida = mm;
                    r["alcance"] = alcance;
                    intactoAoPerguntar &= intacto() && !string.IsNullOrWhiteSpace(alcance);
                    return caso != Subida.Recusar;
                };
                Exception falha = null;
                try
                {
                    aplicar(coletor, saida, ramal, ponta, (minimo, substituir) => { pedidos++; return 150; },
                        caso == Subida.SemConfirmacao ? null : confirmar);
                }
                catch (Exception ex) { falha = ex; }
                r["pedidos"] = pedidos;
                r["ofertas"] = ofertas;
                r["subidaPropostaMm"] = subida;
                r["intactoAoPerguntar"] = intactoAoPerguntar;
                bool devePerguntar = caso == Subida.Aceitar || caso == Subida.Recusar || caso == Subida.PrumadaMovel;
                bool proposta = intactoAoPerguntar && (devePerguntar
                    ? ofertas == 1 && subida > 0 && !double.IsInfinity(subida) : ofertas == 0);
                if (falha != null)
                {
                    r["recusa"] = falha.Message;
                    bool restaurado = intacto();
                    r["intactoNaRecusa"] = restaurado;
                    bool esperada = caso == Subida.Recusar ? falha is OperationCanceledException :
                        falha is InvalidOperationException && (caso == Subida.SemConfirmacao ||
                        caso == Subida.RamalAcima && falha.Message.Contains("baixar") ||
                        caso == Subida.PrumadaFixada && falha.Message.IndexOf("fixad", StringComparison.OrdinalIgnoreCase) >= 0);
                    r["aprovado"] = proposta && esperada && restaurado;
                    return r;
                }

                coletor = (Pipe)doc.GetElement(idC);
                ramal = (Pipe)doc.GetElement(idR);
                XYZ prevista = mantida + subida / Mm * XYZ.BasisZ;
                XYZ final = Portas(ramal).OrderBy(p => p.Origin.DistanceTo(prevista)).First().Origin;
                var eixo = (Line)((LocationCurve)ramal.Location).Curve;
                double erroRamal = eixo.Direction.CrossProduct(direcao).GetLength();
                r["subidaExecutadaMm"] = (final.Z - mantida.Z) * Mm;
                r["erroAngularRamalSeno"] = erroRamal;
                bool montagem = Medir(r, ramal, coletor, prevista, saida, centro, 150, idPrumada == null);
                if (idPrumada != null)
                {
                    var prumada = (Pipe)doc.GetElement(idPrumada);
                    var vizinhos = Vizinhos(doc.GetElement(idCurva)).Select(p => p.Id).ToArray();
                    bool preservada = Portas(prumada).Any(p => p.Origin.DistanceTo(topo) * Mm < 0.05) &&
                        vizinhos.Length == 2 && vizinhos.Contains(idR) && vizinhos.Contains(idPrumada);
                    r["prumadaPreservada"] = preservada;
                    montagem &= preservada;
                }
                r["aprovado"] = (caso == Subida.Aceitar || caso == Subida.PrumadaMovel || emNivel) && proposta && pedidos == 1 &&
                    montagem && erroRamal < 1e-6 && final.DistanceTo(prevista) * Mm < 0.05;
            }
            catch (Exception ex) { r["falhaDoEnsaio"] = ex.ToString(); }
            finally { if (grupo.RollBack() != TransactionStatus.RolledBack) throw new InvalidOperationException("Falha ao restaurar o ensaio de elevação."); }
        }
        return r;
    }

    static Dictionary<string, object> CasoHorizontal(Document doc, PipeType tipo, PipingSystemType sistema, Level nivel,
        AplicarHorizontal aplicar, string nome, double a, bool inverter = false, bool cruzamento = false,
        bool existente = false, bool misto = false, double decliveColetor = 0, double decliveRamal = 0,
        double desnivel = 0, bool cancelar = false, bool prumada = false, bool bloquearPonta = false)
    {
        var r = new Dictionary<string, object> { { "caso", nome }, { "aprovado", false } };
        using (var grupo = new TransactionGroup(doc, "QA inspeção horizontal"))
        {
            grupo.Start();
            try
            {
                var centro = new XYZ(500, 500, nivel.Elevation + 1000 / Mm);
                var eixoC = new XYZ(inverter ? -1 : 1, 0, -decliveColetor);
                var eixoR = new XYZ(0, inverter ? -1 : 1, decliveRamal);
                var farC = centro + 3000 / Mm * eixoC;
                var origemR = centro + desnivel / Mm * XYZ.BasisZ;
                var farR = origemR + (prumada ? new XYZ(0, 2, 3000) / Mm : 2500 / Mm * eixoR);
                var nearC = cruzamento ? centro - 1800 / Mm * eixoC : centro;
                var nearR = cruzamento ? origemR - 1700 / Mm * eixoR : origemR;
                Pipe coletor, ramal;
                ElementId joelho = null, filtro = null, bloqueio = null;
                var sistemaR = sistema;
                using (var t = new Transaction(doc, "Montar tubos da bancada horizontal"))
                {
                    t.Start();
                    if (misto) sistemaR = (PipingSystemType)sistema.Duplicate("QA-Horizontal-" + Guid.NewGuid().ToString("N"));
                    coletor = NovoTubo(doc, sistema, tipo, nivel, inverter ? farC : nearC, inverter ? nearC : farC);
                    ramal = NovoTubo(doc, sistemaR, tipo, nivel, inverter ? nearR : farR, inverter ? farR : nearR);
                    if (existente)
                    {
                        doc.Regenerate();
                        joelho = doc.Create.NewElbowFitting(Portas(coletor).OrderBy(p => p.Origin.DistanceTo(centro)).First(),
                            Portas(ramal).OrderBy(p => p.Origin.DistanceTo(centro)).First()).Id;
                        var selecao = SelectionFilterElement.Create(doc, "QA-Horizontal-" + Guid.NewGuid().ToString("N"));
                        selecao.SetElementIds(new[] { joelho });
                        filtro = selecao.Id;
                    }
                    if (bloquearPonta)
                    {
                        doc.Regenerate();
                        PlumbingUtils.PlaceCapOnOpenEnds(doc, ramal.Id, tipo.Id);
                        doc.Regenerate();
                        bloqueio = Ligados(Portas(ramal).OrderBy(p => p.Origin.DistanceTo(nearR)).First()).Single().Id;
                    }
                    if (t.Commit() != TransactionStatus.Committed) throw new InvalidOperationException("Falha ao criar a cena de QA.");
                }

                var antes = Elementos(doc);
                var bocas = Extremidades(coletor, ramal);
                var idC = coletor.Id;
                var idR = ramal.Id;
                int pedidos = 0;
                bool substituicao = false;
                Exception falha = null;
                try
                {
                    aplicar(coletor, farC, ramal, farR, (minimo, substituir) =>
                    {
                        pedidos++;
                        substituicao = substituir;
                        if (cancelar) throw new OperationCanceledException();
                        return a;
                    });
                }
                catch (Exception ex) { falha = ex; }
                r["pedidos"] = pedidos;
                r["substituirJoelho"] = substituicao;
                coletor = (Pipe)doc.GetElement(idC);
                ramal = (Pipe)doc.GetElement(idR);
                bool recusar = cancelar || desnivel > 0 || a < 3 || prumada || bloquearPonta;
                if (falha != null)
                {
                    r["recusa"] = falha.Message;
                    bool intacto = antes.SetEquals(Elementos(doc)) && bocas.SequenceEqual(Extremidades(coletor, ramal)) &&
                        (!existente || ((SelectionFilterElement)doc.GetElement(filtro)).GetElementIds().SequenceEqual(new[] { joelho }));
                    if (bloquearPonta)
                    {
                        var ponta = Portas(ramal).OrderBy(p => p.Origin.DistanceTo(nearR)).First();
                        intacto &= Ligados(ponta).Single().Id == bloqueio;
                        r["tampaoOriginalLigado"] = intacto;
                    }
                    r["intactoNaRecusa"] = intacto;
                    bool motivo = cancelar ? falha is OperationCanceledException && pedidos == 1 && substituicao :
                        falha is InvalidOperationException && (prumada || bloquearPonta ? pedidos == 0 : desnivel > 0
                            ? new[] { "nível", "eixo", "afastamento", "cota", "altur", "plano" }.Any(p => falha.Message.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0)
                            : falha.Message.IndexOf("tamp", StringComparison.OrdinalIgnoreCase) >= 0);
                    r["aprovado"] = recusar && motivo && intacto;
                    return r;
                }

                bool montagem = Medir(r, ramal, coletor, farR, farC, centro, a);
                var juncao = VizinhoOposto(coletor, farC);
                var acesso = Vizinhos(juncao).OfType<Pipe>().Single(p => p.Id != coletor.Id);
                var pontaCap = Portas(acesso).Single(p => !Liga(p, juncao));
                var pontaJuncao = Portas(acesso).Single(p => Liga(p, juncao));
                var direcaoCap = (pontaCap.Origin - pontaJuncao.Origin).Normalize();
                double erroEixoCap = (pontaCap.Origin - farC).CrossProduct(eixoC.Normalize()).GetLength() * Mm;
                var linhaR = (Line)((LocationCurve)ramal.Location).Curve;
                double erroDecliveR = linhaR.Direction.CrossProduct(eixoR.Normalize()).GetLength();
                bool capOposto = direcaoCap.DotProduct(eixoC.Normalize()) < -0.999999;
                bool selecaoPreservada = !existente || doc.GetElement(joelho) == null && ((SelectionFilterElement)doc.GetElement(filtro))
                    .GetElementIds().SequenceEqual(new[] { VizinhoOposto(ramal, farR).Id });
                var tipos = new[] { sistema.Id, sistemaR.Id };
                bool sistemas = tipos.Contains(Sistema(coletor).Id) && tipos.Contains(Sistema(ramal).Id) &&
                    Sistema(acesso).Id == Sistema(coletor).Id && (!misto || sistema.Id != sistemaR.Id);
                r["afastamentoDoCapAoEixoDoColetorMm"] = erroEixoCap;
                r["capOpostoASaida"] = capOposto;
                r["erroAngularRamalSeno"] = erroDecliveR;
                r["selecaoPreservada"] = selecaoPreservada;
                r["sistemasConferidos"] = sistemas;
                r["aprovado"] = !recusar && pedidos == 1 && existente == substituicao && montagem && capOposto &&
                    erroEixoCap <= 0.5 && erroDecliveR < 1e-6 && selecaoPreservada && sistemas;
            }
            catch (Exception ex) { r["falhaDoEnsaio"] = ex.ToString(); }
            finally { if (grupo.RollBack() != TransactionStatus.RolledBack) throw new InvalidOperationException("Falha ao reverter a cena horizontal."); }
        }
        return r;
    }
}
