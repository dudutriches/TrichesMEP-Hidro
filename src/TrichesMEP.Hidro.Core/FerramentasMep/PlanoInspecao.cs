using System;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.FerramentasMep.Vetor;

namespace TrichesMEP.Hidro.Core.FerramentasMep
{
    /// <summary>Vértices nos eixos dos tubos em milímetros, antes dos recuos das bolsas.</summary>
    public sealed class PlanoInspecao
    {
        public const double ToleranciaAngularGraus = 1.2;

        private PlanoInspecao(int indiceMantidoColuna, Ponto verticeJoelho, Ponto centroJuncao, Ponto direcaoInspecao)
        {
            IndiceMantidoColuna = indiceMantidoColuna;
            VerticeJoelho = verticeJoelho;
            CentroJuncao = centroJuncao;
            DirecaoInspecao = direcaoInspecao;
        }

        public int IndiceMantidoColuna { get; }
        public Ponto VerticeJoelho { get; }
        public Ponto CentroJuncao { get; }
        public Ponto DirecaoInspecao { get; }

        public static PlanoInspecao Calcular(Ponto coluna0, Ponto coluna1, Ponto coletor0, Ponto coletor1,
            int indiceMantidoColetor, double distanciaEntreVerticesMm, double minimoMm)
        {
            if (indiceMantidoColetor != 0 && indiceMantidoColetor != 1)
                throw new ArgumentOutOfRangeException(nameof(indiceMantidoColetor));
            if (!Medida.Finito(minimoMm) || minimoMm < 0)
                throw new ArgumentOutOfRangeException(nameof(minimoMm));
            double minimo = Math.Max(Medida.Epsilon, minimoMm);
            if (!Medida.Finito(distanciaEntreVerticesMm) || distanciaEntreVerticesMm <= minimo)
                throw new InvalidOperationException("A distância entre o joelho e a junção é insuficiente.");
            if (!Medida.Finito(coluna0) || !Medida.Finito(coluna1) || !Medida.Finito(coletor0) || !Medida.Finito(coletor1))
                throw new InvalidOperationException("Os eixos dos tubos têm coordenadas inválidas.");

            int indiceTopo = coluna0.Z > coluna1.Z ? 0 : 1;
            Ponto topo = indiceTopo == 0 ? coluna0 : coluna1;
            Ponto baseColuna = indiceTopo == 0 ? coluna1 : coluna0;
            Ponto subida = Unitario(Subtrair(topo, baseColuna));
            if (Norma(Subtrair(topo, baseColuna)) <= minimo || Math.Abs(subida.X) > 1e-8 || Math.Abs(subida.Y) > 1e-8)
                throw new InvalidOperationException("Selecione uma coluna vertical com comprimento para o encaixe.");
            Ponto mantida = indiceMantidoColetor == 0 ? coletor0 : coletor1;
            Ponto livre = indiceMantidoColetor == 0 ? coletor1 : coletor0;
            Ponto eixo = Subtrair(mantida, livre);
            if (Norma(eixo) <= minimo || eixo.Z > Medida.Epsilon)
                throw new InvalidOperationException("Escolha um coletor nivelado ou com queda em direção à ponta mantida.");
            Ponto jusante = Unitario(eixo);
            double inclinacaoGraus = Math.Atan2(Math.Abs(jusante.Z), Math.Sqrt(jusante.X * jusante.X + jusante.Y * jusante.Y)) * 180 / Math.PI;
            if (inclinacaoGraus / 2 > ToleranciaAngularGraus + 1e-9)
                throw new InvalidOperationException("A inclinação do coletor não permite instalar as duas peças de 45°.");

            // Pontos mais próximos nas duas retas. O vértice de cada peça continua sobre o eixo original.
            Ponto normal = Vetorial(subida, jusante);
            Ponto entreEixos = Subtrair(livre, baseColuna);
            double normalQuadrada = Produto(normal, normal);
            Ponto naColuna = Somar(baseColuna, Escalar(subida, Produto(Vetorial(entreEixos, jusante), normal) / normalQuadrada));
            Ponto noColetor = Somar(livre, Escalar(jusante, Produto(Vetorial(entreEixos, subida), normal) / normalQuadrada));
            if (Norma(Subtrair(naColuna, noColetor)) > Medida.Epsilon)
                throw new InvalidOperationException("A coluna e o coletor precisam estar no mesmo plano vertical.");

            // Com recuos iguais desde a interseção, o tubo diagonal bissecta a mudança de direção
            // da descarga. Sua distância entre vértices inclui a queda do coletor.
            double recuo = distanciaEntreVerticesMm / Norma(Subtrair(jusante, subida));
            Ponto joelho = Somar(naColuna, Escalar(subida, recuo));
            Ponto juncao = Somar(noColetor, Escalar(jusante, recuo));
            if (Produto(Subtrair(topo, joelho), subida) <= minimo || Produto(Subtrair(mantida, juncao), jusante) <= minimo)
                throw new InvalidOperationException("Falta comprimento na coluna ou no lado do coletor que será mantido.");
            return new PlanoInspecao(indiceTopo, joelho, juncao, Escalar(jusante, -1));
        }
    }
}
