using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>O que o tubo encontra na laje de piso de um pavimento, do que mais pede ao que menos pede. Cheia é a bolsa sobre alguma
    /// peça. Fora da laje é o lado aberto: a borda ou um vazio grande entre as peças. Vazio grande é o furo maior que um shaft, como o de
    /// escada. Abertura é a passagem do tamanho de um shaft, num furo da peça ou cercada por lajes e vigas.</summary>
    public enum LajeNoShaft { NaoLida, Cheia, ForaDaLaje, VazioGrande, Abertura }

    /// <summary>Procura, a partir do shaft, até onde vai o espaço sem laje nem viga.</summary>
    internal static class VaoNaLaje
    {
        // shortcut: malha de até 50 mm, que erra até isso em cada medida do vão e fecha o rasgo de menos de 100 mm; medir nos contornos
        // quando um caso real cair nessa faixa.
        private const double PassoMm = 50;
        private const double EmendaMm = 25; // de cada peça: a emenda de até 50 mm entre painéis não abre o contorno

        /// <summary>Todo espaço sem laje que entra no retângulo é cercado e tem as medidas de um vão de shaft.</summary>
        internal static bool Cercado(IReadOnlyList<Ponto> retangulo, IReadOnlyList<Prisma> cobertura)
        {
            var shaft = new RegiaoEmPlanta(retangulo);
            List<RegiaoEmPlanta> perto = cobertura.Select(e => e.Regiao)
                .Where(r => r.CaixaPertoDe(shaft, MedidaDoVao.LadoMaximoMm)).ToList();
            var (aoLongo, colunas) = Passo(retangulo[0], retangulo[1]);
            var (atravessado, linhas) = Passo(retangulo[0], retangulo[3]);
            Ponto Em((int Coluna, int Linha) no) =>
                Somar(Somar(retangulo[0], aoLongo, no.Coluna), atravessado, no.Linha);
            // Sem peça de um dos lados, é a borda. Esta conta evita percorrer a malha em cada local de fora da fachada.
            bool TemPecaEmVolta(Ponto ponto) => new[] { (aoLongo, 1), (aoLongo, -1), (atravessado, 1), (atravessado, -1) }.All(lado =>
            {
                Ponto ate = Somar(ponto, lado.Item1, lado.Item2 * MedidaDoVao.LadoMaximoMm / Medida.Comprimento(default, lado.Item1));
                return perto.Any(r => r.Cobre(ponto, ate, EmendaMm));
            });
            var livres = new Dictionary<(int, int), bool>();
            bool Livre((int, int) no)
            {
                if (!livres.TryGetValue(no, out bool livre))
                    livres[no] = livre = !perto.Any(r => r.Cobre(Em(no), EmendaMm));
                return livre;
            }

            var vistos = new HashSet<(int, int)>();
            for (int coluna = 0; coluna <= colunas; coluna++)
                for (int linha = 0; linha <= linhas; linha++)
                {
                    var no = (coluna, linha);
                    if (vistos.Contains(no) || !Livre(no)) continue;
                    if (!TemPecaEmVolta(Em(no)) || !CabeNumVao(no, Livre, vistos, Medida.Comprimento(default, aoLongo),
                        Medida.Comprimento(default, atravessado))) return false;
                }
            return vistos.Count > 0;
        }

        private static (Ponto Passo, int Quantos) Passo(Ponto de, Ponto ate)
        {
            Ponto lado = Vetor(de, ate);
            int quantos = Math.Max(1, (int)Math.Ceiling(Medida.SemRuido(Medida.Comprimento(de, ate) / PassoMm)));
            return (new Ponto(lado.X / quantos, lado.Y / quantos, 0), quantos);
        }

        /// <summary>Percorre o vão até fechar ou passar das medidas dele.</summary>
        private static bool CabeNumVao((int Coluna, int Linha) inicio, Func<(int, int), bool> livre, HashSet<(int, int)> vistos,
            double colunaMm, double linhaMm)
        {
            var (deColuna, ateColuna, deLinha, ateLinha) = (inicio.Coluna, inicio.Coluna, inicio.Linha, inicio.Linha);
            // A borda fica entre o último nó livre, com a emenda, e um passo adiante: em média, meio passo de cada lado.
            double LarguraMm() => (ateColuna - deColuna + 1) * colunaMm + 2 * EmendaMm;
            double AlturaMm() => (ateLinha - deLinha + 1) * linhaMm + 2 * EmendaMm;
            // O vão em L tem menos área que o retângulo em volta dele e o mesmo contorno.
            int nos = 0;
            double AreaMm2() => nos * colunaMm * linhaMm + 2 * EmendaMm * (LarguraMm() + AlturaMm()) - 4 * EmendaMm * EmendaMm;
            var fila = new Queue<(int Coluna, int Linha)>();
            vistos.Add(inicio);
            fila.Enqueue(inicio);
            while (fila.Count > 0)
            {
                var (coluna, linha) = fila.Dequeue();
                nos++;
                (deColuna, ateColuna) = (Math.Min(deColuna, coluna), Math.Max(ateColuna, coluna));
                (deLinha, ateLinha) = (Math.Min(deLinha, linha), Math.Max(ateLinha, linha));
                if (Math.Max(LarguraMm(), AlturaMm()) > MedidaDoVao.LadoMaximoMm || AreaMm2() > MedidaDoVao.AreaMaximaMm2) return false;
                foreach (var vizinho in new[] { (coluna + 1, linha), (coluna - 1, linha), (coluna, linha + 1), (coluna, linha - 1) })
                    if (livre(vizinho) && vistos.Add(vizinho)) fila.Enqueue(vizinho);
            }
            return AreaMm2() >= MedidaDoVao.AreaMinimaMm2;
        }
    }
}
