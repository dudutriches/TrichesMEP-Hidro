using System;
using System.Collections.Generic;
using System.Linq;

namespace TrichesMEP.Hidro.Core.Shafts
{
    public sealed class LugarNoTipo
    {
        public LugarNoTipo(string nome, IReadOnlyList<Aparelho> aparelhos, double? distanciaMm, bool segundaLinha, bool vaoFechado,
            string pertoDe)
        {
            Nome = nome ?? throw new ArgumentNullException(nameof(nome));
            Aparelhos = aparelhos.ToList().AsReadOnly();
            DistanciaMm = distanciaMm; SegundaLinha = segundaLinha; VaoFechado = vaoFechado; PertoDe = pertoDe;
        }

        public string Nome { get; }
        public IReadOnlyList<Aparelho> Aparelhos { get; }
        public double? DistanciaMm { get; }
        public bool SegundaLinha { get; }
        public bool VaoFechado { get; }
        public string PertoDe { get; }
    }
}
