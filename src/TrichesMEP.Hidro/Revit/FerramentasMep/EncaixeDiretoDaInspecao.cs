using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    internal sealed class EncaixeDiretoDaInspecao
    {
        private const double Mm = Medida.MmPorPe;
        private const double Tolerancia = 0.5 / Mm;
        private const double Angulo = PlanoInspecao.ToleranciaAngularGraus * Math.PI / 180;
        private const string NomeParametro = "Ligação em Conexão";
        private readonly ElementId _donoDaSaida;
        private readonly int _portaDaSaida, _portaInferior, _portaSuperior;
        private readonly XYZ _subida, _braco;

        private EncaixeDiretoDaInspecao(FamilyInstance juncao, FamilyInstance joelho,
            (ElementId Dono, int Porta) saida, int inferior, int superior, XYZ subida, XYZ braco)
        {
            Juncao = juncao;
            Joelho = joelho;
            _donoDaSaida = saida.Dono;
            _portaDaSaida = saida.Porta;
            _portaInferior = inferior;
            _portaSuperior = superior;
            _subida = subida;
            _braco = braco;
        }

        internal FamilyInstance Juncao { get; }
        internal FamilyInstance Joelho { get; }
        internal double DistanciaMm { get; private set; }
        private Document Doc => Juncao.Document;
        private Connector BocaDaJuncao => ConectoresRevit.DoRevit(Doc.GetElement(_donoDaSaida), _portaDaSaida);
        private Connector Inferior => ConectoresRevit.DoRevit(Joelho, _portaInferior);
        private Connector Superior => ConectoresRevit.DoRevit(Joelho, _portaSuperior);

        // O Revit escolhe as famílias e os DNs com trechos longos, mesmo quando as duas bolsas
        // ocupam todo o intervalo entre os vértices. Cada gabarito é desconectado e retirado.
        internal static EncaixeDiretoDaInspecao Preparar(Pipe coluna, Pipe coletor, Pipe acesso, XYZ centro, XYZ vertice, XYZ subida)
        {
            var doc = coletor.Document;
            double folga = FluxoInspecao.FolgaDeEnsaio(coletor);
            XYZ braco = (vertice - centro).Normalize();
            var lateral = FluxoInspecao.Tubo(coluna, centro + folga * braco, centro);
            doc.Regenerate();
            var propriosLateral = Dependentes(lateral);
            var juncao = JuncaoDaInspecao.Montar(coletor, acesso, lateral, centro, vertice);
            var saida = Liberar(lateral, propriosLateral);
            if (saida.Dono != juncao.Id)
            {
                var reducao = doc.GetElement(saida.Dono) as FamilyInstance;
                if (!(reducao?.MEPModel is MechanicalFitting f) || f.PartType != PartType.Transition ||
                    coluna.Diameter >= coletor.Diameter - Tolerancia ||
                    !ConexoesDaPrevia.PortasFisicas(reducao).Any(c => LigadaA(c, juncao.Id)))
                    throw new InvalidOperationException("O braço da junção requer uma redução legítima para o DN da coluna.");
            }

            // O joelho nasce em dois tubos provisórios fora do plano dos tubos selecionados.
            // Assim a mudança na bolsa ocorre com as duas portas livres, sem inverter a coluna.
            XYZ origem = vertice + 2 * folga * subida.CrossProduct(braco).Normalize();
            var alto = FluxoInspecao.Tubo(coluna, origem + folga * subida, origem);
            var baixo = FluxoInspecao.Tubo(coluna, origem, origem - folga * braco);
            doc.Regenerate();
            var propriosAlto = Dependentes(alto);
            var propriosBaixo = Dependentes(baixo);
            var joelho = FluxoInspecao.Joelho(alto, baixo, origem);
            var inferior = Liberar(baixo, propriosBaixo);
            var superior = Liberar(alto, propriosAlto);
            if (inferior.Dono != joelho.Id || superior.Dono != joelho.Id || inferior.Porta == superior.Porta)
                throw new InvalidOperationException("O joelho precisa oferecer duas portas próprias no DN da coluna.");
            var parametro = joelho.LookupParameter(NomeParametro);
            if (parametro != null)
            {
                if (parametro.StorageType != StorageType.Integer || !parametro.Definition.GetDataType().Equals(SpecTypeId.Boolean.YesNo) ||
                    (parametro.AsInteger() != 1 && (parametro.IsReadOnly || !parametro.Set(1))))
                    throw new InvalidOperationException("O joelho não permite ativar Ligação em Conexão na instância.");
                doc.Regenerate();
            }
            var encaixe = new EncaixeDiretoDaInspecao(juncao, joelho, saida, inferior.Porta, superior.Porta, subida, braco);
            encaixe.ConferirOrientacao();
            // Para a distância procurada, ao sobrepor as portas inferiores a porta superior
            // fica exatamente no eixo da coluna. Só a projeção perpendicular à coluna define o recuo.
            XYZ transversal = (braco - braco.DotProduct(subida) * subida).Normalize();
            XYZ entreBolsas = encaixe.BocaDaJuncao.Origin - centro + (encaixe.Superior.Origin - encaixe.Inferior.Origin);
            encaixe.DistanciaMm = Mm * entreBolsas.DotProduct(transversal) / braco.DotProduct(transversal);
            return encaixe;
        }

        private static HashSet<ElementId> Dependentes(Pipe gabarito) =>
            new HashSet<ElementId>(gabarito.GetDependentElements(null)) { gabarito.Id };

        private static (ElementId Dono, int Porta) Liberar(Pipe gabarito, HashSet<ElementId> proprios)
        {
            var doc = gabarito.Document;
            var ponta = ConectoresRevit.Pontas(gabarito).Single(c => c.IsConnected);
            var outra = ponta.AllRefs.Cast<Connector>().Single(c => c.ConnectorType == ConnectorType.End &&
                c.Domain == Domain.DomainPiping && c.Owner is FamilyInstance && ponta.IsConnectedTo(c) && c.IsConnectedTo(ponta));
            var resultado = (outra.Owner.Id, outra.Id);
            ponta.DisconnectFrom(outra);
            if (doc.Delete(gabarito.Id).Any(id => !proprios.Contains(id)))
                throw new InvalidOperationException("Retirar o tubo provisório atingiria outro elemento da montagem.");
            doc.Regenerate();
            return resultado;
        }

        private static bool LigadaA(Connector porta, ElementId dono) => porta.IsConnected && porta.AllRefs.Cast<Connector>()
            .Any(c => c.Owner.Id == dono && c.ConnectorType == ConnectorType.End && porta.IsConnectedTo(c) && c.IsConnectedTo(porta));

        private void ConferirOrientacao()
        {
            if (BocaDaJuncao.CoordinateSystem.BasisZ.AngleTo(_braco) > Angulo ||
                Inferior.CoordinateSystem.BasisZ.AngleTo(-_braco) > Angulo ||
                Superior.CoordinateSystem.BasisZ.AngleTo(_subida) > Angulo)
                throw new InvalidOperationException("As bocas do joelho e da junção não apontam para os eixos do encaixe direto.");
        }

        private static void Encostar(Connector a, Connector b)
        {
            if (a.Origin.DistanceTo(b.Origin) > Tolerancia || a.CoordinateSystem.BasisZ.AngleTo(-b.CoordinateSystem.BasisZ) > Angulo ||
                Math.Abs(a.Radius - b.Radius) * 2 > Tolerancia)
                throw new InvalidOperationException("Os centros, os eixos ou os DNs das bocas não coincidem no encaixe direto.");
            if (a.IsConnectedTo(b) && b.IsConnectedTo(a)) return;
            if (a.IsConnected || b.IsConnected) throw new InvalidOperationException("Uma das bocas do encaixe já está ocupada.");
            a.ConnectTo(b);
        }

        internal void Ligar(Pipe coluna, int mantida)
        {
            ElementTransformUtils.MoveElement(Doc, Joelho.Id, BocaDaJuncao.Origin - Inferior.Origin);
            Doc.Regenerate();
            Encostar(Inferior, BocaDaJuncao);
            Doc.Regenerate();
            var local = (LocationCurve)coluna.Location;
            XYZ topo = local.Curve.GetEndPoint(mantida), bolsa = Superior.Origin;
            XYZ restante = topo - bolsa;
            if (restante.DotProduct(_subida) <= Doc.Application.ShortCurveTolerance ||
                restante.CrossProduct(_subida).GetLength() > Tolerancia)
                throw new InvalidOperationException("O encaixe direto deslocaria o eixo da coluna ou ultrapassaria seu topo.");
            local.Curve = mantida == 0 ? Line.CreateBound(topo, bolsa) : Line.CreateBound(bolsa, topo);
            Doc.Regenerate();
            Encostar(ConexoesDaPrevia.Ponta(coluna, bolsa), Superior);
            Doc.Regenerate();
        }

        internal IReadOnlyList<int> Conferir(Pipe coluna, Pipe coletor, Pipe acesso)
        {
            ConferirOrientacao();
            if (!Inferior.IsConnectedTo(BocaDaJuncao) || !BocaDaJuncao.IsConnectedTo(Inferior) ||
                !LigadaA(Superior, coluna.Id) || (Joelho.LookupParameter(NomeParametro) is Parameter p && p.AsInteger() != 1))
                throw new InvalidOperationException("O Revit não manteve o encaixe direto entre a coluna, o joelho e a junção.");
            ConexoesDaPrevia.ConferirAnguloDoJoelho(Joelho, 45, PlanoInspecao.ToleranciaAngularGraus);
            var pecas = ConexoesDaPrevia.ConferirLigacoes(Juncao, new[] { coluna, coletor, acesso });
            var esperadas = new HashSet<int> { Juncao.Id.IntegerValue, Joelho.Id.IntegerValue, _donoDaSaida.IntegerValue };
            if (!esperadas.SetEquals(pecas))
                throw new InvalidOperationException("O encaixe introduziu peças além do joelho, da junção e da redução prevista.");
            return pecas;
        }
    }
}
