using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    /// <summary>Motivo, para o usuário, de uma ventilação que não foi montada. O modelo fica como estava.</summary>
    internal sealed class RecusaVentilacao : Exception
    {
        internal RecusaVentilacao(string motivo) : base(motivo) { }
    }

    internal sealed class VentilacaoMontada
    {
        internal ElementId Te, Inclinado, Joelho, Final, TipoTubo, Sistema, Nivel, Ramal, Outro;
        internal XYZ CentroTe, EixoRamal;
        internal int Lado;
        internal double DnVentilacaoMm;
        internal VentilacaoMontada Copia() => (VentilacaoMontada)MemberwiseClone();
    }

    /// <summary>Ventilação num ramal existente: tê das preferências de roteamento do tipo do ramal, com a boca girada,
    /// joelho de 45° e 150 mm de tubo em aclive de 1% (geometria em <see cref="SaidaVentilacaoRamal"/>).</summary>
    internal static class MontadorVentilacaoRamal
    {
        private const double Mm = Medida.MmPorPe;
        private const RoutingPreferenceRuleGroupType Juncoes = RoutingPreferenceRuleGroupType.Junctions;

        internal static VentilacaoMontada Montar(Document doc, Pipe ramal, XYZ pontoClicado, View vista, ElementId sistemaVent) =>
            Executar(doc, "Ventilar ramal", () =>
            {
                var linha = (ramal.Location as LocationCurve)?.Curve as Line ?? throw new RecusaVentilacao("O tubo escolhido não é reto.");
                var sistemaRamal = LeituraDeTubo.Sistema(ramal);
                if (sistemaRamal?.SystemClassification != MEPSystemClassification.Sanitary)
                    throw new RecusaVentilacao("Escolha um tubo de esgoto (sistema sanitário).");
                if (ramal.Pinned) throw new RecusaVentilacao("O tubo está fixado. Desafixe para ventilar.");
                if (ramal.GroupId != ElementId.InvalidElementId) throw new RecusaVentilacao("O tubo está dentro de um grupo.");
                if (ramal.ReferenceLevel == null) throw new RecusaVentilacao("O tubo não tem nível de referência.");
                if (ramal.ConnectorManager.Connectors.Cast<Connector>().Any(c => c.ConnectorType == ConnectorType.Curve && c.IsConnected))
                    throw new RecusaVentilacao("Este tubo já tem uma tomada no corpo.");
                XYZ a = linha.GetEndPoint(0), b = linha.GetEndPoint(1), eixo = (b - a).Normalize();
                if (Math.Abs(eixo.Z) >= 1 / Math.Sqrt(2) - 1e-8)
                    throw new RecusaVentilacao("O tubo está inclinado demais para receber a ventilação lateral.");
                double dnRamal = ramal.Diameter * Mm;
                double dnVent = SaidaVentilacaoRamal.DnVentilacao(dnRamal) ??
                    throw new RecusaVentilacao($"Ramal DN {dnRamal:0}: a ventilação automática atende DN 40, 50, 75 e 100.");
                if (!(doc.GetElement(sistemaVent) is PipingSystemType vent) || !EhDeVentilacao(vent))
                    throw new RecusaVentilacao("O sistema de ventilação escolhido não existe mais no projeto.");
                XYZ centro = vista is View3D ? linha.Project(pontoClicado).XYZPoint
                    : ProjecaoCursorRamal.PontoNoEixoEmPlanta(pontoClicado.EmMm(), 0, a.EmMm(), b.EmMm()).EmPes();
                // shortcut: folga fixa de DN ramal + DN ventilação; trocar pela medida das bolsas se o ensaio recusar cliques bons.
                if (Math.Min(centro.DistanceTo(a), centro.DistanceTo(b)) * Mm < dnRamal + dnVent)
                    throw new RecusaVentilacao("Clique mais longe da ponta do tubo: o tê não cabe ali.");

                var vizinhos = Vizinhos(ramal);
                var outro = doc.GetElement(PlumbingUtils.BreakCurve(doc, ramal.Id, centro)) as Pipe ??
                    throw new RecusaVentilacao("O Revit não aceitou dividir o tubo nesse ponto.");
                var v = new VentilacaoMontada
                {
                    TipoTubo = ramal.GetTypeId(), Sistema = sistemaVent, Nivel = ramal.ReferenceLevel.Id,
                    Ramal = ramal.Id, Outro = outro.Id, CentroTe = centro, EixoRamal = eixo, DnVentilacaoMm = dnVent
                };
                var boca = Direcao(SaidaVentilacaoRamal.Tracar(eixo.SemUnidade(), centro.EmMm(), 1, 1).Boca);
                var te = TeDasPreferencias(doc, ramal, outro, v, boca, out var lateral);
                v.Te = te.Id;
                MontarSaida(doc, v, lateral, 1);
                ConferirRamal(ramal, outro, v.TipoTubo, eixo, a, sistemaRamal.Id, dnRamal, vizinhos);
                return v;
            });

        internal static VentilacaoMontada TrocarLado(Document doc, VentilacaoMontada atual) =>
            Executar(doc, "Ventilar ramal: trocar lado", () =>
            {
                var te = doc.GetElement(atual.Te) as FamilyInstance ??
                    throw new RecusaVentilacao("O tê da última ventilação não existe mais.");
                doc.Delete(new[] { atual.Inclinado, atual.Joelho, atual.Final }.Where(id => id != ElementId.InvalidElementId).ToList());
                doc.Regenerate();
                int lado = -atual.Lado;
                var alvo = Direcao(SaidaVentilacaoRamal.Tracar(atual.EixoRamal.SemUnidade(), atual.CentroTe.EmMm(), lado, 1).Boca);
                var lateral = Lateral(te);
                // A boca nova é o espelho da atual: girar o tê em torno do eixo do ramal, sem refazer o corte.
                double angulo = lateral.CoordinateSystem.BasisZ.Normalize().AngleOnPlaneTo(alvo, atual.EixoRamal);
                ElementTransformUtils.RotateElement(doc, te.Id, Line.CreateUnbound(atual.CentroTe, atual.EixoRamal), angulo);
                doc.Regenerate();
                lateral = Lateral(te);
                if (lateral.CoordinateSystem.BasisZ.AngleTo(alvo) > Math.PI / 180)
                    throw new RecusaVentilacao("O Revit não girou o tê para o outro lado.");
                foreach (var id in new[] { atual.Ramal, atual.Outro })
                {
                    var tubo = doc.GetElement(id) as Pipe;
                    var ponta = tubo == null ? null : ConexoesDaPrevia.Ponta(tubo, atual.CentroTe);
                    if (ponta == null || !ponta.AllRefs.Cast<Connector>().Any(c => c.Owner.Id == te.Id && ponta.IsConnectedTo(c) &&
                        c.Origin.DistanceTo(ponta.Origin) * Mm <= .5))
                        throw new RecusaVentilacao("Ao girar, o tê se soltou do ramal.");
                }
                var v = atual.Copia();
                MontarSaida(doc, v, lateral, lado);
                return v;
            });

        private static VentilacaoMontada Executar(Document doc, string nome, Func<VentilacaoMontada> montar)
        {
            using (var t = new Transaction(doc, nome))
            {
                if (t.Start() != TransactionStatus.Started) throw new RecusaVentilacao("O Revit recusou a transação da ventilação.");
                // Erro no commit vira rollback com o motivo, em vez do diálogo do Revit, que poderia apagar peças e deixar o ramal cortado.
                var falhas = new ConexoesDaPrevia.Falhas();
                using (var op = t.GetFailureHandlingOptions())
                    t.SetFailureHandlingOptions(op.SetFailuresPreprocessor(falhas).SetClearAfterRollback(true));
                try
                {
                    var v = montar();
                    if (t.Commit() != TransactionStatus.Committed)
                        throw new RecusaVentilacao(falhas.Motivo ?? "O Revit não confirmou a ventilação.");
                    return v;
                }
                catch (Exception ex)
                {
                    if (t.GetStatus() == TransactionStatus.Started) t.RollBack();
                    if (ex is RecusaVentilacao) throw;
                    throw new RecusaVentilacao(ex.Message);
                }
            }
        }

        // Classe Vent, ou "ventilação" no nome com qualquer classe: o escritório usa "UnMEP Slope - Ventilação".
        internal static PipingSystemType[] SistemasDeVentilacao(Document doc) =>
            new FilteredElementCollector(doc).OfClass(typeof(PipingSystemType)).Cast<PipingSystemType>()
                .Where(EhDeVentilacao).OrderBy(s => s.Name).ToArray();

        internal static bool EhDeVentilacao(PipingSystemType s) => s.SystemClassification == MEPSystemClassification.Vent ||
            ColetorPecasSanitarias.TextoComparavel(s.Name).Split(' ', '-', '_', '.').Any(p => p == "ventilacao" || p == "ventilation");

        // Tenta o tê que o Revit escolhe. Se vier outra peça (uma junção Y), promove cada regra seguinte da lista, uma por vez,
        // e devolve a ordem original antes de seguir: as preferências do tipo terminam como estavam. Só passa um tê de 3 bocas
        // com a lateral a 90° cuja família não seja uma junção Y forçada a 90° (TentarTe).
        private static FamilyInstance TeDasPreferencias(Document doc, Pipe ramal, Pipe outro, VentilacaoMontada v, XYZ boca,
            out Connector lateral)
        {
            var tipo = (PipeType)doc.GetElement(ramal.GetTypeId());
            int total = tipo.RoutingPreferenceManager.GetNumberOfRules(Juncoes);
            for (int i = 0; i < total; i++)
            {
                if (i > 0) Mover(tipo, i, 0);
                try
                {
                    using (var st = new SubTransaction(doc))
                    {
                        st.Start();
                        var te = TentarTe(doc, ramal, outro, v, boca, out lateral);
                        if (te != null) { st.Commit(); return te; }
                        st.RollBack();
                    }
                }
                finally { if (i > 0) Mover(tipo, 0, i); }
            }
            throw new RecusaVentilacao($"O tipo {tipo.Name} não tem tê a 90° nas preferências de roteamento para DN " +
                $"{ramal.Diameter * Mm:0} × {v.DnVentilacaoMm:0}.");
        }

        // O gerenciador é pedido de novo a cada vez: o rollback de uma SubTransaction pode invalidar o anterior.
        private static void Mover(PipeType tipo, int de, int para)
        {
            var rpm = tipo.RoutingPreferenceManager;
            using (var regra = rpm.GetRule(Juncoes, de))
            {
                rpm.RemoveRule(Juncoes, de);
                rpm.AddRule(Juncoes, regra, para);
            }
        }

        private static FamilyInstance TentarTe(Document doc, Pipe ramal, Pipe outro, VentilacaoMontada v, XYZ boca, out Connector lateral)
        {
            lateral = null;
            var c = v.CentroTe;
            var sonda = Tubo(doc, v, c, c + boca * (8 * v.DnVentilacaoMm / Mm));
            doc.Regenerate();
            FamilyInstance te;
            try { te = doc.Create.NewTeeFitting(ConexoesDaPrevia.Ponta(ramal, c), ConexoesDaPrevia.Ponta(outro, c), ConexoesDaPrevia.Ponta(sonda, c)); }
            catch (Autodesk.Revit.Exceptions.ApplicationException) { return null; }
            if (te == null || !(te.MEPModel is MechanicalFitting f) || f.PartType != PartType.Tee ||
                SaidaVentilacaoRamal.EhJuncaoY(te.Symbol.FamilyName)) return null;
            doc.Regenerate();
            var perfil = MontagemLateralMedida.Perfil(te, true);
            var ligada = perfil?.Lateral;
            if (ligada == null || !ligada.AllRefs.Cast<Connector>().Any(r => r.Owner.Id == sonda.Id && ligada.IsConnectedTo(r)) ||
                Math.Abs(Unidades.DnMm(ligada) - v.DnVentilacaoMm) > .5) return null;
            int id = ligada.Id;
            ligada.DisconnectFrom(ConexoesDaPrevia.Ponta(sonda, ligada.Origin));
            doc.Delete(sonda.Id);
            doc.Regenerate();
            lateral = te.MEPModel.ConnectorManager.Lookup(id);
            if (lateral == null || lateral.IsConnected) return null;
            if (lateral.CoordinateSystem.BasisZ.AngleTo(boca) > 0.5 * Math.PI / 180)
                throw new RecusaVentilacao("O tê não ficou com a boca na direção prevista da ventilação.");
            return te;
        }

        private static void MontarSaida(Document doc, VentilacaoMontada v, Connector lateral, int lado)
        {
            double raioTe = lateral.Origin.DistanceTo(v.CentroTe) * Mm;
            // shortcut: 2 DN entre a boca do tê e o centro do joelho; ajustar no ensaio com as famílias do escritório.
            var saida = SaidaVentilacaoRamal.Tracar(v.EixoRamal.SemUnidade(), v.CentroTe.EmMm(), lado, raioTe + 2 * v.DnVentilacaoMm);
            XYZ joelhoPt = saida.JoelhoMm.EmPes(), ponta = saida.PontaMm.EmPes();
            var inclinado = Tubo(doc, v, lateral.Origin, joelhoPt);
            ConexoesDaPrevia.Ponta(inclinado, lateral.Origin).ConnectTo(lateral);
            var final = Tubo(doc, v, joelhoPt, ponta);
            doc.Regenerate();
            var joelho = doc.Create.NewElbowFitting(ConexoesDaPrevia.Ponta(inclinado, joelhoPt), ConexoesDaPrevia.Ponta(final, joelhoPt));
            if (!(joelho?.MEPModel is MechanicalFitting f) || f.PartType != PartType.Elbow)
                throw new RecusaVentilacao("A curva das preferências de roteamento não montou um joelho.");
            ConexoesDaPrevia.ConferirAnguloDoJoelho(joelho, SaidaVentilacaoRamal.AnguloJoelhoGraus, 0.5);
            v.Inclinado = inclinado.Id; v.Joelho = joelho.Id; v.Final = final.Id; v.Lado = lado;
            if (!TipoEmConexao(doc, joelho)) return;
            // Joelho encaixado direto na boca do tê, como o usuário fez à mão: sai o tubo inclinado e o joelho, com o tubo
            // final, desliza ao longo da boca até a ponta encostar. Direção, aclive e comprimento do tubo final não mudam.
            doc.Delete(inclinado.Id);
            doc.Regenerate();
            var livre = ConexoesDaPrevia.PortasFisicas(joelho).Single(p => !p.IsConnected);
            ElementTransformUtils.MoveElements(doc, new List<ElementId> { joelho.Id, final.Id }, lateral.Origin - livre.Origin);
            doc.Regenerate();
            livre = ConexoesDaPrevia.PortasFisicas(joelho).Single(p => !p.IsConnected);
            if (livre.Origin.DistanceTo(lateral.Origin) * Mm > .5)
                throw new RecusaVentilacao("O joelho não chegou à boca do tê.");
            livre.ConnectTo(lateral);
            doc.Regenerate();
            if (!lateral.IsConnectedTo(livre)) throw new RecusaVentilacao("O Revit não ligou o joelho direto no tê.");
            ConexoesDaPrevia.ConferirAnguloDoJoelho(joelho, SaidaVentilacaoRamal.AnguloJoelhoGraus, 0.5);
            v.Inclinado = ElementId.InvalidElementId;
        }

        private const string LigacaoEmConexao = "Ligação em Conexão", InverterLuva = "Inverter Sentido da Luva";

        // Famílias UnMEP: "Ligação em Conexão" e "Inverter Sentido da Luva" em Sim. Na família do escritório (CDV, 25/11) os dois
        // são de instância e se marcam só neste joelho. Se forem de tipo, o tipo é duplicado uma vez por projeto para não mudar os
        // outros joelhos. Sem os dois parâmetros, fica o tubo entre tê e joelho.
        private static bool TipoEmConexao(Document doc, FamilyInstance joelho)
        {
            bool Serve(Element e) => new[] { LigacaoEmConexao, InverterLuva }.All(n =>
                e.LookupParameter(n) is Parameter p && p.StorageType == StorageType.Integer && !p.IsReadOnly);
            if (Serve(joelho))
            {
                foreach (var n in new[] { LigacaoEmConexao, InverterLuva })
                    if (joelho.LookupParameter(n).AsInteger() != 1) joelho.LookupParameter(n).Set(1);
                doc.Regenerate();
                return true;
            }
            var atual = joelho.Symbol;
            if (!Serve(atual))
            {
                Log.Info($"Ventilar Ramal: {atual.FamilyName} : {atual.Name} sem \"{LigacaoEmConexao}\" e \"{InverterLuva}\" editáveis; fica o tubo entre tê e joelho.");
                return false;
            }
            string nome = atual.Name + " - Ligação em Conexão";
            var tipo = atual.Family.GetFamilySymbolIds().Select(id => (FamilySymbol)doc.GetElement(id))
                .FirstOrDefault(s => s.Name == nome) ?? (FamilySymbol)atual.Duplicate(nome);
            foreach (var n in new[] { LigacaoEmConexao, InverterLuva })
                if (tipo.LookupParameter(n).AsInteger() != 1) tipo.LookupParameter(n).Set(1);
            if (joelho.GetTypeId() != tipo.Id) joelho.ChangeTypeId(tipo.Id);
            doc.Regenerate();
            return true;
        }

        private static Pipe Tubo(Document doc, VentilacaoMontada v, XYZ inicio, XYZ fim)
        {
            var tubo = Pipe.Create(doc, v.Sistema, v.TipoTubo, v.Nivel, inicio, fim);
            tubo.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM).Set(v.DnVentilacaoMm / Mm);
            return tubo;
        }

        private static Connector Lateral(FamilyInstance te) => MontagemLateralMedida.Perfil(te, true)?.Lateral ??
            throw new RecusaVentilacao("O tê da última ventilação não tem mais a boca lateral a 90°.");

        private static XYZ Direcao(Ponto p) => new XYZ(p.X, p.Y, p.Z);

        private static (XYZ Origem, HashSet<(int, int)> Ligacoes)[] Vizinhos(Pipe tubo) =>
            tubo.ConnectorManager.Connectors.Cast<Connector>().Where(DestinosDeDescarga.PortaRedonda).Select(c => (c.Origin,
                new HashSet<(int, int)>(c.AllRefs.Cast<Connector>().Where(r => r.ConnectorType == ConnectorType.End &&
                    r.Owner.Id != tubo.Id && c.IsConnectedTo(r)).Select(r => (r.Owner.Id.IntegerValue, r.Id))))).ToArray();

        // Como em DerivacaoNaPrumada: o corte e o tê não podem mudar tipo, sistema, DN, eixo nem os vizinhos das pontas.
        private static void ConferirRamal(Pipe ramal, Pipe outro, ElementId tipo, XYZ eixo, XYZ origem, ElementId sistema, double dnMm,
            (XYZ Origem, HashSet<(int, int)> Ligacoes)[] antes)
        {
            foreach (var tubo in new[] { ramal, outro })
            {
                var linha = ((LocationCurve)tubo.Location).Curve;
                if (tubo.GetTypeId() != tipo || LeituraDeTubo.Sistema(tubo)?.Id != sistema ||
                    Math.Abs(tubo.Diameter * Mm - dnMm) > .5 ||
                    Enumerable.Range(0, 2).Any(i => (linha.GetEndPoint(i) - origem).CrossProduct(eixo).GetLength() * Mm > .5))
                    throw new RecusaVentilacao("O tê mudou o sistema, o tipo, o DN ou o eixo do ramal.");
            }
            var depois = Vizinhos(ramal).Concat(Vizinhos(outro)).ToArray();
            foreach (var ponta in antes)
                if (!depois.Any(d => d.Origem.DistanceTo(ponta.Origem) * Mm <= .5 && d.Ligacoes.SetEquals(ponta.Ligacoes)))
                    throw new RecusaVentilacao("O corte alterou a posição ou as ligações das pontas do ramal.");
        }
    }
}
