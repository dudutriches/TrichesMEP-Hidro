using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    // A indicação referencia o segmento existente da coluna. A boca de chegada só existe
    // dentro do ensaio que cria a junção; as coordenadas são medidas na família do catálogo.
    internal sealed class DerivacaoNaPrumada
    {
        private const double Mm = 304.8;
        private readonly int _segmentoId;
        private readonly XYZ _centro, _direcao;
        private readonly double _dn;
        private readonly ElementId _sistema, _tipo, _nivel;
        private static readonly ConditionalWeakTable<DestinoSanitario,DerivacaoNaPrumada> Indicacoes =
            new ConditionalWeakTable<DestinoSanitario,DerivacaoNaPrumada>();

        private DerivacaoNaPrumada(Pipe coluna,XYZ centro,XYZ direcao,double dn)
        {
            _segmentoId=coluna.Id.IntegerValue; _centro=centro; _direcao=direcao; _dn=dn;
            _sistema=MontadorRamal.Sistema(coluna).Id; _tipo=coluna.GetTypeId(); _nivel=coluna.ReferenceLevel.Id;
        }

        internal static bool Consultar(DestinoSanitario destino,out DerivacaoNaPrumada indicacao) =>
            Indicacoes.TryGetValue(destino,out indicacao);

        internal static DestinoSanitario Ensaiar(Document doc,IEnumerable<Pipe> coluna,IReadOnlyList<PecaSanitaria> origens,
            TipoTrechoSanitario rede,double dn,Func<Element,XYZ,double,double?> limiteDoPavimento,XYZ clique,
            AlturaDeChegadaNaPrumada chegada,out string motivo)
        {
            motivo=null;
            if (doc.IsModifiable || doc.IsReadOnly) {motivo="O modelo precisa permitir um ensaio reversível."; return null;}
            var media = new XYZ(origens.Average(p=>p.SaidaMm.X)/Mm,origens.Average(p=>p.SaidaMm.Y)/Mm,0);
            foreach (var t in coluna.OrderBy(c => clique==null ? 0 : ((LocationCurve)c.Location).Curve.Distance(clique)))
            {
                if (t.Pinned || t.GroupId!=ElementId.InvalidElementId || t.ReferenceLevel==null || t.Diameter*Mm+.5<dn) continue;
                var eixo = ((LocationCurve)t.Location).Curve;
                var a = eixo.GetEndPoint(0); var b = eixo.GetEndPoint(1); if(a.Z>b.Z){var tmp=a;a=b;b=tmp;}
                var zMin = limiteDoPavimento(t,a,dn);
                if (!zMin.HasValue) continue;
                // Reservar comprimento de tubo de cada lado do corte, e queda até o centro
                // calculada a partir das saídas selecionadas, com folga para o corpo da junção.
                double folga=2*Math.Max(t.Diameter,dn/Mm);
                double limite = chegada.CotaMaximaMm(a.EmMm(),dn)/Mm;
                double z = Math.Max(limite-folga,zMin.Value+1/Mm);
                if(z<=a.Z+folga || z>=b.Z-folga || z>limite)
                {
                    double minimoFisico = Math.Max(a.Z+folga,zMin.Value+1/Mm);
                    if (minimoFisico < b.Z-folga)
                        chegada.FaltaAltura(minimoFisico*Mm,limite*Mm,$"instalar a derivação no tubo {t.Id}");
                    continue;
                }
                var centro=a+(b-a)*((z-a.Z)/(b.Z-a.Z));
                var horizontal = new XYZ(media.X-centro.X,media.Y-centro.Y,0);
                if(horizontal.GetLength()<.001)continue;
                horizontal=horizontal.Normalize();
                int ancoraDoSistema=ConexoesDaPrevia.Ponta(t,centro).Id;
                using (var grupo=new TransactionGroup(doc,"One Click · testar derivação na prumada"))
                {
                    if(grupo.Start()!=TransactionStatus.Started){motivo="O Revit recusou o ensaio na coluna.";return null;}
                    try
                    {
                        foreach(var dir in new[]{(horizontal+XYZ.BasisZ).Normalize(),horizontal})
                        {
                            var tentativa=new DerivacaoNaPrumada(t,centro,dir,dn);
                            DestinoSanitario destino=null;
                            motivo=ConexoesDaPrevia.Transacao(doc,"Ensaiar junção do catálogo na coluna",()=>
                            {
                                tentativa.Criar(doc,out var boca,out _);
                                if (boca.Origin.Z<zMin.Value)
                                    throw new InvalidOperationException("A boca desta família está abaixo do limite do pavimento.");
                                if(boca.AssignedFlowDirection==FlowDirectionType.Out || boca.CoordinateSystem.BasisZ.Z<-.0001)
                                    throw new InvalidOperationException("A boca da junção tem sentido incompatível com a descarga.");
                                var ponto = boca.Origin.EmMm();
                                if (chegada.FaltaAltura(ponto.Z,chegada.CotaMaximaMm(ponto,dn),$"a boca da junção ensaiada no tubo {t.Id}"))
                                    throw new InvalidOperationException("A boca desta família está acima da cota alcançável pelo ramal.");
                                destino=new DestinoSanitario(t.Id.IntegerValue,ancoraDoSistema,rede,boca.Origin.EmMm(),
                                    boca.CoordinateSystem.BasisZ.Normalize().SemUnidade(),dn);
                            });
                            if(motivo==null)
                            {
                                Indicacoes.Add(destino,tentativa);
                                return destino;
                            }
                        }
                    }
                    finally {if(grupo.RollBack()!=TransactionStatus.RolledBack)throw new InvalidOperationException("O Revit não confirmou a restituição da prumada após o ensaio.");}
                }
            }
            return null;
        }

        private FamilyInstance Criar(Document doc,out Connector lateral,out Action conferirColuna)
        {
            var coluna=doc.GetElement(new ElementId(_segmentoId)) as Pipe;
            if(coluna==null || coluna.Pinned || coluna.GroupId!=ElementId.InvalidElementId ||
                coluna.GetTypeId()!=_tipo || MontadorRamal.Sistema(coluna)?.Id!=_sistema || coluna.ReferenceLevel?.Id!=_nivel)
                throw new InvalidOperationException("O segmento da prumada mudou desde a indicação.");
            var pontas=coluna.ConnectorManager.Connectors.Cast<Connector>().Where(DestinosDeDescarga.PortaRedonda).Select(c=>
                new{c.Origin, ligacoes=c.AllRefs.Cast<Connector>().Where(v=>v.ConnectorType==ConnectorType.End && v.Owner.Id!=coluna.Id && c.IsConnectedTo(v))
                    .Select(v=>(v.Owner.Id.IntegerValue,v.Id)).ToArray()}).ToArray();
            if(pontas.Length!=2 || coluna.ConnectorManager.Connectors.Cast<Connector>().Any(c=>c.ConnectorType==ConnectorType.Curve && c.IsConnected))
                throw new InvalidOperationException("Este segmento já tem uma tomada no corpo do tubo.");
            var eixoOriginal=(pontas[1].Origin-pontas[0].Origin).Normalize();
            double dnColuna=coluna.Diameter;
            var outroId=PlumbingUtils.BreakCurve(doc,coluna.Id,_centro);
            var outro=doc.GetElement(outroId) as Pipe;
            if(outro==null)throw new InvalidOperationException("O Revit não aceitou a divisão da prumada nessa cota.");
            var sonda=Pipe.Create(doc,_sistema,_tipo,_nivel,_centro,_centro+_direcao*Math.Max(1,8*_dn/Mm));
            sonda.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM).Set(_dn/Mm);
            doc.Regenerate();
            var junta=doc.Create.NewTeeFitting(ConexoesDaPrevia.Ponta(coluna,_centro),ConexoesDaPrevia.Ponta(outro,_centro),ConexoesDaPrevia.Ponta(sonda,_centro));
            doc.Regenerate();
            var bocas=ConexoesDaPrevia.PortasFisicas(junta).ToArray();
            if(bocas.Length!=3)throw new InvalidOperationException("A família da regra não produziu três bocas.");
            var ligada=bocas.SingleOrDefault(c=>c.AllRefs.Cast<Connector>().Any(v=>v.Owner.Id==sonda.Id && c.IsConnectedTo(v)));
            if(ligada==null || Math.Abs(MontadorRamal.DnMm(ligada)-_dn)>.5)throw new InvalidOperationException("O catálogo não ofereceu derivação direta no DN do ramal.");
            int id=ligada.Id;
            ligada.DisconnectFrom(ConexoesDaPrevia.Ponta(sonda,ligada.Origin));
            doc.Delete(sonda.Id);doc.Regenerate();
            lateral=junta.MEPModel.ConnectorManager.Lookup(id);
            if(lateral==null || lateral.IsConnected || Math.Abs(MontadorRamal.DnMm(lateral)-_dn)>.5)throw new InvalidOperationException("O Revit não conservou a boca da derivação no DN requerido.");
            void Conferir()
            {
                foreach(var tubo in new[]{coluna,outro})
                {
                    var linha=((LocationCurve)tubo.Location).Curve;
                    if(tubo.GetTypeId()!=_tipo || MontadorRamal.Sistema(tubo)?.Id!=_sistema || Math.Abs(tubo.Diameter-dnColuna)*Mm>.5 ||
                        Enumerable.Range(0,2).Any(i=>(linha.GetEndPoint(i)-pontas[0].Origin).CrossProduct(eixoOriginal).GetLength()*Mm>.5))
                        throw new InvalidOperationException("A junção mudou o sistema, o perfil, o DN ou o eixo da prumada.");
                    var interno=ConexoesDaPrevia.Ponta(tubo,_centro);
                    var refJunta=interno.AllRefs.Cast<Connector>().SingleOrDefault(v=>v.Owner.Id==junta.Id && interno.IsConnectedTo(v));
                    if(refJunta==null || refJunta.Origin.DistanceTo(interno.Origin)*Mm>.5 || Math.Abs(MontadorRamal.DnMm(refJunta)-tubo.Diameter*Mm)>.5)
                        throw new InvalidOperationException("A família não manteve a passagem contínua da prumada.");
                }
                var externas=new[]{coluna,outro}.SelectMany(t=>t.ConnectorManager.Connectors.Cast<Connector>().Where(DestinosDeDescarga.PortaRedonda)).ToArray();
                foreach(var anterior in pontas)
                {
                    var atual=externas.SingleOrDefault(c=>c.Origin.DistanceTo(anterior.Origin)*Mm<=.5);
                    if(atual==null || !new HashSet<(int,int)>(atual.AllRefs.Cast<Connector>().Where(v=>v.ConnectorType==ConnectorType.End && v.Owner.Id!=atual.Owner.Id && atual.IsConnectedTo(v))
                        .Select(v=>(v.Owner.Id.IntegerValue,v.Id))).SetEquals(anterior.ligacoes))
                        throw new InvalidOperationException("A divisão alterou a posição ou os vizinhos externos da prumada.");
                }
            }
            Conferir();
            conferirColuna=Conferir;
            return junta;
        }

        internal FamilyInstance Ligar(Document doc,Pipe ramal,DestinoSanitario destino)
        {
            var junta=Criar(doc,out var porta,out var conferirColuna);
            var alvo=destino.PontoMm.EmPes();
            var chegada=ConexoesDaPrevia.Ponta(ramal,alvo);
            if(MontadorRamal.Sistema(ramal)?.Id!=_sistema || chegada.IsConnected ||
                Math.Abs(MontadorRamal.DnMm(chegada)-_dn)>.5 || chegada.Origin.DistanceTo(alvo)*Mm>.5 ||
                porta.Origin.DistanceTo(alvo)*Mm>.5 || porta.CoordinateSystem.BasisZ.AngleTo(destino.DirecaoExterna.EmPes().Normalize())>.001 ||
                porta.CoordinateSystem.BasisZ.AngleTo(-chegada.CoordinateSystem.BasisZ)>Math.PI/90)
                throw new InvalidOperationException("A derivação real e o ramal divergiram das bocas ensaiadas.");
            int id=porta.Id;
            chegada.ConnectTo(porta);doc.Regenerate();
            porta=junta.MEPModel.ConnectorManager.Lookup(id);
            chegada=ConexoesDaPrevia.Ponta(ramal,alvo);
            if(!chegada.IsConnectedTo(porta) || porta.Origin.DistanceTo(chegada.Origin)*Mm>.5 ||
                porta.Origin.DistanceTo(alvo)*Mm>.5)
                throw new InvalidOperationException("A derivação não confirmou o encaixe físico previsto.");
            conferirColuna();
            return junta;
        }
    }
}
