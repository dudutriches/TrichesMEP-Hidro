using System.Linq;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit
{
    /// <summary>Passagem entre o Revit (XYZ em pés) e o Core (Ponto em milímetros).</summary>
    internal static class Unidades
    {
        internal static double DnMm(Connector c) => 2 * c.Radius * Medida.MmPorPe;
        internal static Ponto EmMm(this XYZ p) => new Ponto(p.X * Medida.MmPorPe, p.Y * Medida.MmPorPe, p.Z * Medida.MmPorPe);
        /// <summary>Para direções, que não têm unidade.</summary>
        internal static Ponto SemUnidade(this XYZ v) => new Ponto(v.X, v.Y, v.Z);
        internal static XYZ EmPes(this Ponto p) => new XYZ(p.X, p.Y, p.Z) / Medida.MmPorPe;
        internal static XYZ[] EmPes(this RotaRamal rota) => rota.PontosMm.Select(EmPes).ToArray();
        internal static bool Finito(this XYZ p) => p != null && Medida.Finito(p.X) && Medida.Finito(p.Y) && Medida.Finito(p.Z);
    }
}
