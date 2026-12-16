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
        private const string NomeInversao = "Inverter Sentido da Luva";
        private readonly ElementId _donoDaSaida;
        private readonly double _anguloJoelho;
        private readonly bool _inverterLuva, _ligacaoDireta;
        private Pipe _tuboEntrePecas;
        private double _comprimentoEntrePecas;
        private readonly int _portaDaSaida, _portaInferior, _portaSuperior;
        private readonly XYZ _subida, _braco;

        private EncaixeDiretoDaInspecao(FamilyInstance juncao, FamilyInstance joelho,
            (ElementId Dono, int Porta) saida, int inferior, int superior, XYZ subida, XYZ braco,
            double anguloJoelho, bool inverterLuva, bool ligacaoDireta)
        {
            Juncao = juncao;
            Joelho = joelho;
            _donoDaSaida = saida.Dono;
            _portaDaSaida = saida.Porta;
            _portaInferior = inferior;
            _portaSuperior = superior;
            _subida = subida;
            _braco = braco;
            _anguloJoelho = anguloJoelho;
            _inverterLuva = inverterLuva;
            _ligacaoDireta = ligacaoDireta;
        }

        internal FamilyInstance Juncao { get; }
        internal FamilyInstance Joelho { get; }
        internal double DistanciaMm { get; private set; }
        private Document Doc => Juncao.Document;
        private Connector BocaDaJuncao => ConectoresRevit.DoRevit(Doc.GetElement(_donoDaSaida), _portaDaSaida);
        internal XYZ DeslocamentoBoca(XYZ centro) => BocaDaJuncao.Origin - centro + (Superior.Origin - Inferior.Origin);
        internal Connector PortaDoRamo => _tuboEntrePecas == null ? Inferior : ConexoesDaPrevia.Ponta(_tuboEntrePecas, BocaDaJuncao.Origin);
        internal Pipe TuboEntrePecas => _tuboEntrePecas;
        private Connector Inferior => ConectoresRevit.DoRevit(Joelho, _portaInferior);
        private Connector Superior => ConectoresRevit.DoRevit(Joelho, _portaSuperior);

        // O Revit escolhe as famílias e os DNs com trechos longos, mesmo quando as duas bolsas
        // ocupam todo o intervalo entre os vértices. Cada gabarito é desconectado e retirado.
        internal static EncaixeDiretoDaInspecao Preparar(Pipe coluna, Pipe coletor, Pipe acesso, XYZ centro, XYZ vertice, XYZ subida,
            double anguloJoelho = 45, bool inverterLuva = false, bool ligacaoDireta = true, bool aceitarReducao = true)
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
                if (!aceitarReducao)
                    throw new InvalidOperationException("A junção das preferências de roteamento não tem braço no DN da ventilação: o encaixe exigiria redução.");
                var reducao = doc.GetElement(saida.Dono) as FamilyInstance;
                if (!(reducao?.MEPModel is MechanicalFitting f) || f.PartType != PartType.Transition ||
                    coluna.Diameter >= coletor.Diameter - Tolerancia ||
                    !ConexoesDaPrevia.PortasFisicas(reducao).Any(c => LigadaA(c, juncao.Id)))
                    throw new InvalidOperationException("O braço da junção requer uma redução legítima para o DN da coluna.");
            }
            return ComJoelho(coluna, juncao, saida, centro, vertice, braco, subida, folga, anguloJoelho, inverterLuva, ligacaoDireta);
        }

        // Liga numa junção que já está na prumada, pela boca livre do braço: só o joelho é novo.
        internal static EncaixeDiretoDaInspecao NaEspera(Pipe coluna, FamilyInstance juncao, Connector boca, XYZ subida, bool ligacaoDireta)
        {
            if (boca.Owner.Id != juncao.Id)
                throw new InvalidOperationException("A boca da espera não pertence à junção indicada.");
            if (boca.IsConnected)
                throw new InvalidOperationException("A boca da espera já está ocupada.");
            if (Math.Abs(2 * boca.Radius - coluna.Diameter) > Tolerancia)
                throw new InvalidOperationException("A boca da espera não tem o DN da ventilação.");
            double folga = FluxoInspecao.FolgaDeEnsaio(coluna);
            XYZ braco = boca.CoordinateSystem.BasisZ;
            return ComJoelho(coluna, juncao, (juncao.Id, boca.Id), boca.Origin, boca.Origin + folga * braco, braco, subida, folga,
                45, false, ligacaoDireta);
        }

        private static EncaixeDiretoDaInspecao ComJoelho(Pipe coluna, FamilyInstance juncao, (ElementId Dono, int Porta) saida,
            XYZ centro, XYZ vertice, XYZ braco, XYZ subida, double folga, double anguloJoelho, bool inverterLuva, bool ligacaoDireta)
        {
            var doc = coluna.Document;
            // O joelho nasce em dois tubos provisórios fora do plano dos tubos selecionados.
            // Assim a mudança na bolsa ocorre com as duas portas livres, sem inverter a coluna.
            XYZ origem = vertice + 2 * folga * subida.CrossProduct(braco).Normalize();
            var alto = FluxoInspecao.Tubo(coluna, origem + folga * subida, origem);
            var baixo = FluxoInspecao.Tubo(coluna, origem, origem - folga * braco);
            doc.Regenerate();
            var propriosAlto = Dependentes(alto);
            var propriosBaixo = Dependentes(baixo);
            // Na montagem elevada a boca 1 da família Joelho 45_90 recebe o espigão da junção.
            // A ordem dos conectores de NewElbowFitting define em qual lado nasce essa boca.
            var joelho = inverterLuva ? FluxoInspecao.Joelho(baixo, alto, origem, anguloJoelho)
                : FluxoInspecao.Joelho(alto, baixo, origem, anguloJoelho);
            var inferior = Liberar(baixo, propriosBaixo);
            var superior = Liberar(alto, propriosAlto);
            if (inferior.Dono != joelho.Id || superior.Dono != joelho.Id || inferior.Porta == superior.Porta)
                throw new InvalidOperationException("O joelho precisa oferecer duas portas próprias no DN da coluna.");
            ConfigurarInstancia(joelho, NomeParametro, ligacaoDireta);
            if (inverterLuva) ConfigurarInstancia(joelho, NomeInversao, true);
            doc.Regenerate();
            var encaixe = new EncaixeDiretoDaInspecao(juncao, joelho, saida, inferior.Porta, superior.Porta,
                subida, braco, anguloJoelho, inverterLuva, ligacaoDireta);
            encaixe.ConferirOrientacao();
            // Para a distância procurada, ao sobrepor as portas inferiores a porta superior
            // fica exatamente no eixo da coluna. Só a projeção perpendicular à coluna define o recuo.
            XYZ transversal = (braco - braco.DotProduct(subida) * subida).Normalize();
            XYZ entreBolsas = encaixe.DeslocamentoBoca(centro);
            encaixe.DistanciaMm = Mm * entreBolsas.DotProduct(transversal) / braco.DotProduct(transversal);
            return encaixe;
        }

        private static void ConfigurarInstancia(FamilyInstance peca, string nome, bool ativo)
        {
            var parametro = peca.LookupParameter(nome);
            if (parametro == null) return;
            int valor = ativo ? 1 : 0;
            if (parametro.StorageType != StorageType.Integer || !parametro.Definition.GetDataType().Equals(SpecTypeId.Boolean.YesNo) ||
                (parametro.AsInteger() != valor && (parametro.IsReadOnly || !parametro.Set(valor))))
                throw new InvalidOperationException($"O joelho não permite configurar {nome} na instância.");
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

        internal void Ligar(Pipe coluna, int mantida, XYZ bocaNoEixo = null, double comprimentoEntrePecas = 0)
        {
            XYZ origem = BocaDaJuncao.Origin, destino = origem + comprimentoEntrePecas * _braco;
            ElementTransformUtils.MoveElement(Doc, Joelho.Id, destino - Inferior.Origin);
            Doc.Regenerate();
            if (_ligacaoDireta)
                Encostar(Inferior, BocaDaJuncao);
            else
            {
                _comprimentoEntrePecas = comprimentoEntrePecas;
                _tuboEntrePecas = FluxoInspecao.Tubo(coluna, origem, destino);
                Doc.Regenerate();
                Encostar(ConexoesDaPrevia.Ponta(_tuboEntrePecas, origem), BocaDaJuncao);
                Encostar(ConexoesDaPrevia.Ponta(_tuboEntrePecas, destino), Inferior);
            }
            Doc.Regenerate();
            var local = (LocationCurve)coluna.Location;
            XYZ topo = local.Curve.GetEndPoint(mantida), bolsa = bocaNoEixo ?? Superior.Origin;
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
            bool Unidas(Connector a, Connector b) => a.IsConnectedTo(b) && b.IsConnectedTo(a) &&
                a.Origin.DistanceTo(b.Origin) <= Tolerancia && a.CoordinateSystem.BasisZ.AngleTo(-b.CoordinateSystem.BasisZ) <= Angulo &&
                Math.Abs(a.Radius - b.Radius) * 2 <= Tolerancia;
            bool entrePecas = _ligacaoDireta
                ? Unidas(Inferior, BocaDaJuncao)
                : _tuboEntrePecas != null && Unidas(Inferior, ConexoesDaPrevia.Ponta(_tuboEntrePecas, Inferior.Origin)) &&
                    Unidas(BocaDaJuncao, PortaDoRamo) &&
                    (Inferior.Origin - BocaDaJuncao.Origin).DistanceTo(_comprimentoEntrePecas * _braco) <= Tolerancia;
            if (!entrePecas || !Unidas(Superior, ConexoesDaPrevia.Ponta(coluna, Superior.Origin)) ||
                (Joelho.LookupParameter(NomeParametro) is Parameter p && p.AsInteger() != (_ligacaoDireta ? 1 : 0)) ||
                (_inverterLuva && Joelho.LookupParameter(NomeInversao) is Parameter luva && luva.AsInteger() != 1))
                throw new InvalidOperationException("O Revit não manteve o encaixe direto entre a coluna, o joelho e a junção.");
            ConexoesDaPrevia.ConferirAnguloDoJoelho(Joelho, _anguloJoelho, PlanoInspecao.ToleranciaAngularGraus);
            var pecas = _ligacaoDireta
                ? ConexoesDaPrevia.ConferirLigacoes(Juncao, new[] { coluna, coletor, acesso })
                : ConexoesDaPrevia.ConferirLigacoes(Juncao, new[] { _tuboEntrePecas, coletor, acesso })
                    .Concat(ConexoesDaPrevia.ConferirLigacoes(Joelho, new[] { _tuboEntrePecas, coluna })).ToList();
            var esperadas = new HashSet<int> { Juncao.Id.IntegerValue, Joelho.Id.IntegerValue, _donoDaSaida.IntegerValue };
            if (!esperadas.SetEquals(pecas))
                throw new InvalidOperationException("O encaixe introduziu peças além do joelho, da junção e da redução prevista.");
            return pecas;
        }
    }
}
