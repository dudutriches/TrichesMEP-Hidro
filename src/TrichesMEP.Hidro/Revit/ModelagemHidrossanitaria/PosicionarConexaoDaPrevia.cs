using System;
using Autodesk.Revit.DB;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal static class PosicionarConexaoDaPrevia
    {
        internal static Connector Porta(FamilyInstance f, int id) => f.MEPModel.ConnectorManager.Lookup(id);

        internal static void Alinhar(Document doc, FamilyInstance f, int porta, XYZ eixoDesejado)
        {
            var p = Porta(f,porta);
            var u = p.CoordinateSystem.BasisZ;
            var v = eixoDesejado.Normalize();
            var eixo = u.CrossProduct(v);
            if (eixo.GetLength()<1e-9)
                eixo = u.CrossProduct(Math.Abs(u.Z)>.9 ? XYZ.BasisX : XYZ.BasisZ);
            Girar(doc,f,p.Origin,eixo,u.AngleTo(v));
        }

        internal static void GirarAoRedorDaBoca(Document doc, FamilyInstance f, int porta, XYZ radialAtual, XYZ radialDesejada)
        {
            var p = Porta(f,porta);
            var u = p.CoordinateSystem.BasisZ.Normalize();
            var a = (radialAtual-u*u.DotProduct(radialAtual)).Normalize();
            var b = (radialDesejada-u*u.DotProduct(radialDesejada)).Normalize();
            Girar(doc,f,p.Origin,u,Math.Atan2(u.DotProduct(a.CrossProduct(b)),a.DotProduct(b)));
        }

        static void Girar(Document doc, FamilyInstance f, XYZ centro, XYZ eixo, double angulo)
        {
            if (Math.Abs(angulo)<1e-9) return;
            using (var linha = Line.CreateUnbound(centro,eixo.Normalize()))
                ElementTransformUtils.RotateElement(doc,f.Id,linha,angulo);
            doc.Regenerate();
        }

        internal static void LevarBoca(Document doc, FamilyInstance f, int porta, XYZ ponto)
        {
            ElementTransformUtils.MoveElement(doc,f.Id,ponto-Porta(f,porta).Origin);
            doc.Regenerate();
        }
    }
}
