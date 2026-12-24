namespace TrichesMEP.Hidro.Janelas
{
    /// <summary>Um item de lista suspensa. O texto sai de ToString porque é dali que o leitor de tela tira o nome do item.</summary>
    internal sealed class Opcao<T>
    {
        private readonly string _texto;

        internal Opcao(T valor, string texto) { Valor = valor; _texto = texto; }

        internal T Valor { get; }

        public override string ToString() => _texto;
    }
}
