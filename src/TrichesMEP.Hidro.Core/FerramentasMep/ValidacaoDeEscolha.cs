namespace TrichesMEP.Hidro.Core.FerramentasMep
{
    public static class ValidacaoDeEscolha
    {
        /// <summary>Nulo quando os elementos são diferentes; senão, o texto do aviso.</summary>
        public static string DoisElementos(int idFixo, int idMovel) =>
            idFixo == idMovel ? "Escolha dois elementos diferentes." : null;
    }
}
