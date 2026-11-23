using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    // Uma família configurável pode ter peças a 45° executadas no projeto mesmo quando o
    // NewTeeFitting só aceita 90°. Aqui o corpo, as bolsas e os ângulos vêm de um exemplar
    // exato de uma regra do PipeType. Somente a cópia participa da montagem de ensaio.
    internal static class ExemplarDeJuncao
    {
        private const double Graus = Math.PI/180;
        private static Transform Referencial(XYZ origem,XYZ u,XYZ lateral)
        {
            var x=u.Normalize();
            var z=x.CrossProduct(lateral).Normalize();
            var t=Transform.Identity;
            t.Origin=origem; t.BasisX=x; t.BasisY=z.CrossProduct(x); t.BasisZ=z;
            return t;
        }

        internal static FamilyInstance Montar(Document doc,Pipe[] tubos,NoConexaoSanitaria no,bool usarReducao)
        {
            var tipo=(PipeType)doc.GetElement(tubos[0].Diameter>=tubos[1].Diameter?tubos[0].GetTypeId():tubos[1].GetTypeId());
            double dnTronco=Math.Max(tubos[0].Diameter,tubos[1].Diameter);
            var simbolos=new List<int>();
            var rpm=tipo.RoutingPreferenceManager;
            var grupo=RoutingPreferenceRuleGroupType.Junctions;
            for(int i=0;i<rpm.GetNumberOfRules(grupo);i++)
                using(var r=rpm.GetRule(grupo,i))
                {
                    bool valido=true;
                    for (int j=0;j<r.NumberOfCriteria;j++)
                        using (var c=r.GetCriterion(j))
                            if (!(c is PrimarySizeCriterion tamanho) || dnTronco<tamanho.MinimumSize-1e-8 || dnTronco>tamanho.MaximumSize+1e-8)
                                valido=false;
                    if(valido && doc.GetElement(r.MEPPartId) is FamilySymbol) simbolos.Add(r.MEPPartId.IntegerValue);
                }
            var dir=no.Portas.Select(p=>new XYZ(p.Direcao.X,p.Direcao.Y,p.Direcao.Z)).ToArray();
            var centro=no.PontoMm.EmPes();
            var destino=Referencial(centro,dir[0],dir[2]);
            var possiveis=new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_PipeFitting).WhereElementIsNotElementType()
                .OfType<FamilyInstance>().Where(f=>simbolos.Contains(f.GetTypeId().IntegerValue) && f.MEPModel is MechanicalFitting &&
                    f.MEPModel.ConnectorManager!=null).OrderBy(f=>simbolos.IndexOf(f.GetTypeId().IntegerValue))
                .ThenBy(f=>usarReducao?ConexoesDaPrevia.PortasFisicas(f).Where(c=>c.Shape==ConnectorProfileType.Round).Sum(MontadorRamal.DnMm):0);
            foreach(var f in possiveis)
            {
                var portas=ConexoesDaPrevia.PortasFisicas(f).Where(p=>p.Shape==ConnectorProfileType.Round).ToArray();
                if(portas.Length!=3) continue;
                for(int a=0;a<3;a++) for(int b=0;b<3;b++)
                {
                    if(b==a) continue;
                    var bocas=new[]{portas[a],portas[b],portas[3-a-b]};
                    var eixos=bocas.Select(p=>p.CoordinateSystem.BasisZ.Normalize()).ToArray();
                    var dns=bocas.Select(MontadorRamal.DnMm).ToArray();
                    if (Math.Abs(dns[0]-no.Portas[0].DnMm)>0.5 || Math.Abs(dns[1]-no.Portas[1].DnMm)>0.5) continue;
                    if (usarReducao ? dns[2] <= no.Portas[2].DnMm+0.5 : Math.Abs(dns[2]-no.Portas[2].DnMm)>0.5) continue;
                    if(eixos[0].AngleTo(eixos[1])<179*Graus || Math.Abs(eixos[0].AngleTo(eixos[2])-dir[0].AngleTo(dir[2]))>1.2*Graus) continue;
                    var cruz=eixos[0].CrossProduct(eixos[2]);
                    double dist=(bocas[2].Origin-bocas[0].Origin).CrossProduct(eixos[2]).DotProduct(cruz)/cruz.DotProduct(cruz);
                    var intersecao=bocas[0].Origin+eixos[0]*dist;
                    var t=destino.Multiply(Referencial(intersecao,eixos[0],eixos[2]).Inverse);
                    // A folga angular só acomoda a diferença entre declividades dos ramais.
                    // Não translate independentemente bolsas ou dimensões da peça.
                    if(Enumerable.Range(0,3).Any(i=>t.OfVector(eixos[i]).AngleTo(dir[i])>1.2*Graus ||
                        (t.OfPoint(bocas[i].Origin)-centro).CrossProduct(dir[i]).GetLength()*304.8>2.5)) continue;
                    // As cópias de algumas famílias MEP reatribuem portas ou nivelam a
                    // orientação inicial. Medir e girar a cópia antes de levá-la à rede.
                    var ids=ElementTransformUtils.CopyElement(doc,f.Id,centro+100*XYZ.BasisZ-intersecao);
                    var copia=ids.Select(doc.GetElement).OfType<FamilyInstance>().Single(k=>k.GetTypeId()==f.GetTypeId());
                    doc.Regenerate();
                    var portaIds=Orientar(doc,copia,f,dns,dir,centro);
                    for(int k=0;k<3;k++)
                    {
                        var boca=copia.MEPModel.ConnectorManager.Lookup(portaIds[k]);
                        var ponta=ConexoesDaPrevia.Ponta(tubos[k],centro);
                        if (boca.IsConnected && boca.IsConnectedTo(ponta)) continue;
                        var desalinhamento=(boca.Origin-centro).CrossProduct(dir[k]).GetLength()*304.8;
                        if(boca.IsConnected || desalinhamento>2.5)
                            throw new InvalidOperationException($"Exemplar {f.Id}, boca {boca.Id} (DN {MontadorRamal.DnMm(boca):0.#}): ocupada={boca.IsConnected}, desvio transversal={desalinhamento:0.00} mm.");
                        var linha=(LocationCurve)tubos[k].Location;
                        XYZ inicio=linha.Curve.GetEndPoint(0), fim=linha.Curve.GetEndPoint(1);
                        bool noInicio=inicio.DistanceTo(centro)<fim.DistanceTo(centro);
                        var fixo=noInicio?fim:inicio;
                        if((fixo-boca.Origin).DotProduct(dir[k])<=doc.Application.ShortCurveTolerance ||
                            (fixo-boca.Origin).AngleTo(dir[k])>1.2*Graus)
                            throw new InvalidOperationException("Sem comprimento ou alinhamento para a bolsa desta junção.");
                        linha.Curve=noInicio?Line.CreateBound(boca.Origin,fixo):Line.CreateBound(fixo,boca.Origin);
                        doc.Regenerate();
                        boca=copia.MEPModel.ConnectorManager.Lookup(portaIds[k]);
                        ponta=ConexoesDaPrevia.Ponta(tubos[k],boca.Origin);
                        if (Math.Abs(MontadorRamal.DnMm(ponta)-MontadorRamal.DnMm(boca))<=0.5)
                            ponta.ConnectTo(boca);
                        else
                        {
                            FamilyInstance reducao;
                            try { reducao=doc.Create.NewTransitionFitting(ponta,boca); }
                            catch (Autodesk.Revit.Exceptions.ApplicationException e)
                            { throw new InvalidOperationException($"Redução de catálogo DN {dns[k]:0}×{no.Portas[k].DnMm:0} sem encaixe: {e.Message}",e); }
                            if (reducao==null) throw new InvalidOperationException($"Falta redução de catálogo DN {dns[k]:0}×{no.Portas[k].DnMm:0}.");
                        }
                    }
                    doc.Regenerate();
                    return copia;
                }
            }
            throw new InvalidOperationException(usarReducao ? "O projeto não contém uma junção da regra com tronco compatível e boca lateral maior para redução." :
                "O projeto não contém exemplar aplicável da regra com o DN e o ângulo desta junção.");
        }

        private static int[] Orientar(Document doc,FamilyInstance copia,FamilyInstance fonte,double[] dns,XYZ[] dir,XYZ centro)
        {
            // Alguns acessórios reinicializam valores da tabela após perder os tubos originais.
            // Restaurar apenas dimensões nominais e ângulos declarados na mesma família.
            foreach (Parameter p in fonte.Parameters)
            {
                if (p.StorageType!=StorageType.Double || p.IsReadOnly) continue;
                string n=p.Definition.Name.ToLowerInvariant();
                if (!n.Contains("nominal") && !n.Contains("ângulo") && !n.Contains("angulo") && !n.Contains("angle")) continue;
                var copiaParam=copia.get_Parameter(p.Definition);
                if (copiaParam!=null && !copiaParam.IsReadOnly && Math.Abs(copiaParam.AsDouble()-p.AsDouble())>1e-8)
                    copiaParam.Set(p.AsDouble());
            }
            doc.Regenerate();
            var portas=ConexoesDaPrevia.PortasFisicas(copia).ToArray();
            for (int a=0;a<portas.Length;a++) for(int b=0;b<portas.Length;b++)
            {
                if(a==b || portas.Length!=3) continue;
                var entrada=new[]{portas[a],portas[b],portas[3-a-b]};
                if(Enumerable.Range(0,3).Any(i=>Math.Abs(MontadorRamal.DnMm(entrada[i])-dns[i])>0.5)) continue;
                XYZ x=entrada[0].CoordinateSystem.BasisZ, y=entrada[2].CoordinateSystem.BasisZ;
                if (x.AngleTo(entrada[1].CoordinateSystem.BasisZ)<179*Graus || Math.Abs(x.AngleTo(y)-dir[0].AngleTo(dir[2]))>1.2*Graus) continue;
                var ids=entrada.Select(c=>c.Id).ToArray();
                Connector Porta(int i) => copia.MEPModel.ConnectorManager.Lookup(ids[i]);
                XYZ Eixo(int i) => Porta(i).CoordinateSystem.BasisZ.Normalize();
                XYZ Origem()
                {
                    var cruz=Eixo(0).CrossProduct(Eixo(2));
                    var delta=Porta(2).Origin-Porta(0).Origin;
                    return Porta(0).Origin+Eixo(0)*delta.CrossProduct(Eixo(2)).DotProduct(cruz)/cruz.DotProduct(cruz);
                }
                void Girar(XYZ eixo,double angulo)
                {
                    if(Math.Abs(angulo)<1e-8) return;
                    var o=Origem();
                    ElementTransformUtils.RotateElement(doc,copia.Id,Line.CreateBound(o,o+eixo.Normalize()),angulo);
                    doc.Regenerate();
                }
                var eixo=x.CrossProduct(dir[0]);
                Girar(eixo.GetLength()<1e-8 ? x.CrossProduct(y) : eixo,x.AngleTo(dir[0]));
                var u=Eixo(2)-dir[0]*Eixo(2).DotProduct(dir[0]);
                var v=dir[2]-dir[0]*dir[2].DotProduct(dir[0]);
                Girar(dir[0],Math.Atan2(dir[0].DotProduct(u.CrossProduct(v)),u.DotProduct(v)));
                ElementTransformUtils.MoveElement(doc,copia.Id,centro-Origem());
                doc.Regenerate();
                return ids;
            }
            throw new InvalidOperationException($"Exemplar {fonte.Id}: após copiar, a junção apresentou bocas DN {string.Join("/",portas.Select(p=>MontadorRamal.DnMm(p).ToString("0.#")))} " +
                $"e ângulos {string.Join("/",portas.SelectMany((c,i)=>portas.Skip(i+1).Select(d=>(d.CoordinateSystem.BasisZ.AngleTo(c.CoordinateSystem.BasisZ)/Graus).ToString("0.#"))))}°.");
        }
    }
}
