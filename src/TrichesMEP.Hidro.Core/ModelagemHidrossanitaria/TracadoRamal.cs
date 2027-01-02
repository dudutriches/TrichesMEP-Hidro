using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    public sealed class AlternativaRamal
    {
        public const string Reta = "reta", DesvioNoFinal = "45-final", DesvioNoInicio = "45-inicio", DesvioCentral = "45-central";

        public AlternativaRamal(string id, string nome, RotaRamal rota)
        {
            Id = id;
            Nome = nome;
            Rota = rota;
        }

        public string Id { get; }
        public string Nome { get; }
        public RotaRamal Rota { get; }
        public PlanoChegadaPrumadaRamal ChegadaPrumada { get; internal set; }
        public bool EhReta => Id == Reta || (ChegadaPrumada != null && Rota.PontosMm.Count == 2);
    }

    public sealed class RotaRamal
    {
        internal RotaRamal(Ponto[] pontosMm, double diametroMm, double declividadePercentual)
        {
            PontosMm = Array.AsReadOnly(pontosMm);
            DiametroMm = diametroMm;
            DeclividadePercentual = declividadePercentual;
            for (int i = 1; i < pontosMm.Length; i++) ComprimentoHorizontalMm += Medida.Horizontal(pontosMm[i - 1], pontosMm[i]);
            QuedaMm = pontosMm[0].Z - pontosMm[pontosMm.Length - 1].Z;
        }

        public IReadOnlyList<Ponto> PontosMm { get; }
        public double DiametroMm { get; }
        public double DeclividadePercentual { get; }
        /// <summary>Soma dos trechos em planta.</summary>
        public double ComprimentoHorizontalMm { get; }
        /// <summary>Do primeiro ao último ponto.</summary>
        public double QuedaMm { get; }
    }

    public static class TracadoRamal
    {
        private const double DesvioDaReta = 25;
        private const string SemDirecao = "A saída precisa ter uma direção em planta.";
        private const string Atras = "O destino está atrás da saída: o ramal só segue para a frente dela.";

        /// <summary>Maior quebra, em graus, que a luva aceita entre dois tubos. Medido no Revit 2023: une a 0,802°
        /// (ponta plana e ramal a 1,4 %) e recusa a 0,917° (1,6 %). O limite fica logo acima do valor que uniu.
        /// A captura, a origem e a mensagem leem este valor; a montagem confere os conectores reais com limite próprio (ver MontadorRamal.Ligados).
        /// No One Click é a única quebra em linha entre tubos: a chegada ao conector (passante da última junção e boca com
        /// caimento de tubo), a redução da caixa, o tê da tomada na interferência e a topologia (emenda reta, redução e
        /// passante da junção) usam este valor.</summary>
        public const double LimiteDeAlinhamentoGraus = 0.81;

        public static readonly double CossenoDeAlinhamento = Math.Cos(LimiteDeAlinhamentoGraus * Math.PI / 180);

        /// <summary>Encaixe direto do tubo na bolsa de uma peça de mesmo DN.</summary>
        public const double LimiteDeAlinhamentoEmPecaGraus = 2;
        // No limite, normalizar a direção obtida pela tangente pode arredondar o cosseno para baixo.
        internal static readonly double CossenoEmPeca = Math.Cos(LimiteDeAlinhamentoEmPecaGraus * Math.PI / 180) - 1e-12;

        public static string RecusaDeFluxo(DirecaoFluxoBoca fluxo, bool origem, bool contraEscoamento)
        {
            if (fluxo == DirecaoFluxoBoca.Indefinida) return null;
            bool saiDaPeca = origem != contraEscoamento;
            if (saiDaPeca && fluxo == DirecaoFluxoBoca.Entrada)
                return "A boca da peça é uma entrada. O escoamento precisa chegar à peça.";
            if (!saiDaPeca && fluxo == DirecaoFluxoBoca.Saida)
                return "A boca da peça é uma saída. O escoamento precisa sair da peça.";
            return null;
        }

        /// <summary>Distância que a montagem aceita entre dois conectores ligados e entre a peça criada e a rota.</summary>
        public const double ToleranciaDeLigacaoMm = 1;

        /// <summary>Diferença de diâmetro até a qual duas pontas têm o mesmo DN.</summary>
        public const double ToleranciaDeDnMm = 0.1;

        /// <summary>Menor componente horizontal do eixo unitário de uma ponta para ela ter direção em planta.</summary>
        public const double HorizontalMinimo = 0.95;

        /// <summary>Menor trecho de tubo: dois diâmetros deixam espaço para a tomada das conexões, e o Revit não cria
        /// tubo menor que a tolerância de curva curta do documento.</summary>
        public static double ComprimentoMinimoMm(double diametroMm, double curvaCurtaMm) => Math.Max(2 * diametroMm, curvaCurtaMm);

        /// <summary>Rotas distintas com o mesmo destino e queda. Perto do eixo da saída (DesvioDaReta) o destino é
        /// projetado nele e o ramal sai reto. Sem nenhuma, <paramref name="motivo"/> diz por que não cabem, com a medida;
        /// nulo quando há rota.</summary>
        public static IReadOnlyList<AlternativaRamal> CalcularAlternativas(SaidaRamal saida, double destinoXmm, double destinoYmm,
            out string motivo) => Calcular(saida, destinoXmm, destinoYmm, false, out motivo);

        /// <summary>Só o ramal reto, para o tipo de tubo que não monta a curva. Fora do eixo da saída não há rota nem
        /// motivo, salvo atrás dela: ali só um desvio a 45° chegaria, e o motivo é de quem o retirou.</summary>
        internal static IReadOnlyList<AlternativaRamal> CalcularReta(SaidaRamal saida, double destinoXmm, double destinoYmm,
            out string motivo) => Calcular(saida, destinoXmm, destinoYmm, true, out motivo);

        private static IReadOnlyList<AlternativaRamal> Calcular(SaidaRamal saida, double destinoXmm, double destinoYmm,
            bool soReto, out string motivo)
        {
            var alternativas = new List<AlternativaRamal>();
            motivo = null;
            if (!Referir(saida, destinoXmm, destinoYmm, out double eixoX, out double eixoY, out double avanco, out double desvio))
            {
                motivo = SemDirecao;
                return alternativas.AsReadOnly();
            }
            if (desvio <= DesvioDaReta)
            {
                destinoXmm = saida.OrigemMm.X + avanco * eixoX;
                destinoYmm = saida.OrigemMm.Y + avanco * eixoY;
            }
            else if (soReto)
            {
                if (!(avanco > 0)) motivo = Atras;
                return alternativas.AsReadOnly();
            }
            if (!TentarCalcular(saida, destinoXmm, destinoYmm, out var final, out motivo)) return alternativas.AsReadOnly();

            if (final.PontosMm.Count == 2)
            {
                alternativas.Add(new AlternativaRamal(AlternativaRamal.Reta, "Ramal reto", final));
                return alternativas.AsReadOnly();
            }
            alternativas.Add(new AlternativaRamal(AlternativaRamal.DesvioNoFinal, "Desvio a 45° no final", final));
            double minimo = saida.ComprimentoMinimoMm;
            Virada(saida.DeclividadePercentual / 100, out _, out double tangente);
            double reto = avanco - desvio / tangente;
            if (AbaixoDoMinimo(reto - minimo, minimo)) return alternativas.AsReadOnly();

            AdicionarAlternativa(alternativas, AlternativaRamal.DesvioNoInicio, "Desvio a 45° no início", final,
                eixoX, eixoY, minimo, minimo);
            AdicionarAlternativa(alternativas, AlternativaRamal.DesvioCentral, "Desvio a 45° central", final,
                eixoX, eixoY, reto / 2, minimo);
            return alternativas.AsReadOnly();
        }

        /// <summary>Rota com uma curva de 45°, 8 diâmetros à frente e 3 ao lado da saída, para ensaiar a curva que o
        /// tipo de tubo realmente cria. Nulo quando ela não cabe.</summary>
        public static RotaRamal RotaDeEnsaio(SaidaRamal saida)
        {
            double modulo = Math.Sqrt(saida.DirecaoX * saida.DirecaoX + saida.DirecaoY * saida.DirecaoY);
            double x = saida.DirecaoX / modulo * saida.DiametroMm, y = saida.DirecaoY / modulo * saida.DiametroMm;
            return CalcularAlternativas(saida, saida.OrigemMm.X + 8 * x - 3 * y, saida.OrigemMm.Y + 8 * y + 3 * x, out _)
                .FirstOrDefault(a => a.Id == AlternativaRamal.DesvioNoFinal)?.Rota;
        }

        /// <summary>A luva só une tubos alinhados: diz se a ponta de origem, com o eixo dado para fora do tubo,
        /// aceita um ramal na declividade pedida, e quanto a ponta desce no sentido da saída (negativo: sobe).</summary>
        public static bool SaidaAlinhada(double eixoX, double eixoY, double eixoZ, double declividadePercentual,
            out double quedaDaOrigemPercentual) =>
            CossenoDaSaida(eixoX, eixoY, eixoZ, declividadePercentual, out quedaDaOrigemPercentual) >= CossenoDeAlinhamento;

        public static bool SaidaDePecaAlinhada(double eixoX, double eixoY, double eixoZ, double declividadePercentual,
            out double quedaDaOrigemPercentual) =>
            CossenoDaSaida(eixoX, eixoY, eixoZ, declividadePercentual, out quedaDaOrigemPercentual) >= CossenoEmPeca;

        private static double CossenoDaSaida(double eixoX, double eixoY, double eixoZ, double declividadePercentual,
            out double quedaDaOrigemPercentual)
        {
            double horizontal = Math.Sqrt(eixoX * eixoX + eixoY * eixoY), queda = declividadePercentual / 100;
            quedaDaOrigemPercentual = DeclividadeRamal.QuedaPercentual(eixoZ, horizontal);
            return (horizontal - eixoZ * queda)
                / (Math.Sqrt(horizontal * horizontal + eixoZ * eixoZ) * Math.Sqrt(1 + queda * queda));
        }

        /// <summary>A mesma alternativa com o último ponto na cota dada e a última curva com 45° exatos. Só o último
        /// trecho muda de declividade, e o vértice dele anda para a curva não sair do ângulo. Nulo quando um
        /// trecho fica abaixo do mínimo ou sem queda.</summary>
        public static AlternativaRamal AteACota(AlternativaRamal alternativa, double cotaDestinoMm, double comprimentoMinimoMm)
        {
            RotaRamal rota = alternativa.Rota;
            Ponto[] pontos = rota.PontosMm.ToArray();
            int n = pontos.Length;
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
                if (!Medida.Finito(reto)) return null;
                pontos[n - 2] = new Ponto(q.X + reto * ax, q.Y + reto * ay, q.Z - reto * s);
            }
            pontos[n - 1] = new Ponto(pontos[n - 1].X, pontos[n - 1].Y, cotaDestinoMm);
            for (int i = 1; i < n; i++)
                if (AbaixoDoMinimo(Medida.Horizontal(pontos[i - 1], pontos[i]), comprimentoMinimoMm) || !(pontos[i].Z < pontos[i - 1].Z))
                    return null;
            return new AlternativaRamal(alternativa.Id, alternativa.Nome, new RotaRamal(pontos, rota.DiametroMm, rota.DeclividadePercentual));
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
                double horizontal = Medida.Horizontal(pontos[i - 1], pontos[i]);
                if (AbaixoDoMinimo(horizontal, minimo)) return;
                acumulado += horizontal;
                double z = i == pontos.Length - 1 ? destino.Z : origem.Z - acumulado * referencia.DeclividadePercentual / 100;
                if (!Medida.Finito(z) || z >= pontos[i - 1].Z) return;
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
            alternativas.Add(new AlternativaRamal(id, nome, new RotaRamal(pontos, referencia.DiametroMm, referencia.DeclividadePercentual)));
        }

        /// <summary>Avança pela direção de saída e, quando preciso, vira para chegar ao destino, com 45° exatos entre
        /// os dois trechos no espaço (em planta, um pouco mais: ver Virada).
        /// A cota parte da origem e desce na declividade informada sobre a distância horizontal. Sem rota,
        /// <paramref name="motivo"/> diz por quê, com a medida: atrás da saída, reta curta, desvio lateral pequeno demais
        /// para a diagonal ou avanço que falta para o trecho reto antes dela.</summary>
        public static bool TentarCalcular(SaidaRamal saida, double destinoXmm, double destinoYmm, out RotaRamal rota,
            out string motivo)
        {
            rota = null;
            Ponto origemMm = saida.OrigemMm;
            if (!Medida.Finito(origemMm) || !Medida.Finito(destinoXmm) || !Medida.Finito(destinoYmm))
            {
                motivo = "A origem e o destino precisam ter coordenadas válidas.";
                return false;
            }

            if (!Referir(saida, destinoXmm, destinoYmm, out double eixoX, out double eixoY, out double avanco, out double desvio))
            {
                motivo = SemDirecao;
                return false;
            }

            double comprimentoMinimoMm = saida.ComprimentoMinimoMm;
            if (!Medida.Positivo(saida.DiametroMm) || !Medida.Positivo(saida.DeclividadePercentual) || !Medida.Positivo(comprimentoMinimoMm))
            {
                motivo = "Informe DN, declividade e comprimento mínimo positivos.";
                return false;
            }

            bool emLinha = desvio <= Medida.Epsilon;
            double declividade = saida.DeclividadePercentual / 100;
            Virada(declividade, out double seno, out double tangente);
            double trechoReto = emLinha ? avanco : avanco - desvio / tangente;
            double diagonal = emLinha ? 0 : desvio / seno;
            bool diagonalCurta = !emLinha && AbaixoDoMinimo(diagonal, comprimentoMinimoMm);
            if (AbaixoDoMinimo(trechoReto, comprimentoMinimoMm) || diagonalCurta)
            {
                // Medidas arredondadas para o lado que não contradiz o limite ao lado delas (199,7 não vira "200 de 200").
                double limite = Math.Ceiling(comprimentoMinimoMm * seno);
                motivo = !(avanco > 0) ? Atras
                    : emLinha ? $"Trecho reto de {Centimetros(Math.Floor(avanco))}: o mínimo é {Centimetros(comprimentoMinimoMm)}."
                    : diagonalCurta
                        ? $"Desvio lateral de {Centimetros(Math.Min(Math.Ceiling(desvio), limite - 1))}: até {Centimetros(DesvioDaReta)} o ramal sai reto e a partir de {Centimetros(limite)} cabe o desvio a 45°."
                        : $"Faltam {Centimetros(Math.Ceiling(comprimentoMinimoMm - trechoReto))} de avanço: o trecho reto antes do desvio a 45° tem no mínimo {Centimetros(comprimentoMinimoMm)}.";
                return false;
            }

            var fimDoReto = new Ponto(origemMm.X + trechoReto * eixoX, origemMm.Y + trechoReto * eixoY,
                origemMm.Z - trechoReto * declividade);
            double cotaDestino = origemMm.Z - (trechoReto + diagonal) * declividade;
            if (!Medida.Finito(fimDoReto.X) || !Medida.Finito(fimDoReto.Y) || !Medida.Finito(cotaDestino) ||
                !(fimDoReto.Z < origemMm.Z) || (!emLinha && !(cotaDestino < fimDoReto.Z)))
            {
                motivo = "A declividade informada não produz uma queda válida para o destino.";
                return false;
            }

            Ponto[] pontos = emLinha
                ? new[] { origemMm, fimDoReto }
                : new[] { origemMm, fimDoReto, new Ponto(destinoXmm, destinoYmm, cotaDestino) };
            rota = new RotaRamal(pontos, saida.DiametroMm, saida.DeclividadePercentual);
            motivo = null;
            return true;
        }

        // Eixo unitário da saída, avanço do destino ao longo dele e afastamento lateral. Falso sem direção em planta.
        private static bool Referir(SaidaRamal saida, double destinoXmm, double destinoYmm, out double eixoX, out double eixoY,
            out double avanco, out double desvio)
        {
            eixoX = eixoY = avanco = desvio = 0;
            double modulo = Math.Sqrt(saida.DirecaoX * saida.DirecaoX + saida.DirecaoY * saida.DirecaoY);
            if (!Medida.Finito(modulo) || modulo <= 1e-9) return false;
            eixoX = saida.DirecaoX / modulo;
            eixoY = saida.DirecaoY / modulo;
            double deltaX = destinoXmm - saida.OrigemMm.X, deltaY = destinoYmm - saida.OrigemMm.Y;
            avanco = deltaX * eixoX + deltaY * eixoY;
            desvio = Math.Abs(deltaY * eixoX - deltaX * eixoY);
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

        // No limite, a conta já não dá um número inteiro (o destino vem de pés): o trecho que fica um centésimo de
        // milionésimo abaixo do mínimo ainda vale.
        private static bool AbaixoDoMinimo(double trechoMm, double minimoMm) =>
            !Medida.Finito(trechoMm) || trechoMm + 1e-8 * Math.Max(1, minimoMm) < minimoMm;
    }
}
