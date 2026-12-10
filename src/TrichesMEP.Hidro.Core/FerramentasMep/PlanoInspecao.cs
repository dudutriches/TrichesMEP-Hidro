using System;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.FerramentasMep.Vetor;

namespace TrichesMEP.Hidro.Core.FerramentasMep
{
    /// <summary>Vértices nos eixos dos tubos em milímetros, antes dos recuos das bolsas.</summary>
    public sealed class PlanoInspecao
    {
        public const double ToleranciaAngularGraus = 1.2;
        private const double ToleranciaLateralMm = 0.5;
        private const double FolgaNumericaMm = 1e-8;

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

        public static bool EhColuna(Ponto inicio, Ponto fim)
        {
            Ponto delta = Subtrair(fim, inicio);
            if (!Medida.Finito(delta) || Math.Abs(delta.Z) <= Medida.Epsilon) return false;
            double lateral = Math.Sqrt(delta.X * delta.X + delta.Y * delta.Y);
            // Até meio milímetro de deriva entre pontas. Nos trechos curtos, usa também o
            // limite de 1° da identificação de prumadas para distinguir uma coluna de um desvio.
            return lateral <= Math.Min(ToleranciaLateralMm, Math.Abs(delta.Z) * Math.Tan(Math.PI / 180)) + FolgaNumericaMm;
        }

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
            if (!EhColuna(baseColuna, topo) || Norma(Subtrair(topo, baseColuna)) <= minimo)
                throw new InvalidOperationException("Selecione uma coluna vertical com comprimento para o encaixe.");
            Ponto mantida = indiceMantidoColetor == 0 ? coletor0 : coletor1;
            Ponto livre = indiceMantidoColetor == 0 ? coletor1 : coletor0;
            Ponto eixo = Subtrair(mantida, livre);
            if (Norma(eixo) <= minimo || eixo.Z > Medida.Epsilon)
                throw new InvalidOperationException("Escolha um coletor nivelado ou com queda em direção à ponta mantida.");
            Ponto jusante = Unitario(eixo);

            // Menor afastamento entre os eixos originais (reverso da prumada até o coletor).
            Ponto normal = Vetorial(subida, jusante);
            Ponto entreEixos = Subtrair(livre, baseColuna);
            double normalQuadrada = Produto(normal, normal);
            if (normalQuadrada < 1e-8)
                throw new InvalidOperationException("A coluna e o coletor não podem ter eixos paralelos.");
            Ponto naColuna = Somar(baseColuna, Escalar(subida, Produto(Vetorial(entreEixos, jusante), normal) / normalQuadrada));
            Ponto noColetor = Somar(livre, Escalar(jusante, Produto(Vetorial(entreEixos, subida), normal) / normalQuadrada));
            if (Norma(Subtrair(naColuna, noColetor)) > ToleranciaLateralMm + FolgaNumericaMm)
                throw new InvalidOperationException("A coluna e o coletor precisam estar no mesmo plano vertical.");
            if (Produto(Subtrair(topo, noColetor), subida) <= minimo)
                throw new InvalidOperationException("Falta comprimento na coluna para o encaixe.");

            // Corrige só a ponta de encaixe da coluna, conservando o topo e o eixo do coletor.
            // A medição e a montagem usam o mesmo plano e a mesma bissetriz em qualquer distância.
            subida = Unitario(Subtrair(topo, noColetor));
            double desvioDaPerpendicular = Math.Asin(Math.Min(1, Math.Abs(Produto(subida, jusante)))) * 180 / Math.PI;
            if (desvioDaPerpendicular / 2 > ToleranciaAngularGraus + 1e-9)
                throw new InvalidOperationException("A inclinação do coletor não permite instalar as duas peças de 45°.");
            double recuo = distanciaEntreVerticesMm / Norma(Subtrair(jusante, subida));
            Ponto joelho = Somar(noColetor, Escalar(subida, recuo));
            Ponto juncao = Somar(noColetor, Escalar(jusante, recuo));
            if (Produto(Subtrair(topo, joelho), subida) <= minimo || Produto(Subtrair(mantida, juncao), jusante) <= minimo)
                throw new InvalidOperationException("Falta comprimento na coluna ou no lado do coletor que será mantido.");
            return new PlanoInspecao(indiceTopo, joelho, juncao, Escalar(jusante, -1));
        }
    }
}
