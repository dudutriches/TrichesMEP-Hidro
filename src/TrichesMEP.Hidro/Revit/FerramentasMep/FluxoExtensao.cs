using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using TrichesMEP.Hidro.Janelas;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    internal static class FluxoExtensao
    {
        private const double ToleranciaPes = TracadoRamal.ToleranciaDeLigacaoMm / Medida.MmPorPe;

        // O mesmo aparelho pode ter bocas de água e de esgoto. O histórico pertence ao documento e à classificação.
        private static readonly ConditionalWeakTable<Document, Dictionary<MEPSystemClassification, ElementId>> TiposUsados =
            new ConditionalWeakTable<Document, Dictionary<MEPSystemClassification, ElementId>>();

        internal static void Executar(UIDocument ui)
        {
            Document doc = ui.Document;
            var selecao = SelecaoMep.PreSelecao(ui);
            if (selecao.Count == 0)
                selecao = SelecaoMep.PedirVarios(ui, new FiltroMep(doc), "Escolha os elementos a prolongar e clique em Concluir");
            if (selecao.Count == 0) throw new InvalidOperationException("Escolha pelo menos um elemento para prolongar.");

            var livres = selecao.SelectMany(e => ConectoresRevit.Pontas(e).Where(b => !b.IsConnected)
                .OrderBy(b => b.Id).Select(b => (Dono: e, Id: b.Id))).ToList();
            if (livres.Count == 0) throw new InvalidOperationException("Os elementos selecionados não têm bocas de tubulação livres.");
            var memoria = TiposUsados.GetOrCreateValue(doc);
            var catalogo = new Lazy<Pipe[]>(() => new FilteredElementCollector(doc).OfClass(typeof(Pipe)).Cast<Pipe>().ToArray());
            // Resolver todas as referências antes da transação: nenhuma boca nova influencia a escolha das demais.
            var planos = livres.Select(p =>
            {
                Connector boca = ConectoresRevit.DoRevit(p.Dono, p.Id);
                if (boca.Shape != ConnectorProfileType.Round || !Medida.Positivo(boca.Radius))
                    throw new InvalidOperationException($"A boca {boca.Id} do elemento {p.Dono.Id} não tem diâmetro circular válido.");
                var perfil = Perfil(boca, memoria, catalogo, ui.Application.MainWindowHandle);
                var nivel = (p.Dono as MEPCurve)?.ReferenceLevel?.Id ?? (p.Dono is FamilyInstance f
                    ? ColetorLayoutSanitario.NivelDaPeca(f)?.Id : null) ?? Level.GetNearestLevelId(doc, boca.Origin.Z);
                if (!(doc.GetElement(nivel) is Level)) throw new InvalidOperationException("Não foi possível identificar o nível da boca.");
                return (p.Dono, p.Id, perfil.Tipo, perfil.Sistema, Nivel: nivel, Inicio: boca.Origin,
                    Avanco: boca.CoordinateSystem.BasisZ.Normalize() * (ComprimentosMep.ExtensaoMm / Medida.MmPorPe),
                    Dn: Unidades.DnMm(boca));
            }).ToList();
            var preferenciasNovas = new Dictionary<MEPSystemClassification, ElementId>();
            OperacoesMep.EmTransacao(doc, "Extensão de tubo", () =>
            {
                var criados = new List<Pipe>();
                foreach (var p in planos)
                {
                    Connector boca = ConectoresRevit.DoRevit(p.Dono, p.Id);
                    if (boca.IsConnected) throw new InvalidOperationException("Uma das bocas deixou de estar livre durante a operação.");
                    Pipe novo;
                    XYZ fimPrevisto = p.Inicio + p.Avanco;
                    if (p.Dono is Pipe || p.Sistema == null)
                    {
                        // O Revit herda o sistema da boca e pode inserir a união prevista para o tubo.
                        novo = Pipe.Create(doc, p.Tipo, p.Nivel, boca, fimPrevisto);
                    }
                    else
                    {
                        // Manter o tipo de sistema exato do tubo de referência, inclusive quando o projeto tem
                        // vários sistemas da mesma classificação ou a boca do tê ainda não recebeu uma rede.
                        novo = Pipe.Create(doc, p.Sistema, p.Tipo, p.Nivel, p.Inicio, fimPrevisto);
                        if (Math.Abs(novo.Diameter * Medida.MmPorPe - p.Dn) > TracadoRamal.ToleranciaDeDnMm)
                            novo.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM).Set(p.Dn / Medida.MmPorPe);
                        doc.Regenerate();
                        boca = ConectoresRevit.DoRevit(p.Dono, p.Id);
                        var inicioNovo = ConexoesDaPrevia.Ponta(novo, p.Inicio);
                        if (!boca.IsConnectedTo(inicioNovo)) inicioNovo.ConnectTo(boca);
                    }
                    OperacoesMep.AplicarFaseDaVista(doc, novo);
                    doc.Regenerate();
                    var encaixe = ConferirEncaixe(ConectoresRevit.DoRevit(p.Dono, p.Id), novo, p.Inicio, p.Avanco);
                    if (encaixe.Uniao != null)
                    {
                        OperacoesMep.AplicarFaseDaVista(doc, encaixe.Uniao);
                        // A bolsa pode consumir parte da linha inicial. Só ajustamos a extremidade livre do tubo novo.
                        XYZ inicio = encaixe.Inicio.Origin, fim = inicio + p.Avanco;
                        if (encaixe.Fim.Origin.DistanceTo(fim) > ToleranciaPes)
                        {
                            var local = (LocationCurve)novo.Location;
                            bool ligadoNoInicio = local.Curve.GetEndPoint(0).DistanceTo(inicio) <= ToleranciaPes;
                            local.Curve = ligadoNoInicio ? Line.CreateBound(inicio, fim) : Line.CreateBound(fim, inicio);
                        }
                    }
                    criados.Add(novo);
                }
                doc.Regenerate();
                for (int i = 0; i < planos.Count; i++)
                {
                    var p = planos[i];
                    Pipe novo = criados[i];
                    var encaixe = ConferirEncaixe(ConectoresRevit.DoRevit(p.Dono, p.Id), novo, p.Inicio, p.Avanco);
                    PipingSystemType sistema = LeituraDeTubo.Sistema(novo);
                    if (encaixe.Fim.Origin.DistanceTo(encaixe.Inicio.Origin + p.Avanco) > ToleranciaPes ||
                        Math.Abs(novo.Diameter * Medida.MmPorPe - p.Dn) > TracadoRamal.ToleranciaDeDnMm ||
                        novo.GetTypeId() != p.Tipo || novo.ReferenceLevel?.Id != p.Nivel || (p.Sistema != null && sistema?.Id != p.Sistema))
                        throw new InvalidOperationException("O Revit não manteve a ligação, o tipo de tubo, o nível, o sistema, o diâmetro ou os 500 mm previstos.");
                    if (sistema != null) preferenciasNovas[sistema.SystemClassification] = p.Tipo;
                }
            });
            // Só uma transação efetivamente concluída altera a preferência da sessão.
            foreach (var preferencia in preferenciasNovas) memoria[preferencia.Key] = preferencia.Value;
        }

        private static (Connector Inicio, Connector Fim, FamilyInstance Uniao) ConferirEncaixe(Connector boca, Pipe novo, XYZ origem, XYZ avanco)
        {
            var pontas = ConectoresRevit.Pontas(novo).ToArray();
            if (pontas.Length != 2 || pontas.Count(c => c.IsConnected) != 1)
                throw new InvalidOperationException("A extensão deve ter uma ponta ligada e uma ponta livre.");
            var inicio = pontas.Single(c => c.IsConnected);
            var fim = pontas.Single(c => !c.IsConnected);
            bool Ligadas(Connector a, Connector b) => a.IsConnectedTo(b) && a.Origin.DistanceTo(b.Origin) <= ToleranciaPes;
            if (Ligadas(boca, inicio) && inicio.Origin.DistanceTo(origem) <= ToleranciaPes)
                return (inicio, fim, null);

            // Só aceitar uma luva reta de duas pontas entre a boca escolhida e o tubo novo.
            // Pertencer ao mesmo sistema ou encostar geometricamente não comprova essa ligação.
            if (boca.Owner is Pipe)
            {
                var eixo = avanco.Normalize();
                var recuo = origem - boca.Origin;
                var deslocamento = inicio.Origin - origem;
                if (recuo.CrossProduct(eixo).GetLength() <= ToleranciaPes && recuo.DotProduct(eixo) >= -ToleranciaPes &&
                    deslocamento.CrossProduct(eixo).GetLength() <= ToleranciaPes && deslocamento.DotProduct(eixo) >= -ToleranciaPes)
                {
                    foreach (Connector entrada in boca.AllRefs)
                    {
                        if (entrada.ConnectorType != ConnectorType.End || entrada.Domain != Domain.DomainPiping ||
                            !(entrada.Owner is FamilyInstance luva) || !(luva.MEPModel is MechanicalFitting f) ||
                            f.PartType != PartType.Union || !Ligadas(boca, entrada)) continue;
                        var portas = ConectoresRevit.Pontas(luva).ToArray();
                        if (portas.Length == 2 && portas.Any(c => c.Id != entrada.Id && Ligadas(c, inicio)))
                            return (inicio, fim, luva);
                    }
                }
            }
            throw new InvalidOperationException("O tubo novo não está ligado à boca escolhida, diretamente ou por uma união reta.");
        }

        private static (ElementId Tipo, ElementId Sistema) Perfil(Connector boca,
            Dictionary<MEPSystemClassification, ElementId> memoria, Lazy<Pipe[]> catalogo, IntPtr janela)
        {
            Element dono = boca.Owner;
            if (dono is Pipe tubo) return (tubo.GetTypeId(), LeituraDeTubo.Sistema(tubo)?.Id);

            Document doc = dono.Document;
            PipingSystemType sistema = boca.MEPSystem == null ? null : doc.GetElement(boca.MEPSystem.GetTypeId()) as PipingSystemType;
            MEPSystemClassification? classe = sistema?.SystemClassification;
            if (!classe.HasValue && dono is FamilyInstance && Enum.TryParse(ColetorPecasSanitarias.ClasseTubulacao(boca).ToString(),
                    out MEPSystemClassification atribuida) && atribuida != MEPSystemClassification.Fitting && atribuida != MEPSystemClassification.Global)
                classe = atribuida;

            bool Compativel(Pipe p)
            {
                PipingSystemType tipoSistema = LeituraDeTubo.Sistema(p);
                if (sistema != null) return tipoSistema?.Id == sistema.Id;
                return !classe.HasValue || tipoSistema?.SystemClassification == classe.Value;
            }

            // Se um aparelho tem várias redes, uma boca livre não deve herdar o tipo de um tubo de outra classificação.
            var vizinhos = ConectoresRevit.Pontas(dono).Where(c => c.IsConnected).SelectMany(c => c.AllRefs.Cast<Connector>()
                    .Where(r => r.ConnectorType == ConnectorType.End && r.Owner is Pipe && c.IsConnectedTo(r)))
                .Select(r => (Pipe)r.Owner).Where(Compativel).OrderBy(p => p.Id.IntegerValue)
                .GroupBy(p => (p.GetTypeId(), LeituraDeTubo.Sistema(p)?.Id)).Select(g => g.First()).ToArray();
            if (vizinhos.Length > 0)
            {
                int indice = 0;
                if (vizinhos.Length > 1)
                {
                    var opcoes = vizinhos.Select(p => $"Tubo {p.Id} · {p.Name} · {LeituraDeTubo.Sistema(p)?.Name}").ToArray();
                    indice = JanelaUsoPeca.EscolherOpcao(janela, $"Elemento {dono.Id} · boca {boca.Id}",
                        "Qual tubo ligado fornece o tipo da extensão?", opcoes, "Extensão de tubo");
                    if (indice < 0) throw new OperationCanceledException();
                }
                return (vizinhos[indice].GetTypeId(), LeituraDeTubo.Sistema(vizinhos[indice])?.Id);
            }

            if (classe.HasValue && memoria.TryGetValue(classe.Value, out var ultimo) && doc.GetElement(ultimo) is PipeType)
                return (ultimo, sistema?.Id);
            if (classe.HasValue)
            {
                // Entre os tubos do sistema da boca, o mais próximo fornece o tipo de referência inicial.
                var referencia = catalogo.Value.Where(Compativel)
                    .OrderBy(p => ((LocationCurve)p.Location).Curve.Distance(boca.Origin)).ThenBy(p => p.Id.IntegerValue).FirstOrDefault();
                if (referencia != null) return (referencia.GetTypeId(), sistema?.Id);
            }
            ElementId padrao = doc.GetDefaultElementTypeId(ElementTypeGroup.PipeType);
            if (!(doc.GetElement(padrao) is PipeType)) throw new InvalidOperationException("O projeto não tem tipo padrão de tubo para a extensão.");
            return (padrao, sistema?.Id);
        }
    }
}
