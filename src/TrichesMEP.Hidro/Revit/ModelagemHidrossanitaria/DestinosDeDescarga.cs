using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal static class DestinosDeDescarga
    {
        internal static bool AceitaElemento(Element e)
        {
            if (e is Pipe) return true;
            if (!(e is FamilyInstance f) || !(f.MEPModel is MechanicalFitting) ||
                f.Category?.Id.IntegerValue != (int)BuiltInCategory.OST_PipeFitting) return false;
            // Algumas caixas e ralos do escritório também são famílias de Conexões de tubo.
            string nome = ColetorPecasSanitarias.Nome(f);
            return ColetorPecasSanitarias.UsoNaInstancia(f) == TipoPecaSanitaria.Desconhecido &&
                !ColetorPecasSanitarias.RaloLinearNomeado(nome);
        }

        internal static ConnectorManager Portas(Element e) =>
            e is Pipe p ? p.ConnectorManager : (e as FamilyInstance)?.MEPModel?.ConnectorManager;

        internal static FamilyInstance BaciaLigadaPelaSaida(Element destino)
        {
            if (!(destino is Pipe tubo)) return null;
            foreach (var ponta in tubo.ConnectorManager.Connectors.Cast<Connector>().Where(PortaRedonda))
            {
                if (!ponta.IsConnected) continue;
                foreach (Connector boca in ponta.AllRefs)
                {
                    if (boca.Owner is FamilyInstance bacia && PortaRedonda(boca) && ponta.IsConnectedTo(boca) &&
                        ColetorPecasSanitarias.UsoNaInstancia(bacia) == TipoPecaSanitaria.Bacia &&
                        ColetorPecasSanitarias.ClasseTubulacao(boca) == PipeSystemType.Sanitary &&
                        boca.AssignedFlowDirection == FlowDirectionType.Out)
                        return bacia;
                }
            }
            return null;
        }

        internal static PipingSystemType Sistema(Connector c)
        {
            if (c.Owner is Pipe p) return MontadorRamal.Sistema(p);
            var doc = c.Owner.Document;
            var id = c.MEPSystem?.GetTypeId() ?? c.Owner.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM)?.AsElementId();
            if (id != null && doc.GetElement(id) is PipingSystemType sistema) return sistema;
            // Em uma junção com boca livre, o sistema pode estar informado só nos tubos de passagem.
            var tipos = Portas(c.Owner).Connectors.Cast<Connector>().Where(PortaRedonda)
                .SelectMany(b => b.AllRefs.Cast<Connector>().Where(r => r.Owner is Pipe && r.ConnectorType == ConnectorType.End && b.IsConnectedTo(r)))
                .Select(r => MontadorRamal.Sistema((Pipe)r.Owner)).Where(s => s != null)
                .GroupBy(s => s.Id.IntegerValue).ToArray();
            return tipos.Length == 1 ? tipos[0].First() : null;
        }

        internal static bool PortaRedonda(Connector c) => c.Domain == Domain.DomainPiping &&
            c.ConnectorType == ConnectorType.End && c.Shape == ConnectorProfileType.Round;

        internal static IReadOnlyList<DestinoSanitario> LerIndicacao(Document doc, Element alvo, XYZ ponto,
            IReadOnlyList<PecaSanitaria> pecas, Func<string,string[],int> escolher)
        {
            if (alvo == null || !alvo.Document.Equals(doc) || !AceitaElemento(alvo))
                throw new ArgumentException("Indique um tubo, uma espera ou uma conexão de esgoto deste modelo.");
            if (alvo is Pipe coluna && PrumadaDeDescarga.Vertical(coluna))
                return new[]{MedirBoca(doc,PrumadaDeDescarga.Resolver(doc,coluna,ponto,pecas,escolher),pecas)};
            return Ler(doc,new[]{alvo},pecas,escolher);
        }

        internal static Func<Element,bool> NaFaseEOpcao(Document doc, IReadOnlyList<PecaSanitaria> pecas)
        {
            var fase = doc.ActiveView?.get_Parameter(BuiltInParameter.VIEW_PHASE)?.AsElementId();
            var opcoes = pecas.Select(p => doc.GetElement(new ElementId(p.Id))?.DesignOption?.Id)
                .Where(id => id != null).ToArray();
            return e => (e.DesignOption == null || opcoes.Contains(e.DesignOption.Id)) &&
                (fase == null || fase == ElementId.InvalidElementId || !e.HasPhases() ||
                e.GetPhaseStatus(fase) == ElementOnPhaseStatus.Existing || e.GetPhaseStatus(fase) == ElementOnPhaseStatus.New);
        }

        internal static IReadOnlyList<DestinoSanitario> Ler(Document doc, IEnumerable<Element> destinos,
            IReadOnlyList<PecaSanitaria> pecas, Func<string,string[],int> escolher)
        {
            var resultado = new List<DestinoSanitario>();
            var atual = NaFaseEOpcao(doc,pecas);
            foreach (var e in destinos)
            {
                if (!atual(e))
                    throw new ArgumentException($"Destino {e.Id} fora da fase ou da opção de projeto das peças.");
                var candidatos = new List<DestinoSanitario>();
                var rotulos = new List<string>();
                foreach (var c in Portas(e).Connectors.Cast<Connector>().Where(PortaRedonda).Where(p => !p.IsConnected).OrderBy(p => p.Id))
                {
                    var s = Sistema(c);
                    var rede = s == null ? null : TiposDeTuboDaPrevia.RedeDoSistema(s.SystemClassification,s.Name);
                    if (!rede.HasValue || rede == TipoTrechoSanitario.Ventilacao) continue;
                    var eixo = c.CoordinateSystem.BasisZ.Normalize();
                    if (eixo.Z < -0.0001 || (e is FamilyInstance && c.AssignedFlowDirection == FlowDirectionType.Out)) continue;
                    var ponto = c.Origin.EmMm();
                    double dn = MontadorRamal.DnMm(c);
                    candidatos.Add(new DestinoSanitario(e.Id.IntegerValue,c.Id,rede.Value,ponto,eixo.SemUnidade(),dn));
                    rotulos.Add($"{s.Name} · boca {c.Id} · DN {dn:0} · X {ponto.X:0}, Y {ponto.Y:0}, Z {ponto.Z:0} mm");
                }
                // Uma boca livre explicitamente selecionada mantém o fluxo original. Se o tubo
                // vertical só tiver bocas ocupadas, seguir a passagem até a espera do pavimento.
                if (candidatos.Count == 0 && e is Pipe coluna && PrumadaDeDescarga.Vertical(coluna) &&
                    MontadorRamal.Sistema(coluna)?.SystemClassification == MEPSystemClassification.Sanitary)
                {
                    var destinoDaColuna = PrumadaDeDescarga.Resolver(doc,coluna,null,pecas,escolher);
                    candidatos.Add(destinoDaColuna);
                }
                if (candidatos.Count == 0) throw new ArgumentException($"Destino {e.Id} sem boca livre de entrada identificada em esgoto, gordura ou serviço. Selecione a espera ou a junção da prumada.");
                if (candidatos.Count > 1 && escolher == null) throw new ArgumentException($"O destino {e.Id} possui mais de uma boca livre. Indique a boca que receberá o ramal.");
                int i = candidatos.Count == 1 ? 0 : escolher($"ID {e.Id} · {e.Name} · coordenadas internas",rotulos.ToArray());
                if (i < 0 || i >= candidatos.Count) throw new OperationCanceledException();
                var destino = candidatos[i];
                if (resultado.Any(d => d.Rede == destino.Rede))
                    throw new ArgumentException($"Há dois destinos para {destino.Rede}. Selecione apenas a boca que receberá essa rede.");
                resultado.Add(MedirBoca(doc,destino,pecas));
            }
            return resultado;
        }

        private static DestinoSanitario MedirBoca(Document doc,DestinoSanitario destino,IReadOnlyList<PecaSanitaria> pecas)
        {
            if (destino.Rede == TipoTrechoSanitario.Esgoto && !DerivacaoNaPrumada.Consultar(destino,out _) &&
                doc.GetElement(new ElementId(destino.ElementoId)) is Pipe receptor &&
                pecas.Any(p => p.Tipo == TipoPecaSanitaria.CaixaSifonada) && pecas.Any(p => p.Tipo == TipoPecaSanitaria.Bacia))
            {
                destino.RecuoCurva45Mm = CurvaNaBocaDoColetor.MedirRecuo(receptor);
                if (destino.RecuoCurva45Mm.HasValue) destino.PerfilLateral = MontagemLateralMedida.Medir(receptor,pecas);
            }
            return destino;
        }

        internal static FamilyInstance Ligar(Document doc,Pipe ramal,DestinoSanitario destino,out double aparoMm)
        {
            aparoMm = 0;
            if (DerivacaoNaPrumada.Consultar(destino,out var indicacao)) return indicacao.Ligar(doc,ramal,destino);
            var dono = doc.GetElement(new ElementId(destino.ElementoId));
            var portas = Portas(dono);
            var alvo = portas?.Lookup(destino.ConectorId);
            var ponto = destino.PontoMm.EmPes();
            var chegada = ConexoesDaPrevia.Ponta(ramal,ponto);
            const double toleranciaPes = 0.5/304.8;
            if (alvo == null || !PortaRedonda(alvo) || alvo.IsConnected || chegada.IsConnected ||
                alvo.Origin.DistanceTo(ponto) > toleranciaPes || chegada.Origin.DistanceTo(ponto) > toleranciaPes ||
                Math.Abs(MontadorRamal.DnMm(alvo)-MontadorRamal.DnMm(chegada)) > 0.5 ||
                Sistema(alvo)?.Id != MontadorRamal.Sistema(ramal)?.Id ||
                alvo.CoordinateSystem.BasisZ.AngleTo(-chegada.CoordinateSystem.BasisZ) > Math.PI/90)
                throw new InvalidOperationException("A boca, o sistema, o DN ou o eixo da chegada diverge do destino.");
            var demais = portas.Connectors.Cast<Connector>().Where(PortaRedonda).Where(c => c.Id != alvo.Id)
                .ToDictionary(c => c.Id,c => c.Origin);
            var origem = alvo.Origin;
            var eixo = alvo.CoordinateSystem.BasisZ.Normalize();
            FamilyInstance luva = null;
            if (dono is Pipe)
            {
                try { luva = doc.Create.NewUnionFitting(chegada,alvo); }
                catch (Exception ex) when (ex is Autodesk.Revit.Exceptions.ApplicationException ||
                    ex is InvalidOperationException || ex is ArgumentException)
                {
                    var tipo = (PipeType)doc.GetElement(ramal.GetTypeId());
                    string detalhe = tipo.RoutingPreferenceManager.GetNumberOfRules(RoutingPreferenceRuleGroupType.Unions) == 0
                        ? $"O tipo {tipo.Name} está sem regra de luva nas preferências de roteamento."
                        : $"Confira a luva nas preferências de roteamento de {tipo.Name} e as folgas nas duas bocas.";
                    throw new InvalidOperationException($"O Revit não montou a luva DN {destino.DnMm:0}. {detalhe} {ex.Message}",ex);
                }
            }
            else chegada.ConnectTo(alvo);
            doc.Regenerate();
            alvo = Portas(dono).Lookup(destino.ConectorId);
            chegada = ConexoesDaPrevia.Ponta(ramal,ponto);
            if (demais.Any(b => Portas(dono).Lookup(b.Key).Origin.DistanceTo(b.Value) > toleranciaPes) ||
                alvo.CoordinateSystem.BasisZ.AngleTo(eixo) > 0.001 ||
                (dono is FamilyInstance && alvo.Origin.DistanceTo(ponto) > toleranciaPes) ||
                ((alvo.Origin-origem).CrossProduct(eixo)).GetLength() > toleranciaPes)
                throw new InvalidOperationException("A conexão alterou a posição ou o eixo do destino existente.");
            if (dono is FamilyInstance && luva == null && chegada.IsConnectedTo(alvo) && chegada.Origin.DistanceTo(alvo.Origin) <= toleranciaPes)
                return null;
            // Alguns catálogos criam a luva durante ConnectTo ou devolvem null em NewUnionFitting.
            var vizinhas = chegada.AllRefs.Cast<Connector>().Where(c => c.Owner is FamilyInstance && c.Owner.Id != dono.Id &&
                c.ConnectorType == ConnectorType.End && chegada.IsConnectedTo(c)).ToList();
            if (luva == null && vizinhas.Count == 1) luva = vizinhas[0].Owner as FamilyInstance;
            if (luva != null)
            {
                var bocas = ConexoesDaPrevia.PortasFisicas(luva).ToArray();
                bool Ligada(Connector b,Connector c) => b.IsConnectedTo(c) && b.Origin.DistanceTo(c.Origin) <= toleranciaPes &&
                    Math.Abs(MontadorRamal.DnMm(b)-MontadorRamal.DnMm(c)) <= 0.5;
                if (bocas.Length == 2 && bocas.Any(b => Ligada(b,chegada)) && bocas.Any(b => Ligada(b,alvo)))
                {
                    if (dono is Pipe)
                    {
                        double aparo = (origem-alvo.Origin).DotProduct(eixo);
                        double comprimentoLuva = Math.Abs((bocas[0].Origin-bocas[1].Origin).DotProduct(eixo));
                        if (aparo < -toleranciaPes)
                            throw new InvalidOperationException($"A luva exigiria prolongar o tubo receptor em {-aparo*304.8:0.#} mm.");
                        if (aparo > comprimentoLuva+toleranciaPes)
                            throw new InvalidOperationException($"O aparo de {aparo*304.8:0.#} mm excede os {comprimentoLuva*304.8:0.#} mm entre as bocas da luva.");
                        if (aparo > toleranciaPes) aparoMm = aparo*304.8;
                    }
                    return luva;
                }
            }
            if (dono is Pipe) throw new InvalidOperationException($"O Revit não confirmou uma luva DN {destino.DnMm:0} entre os dois tubos. Confira o encaixe e as preferências de roteamento.");
            throw new InvalidOperationException("O Revit não confirmou a ligação física do ramal à boca escolhida.");
        }
    }
}
