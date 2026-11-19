using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    public sealed class AlternativaRamal
    {
        public AlternativaRamal(string id, string nome, RotaRamal rota)
        {
            Id = id;
            Nome = nome;
            Rota = rota;
        }

        public string Id { get; }
        public string Nome { get; }
        public RotaRamal Rota { get; }
    }

    public sealed class RotaRamal
    {
        internal RotaRamal(Ponto[] pontosMm, double diametroMm, double declividadePercentual,
            double comprimentoHorizontalMm, double quedaMm)
        {
            PontosMm = Array.AsReadOnly(pontosMm);
            DiametroMm = diametroMm;
            DeclividadePercentual = declividadePercentual;
            ComprimentoHorizontalMm = comprimentoHorizontalMm;
            QuedaMm = quedaMm;
        }

        public IReadOnlyList<Ponto> PontosMm { get; }
        public double DiametroMm { get; }
        public double DeclividadePercentual { get; }
        public double ComprimentoHorizontalMm { get; }
        public double QuedaMm { get; }
    }

    public static class TracadoRamal
    {
        // Até este afastamento do eixo da saída o destino é projetado nele e o ramal sai reto.
        private const double DesvioDaReta = 25;
        private const string SemDirecao = "A saída precisa ter uma direção em planta.";
        private const string Atras = "O destino está atrás da saída: o ramal só segue para a frente dela.";

        /// <summary>Oferece rotas distintas com o mesmo destino e queda. Até 25 mm do eixo, projeta o destino na reta.</summary>
        public static IReadOnlyList<AlternativaRamal> CalcularAlternativas(Ponto origemMm, double direcaoX, double direcaoY,
            double destinoXmm, double destinoYmm, double diametroMm, double declividadePercentual, double comprimentoMinimoMm) =>
            CalcularAlternativas(origemMm, direcaoX, direcaoY, destinoXmm, destinoYmm, diametroMm, declividadePercentual,
                comprimentoMinimoMm, false, out _);

        /// <summary>As mesmas rotas e, sem nenhuma, <paramref name="motivo"/>: por que não cabem, com a medida e a saída
        /// (o de TentarCalcular). Nulo quando há rota. Com <paramref name="soReto"/> (sessão que só oferece o ramal reto),
        /// fora do eixo da saída não há rota nem motivo: ali só um desvio a 45° chegaria e o motivo é de quem o retirou.</summary>
        public static IReadOnlyList<AlternativaRamal> CalcularAlternativas(Ponto origemMm, double direcaoX, double direcaoY,
            double destinoXmm, double destinoYmm, double diametroMm, double declividadePercentual, double comprimentoMinimoMm,
            bool soReto, out string motivo)
        {
            var alternativas = new List<AlternativaRamal>();
            motivo = null;
            double modulo = Math.Sqrt(direcaoX * direcaoX + direcaoY * direcaoY);
            if (!Finito(modulo) || modulo <= 1e-9) { motivo = SemDirecao; return alternativas.AsReadOnly(); }
            double eixoX = direcaoX / modulo, eixoY = direcaoY / modulo;
            double dx = destinoXmm - origemMm.X, dy = destinoYmm - origemMm.Y;
            double avanco = dx * eixoX + dy * eixoY;
            double desvio = Math.Abs(dy * eixoX - dx * eixoY);
            if (desvio <= DesvioDaReta)
            {
                destinoXmm = origemMm.X + avanco * eixoX;
                destinoYmm = origemMm.Y + avanco * eixoY;
            }
            else if (soReto)
            {
                if (!(avanco > 0)) motivo = Atras;
                return alternativas.AsReadOnly();
            }
            if (!TentarCalcular(origemMm, direcaoX, direcaoY, destinoXmm, destinoYmm, diametroMm,
                declividadePercentual, comprimentoMinimoMm, out var final, out motivo)) return alternativas.AsReadOnly();
            motivo = null;

            if (final.PontosMm.Count == 2)
            {
                alternativas.Add(new AlternativaRamal("reta", "Ramal reto", final));
                return alternativas.AsReadOnly();
            }
            alternativas.Add(new AlternativaRamal("45-final", "Desvio a 45° no final", final));
            Virada(declividadePercentual / 100, out _, out double tangente);
            double reto = avanco - desvio / tangente;
            // A mesma folga de AdicionarAlternativa: no limite, o reto já não é um número inteiro.
            if (reto + Folga(comprimentoMinimoMm) < 2 * comprimentoMinimoMm) return alternativas.AsReadOnly();

            AdicionarAlternativa(alternativas, "45-inicio", "Desvio a 45° no início", final,
                eixoX, eixoY, comprimentoMinimoMm, comprimentoMinimoMm);
            AdicionarAlternativa(alternativas, "45-central", "Desvio a 45° central", final,
                eixoX, eixoY, reto / 2, comprimentoMinimoMm);
            return alternativas.AsReadOnly();
        }

        /// <summary>Maior quebra, em graus, que a luva aceita entre dois tubos. Medido no Revit 2023: une a 0,802°
        /// (ponta plana e ramal a 1,4 %) e recusa a 0,917° (1,6 %). O limite fica logo acima do valor que uniu.
        /// A captura, a origem e a mensagem leem este valor; a montagem confere os conectores reais a 1° (ver MontadorRamal.Ligados).</summary>
        public const double LimiteDeAlinhamentoGraus = 0.81;

        /// <summary>Cosseno de <see cref="LimiteDeAlinhamentoGraus"/>.</summary>
        public static readonly double CossenoDeAlinhamento = Math.Cos(LimiteDeAlinhamentoGraus * Math.PI / 180);

        /// <summary>A luva só une tubos alinhados: diz se a ponta de origem, com o eixo dado para fora do tubo,
        /// aceita um ramal na declividade pedida, e quanto a ponta desce no sentido da saída (negativo: sobe).</summary>
        public static bool SaidaAlinhada(double eixoX, double eixoY, double eixoZ, double declividadePercentual,
            out double quedaDaOrigemPercentual)
        {
            double horizontal = Math.Sqrt(eixoX * eixoX + eixoY * eixoY), queda = declividadePercentual / 100;
            quedaDaOrigemPercentual = -eixoZ / horizontal * 100;
            double cosseno = (horizontal - eixoZ * queda)
                / (Math.Sqrt(horizontal * horizontal + eixoZ * eixoZ) * Math.Sqrt(1 + queda * queda));
            return cosseno >= CossenoDeAlinhamento;
        }

        /// <summary>A mesma alternativa com o último ponto na cota dada e a última curva com 45° exatos. Só o último
        /// trecho muda de declividade, e o vértice dele anda para a curva não sair do ângulo. Nulo quando um
        /// trecho fica abaixo do mínimo ou sem queda.</summary>
        public static AlternativaRamal AteACota(AlternativaRamal alternativa, double cotaDestinoMm, double comprimentoMinimoMm)
        {
            RotaRamal rota = alternativa.Rota;
            Ponto[] pontos = rota.PontosMm.ToArray();
            int n = pontos.Length;
            double folga = Folga(comprimentoMinimoMm);
            if (n > 2)
            {
                // Trecho de q até o vértice, na declividade s, e do vértice até o destino. Com A o avanço do destino
                // ao longo do trecho, D o afastamento lateral e e = q.Z - cota - A*s, o ângulo entre os dois é de
                // 45° quando o último trecho avança u = (-s*e + raiz((1 + s²)*D² + e²)) / (1 + s²).
                Ponto q = pontos[n - 3], v = pontos[n - 2], fim = pontos[n - 1];
                double ax = v.X - q.X, ay = v.Y - q.Y, modulo = Math.Sqrt(ax * ax + ay * ay);
                ax /= modulo; ay /= modulo;
                double dx = fim.X - q.X, dy = fim.Y - q.Y, s = rota.DeclividadePercentual / 100;
                double avanco = dx * ax + dy * ay, desvio = dy * ax - dx * ay, e = q.Z - cotaDestinoMm - avanco * s;
                double reto = avanco - (-s * e + Math.Sqrt((1 + s * s) * desvio * desvio + e * e)) / (1 + s * s);
                if (!Finito(reto)) return null;
                pontos[n - 2] = new Ponto(q.X + reto * ax, q.Y + reto * ay, q.Z - reto * s);
            }
            pontos[n - 1] = new Ponto(pontos[n - 1].X, pontos[n - 1].Y, cotaDestinoMm);
            double horizontalTotal = 0;
            for (int i = 1; i < n; i++)
            {
                double hx = pontos[i].X - pontos[i - 1].X, hy = pontos[i].Y - pontos[i - 1].Y;
                double horizontal = Math.Sqrt(hx * hx + hy * hy);
                if (!Finito(horizontal) || horizontal + folga < comprimentoMinimoMm || !(pontos[i].Z < pontos[i - 1].Z)) return null;
                horizontalTotal += horizontal;
            }
            return new AlternativaRamal(alternativa.Id, alternativa.Nome, new RotaRamal(pontos, rota.DiametroMm,
                rota.DeclividadePercentual, horizontalTotal, pontos[0].Z - cotaDestinoMm));
        }

        private static void AdicionarAlternativa(List<AlternativaRamal> alternativas, string id, string nome,
            RotaRamal referencia, double eixoX, double eixoY, double primeiroReto, double minimo)
        {
            Ponto origem = referencia.PontosMm[0], vertice = referencia.PontosMm[1], destino = referencia.PontosMm[2];
            double x1 = origem.X + primeiroReto * eixoX, y1 = origem.Y + primeiroReto * eixoY;
            var pontos = new[] { origem, new Ponto(x1, y1, 0),
                new Ponto(x1 + destino.X - vertice.X, y1 + destino.Y - vertice.Y, 0), destino };
            double acumulado = 0;
            for (int i = 1; i < pontos.Length; i++)
            {
                double dx = pontos[i].X - pontos[i - 1].X, dy = pontos[i].Y - pontos[i - 1].Y;
                double horizontal = Math.Sqrt(dx * dx + dy * dy);
                if (!Finito(horizontal) || horizontal + Folga(minimo) < minimo) return;
                acumulado += horizontal;
                double z = i == pontos.Length - 1 ? destino.Z : origem.Z - acumulado * referencia.DeclividadePercentual / 100;
                if (!Finito(z) || z >= pontos[i - 1].Z) return;
                pontos[i] = new Ponto(pontos[i].X, pontos[i].Y, z);
            }
            foreach (var existente in alternativas)
            {
                if (existente.Rota.PontosMm.Count != pontos.Length) continue;
                bool igual = true;
                for (int i = 0; i < pontos.Length && igual; i++)
                {
                    Ponto a = existente.Rota.PontosMm[i], b = pontos[i];
                    igual = Math.Abs(a.X - b.X) <= Medida.Epsilon && Math.Abs(a.Y - b.Y) <= Medida.Epsilon &&
                        Math.Abs(a.Z - b.Z) <= Medida.Epsilon;
                }
                if (igual) return;
            }
            alternativas.Add(new AlternativaRamal(id, nome, new RotaRamal(pontos, referencia.DiametroMm,
                referencia.DeclividadePercentual, referencia.ComprimentoHorizontalMm, referencia.QuedaMm)));
        }

        /// <summary>Avança pela direção de saída e, quando preciso, vira para chegar ao destino, com 45° exatos entre
        /// os dois trechos no espaço (em planta, um pouco mais: ver Virada).
        /// A cota parte da origem e desce na declividade informada sobre a distância horizontal. Sem rota,
        /// <paramref name="motivo"/> diz por quê, com a medida: atrás da saída, reta curta, desvio lateral pequeno demais
        /// para a diagonal ou avanço que falta para o trecho reto antes dela.</summary>
        public static bool TentarCalcular(Ponto origemMm, double direcaoX, double direcaoY,
            double destinoXmm, double destinoYmm, double diametroMm, double declividadePercentual,
            double comprimentoMinimoMm, out RotaRamal rota, out string motivo)
        {
            rota = null;
            if (!Finito(origemMm.X) || !Finito(origemMm.Y) || !Finito(origemMm.Z) ||
                !Finito(destinoXmm) || !Finito(destinoYmm))
            {
                motivo = "A origem e o destino precisam ter coordenadas válidas.";
                return false;
            }

            double moduloDirecao = Math.Sqrt(direcaoX * direcaoX + direcaoY * direcaoY);
            if (!Finito(moduloDirecao) || moduloDirecao <= 1e-9)
            {
                motivo = SemDirecao;
                return false;
            }

            if (!Positivo(diametroMm) || !Positivo(declividadePercentual) || !Positivo(comprimentoMinimoMm))
            {
                motivo = "Informe DN, declividade e comprimento mínimo positivos.";
                return false;
            }

            double eixoX = direcaoX / moduloDirecao;
            double eixoY = direcaoY / moduloDirecao;
            double deltaX = destinoXmm - origemMm.X;
            double deltaY = destinoYmm - origemMm.Y;
            double avanco = deltaX * eixoX + deltaY * eixoY;
            double desvio = Math.Abs(deltaY * eixoX - deltaX * eixoY);
            bool emLinha = desvio <= Medida.Epsilon;
            double declividade = declividadePercentual / 100;
            Virada(declividade, out double seno, out double tangente);
            double trechoReto = emLinha ? avanco : avanco - desvio / tangente;
            double diagonal = emLinha ? 0 : desvio / seno;
            if (!Finito(trechoReto) || !Finito(diagonal) || trechoReto < comprimentoMinimoMm ||
                (!emLinha && diagonal < comprimentoMinimoMm))
            {
                // Medidas arredondadas para o lado que não contradiz o limite ao lado delas (199,7 não vira "200 de 200").
                double limite = Math.Ceiling(comprimentoMinimoMm * seno);
                motivo = !(avanco > 0) ? Atras
                    : emLinha ? $"Trecho reto de {Math.Floor(avanco):0} mm: o mínimo é {comprimentoMinimoMm:0} mm."
                    : diagonal < comprimentoMinimoMm
                        ? $"Desvio lateral de {Math.Min(Math.Ceiling(desvio), limite - 1):0} mm: até {DesvioDaReta:0} mm o ramal sai reto e a partir de {limite:0} mm cabe o desvio a 45°."
                        : $"Faltam {Math.Ceiling(comprimentoMinimoMm - trechoReto):0} mm de avanço: o trecho reto antes do desvio a 45° tem no mínimo {comprimentoMinimoMm:0} mm.";
                return false;
            }

            double comprimentoHorizontal = trechoReto + diagonal;
            double queda = comprimentoHorizontal * declividade;
            var fimDoReto = new Ponto(origemMm.X + trechoReto * eixoX, origemMm.Y + trechoReto * eixoY,
                origemMm.Z - trechoReto * declividade);
            double cotaDestino = origemMm.Z - queda;
            if (!Finito(fimDoReto.X) || !Finito(fimDoReto.Y) || !Finito(cotaDestino) ||
                !(fimDoReto.Z < origemMm.Z) || (!emLinha && !(cotaDestino < fimDoReto.Z)))
            {
                motivo = "A declividade informada não produz uma queda válida para o destino.";
                return false;
            }

            Ponto[] pontos = emLinha
                ? new[] { origemMm, fimDoReto }
                : new[] { origemMm, fimDoReto, new Ponto(destinoXmm, destinoYmm, cotaDestino) };
            rota = new RotaRamal(pontos, diametroMm, declividadePercentual, comprimentoHorizontal, queda);
            motivo = string.Empty;
            return true;
        }

        /// <summary>Virada em planta que dá 45° exatos no espaço entre dois trechos na mesma declividade.
        /// Virar 45° em planta daria menos: 44,991° a 2%, e uma curva assim não existe no catálogo.</summary>
        private static void Virada(double declividade, out double seno, out double tangente)
        {
            double cosseno = Math.Sqrt(0.5) * (1 + declividade * declividade) - declividade * declividade;
            seno = Math.Sqrt(1 - cosseno * cosseno);
            tangente = seno / cosseno;
        }

        // Folga relativa das comparações com o comprimento mínimo: no limite, a conta já não dá um número inteiro.
        private static double Folga(double minimo) => 1e-8 * Math.Max(1, minimo);
        private static bool Finito(double valor) => !double.IsNaN(valor) && !double.IsInfinity(valor);
        private static bool Positivo(double valor) => Finito(valor) && valor > 0;
    }
}
