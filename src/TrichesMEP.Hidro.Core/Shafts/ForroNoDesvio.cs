using System;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Quanto sobra entre o desvio e o forro, em separado onde o forro foi lido e onde a conta usou o pé-direito informado. Só o
    /// lido diz o que a arquitetura muda: no suposto, é preciso medir antes.</summary>
    internal static class ForroNoDesvio
    {
        /// <summary>A sobra é infinita quando nenhum ponto do desvio é daquele tipo. <c>SemLeitura</c> diz que o ponto crítico é suposto, e
        /// <c>BaixaMm</c> é só o que o forro lido baixa.</summary>
        internal static (double LidoMm, double SupostoMm, bool SemLeitura, double BaixaMm) Sobras(OpcaoDeTransicao opcao, AlturasDoPavimento alturas)
        {
            double lido = double.PositiveInfinity, suposto = double.PositiveInfinity;
            var reserva = new RegiaoEmPlanta(opcao.Local.Local.Retangulo);
            foreach (var (prumada, rota) in opcao.Prumadas.Where(p => p.TemRota).Zip(opcao.Local.Trecho1, (p, r) => (p, r)))
            {
                double alcance = prumada.DiametroExternoDoDesvioMm / 2 + GradeDeRotas.FolgaDeObstaculoMm;
                Medir(rota.Pontos[0]);
                // O forro termina na borda da reserva.
                for (int i = 1; i < rota.Pontos.Count && !reserva.Contem(rota.Pontos[i - 1]); i++)
                {
                    Ponto de = rota.Pontos[i - 1], d = Medida.Diferenca(rota.Pontos[i], de);
                    double ate = reserva.Cruzamentos(de, rota.Pontos[i]).DefaultIfEmpty(1).Min();
                    // O mesmo passo da grade que traçou a rota.
                    int passos = (int)Math.Ceiling(ate * Medida.Horizontal(de, rota.Pontos[i]) / AlturasDoPavimento.CelulaDaGradeMm);
                    for (int p = 1; p <= passos; p++)
                        Medir(new Ponto(de.X + d.X * ate * p / passos, de.Y + d.Y * ate * p / passos, de.Z + d.Z * ate * p / passos));
                }

                void Medir(Ponto ponto)
                {
                    var forro = alturas.TopoDoForro(ponto, alcance);
                    double sobra = Medida.SemRuido(ponto.Z - forro.ValorMm - alcance);
                    if (forro.Origem == OrigemDaMedida.Lida) lido = Math.Min(lido, sobra);
                    else if (forro.Origem == OrigemDaMedida.Informada) suposto = Math.Min(suposto, sobra);
                }
            }
            bool semLeitura = suposto < lido - Medida.Epsilon;
            return (lido, suposto, semLeitura, semLeitura ? Math.Max(0, -Math.Floor(lido)) : opcao.RebaixoMm);
        }
    }
}
