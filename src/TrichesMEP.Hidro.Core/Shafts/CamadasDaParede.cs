using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using static TrichesMEP.Hidro.Core.Shafts.ContornosEmPlanta;
using Pedaco = (TrichesMEP.Hidro.Core.Shafts.RegiaoEmPlanta Regiao, double FundoMm, double TopoMm);

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>As camadas da mesma parede, que podem vir cada uma num volume, contam como uma parede só. Soltas, o reboco seria
    /// uma parede fina, e o shaft desenhado cheio não seria reconhecido.</summary>
    public static class CamadasDaParede
    {
        private const double FrestaMm = 1, MesmaAreaMm2 = 1;
        // O revestimento que para no forro chega a tanto. A verga e o peitoril comuns, não.
        // shortcut: na parede de 6,3 m ou mais, a verga da porta chega, e o peitoril da janela alta também: a abertura fecha. Olhar
        // o lado em que os dois se encostam se isso der lugar errado.
        private const double AlturaComumMinima = 2.0 / 3;

        /// <summary>Os pedaços de uma parede só, com as camadas juntas na envoltória delas. Os que não se juntam voltam como
        /// vieram. Saem na ordem do primeiro de cada um.</summary>
        public static IReadOnlyList<Pedaco> Juntar(IReadOnlyList<Pedaco> pedacos)
        {
            if (pedacos.Count < 2) return pedacos;
            List<Pedaco> juntos = pedacos.ToList();
            // shortcut: refaz os pares a cada junção: 30 pedaços levam 30 ms, e 100, 1 s; guardar os pares se houver parede assim.
            for (var pares = Pares(juntos); pares.Count > 0; pares = Pares(juntos))
            {
                var (primeiro, segundo, uniao) = OQueVemAntes(pares);
                juntos[primeiro] = uniao;
                juntos.RemoveAt(segundo);
            }
            return juntos;
        }

        private static List<(int Primeiro, int Segundo, Pedaco Uniao)> Pares(IReadOnlyList<Pedaco> pedacos)
        {
            var pares = new List<(int, int, Pedaco)>();
            for (int i = 0; i < pedacos.Count; i++)
                for (int j = i + 1; j < pedacos.Count; j++)
                {
                    Pedaco? uniao = Unir(pedacos[i], pedacos[j]);
                    if (uniao.HasValue) pares.Add((i, j, uniao.Value));
                }
            return pares;
        }

        /// <summary>O par de maior envoltória, ao milímetro quadrado, e no empate o de fundo mais baixo. O topo e a posição
        /// separam os que ainda empatam: sem eles, a ordem em que o modelo dá os volumes mudaria o resultado.</summary>
        private static (int Primeiro, int Segundo, Pedaco Uniao) OQueVemAntes(List<(int Primeiro, int Segundo, Pedaco Uniao)> pares)
        {
            double maiorMm2 = pares.Max(par => AreaMm2(par.Uniao.Regiao.Contorno));
            return pares.Where(par => Medida.SemRuido(maiorMm2 - AreaMm2(par.Uniao.Regiao.Contorno)) < MesmaAreaMm2)
                .OrderBy(par => Medida.SemRuido(par.Uniao.FundoMm)).ThenBy(par => Medida.SemRuido(par.Uniao.TopoMm))
                .ThenBy(par => Medida.SemRuido(par.Uniao.Regiao.Contorno.Average(canto => canto.X)))
                .ThenBy(par => Medida.SemRuido(par.Uniao.Regiao.Contorno.Average(canto => canto.Y))).First();
        }

        /// <summary>A envoltória dos dois, do menor fundo ao maior topo. Nula quando não são camadas da mesma parede.</summary>
        private static Pedaco? Unir(Pedaco a, Pedaco b)
        {
            double comumMm = Math.Min(a.TopoMm, b.TopoMm) - Math.Max(a.FundoMm, b.FundoMm);
            double maiorMm = Math.Max(a.TopoMm - a.FundoMm, b.TopoMm - b.FundoMm);
            if (Medida.SemRuido(comumMm) < Medida.SemRuido(maiorMm * AlturaComumMinima)) return null;
            if (a.Regiao.Furos.Count > 0 || b.Regiao.Furos.Count > 0 || !Encostam(a.Regiao, b.Regiao)) return null;
            List<Ponto> envoltoria = Envoltoria(a.Regiao.Contorno.Concat(b.Regiao.Contorno));
            // O vértice alinhado, que pode ser só ruído da conta, dividiria o maior lado.
            List<Ponto> cantos = FaceDeApoio.Cantos(envoltoria);
            if (!ContornoImplantacao.Valido(cantos)) return null;
            var regiao = new RegiaoEmPlanta(cantos);
            double maiorLadoMm = regiao.Lados.Max(lado => Medida.Horizontal(lado.De, lado.Ate));
            double sobraMm2 = Math.Abs(AreaMm2(envoltoria) - AreaMm2(a.Regiao.Contorno) - AreaMm2(b.Regiao.Contorno));
            if (Medida.SemRuido(sobraMm2 / maiorLadoMm) > FrestaMm) return null;
            return (regiao, Math.Min(a.FundoMm, b.FundoMm), Math.Max(a.TopoMm, b.TopoMm));
        }

        // Nos dois sentidos: até a região que envolve um pedaço, a distância é zero, mesmo longe do contorno dela.
        private static bool Encostam(RegiaoEmPlanta a, RegiaoEmPlanta b) => Chega(a, b) && Chega(b, a);

        private static bool Chega(RegiaoEmPlanta a, RegiaoEmPlanta b) =>
            a.Lados.Any(lado => Medida.SemRuido(b.DistanciaMm(lado.De, lado.Ate)) <= FrestaMm);
    }
}
