using System;
using System.Runtime.InteropServices;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    /// <summary>Retângulo na tela, em pixels físicos. O Windows preenche esta struct como RECT (JanelaNativa.Area e o
    /// rcCaret de GUITHREADINFO, em EntradaViewportRamal): os quatro campos, nesta ordem, e nenhum outro.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct AreaViewportRamal
    {
        internal int Esquerda, Topo, Direita, Base;
        internal bool Contem(int x, int y) => x >= Esquerda && x < Direita && y >= Topo && y < Base;
        internal bool MesmaArea(AreaViewportRamal outro) => Math.Abs((long)Esquerda - outro.Esquerda) <= 4
            && Math.Abs((long)Topo - outro.Topo) <= 4 && Math.Abs((long)Direita - outro.Direita) <= 4
            && Math.Abs((long)Base - outro.Base) <= 4;
    }
}
