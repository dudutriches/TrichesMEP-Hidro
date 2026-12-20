using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    internal static class LigacaoCaixaSanitaria
    {
        internal const double ReservaNormalEmDn = 2;
        internal const double ReservaCompactaEmDn = 1.25;

        // Usa as normais externas das bocas. A chegada permanece do lado externo da face de entrada.
        internal static List<Ponto> Calcular(PecaSanitaria fonte, EntradaCaixaSanitaria entrada, int dn)
        {
            Ponto saida = fonte.SaidaMm, fim = entrada.PontoMm;
            var eixoFinal = entrada.Direcao;
            if (eixoFinal.HasValue && (!Medida.Finito(eixoFinal.Value) || Math.Abs(eixoFinal.Value.Z) > 0.1)) return null;
            if (eixoFinal.HasValue && Projecao(fim, saida, eixoFinal.Value) < -Medida.Epsilon) return null;
            bool vertical = fonte.DirecaoSaida.HasValue && fonte.DirecaoSaida.Value.Z < -0.999999;
            var eixoInicial = vertical ? null : fonte.DirecaoSaida;
            if (eixoInicial.HasValue && eixoInicial.Value.Z < -DeclividadeRamal.MinimoUsual(dn) / 100)
                saida = new Ponto(saida.X + 2 * dn * eixoInicial.Value.X, saida.Y + 2 * dn * eixoInicial.Value.Y,
                    saida.Z + 2 * dn * eixoInicial.Value.Z);
            IEnumerable<(List<Ponto> Pontos, bool QuedaObrigatoria)> Plantas()
            {
                var nominal = CaminhoDe45(saida, fim, eixoInicial, eixoFinal, dn);
                if (nominal != null) yield return (nominal, false);
                if (eixoInicial.HasValue && eixoFinal.HasValue)
                {
                    var desvio = Deslocar(saida, eixoInicial.Value, 3 * dn);
                    var restante = CaminhoDe45(desvio, fim, null, eixoFinal, dn);
                    if (restante != null)
                    {
                        restante.Insert(0, saida);
                        yield return (restante, true);
                    }
                }
            }
            foreach (var candidata in Plantas())
            {
                var planta = candidata.Pontos;
                if (planta == null || (eixoFinal.HasValue && planta.Any(p => Projecao(fim, p, eixoFinal.Value) < -Medida.Epsilon))) continue;
                double comprimento = 0;
                for (int j = 1; j < planta.Count; j++) comprimento += Medida.Horizontal(planta[j - 1], planta[j]);
                double declive = DeclividadeRamal.MinimoUsual(dn) / 100;
                double excesso = saida.Z - fim.Z - comprimento * declive;
                if (excesso < -1e-7 || (vertical && excesso < 2 * dn) || (candidata.QuedaObrigatoria && excesso < 3 * dn)) continue;
                // Pequeno saldo de cota cabe numa declividade constante. Reservar espaço para as duas curvas quando houver queda vertical.
                int indiceDescida = excesso < 2 * dn ? -1 : eixoInicial.HasValue ? 1 : 0;
                if (indiceDescida < 0) declive = (saida.Z - fim.Z) / comprimento;
                if (indiceDescida == planta.Count - 1)
                    planta.Insert(1, new Ponto((saida.X + fim.X) / 2, (saida.Y + fim.Y) / 2, 0));
                var rota = new List<Ponto> { fonte.SaidaMm };
                if (!saida.Equals(fonte.SaidaMm)) rota.Add(saida);
                double z = saida.Z;
                for (int j = 0; j < planta.Count; j++)
                {
                    if (j > 0)
                    {
                        z -= Medida.Horizontal(planta[j - 1], planta[j]) * declive;
                        rota.Add(j == planta.Count - 1 ? fim : new Ponto(planta[j].X, planta[j].Y, z));
                    }
                    if (j == indiceDescida)
                    {
                        z -= excesso;
                        rota.Add(new Ponto(planta[j].X, planta[j].Y, z));
                    }
                }
                return rota;
            }
            return null;
        }

        private static double Projecao(Ponto a, Ponto b, Ponto dir) => (b.X - a.X) * dir.X + (b.Y - a.Y) * dir.Y;

        private static Ponto Deslocar(Ponto a, Ponto dir, double mm)
        {
            double norma = Math.Sqrt(dir.X * dir.X + dir.Y * dir.Y);
            return new Ponto(a.X + dir.X / norma * mm, a.Y + dir.Y / norma * mm, 0);
        }

        // Com bocas fixas, a direção da primeira e da última reta é dada pelas famílias. Os
        // comprimentos intermediários são resolvidos em planta, mantendo cada mudança em 45°.
        internal static List<Ponto> CaminhoDe45(Ponto inicio, Ponto fim, Ponto? saida, Ponto? entrada, int dn,
            double reservaMm=0, int ladoDoDesvio=0,bool resguardarFace=true,bool compacto=false,double minimoInicial=0,double minimoFinal=0)
        {
            double dx = fim.X - inicio.X, dy = fim.Y - inicio.Y, minimo = Math.Max((compacto ? ReservaCompactaEmDn : ReservaNormalEmDn)*dn,reservaMm);
            double extraInicial=Math.Max(0,minimoInicial-minimo);
            double extraFinal=Math.Max(0,minimoFinal-minimo);
            if (Math.Sqrt(dx*dx + dy*dy) < minimo) return null;
            if (!saida.HasValue && !entrada.HasValue) return new List<Ponto> { inicio, fim };
            double baseAngular = saida.HasValue ? Math.Atan2(saida.Value.Y, saida.Value.X) :
                Math.Atan2(-entrada.Value.Y, -entrada.Value.X);
            int? chegada = null;
            if (entrada.HasValue)
            {
                double a = Math.Atan2(-entrada.Value.Y,-entrada.Value.X) - baseAngular;
                int k = (int)Math.Round(a / (Math.PI / 4));
                if (Math.Abs(a - k * Math.PI / 4) > Math.PI / 720) return null;
                chegada = (k % 8 + 8) % 8;
            }
            var eixos = Enumerable.Range(0,8).Select(i =>
                new Ponto(Math.Cos(baseAngular+i*Math.PI/4),Math.Sin(baseAngular+i*Math.PI/4),0)).ToArray();
            // Em duas dimensões, o saldo após reservar os comprimentos mínimos pode ser composto
            // por até duas direções do percurso. Preferir menos curvas e, entre elas, o menor percurso.
            for (int n=1; n<=5; n++)
            {
                var direcoes = new int[n];
                List<Ponto> melhor = null;
                double menorComprimento = double.MaxValue;
                void Avaliar()
                {
                    if (chegada.HasValue && direcoes[n-1] != chegada.Value) return;
                    if (ladoDoDesvio!=0)
                    {
                        int lateral=direcoes.FirstOrDefault(k=>k!=0 && k!=4);
                        if(lateral!=0 && (lateral<4 ? 1 : -1)!=ladoDoDesvio) return;
                    }
                    var vetores = direcoes.Select(i=>eixos[i]).ToArray();
                    double reservaFinal=n==1 ? Math.Max(0,extraFinal-extraInicial) : extraFinal;
                    double x = dx - minimo*vetores.Sum(v=>v.X)-extraInicial*vetores[0].X-reservaFinal*vetores[n-1].X;
                    double y = dy - minimo*vetores.Sum(v=>v.Y)-extraInicial*vetores[0].Y-reservaFinal*vetores[n-1].Y;
                    for (int i=0; i<n; i++)
                    for (int j=i; j<n; j++)
                    {
                        var u=vetores[i]; var v=vetores[j];
                        double det=u.X*v.Y-u.Y*v.X, m, l;
                        if (i==j)
                        {
                            if (Math.Abs(x*u.Y-y*u.X)>1e-6) continue;
                            m=x*u.X+y*u.Y; l=0;
                        }
                        else
                        {
                            if (Math.Abs(det)<1e-6) continue;
                            m=(x*v.Y-y*v.X)/det; l=(u.X*y-u.Y*x)/det;
                        }
                            double comprimento=n*minimo+extraInicial+reservaFinal+m+l;
                        if (m < -1e-6 || l < -1e-6 || comprimento >= menorComprimento-(ladoDoDesvio==0 ? 0 : Medida.Epsilon)) continue;
                        var pontos = new List<Ponto> { inicio };
                        for (int k=0;k<n-1;k++)
                        {
                            double d=minimo+(k==0?extraInicial:0)+(k==i?m:0)+(k==j?l:0);
                            var anterior=pontos[pontos.Count-1];
                            pontos.Add(new Ponto(anterior.X+d*vetores[k].X,anterior.Y+d*vetores[k].Y,0));
                        }
                        if (resguardarFace && entrada.HasValue && pontos.Any(p=>Projecao(fim,p,entrada.Value) < -Medida.Epsilon)) continue;
                        pontos.Add(fim);
                        melhor=pontos; menorComprimento=comprimento;
                    }
                }
                void Continuar(int i)
                {
                    if(i==n) { Avaliar(); return; }
                    int anterior=direcoes[i-1];
                    direcoes[i]=(anterior+1)%8; Continuar(i+1);
                    direcoes[i]=(anterior+7)%8; Continuar(i+1);
                }
                for (int primeiro=0;primeiro<(saida.HasValue ? 1 : 8);primeiro++)
                { direcoes[0]=primeiro; Continuar(1); }
                if (melhor != null) return melhor;
            }
            return null;
        }

    }
}
