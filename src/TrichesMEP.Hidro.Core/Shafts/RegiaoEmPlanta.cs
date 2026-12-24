using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Contorno externo com furos, em planta.</summary>
    public sealed class RegiaoEmPlanta
    {
        private readonly Ponto _minimo, _maximo;

        public RegiaoEmPlanta(IReadOnlyList<Ponto> contorno, IReadOnlyList<IReadOnlyList<Ponto>> furos = null)
        {
            Contorno = Copiar(contorno, nameof(contorno));
            Furos = (furos ?? Array.Empty<IReadOnlyList<Ponto>>()).Select(f => Copiar(f, nameof(furos))).ToList().AsReadOnly();
            _minimo = new Ponto(Contorno.Min(p => p.X), Contorno.Min(p => p.Y), 0);
            _maximo = new Ponto(Contorno.Max(p => p.X), Contorno.Max(p => p.Y), 0);
        }

        public IReadOnlyList<Ponto> Contorno { get; }
        public IReadOnlyList<IReadOnlyList<Ponto>> Furos { get; }

        /// <summary>Dentro do contorno e fora dos furos.</summary>
        public bool Contem(Ponto ponto) => ContemNoContorno(ponto) && !Furos.Any(f => ContornoImplantacao.Interior(ponto, f));

        /// <summary>Dentro do contorno, mesmo num furo.</summary>
        public bool ContemNoContorno(Ponto ponto) => ContornoImplantacao.Interior(ponto, Contorno);

        /// <summary>Zero dentro da região; fora dela ou num furo, até a borda mais próxima.</summary>
        public double DistanciaMm(Ponto ponto)
        {
            if (Contem(ponto)) return 0;
            double menor = double.PositiveInfinity;
            foreach (var borda in Furos.Append(Contorno))
                for (int i = 0; i < borda.Count; i++)
                    menor = Math.Min(menor, Medida.Horizontal(ponto,
                        ContornoImplantacao.Projetar(ponto, borda[i], borda[(i + 1) % borda.Count])));
            return menor;
        }

        /// <summary>A região contém o ponto ou fica a menos de <paramref name="alcanceMm"/> dele. A caixa envolvente recusa
        /// antes porque a grade de rotas faz esta pergunta para cada elemento em dezenas de milhares de células.</summary>
        public bool Cobre(Ponto ponto, double alcanceMm) =>
            ponto.X >= _minimo.X - alcanceMm && ponto.X <= _maximo.X + alcanceMm &&
            ponto.Y >= _minimo.Y - alcanceMm && ponto.Y <= _maximo.Y + alcanceMm &&
            (alcanceMm > 0 ? DistanciaMm(ponto) < alcanceMm : Contem(ponto)); // a distância já é zero dentro da região

        /// <summary>Centros, dentro da região, das células de uma malha com origem múltipla do passo.</summary>
        internal IEnumerable<Ponto> CentrosDaMalha(double passoMm)
        {
            for (double x = (Math.Floor(_minimo.X / passoMm) + 0.5) * passoMm; x < _maximo.X; x += passoMm)
                for (double y = (Math.Floor(_minimo.Y / passoMm) + 0.5) * passoMm; y < _maximo.Y; y += passoMm)
                {
                    var centro = new Ponto(x, y, 0);
                    if (Contem(centro)) yield return centro;
                }
        }

        /// <summary>Encostar conta; um polígono inteiro dentro de um furo, não. Aceita também um segmento, com dois pontos.
        /// A caixa envolvente recusa antes porque cada local de shaft faz esta pergunta a todos os impedimentos.</summary>
        public bool Sobrepoe(IReadOnlyList<Ponto> poligono) =>
            ChegaACaixa(poligono) && ContornoImplantacao.Sobrepoe(Contorno, poligono) &&
            !Furos.Any(f => ContornoImplantacao.Interior(poligono[0], f) && !ContornoImplantacao.BordasSeTocam(poligono, f));

        // Fica fora quando todos os pontos estão do mesmo lado da caixa, além da tolerância em que duas bordas se tocam.
        private bool ChegaACaixa(IReadOnlyList<Ponto> poligono)
        {
            const double alcanceMm = ContornoImplantacao.Tolerancia;
            bool aOeste = true, aLeste = true, aoSul = true, aoNorte = true;
            for (int i = 0; i < poligono.Count; i++)
            {
                Ponto p = poligono[i];
                aOeste &= p.X < _minimo.X - alcanceMm; aLeste &= p.X > _maximo.X + alcanceMm;
                aoSul &= p.Y < _minimo.Y - alcanceMm; aoNorte &= p.Y > _maximo.Y + alcanceMm;
            }
            return !(aOeste || aLeste || aoSul || aoNorte);
        }

        private static IReadOnlyList<Ponto> Copiar(IReadOnlyList<Ponto> contorno, string parametro)
        {
            if (!ContornoImplantacao.Valido(contorno))
                throw new ArgumentException("O contorno precisa de três ou mais pontos finitos e de uma área.", parametro);
            return contorno.ToList().AsReadOnly();
        }
    }
}
