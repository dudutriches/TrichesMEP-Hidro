using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    public enum TipoDeAparelho { Chuveiro, Pia, Servico, Lavabo }

    /// <summary>Um aparelho do pavimento tipo, lido no modelo ou clicado pelo usuário.</summary>
    public sealed class Aparelho
    {
        public Aparelho(TipoDeAparelho tipo, int numero, IReadOnlyList<Ponto> pontos, int ambiente, bool clicado)
            : this(tipo, numero, pontos, ambiente, clicado, pontos) { }

        internal Aparelho(TipoDeAparelho tipo, int numero, IReadOnlyList<Ponto> pontos, int ambiente, bool clicado,
            IReadOnlyList<Ponto> pecas)
        {
            if (pontos == null) throw new ArgumentNullException(nameof(pontos));
            if (pontos.Count == 0 || !pontos.All(Medida.Finito))
                throw new ArgumentException("O aparelho precisa de um ou mais pontos finitos.", nameof(pontos));
            Tipo = tipo; Numero = numero; Ambiente = ambiente; Clicado = clicado;
            Pontos = EmPlanta(pontos);
            Pecas = EmPlanta(pecas);
            Meio = Media(Pontos);
        }

        public TipoDeAparelho Tipo { get; }
        public int Numero { get; }
        /// <summary>De onde medir a distância ao shaft. No serviço, os tanques ou, sem eles, as lavadoras.</summary>
        public IReadOnlyList<Ponto> Pontos { get; }
        /// <summary>O que <see cref="AmbientesDoPavimento.MaisProximo"/> encontrou, mesmo junto da parede.</summary>
        public int Ambiente { get; }
        public bool Clicado { get; }
        public string Nome => (Tipo == TipoDeAparelho.Servico ? "Serviço" : Tipo.ToString()) + " " + Numero;

        internal Ponto Meio { get; }
        /// <summary>O centro de cada peça reunida nele e o ponto do clique. É por eles que outra análise o reconhece: o ponto junto da
        /// parede salta de um lado da peça para o outro com poucos milímetros de diferença.</summary>
        internal IReadOnlyList<Ponto> Pecas { get; }

        private static IReadOnlyList<Ponto> EmPlanta(IEnumerable<Ponto> pontos) =>
            pontos.Select(p => new Ponto(p.X, p.Y, 0)).ToList().AsReadOnly();

        internal static Ponto Media(IReadOnlyList<Ponto> pontos) =>
            new Ponto(pontos.Average(p => p.X), pontos.Average(p => p.Y), 0);
    }
}
