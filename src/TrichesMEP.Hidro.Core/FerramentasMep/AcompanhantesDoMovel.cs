using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Infra;

namespace TrichesMEP.Hidro.Core.FerramentasMep
{
    /// <summary>As outras peças selecionadas só acompanham o móvel do Conectar e do Alinhar 3D quando o usuário confirma.</summary>
    public static class AcompanhantesDoMovel
    {
        /// <summary>Ids das peças selecionadas que não são o fixo nem o móvel, sem repetir.</summary>
        public static IReadOnlyList<int> Outras(IEnumerable<int> selecionadas, int fixo, int movel) =>
            selecionadas.Where(id => id != fixo && id != movel).Distinct().ToList();

        /// <summary>O giro que o Conectar oferece, se houver, já é a pergunta: a resposta decide também sobre as outras peças.</summary>
        public static string Pergunta(string perguntaDeGiro, bool alinhar, int outras) => perguntaDeGiro ?? (outras == 1
            ? $"Há outra peça selecionada. {Acao(alinhar)} também essa peça?"
            : $"Há outras peças selecionadas. {Acao(alinhar)} também essas peças?");

        public static string Alcance(int tubos, int conexoes, int demais)
        {
            var partes = new List<string>();
            if (tubos > 0) partes.Add(tubos == 1 ? "1 tubo" : tubos + " tubos");
            if (conexoes > 0) partes.Add(conexoes == 1 ? "1 conexão" : conexoes + " conexões");
            if (demais > 0) partes.Add(demais == 1 ? "1 outra peça" : demais + " outras peças");
            return "Além do elemento fixo e do móvel, a seleção tem " + Enumeracao.Texto(partes) + ".";
        }

        public static string SoOEscolhido(bool alinhar) => Acao(alinhar) + " só o elemento escolhido";

        public static string TambemAsOutras(bool alinhar, int outras) =>
            Acao(alinhar) + (outras == 1 ? " também a outra peça" : " também as outras peças");

        private static string Acao(bool alinhar) => alinhar ? "Girar e mover" : "Mover";
    }
}
