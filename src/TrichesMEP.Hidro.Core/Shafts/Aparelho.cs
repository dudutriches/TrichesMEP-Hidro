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
        {
            if (pontos == null) throw new ArgumentNullException(nameof(pontos));
            if (pontos.Count == 0 || !pontos.All(Medida.Finito))
                throw new ArgumentException("O aparelho precisa de um ou mais pontos finitos.", nameof(pontos));
            Tipo = tipo; Numero = numero; Ambiente = ambiente; Clicado = clicado;
            Pontos = pontos.Select(p => new Ponto(p.X, p.Y, 0)).ToList().AsReadOnly();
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

        internal static Ponto Media(IReadOnlyList<Ponto> pontos) =>
            new Ponto(pontos.Average(p => p.X), pontos.Average(p => p.Y), 0);
    }
}
