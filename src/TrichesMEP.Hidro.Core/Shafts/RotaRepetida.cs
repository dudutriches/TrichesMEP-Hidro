using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Uma rota da busca, refeita célula a célula em outra leitura do mesmo andar. A busca acharia de novo a mais curta, e não
    /// esta.</summary>
    internal static class RotaRepetida
    {
        /// <summary>As mesmas células, com as cotas de agora. Nula quando o tubo não passa mais por alguma ou quando a rota não é da
        /// busca, como a que as curvas já montaram.</summary>
        internal static Rota Em(GradeDeRotas grade, Rota antes, PrumadaDeEntrada tubo, LocalDeShaft shaft,
            IReadOnlyList<PrumadaDeEntrada> prumadas)
        {
            bool NoCentro(Ponto p) => Medida.Horizontal(p, grade.Centro(grade.Celula(p))) <= Medida.Epsilon;
            // Um vértice só: o tubo já está no centro da célula de chegada.
            var depois = antes.Pontos.Skip(1).DefaultIfEmpty(antes.Pontos[0]).ToList();
            Ponto? virada = NoCentro(depois[0]) ? (Ponto?)null : depois[0];
            var vertices = depois.Skip(virada.HasValue ? 1 : 0).ToList();
            if (vertices.Count == 0 || !vertices.All(NoCentro)) return null;
            // A célula de onde a rota segue pode não ser um vértice, quando o tubo sai da prumada já no rumo do trecho.
            Ponto de = virada ?? tubo.Ponto;
            var saidas = new SaidasDaPrumada(grade, tubo.Ponto);
            PartidaDoTubo partida = grade.NaCaixa(new[] { de, vertices[0] }, Medida.Epsilon)
                .Where(c => Medida.Horizontal(grade.Centro(c), Projetar(grade.Centro(c), de, vertices[0])) <= Medida.Epsilon)
                .Select(c => saidas.Ate(c, virada)).Where(p => p != null).OrderBy(p => p.DistanciaMm).FirstOrDefault();
            if (partida == null || !(Caminho(grade, partida, vertices) is List<(int Celula, double DistanciaMm)> caminho)) return null;

            var regiao = new RegiaoEmPlanta(shaft.Retangulo);
            PontaDaRota ponta = grade.PontasEm(regiao, shaft.Centro, shaft.Lugares(2 * grade.DoTubo.RaioMm, prumadas),
                tubo.DeclividadePercentual, grade.LivresNa(regiao).Count).Chegada(caminho[caminho.Count - 1].Celula);
            if (ponta == null) return null;
            var rota = MontagemDaRota.Montar(grade, tubo.Ponto, partida, caminho, ponta, tubo.DeclividadePercentual);
            return Medida.SemRuido(rota.SobraMm + grade.DoTubo.RebaixoDoForroMm) >= 0 ? rota : null;
        }

        // Nulo quando algum passo está fechado nesta grade.
        private static List<(int Celula, double DistanciaMm)> Caminho(GradeDeRotas grade, PartidaDoTubo partida, IReadOnlyList<Ponto> vertices)
        {
            int celula = partida.Celula, centesimos = Chegada.Centesimos(partida.DistanciaMm);
            var caminho = new List<(int, double)> { (celula, Chegada.Mm(centesimos)) };
            foreach (Ponto vertice in vertices)
                while (celula != grade.Celula(vertice))
                {
                    Ponto aqui = grade.Centro(celula);
                    var seguinte = new Ponto(aqui.X + Math.Sign(Math.Round(vertice.X - aqui.X)) * AlturasDoPavimento.CelulaDaGradeMm,
                        aqui.Y + Math.Sign(Math.Round(vertice.Y - aqui.Y)) * AlturasDoPavimento.CelulaDaGradeMm, 0);
                    int direcao = Enumerable.Range(0, GradeDeRotas.Direcoes).Where(d => grade.Vizinha(celula, d) == grade.Celula(seguinte))
                        .DefaultIfEmpty(GradeDeRotas.Fora).First();
                    if (direcao == GradeDeRotas.Fora) return null;
                    celula = grade.Celula(seguinte);
                    caminho.Add((celula, Chegada.Mm(centesimos += GradeDeRotas.PassoCentesimos(direcao))));
                }
            return caminho;
        }
    }
}
