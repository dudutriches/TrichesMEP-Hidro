using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using static TrichesMEP.Hidro.Core.Geometria.Medida;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Um eixo de estudo em milímetros, do nível superior até a descida no nível analisado.</summary>
    public sealed class EixoDoDesvio
    {
        private readonly List<Ponto> _tracado = new List<Ponto>();
        private readonly List<double> _raios = new List<double>();

        internal EixoDoDesvio(PrumadaDeEntrada prumada, Rota rota, TuboDaDescida tubo, PavimentoLido piso,
            double descidaDaCurvaMm, List<string> avisos, ObstaculosDoTubo obstaculos)
        {
            Prumada = prumada;
            RaioDaCurvaMm = Math.Max(descidaDaCurvaMm, prumada.DiametroExternoDoDesvioMm / 2);
            var pontos = new List<Ponto>();
            foreach (var p in rota.Pontos)
                if (pontos.Count == 0 || Comprimento(pontos.Last(), p) > Epsilon) pontos.Add(p);
            Ponto fim = pontos.Last();
            ComplementoMm = Horizontal(fim, tubo.Centro);
            if (ComplementoMm > Epsilon)
                pontos.Add(new Ponto(tubo.Centro.X, tubo.Centro.Y, fim.Z - ComplementoMm * prumada.DeclividadePercentual / 100));
            if (pontos.Any(p => p.Z < piso.NivelMm - Epsilon || p.Z > piso.NivelAcimaMm + Epsilon))
                avisos.Add($"{prumada.Nome} tem cota de eixo fora do pavimento.");
            if (pontos.Zip(pontos.Skip(1), (a, b) => FaltaQueda(a, b, prumada.DeclividadePercentual)).Any(f => f))
                avisos.Add($"{prumada.Nome} tem trecho com queda inferior à declividade informada.");
            else if (obstaculos != null)
            {
                int antes = pontos.Count;
                double rebaixo = Math.Max(0, -rota.SobraMm);
                RemoverQuebra(pontos, 1, obstaculos, rota, rebaixo);
                if (ComplementoMm > Epsilon) RemoverQuebra(pontos, pontos.Count - 2, obstaculos, rota, rebaixo);
                AjustouPontas = antes != pontos.Count;
            }
            Pontos = pontos.AsReadOnly();
            QuedaMm = pontos[0].Z - pontos.Last().Z;
            PercursoMm = pontos.Zip(pontos.Skip(1), Horizontal).Sum();

            var vertices = new List<Ponto>(pontos);
            if (Math.Abs(piso.NivelAcimaMm - pontos[0].Z) > Epsilon)
                vertices.Insert(0, new Ponto(pontos[0].X, pontos[0].Y, piso.NivelAcimaMm));
            if (Math.Abs(pontos.Last().Z - piso.NivelMm) > Epsilon)
                vertices.Add(new Ponto(tubo.Centro.X, tubo.Centro.Y, piso.NivelMm));
            if (!Arredondar(vertices))
            {
                avisos.Add($"{prumada.Nome} sem trecho suficiente para a curva estimada. Confira o encaixe das conexões.");
                // Guarda os vértices para localizar o conflito sem desenhar um arco que não cabe.
                _tracado.Clear();
                _raios.Clear();
                Curvas = 0;
                foreach (Ponto p in vertices) Acrescentar(p);
            }
            Tracado3D = _tracado.AsReadOnly();
        }

        public PrumadaDeEntrada Prumada { get; }
        /// <summary>Vértices teóricos da rota, inclusive o encontro com o tubo de descida.</summary>
        public IReadOnlyList<Ponto> Pontos { get; }
        /// <summary>Eixo com as duas verticais e, se couberem, as curvas em cordas.</summary>
        public IReadOnlyList<Ponto> Tracado3D { get; }
        public double ComplementoMm { get; }
        public bool AjustouPontas { get; }
        public double PercursoMm { get; }
        public double QuedaMm { get; }
        public double RaioDaCurvaMm { get; }
        public int Curvas { get; private set; }

        // A primeira e a última célula podem criar uma quina fictícia de poucos centímetros.
        // Mantém ambas as cotas e só une as retas quando a nova passagem cabe com o mesmo rebaixo.
        private void RemoverQuebra(List<Ponto> pontos, int i, ObstaculosDoTubo dados, Rota rota, double rebaixo)
        {
            if (i <= 0 || i >= pontos.Count - 1) return;
            var a = pontos[i - 1];
            var b = pontos[i];
            var c = pontos[i + 1];
            double meiaDiagonal = AlturasDoPavimento.CelulaDaGradeMm / Math.Sqrt(2);
            if (Horizontal(b, ContornoImplantacao.Projetar(b, a, c)) > meiaDiagonal || Horizontal(a, c) <= Epsilon ||
                FaltaQueda(a, c, Prumada.DeclividadePercentual) || !dados.SobOTeto(a, c)) return;
            foreach (var o in dados.Todos)
            {
                if (o.PassaPorCima(c.Z) || a.Z <= o.EixoMaximoMm + Epsilon && c.Z + rebaixo >= o.EixoMinimoMm - Epsilon) continue;
                if (o.Regiao.Cobre(a, c, dados.AlcanceMm)) return;
            }
            if (ObstaculosDoTubo.Cruzadas(dados.ParedesLeves(c.Z), a, c).Except(rota.ParedesAtravessadas).Any()) return;
            foreach (var ponto in new[] { a, c })
            {
                var forro = dados.EixoSobreOForro(ponto);
                var laje = dados.EixoSobALaje(ponto, dados.AlcanceMm);
                if (forro.Origem == OrigemDaMedida.Ausente || laje.Origem == OrigemDaMedida.Ausente ||
                    ponto.Z + rebaixo < forro.ValorMm - Epsilon || ponto.Z > laje.ValorMm + Epsilon) return;
            }
            pontos.RemoveAt(i);
        }

        private static bool FaltaQueda(Ponto a, Ponto b, double percentual)
        {
            // A busca arredonda a distância de cada passo a centésimos de milímetro antes de calcular a queda.
            double distancia = Horizontal(a, b);
            double erro = 0.005 * Math.Ceiling(distancia / AlturasDoPavimento.CelulaDaGradeMm);
            return a.Z - b.Z + Epsilon < (distancia - erro) * percentual / 100;
        }

        private static Ponto Somar(Ponto p, Ponto direcao, double mm) =>
            new Ponto(p.X + direcao.X * mm, p.Y + direcao.Y * mm, p.Z + direcao.Z * mm);

        private static Ponto Unitario(Ponto a, Ponto b) => Somar(default, Diferenca(b, a), 1 / Comprimento(a, b));

        // Raio de estudo no eixo. Cada curva ocupa R tan(ângulo/2) das duas retas vizinhas.
        private bool Arredondar(List<Ponto> vertices)
        {
            double ocupado = 0;
            Acrescentar(vertices[0]);
            for (int i = 1; i + 1 < vertices.Count; i++)
            {
                Ponto a = vertices[i - 1], b = vertices[i], c = vertices[i + 1];
                Ponto u = Unitario(a, b), v = Unitario(b, c);
                double cos = Math.Min(1, Math.Max(-1, ProdutoEscalar(u, v)));
                double angulo = Math.Acos(cos);
                double recuo = RaioDaCurvaMm * Math.Tan(angulo / 2);
                if (ocupado + recuo > Comprimento(a, b) + Epsilon || recuo > Comprimento(b, c) + Epsilon) return false;
                ocupado = recuo;
                if (angulo < 1e-6) { Acrescentar(b); continue; }
                Curvas++;
                Ponto entrada = Somar(b, u, -recuo);
                Acrescentar(entrada);
                Ponto normal = Unitario(default, Somar(v, u, -cos));
                int partes = (int)Math.Ceiling(angulo / (Math.PI / 18));
                // Aumentar o raio pela flecha da corda cobre também o lado de fora do arco.
                double flecha = RaioDaCurvaMm * (1 - Math.Cos(angulo / (2 * partes)));
                for (int j = 1; j <= partes; j++)
                {
                    double t = j * angulo / partes;
                    Acrescentar(Somar(Somar(entrada, u, RaioDaCurvaMm * Math.Sin(t)),
                        normal, RaioDaCurvaMm * (1 - Math.Cos(t))), flecha);
                }
            }
            Acrescentar(vertices.Last());
            return true;
        }

        private void Acrescentar(Ponto ponto, double flecha = 0)
        {
            if (_tracado.Count > 0)
            {
                if (Comprimento(_tracado.Last(), ponto) <= Epsilon) return;
                _raios.Add(Prumada.DiametroExternoDoDesvioMm / 2 + flecha);
            }
            _tracado.Add(ponto);
        }

        internal bool InterfereCom(EixoDoDesvio outro)
        {
            for (int i = 0; i < _raios.Count; i++)
            for (int j = 0; j < outro._raios.Count; j++)
            {
                double limite = _raios[i] + outro._raios[j] - Epsilon;
                if (InterferenciaSanitaria.DistanciaQuadrada(_tracado[i], _tracado[i + 1],
                    outro._tracado[j], outro._tracado[j + 1]) < limite * limite) return true;
            }
            return false;
        }
    }
}
