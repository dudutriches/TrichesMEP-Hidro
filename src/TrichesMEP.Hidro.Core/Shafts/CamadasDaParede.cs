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
        // shortcut: na parede com três vezes a altura da abertura ou mais, ainda se juntam aos lados a verga da abertura de largura
        // até a espessura da parede e o peitoril que vem num volume à parte. Medir o trecho encostado se isso der lugar errado.
        private const double AlturaComumMinima = 2.0 / 3;

        /// <summary>Os pedaços de uma parede só, com as camadas juntas na envoltória delas. Os que não se juntam voltam como
        /// vieram. Saem na ordem do primeiro de cada um.</summary>
        public static IReadOnlyList<Pedaco> Juntar(IReadOnlyList<Pedaco> pedacos)
        {
            if (pedacos.Count < 2) return pedacos;
            // O que se juntou a outro fica nulo até o fim. Os pares dos outros não mudam, e só os do pedaço novo são refeitos: a
            // parede de um corredor tem dezenas de portas.
            List<Pedaco?> juntos = pedacos.Select(pedaco => (Pedaco?)pedaco).ToList();
            var pares = new List<(int Primeiro, int Segundo, Pedaco Uniao)>();
            for (int i = 0; i < juntos.Count; i++) pares.AddRange(ParesDe(juntos, i, i + 1));
            while (pares.Count > 0)
            {
                var (primeiro, segundo, uniao) = OQueVemAntes(pares);
                juntos[primeiro] = uniao;
                juntos[segundo] = null;
                pares.RemoveAll(par => par.Primeiro == primeiro || par.Primeiro == segundo || par.Segundo == primeiro ||
                    par.Segundo == segundo);
                pares.AddRange(ParesDe(juntos, primeiro, 0));
            }
            return juntos.Where(pedaco => pedaco.HasValue).Select(pedaco => pedaco.Value).ToList();
        }

        /// <summary>Os pares de um pedaço com os outros, a partir do índice dado.</summary>
        private static IEnumerable<(int Primeiro, int Segundo, Pedaco Uniao)> ParesDe(List<Pedaco?> pedacos, int um, int desde)
        {
            for (int outro = desde; outro < pedacos.Count; outro++)
            {
                if (outro == um || !pedacos[outro].HasValue) continue;
                int primeiro = Math.Min(um, outro), segundo = Math.Max(um, outro);
                Pedaco? uniao = Unir(pedacos[primeiro].Value, pedacos[segundo].Value);
                if (uniao.HasValue) yield return (primeiro, segundo, uniao.Value);
            }
        }

        /// <summary>O par de maior envoltória, ao milímetro quadrado, e no empate o de fundo mais baixo. O topo e a posição
        /// separam os que ainda empatam: sem eles, a ordem em que o modelo dá os volumes mudaria o resultado.</summary>
        // shortcut: a posição usa os eixos do modelo, e entre dois pares iguais em tudo o prédio girado meia volta junta o outro.
        // Pares espelhados não têm escolha sem eixo; não juntar nenhum dos dois se uma parede real cair nisso.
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
            // O de fundo mais alto desce até o fundo do outro. A verga desceria até o piso e fecharia a porta.
            var (baixo, alto) = a.FundoMm > b.FundoMm ? (b, a) : (a, b);
            if (Medida.SemRuido(alto.FundoMm - baixo.FundoMm) > 0 && !Deitada(alto.Regiao, baixo.Regiao)) return null;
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

        /// <summary>A camada encosta na outra pelo comprimento: um lado dela, não menor que a profundidade dela atrás dele, tem o
        /// meio a até a fresta da outra. A verga encosta no lado da porta pela ponta.</summary>
        private static bool Deitada(RegiaoEmPlanta camada, RegiaoEmPlanta outra)
        {
            double areaMm2 = AreaMm2(camada.Contorno);
            return camada.Lados.Any(lado =>
            {
                double ladoMm = Medida.Horizontal(lado.De, lado.Ate);
                var meio = new Ponto((lado.De.X + lado.Ate.X) / 2, (lado.De.Y + lado.Ate.Y) / 2, 0);
                // Em milímetro, e não em área: longe da origem do modelo, o ruído da área passa do que SemRuido tira.
                return Medida.SemRuido(ladoMm - areaMm2 / ladoMm) >= 0 && Medida.SemRuido(outra.DistanciaMm(meio)) <= FrestaMm;
            });
        }

        // Nos dois sentidos: até a região que envolve um pedaço, a distância é zero, mesmo longe do contorno dela. A caixa recusa
        // antes quase todos os pares; a folga dela é o dobro da fresta para o ruído não recusar quem a conta aceita.
        private static bool Encostam(RegiaoEmPlanta a, RegiaoEmPlanta b) =>
            a.CaixaPertoDe(b, 2 * FrestaMm) && Chega(a, b) && Chega(b, a);

        private static bool Chega(RegiaoEmPlanta a, RegiaoEmPlanta b) =>
            a.Lados.Any(lado => Medida.SemRuido(b.DistanciaMm(lado.De, lado.Ate)) <= FrestaMm);
    }
}
