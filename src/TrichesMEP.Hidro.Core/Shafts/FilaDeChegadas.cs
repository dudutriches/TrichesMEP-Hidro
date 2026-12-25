using System;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Um jeito de o tubo chegar a uma célula da grade. A distância, em centésimos de milímetro, é inteira para o
    /// empate entre rotas ser exato.</summary>
    internal readonly struct Chegada
    {
        private const double CentesimosPorMm = 100;
        private const double GanhoMinimoMm = 10; // para guardar uma chegada mais longa
        private const double GanhoQueContaMm = GanhoMinimoMm + Medida.Epsilon;

        public Chegada(int celula, int anterior, int distanciaCentesimos, double eixoMm, double pisoMm, double sobraMm,
            int direcao = GradeDeRotas.Fora, int curvas = 0)
        {
            Celula = celula; Anterior = anterior; DistanciaCentesimos = distanciaCentesimos; EixoMm = eixoMm; PisoMm = pisoMm;
            SobraMm = Medida.SemRuido(sobraMm); Direcao = direcao; Curvas = curvas;
        }

        public int Celula { get; }
        /// <summary>Índice da chegada de onde esta veio, ou <see cref="GradeDeRotas.Fora"/> na partida.</summary>
        public int Anterior { get; }
        public int DistanciaCentesimos { get; }
        public double EixoMm { get; }
        /// <summary>Até onde o eixo pode baixar aqui, quando o passo seguinte pede o tubo mais baixo já na entrada.</summary>
        public double PisoMm { get; }
        public double SobraMm { get; }
        /// <summary>A do último passo, ou <see cref="GradeDeRotas.Fora"/> na partida.</summary>
        public int Direcao { get; }
        /// <summary>De 45 graus, desde a partida: a virada de 90 conta duas.</summary>
        public int Curvas { get; }

        /// <summary>Esta, mais curta, dispensa a outra quando ela não ganha mais que o mínimo em nada do que muda o resto da rota: a
        /// altura, a sobra e até onde o eixo pode baixar. Contra o escoamento, o desvio de uma viga chega sempre mais baixo, mesmo com
        /// muito mais sobra. Ao lado de um forro alto, quem já andou um passo fora dele chega mais baixo e com menos sobra, mas só ele
        /// pode descer para a viga seguinte. A direção e as curvas só desempatam.</summary>
        public bool Dispensa(in Chegada outra) => outra.EixoMm - EixoMm <= GanhoQueContaMm &&
            outra.SobraMm - SobraMm <= GanhoQueContaMm && PisoMm - outra.PisoMm <= GanhoQueContaMm;

        public static int Centesimos(double mm) => (int)Math.Round(mm * CentesimosPorMm);
        public static double Mm(int centesimos) => centesimos / CentesimosPorMm;
    }

    /// <summary>Fila da busca de rotas: sai primeiro a chegada mais curta, depois a de eixo mais alto, a de maior sobra, a de menos
    /// curvas, a de menor célula e, no empate total, a que entrou primeiro. É um heap binário, porque são centenas de milhares de
    /// chegadas por busca.</summary>
    internal sealed class FilaDeChegadas
    {
        private (Chegada Chegada, int Ordem)[] _itens = new (Chegada, int)[1024];
        private int _entradas;

        public int Quantidade { get; private set; }

        public void Entrar(Chegada chegada)
        {
            if (Quantidade == _itens.Length) Array.Resize(ref _itens, Quantidade * 2);
            var item = (chegada, _entradas++);
            int posicao = Quantidade++;
            for (int pai = (posicao - 1) / 2; posicao > 0 && Antes(item, _itens[pai]); posicao = pai, pai = (posicao - 1) / 2)
                _itens[posicao] = _itens[pai];
            _itens[posicao] = item;
        }

        public Chegada Sair()
        {
            Chegada primeira = _itens[0].Chegada;
            var item = _itens[--Quantidade];
            int posicao = 0;
            for (int filho = 1; filho < Quantidade; filho = 2 * posicao + 1)
            {
                if (filho + 1 < Quantidade && Antes(_itens[filho + 1], _itens[filho])) filho++;
                if (!Antes(_itens[filho], item)) break;
                _itens[posicao] = _itens[filho];
                posicao = filho;
            }
            _itens[posicao] = item;
            return primeira;
        }

        private static bool Antes(in (Chegada Chegada, int Ordem) a, in (Chegada Chegada, int Ordem) b)
        {
            if (a.Chegada.DistanciaCentesimos != b.Chegada.DistanciaCentesimos)
                return a.Chegada.DistanciaCentesimos < b.Chegada.DistanciaCentesimos;
            if (a.Chegada.EixoMm != b.Chegada.EixoMm) return a.Chegada.EixoMm > b.Chegada.EixoMm;
            if (a.Chegada.SobraMm != b.Chegada.SobraMm) return a.Chegada.SobraMm > b.Chegada.SobraMm;
            if (a.Chegada.Curvas != b.Chegada.Curvas) return a.Chegada.Curvas < b.Chegada.Curvas;
            return a.Chegada.Celula != b.Chegada.Celula ? a.Chegada.Celula < b.Chegada.Celula : a.Ordem < b.Ordem;
        }
    }
}
