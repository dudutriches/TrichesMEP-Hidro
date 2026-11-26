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
    /// <summary>Peça indicativa sob o cursor quando a rota foi recusada. A amostra é da família da preferência de
    /// roteamento da principal e dos diâmetros nomeados. Só a geometria, sem Element ou Connector, fica na sessão.</summary>
    internal sealed class CatalogoJuncaoPrevia
    {
        private readonly Dictionary<(int Tipo, int Sistema, double Principal, double Ramo, double Angulo), PecaFisicaRamal> _amostras =
            new Dictionary<(int, int, double, double, double), PecaFisicaRamal>();

        internal PecaFisicaRamal Obter(Document doc, DerivacaoRamal corte, Ponto afluente, double dn, double angulo, out string mensagem,
            double? declividade = null)
        {
            var tubo = doc.GetElement(new ElementId(corte.TuboId)) as Pipe;
            var tipo = tubo?.PipeType;
            if (tipo == null || !Medida.Positivo(dn) || (angulo != 45 && angulo != 90))
            {
                mensagem = "Não há uma peça identificada para mostrar neste contato.";
                return null;
            }
            var chave = (tipo.Id.IntegerValue, corte.SistemaId, corte.DiametroMm, dn, angulo);
            if (!_amostras.TryGetValue(chave, out var amostra))
            {
                try { amostra = Existente(doc, tipo, corte.DiametroMm, dn, angulo) ?? Ensaiar(doc, tubo, corte, dn, angulo); }
                catch (Exception ex) when (ex is InvalidOperationException || ex is ArgumentException ||
                    ex is Autodesk.Revit.Exceptions.ApplicationException && !(ex is Autodesk.Revit.Exceptions.RegenerationFailedException)
                    && !(ex is Autodesk.Revit.Exceptions.ModificationForbiddenException))
                {
                    Log.Info("Traçar Ramal: não foi possível obter a geometria da peça candidata: " + ex.Message);
                }
                _amostras[chave] = amostra;
            }
            if (amostra == null)
            {
                mensagem = $"Sem geometria compatível de {angulo:0}° para DN {Numero(corte.DiametroMm)} × {Numero(dn)}.";
                return null;
            }
            XYZ a = corte.Trecho.InicioMm.EmPes(), b = corte.Trecho.FimMm.EmPes(), q = corte.PontoMm.EmPes();
            // Eixo longitudinal para montante. A boca lateral da junção recebe o fluxo vindo da afluente.
            XYZ u = (a.Z > b.Z ? a - b : b - a).Normalize();
            Ponto alvo = corte.PontoMm;
            // Na chegada, a boca aponta do centro da peça de volta para a afluente. Mesmo com diferença de cota,
            // não inclinar o desenho na direção de um ponto inalcançável.
            double queda = declividade ?? corte.Trecho.DeclividadePercentual;
            var chegada = corte.SaidaPara(2*alvo.X-afluente.X, 2*alvo.Y-afluente.Y, queda, 1, angulo);
            XYZ rumo = chegada == null ? new XYZ(afluente.X-alvo.X, afluente.Y-alvo.Y, 0)
                : new XYZ(-chegada.DirecaoX, -chegada.DirecaoY, queda/100);
            XYZ lateral = (rumo - u * rumo.DotProduct(u)).Normalize();
            if (lateral.GetLength() < 1e-8) lateral = XYZ.BasisZ.CrossProduct(u).Normalize();
            XYZ normal = u.CrossProduct(lateral);
            mensagem = $"Peça candidata: {amostra.Familia}, {angulo:0}°.";
            return amostra.Transformar(p => q + p.X * u + p.Y * lateral + p.Z * normal);
        }

        private static PecaFisicaRamal Existente(Document doc, PipeType tipo, double principal, double ramo, double angulo)
        {
            var preferencias = tipo.RoutingPreferenceManager;
            if (preferencias.PreferredJunctionType == PreferredJunctionType.Tap) return null;
            // Consulta a regra resolvida para estes três diâmetros, respeitando prioridade e faixa de cada regra.
            var condicoes = new RoutingConditions(RoutingPreferenceErrorLevel.None);
            foreach (double dn in new[] { principal, principal, ramo }) condicoes.AppendCondition(new RoutingCondition(dn / Medida.MmPorPe));
            var id = preferencias.GetMEPPartId(RoutingPreferenceRuleGroupType.Junctions, condicoes);
            if (!(doc.GetElement(id) is FamilySymbol simbolo)) return null;
            foreach (FamilyInstance peca in new FilteredElementCollector(doc).OfClass(typeof(FamilyInstance)).OfCategory(BuiltInCategory.OST_PipeFitting))
            {
                if (peca.GetTypeId() != simbolo.Id) continue;
                var amostra = NoReferencial(peca, principal, ramo, angulo);
                if (amostra != null) return amostra;
            }
            return null;
        }

        // Centro virtual: projeção da interseção da diretriz do braço na reta da principal. Não usar LocationPoint:
        // a origem da família pode ser um encaixe, e uma família reduzida pode ter a boca lateral excêntrica.
        internal static PecaFisicaRamal NoReferencial(FamilyInstance f, double dnPrincipal, double dnRamo, double angulo)
        {
            var portas = f.MEPModel?.ConnectorManager?.Connectors.Cast<Connector>()
                .Where(c => c.ConnectorType == ConnectorType.End && c.Domain == Domain.DomainPiping && c.Shape == ConnectorProfileType.Round)
                .ToArray();
            if (portas == null || portas.Length != 3) return null;
            for (int i = 0; i < 3; i++)
            {
                Connector braco = portas[i], uma = portas[(i+1)%3], outra = portas[(i+2)%3];
                if (uma.CoordinateSystem.BasisZ.DotProduct(outra.CoordinateSystem.BasisZ) > -Math.Cos(Math.PI/180)) continue;
                if (Math.Abs(MontadorRamal.DnMm(uma)-dnPrincipal) > TracadoRamal.ToleranciaDeDnMm ||
                    Math.Abs(MontadorRamal.DnMm(outra)-dnPrincipal) > TracadoRamal.ToleranciaDeDnMm ||
                    Math.Abs(MontadorRamal.DnMm(braco)-dnRamo) > TracadoRamal.ToleranciaDeDnMm ||
                    uma.CoordinateSystem.BasisZ.DotProduct(outra.CoordinateSystem.BasisZ) > -0.99999) continue;
                XYZ u = (outra.Origin - uma.Origin).Normalize(), v = braco.CoordinateSystem.BasisZ;
                if (angulo == 90 ? u.Z < 0 : v.DotProduct(u) < 0) u = -u;
                double cosseno = v.DotProduct(u);
                // Uma peça ajustada na obra pode trazer centésimos de grau de diferença do nominal.
                if (Math.Abs(Math.Acos(Math.Min(1, Math.Abs(cosseno)))*180/Math.PI - angulo) > 0.1) continue;
                XYZ w = braco.Origin - uma.Origin;
                XYZ centro = uma.Origin + u * ((w.DotProduct(u) - cosseno*w.DotProduct(v))/(1-cosseno*cosseno));
                XYZ lateral = (v - u*cosseno).Normalize(), normal = u.CrossProduct(lateral);
                return PecaFisicaRamal.Ler(f).ComBoca(braco.Origin).Transformar(p =>
                {
                    XYZ delta = p-centro;
                    return new XYZ(delta.DotProduct(u), delta.DotProduct(lateral), delta.DotProduct(normal));
                });
            }
            return null;
        }

        private static PecaFisicaRamal Ensaiar(Document doc, Pipe exemplo, DerivacaoRamal contato, double dn, double angulo)
        {
            using (var grupo = new TransactionGroup(doc, "Obter amostra da junção para a prévia"))
            {
                if (grupo.Start() != TransactionStatus.Started) return null;
                try
                {
                    double declividade = Math.Max(1, Math.Min(5, contato.Trecho.DeclividadePercentual));
                    XYZ centro = contato.PontoMm.EmPes() + XYZ.BasisZ * 8;
                    XYZ eixo = new XYZ(1, 0, -declividade/100);
                    ElementId afluenteId;
                    int porta;
                    Pipe Criar(XYZ a, XYZ b, double diametro)
                    {
                        var tubo = Pipe.Create(doc, new ElementId(contato.SistemaId), exemplo.GetTypeId(), exemplo.ReferenceLevel.Id, a, b);
                        tubo.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM).Set(diametro / Medida.MmPorPe);
                        return tubo;
                    }
                    DerivacaoRamal corte;
                    using (var tx = new Transaction(doc, "Tubos provisórios da amostra"))
                    {
                        if (tx.Start() != TransactionStatus.Started) return null;
                        var principal = Criar(centro-8*eixo, centro+8*eixo, contato.DiametroMm);
                        doc.Regenerate();
                        var trecho = MontadorRamal.TrechoDeOrigem(principal);
                        corte = trecho.Projetar(centro.X*Medida.MmPorPe, centro.Y*Medida.MmPorPe, 100);
                        if (corte == null) return null;
                        var s = corte.SaidaPara(corte.PontoMm.X, corte.PontoMm.Y+1000, declividade, 100, angulo);
                        if (s == null) return null;
                        var braco = new XYZ(s.DirecaoX, s.DirecaoY, -declividade/100);
                        var afluente = Criar(centro-12*braco, centro-8*braco, dn);
                        doc.Regenerate(); afluenteId = afluente.Id;
                        porta = afluente.ConnectorManager.Connectors.Cast<Connector>().Where(c=>c.ConnectorType==ConnectorType.End)
                            .OrderBy(c=>c.Origin.DistanceTo(centro)).First().Id;
                        if (tx.Commit()!=TransactionStatus.Committed) return null;
                    }
                    var saida = MontadorRamal.Saida((Pipe)doc.GetElement(afluenteId), porta, declividade);
                    var captura = CapturaPrincipalRamal.Avaliar(saida, corte, declividade);
                    var alternativa = captura.Alternativas.FirstOrDefault(o=>o.EhReta && captura.AnguloNominal(o)==angulo);
                    if (alternativa == null) return null;
                    var montagem = MontadorRamal.MontarComDerivacao(doc, afluenteId, porta, alternativa.Rota, null, null, corte);
                    return montagem.ConexoesIds.Select(id=>doc.GetElement(id)).OfType<FamilyInstance>()
                        .Select(f=>NoReferencial(f, contato.DiametroMm, dn, angulo)).FirstOrDefault(p=>p!=null);
                }
                finally
                {
                    if (grupo.RollBack() != TransactionStatus.RolledBack)
                        throw new FalhaReversaoPrevia();
                }
            }
        }
    }
}
