using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Reorganiza só a fila de tubos, mantendo o retângulo e os índices de cada rede.</summary>
    public static class PosicoesNaLaje
    {
        // Envoltórias de estudo. A bolsa do joelho DN 100 mediu cerca de 115 mm e a reserva tem 120 mm.
        private static readonly (double DnMm, double RaioMinimoMm, double FolgaRadialMm)[] BolsasComerciaisMm =
        {
            (40, 24, 4), (50, 30, 5), (75, 44, 6.5), (100, 60, 5), (150, 83, 8), (200, 109, 9)
        };

        public static double RaioDaBolsaMm(TuboDaDescida tubo) => RaioDaBolsaMm(tubo.DnMm, tubo.ExternoMm);

        internal static double RaioDaBolsaMm(double dn, double externo)
        {
            if (Math.Abs(dn - 100) <= 0.5 && externo <= 110 + Medida.Epsilon) return 60;
            foreach (var item in BolsasComerciaisMm)
                if (Math.Abs(dn - item.DnMm) <= 0.5)
                    return Math.Max(item.RaioMinimoMm, externo / 2 + item.FolgaRadialMm);
            return externo / 2 + FolgaRadialPadraoMm(dn);
        }

        private static double FolgaRadialPadraoMm(double dn) => Math.Max(4, Math.Min(12, Math.Round(dn * 0.06, 1)));

        internal static double EntreEixosMm(TuboDaDescida a, TuboDaDescida b) =>
            RaioDaBolsaMm(a) + RaioDaBolsaMm(b) + ArranjoDosTubos.FolgaMm;

        private static IEnumerable<Prisma> Vazadas(PavimentoLido piso, bool partida) =>
            (partida ? piso.LajesDoTeto : piso.LajesDoPiso).Where(l => l.Categoria == CategoriaDoPrisma.Laje && l.Regiao.Furos.Count > 0);

        // Uma capa maciça sobre os vazios ainda exige passagem própria.
        public static int Interferencias(IReadOnlyList<TuboDaDescida> tubos, PavimentoLido piso, bool partida) =>
            Vazadas(piso, partida).Sum(l => tubos.Count(t => l.Regiao.Cobre(t.Centro, RaioDaBolsaMm(t))));

        internal static IEnumerable<string> Passagens(OpcaoDeTransicao opcao)
        {
            var piso = opcao.Local.Descida.Caminho.Analisado.Pavimento;
            var partida = opcao.Origens.SelectMany(o => TubosDaTransicao.NoAndar(o.Descida, opcao.Indice)).ToArray();
            foreach (var laje in piso.LajesDoTeto)
                if (laje.Categoria == CategoriaDoPrisma.Laje && partida.Any(t => laje.Regiao.Cobre(t.Centro, RaioDaBolsaMm(t))))
                    yield return laje.Referencia;
            foreach (var laje in piso.LajesDoPiso)
                if (laje.Categoria == CategoriaDoPrisma.Laje && opcao.Local.Descida.Tubos.Any(t => laje.Regiao.Cobre(t.Centro, RaioDaBolsaMm(t))))
                    yield return laje.Referencia;
        }

        public static IEnumerable<IReadOnlyList<TuboDaDescida>> Opcoes(LocalDeShaft local, IReadOnlyList<TuboDaDescida> tubos,
            PavimentoLido piso, bool partida) => Opcoes(local, tubos, piso, partida, false);

        internal static IEnumerable<IReadOnlyList<TuboDaDescida>> Opcoes(LocalDeShaft local, IReadOnlyList<TuboDaDescida> tubos,
            PavimentoLido piso, bool partida, bool nasPontas)
        {
            var opcoes = new List<IReadOnlyList<TuboDaDescida>>();
            if (tubos.Count > 0 && tubos.Max(RaioDaBolsaMm) * 2 <= local.Dimensoes.ProfundidadeMm + Medida.Epsilon)
            {
                var lajes = Vazadas(piso, partida).ToArray();
                if (nasPontas && lajes.Length == 0) return opcoes;
                var fila = Enumerable.Range(0, tubos.Count).OrderBy(i => Dot(Vetor(local.Centro, tubos[i].Centro), local.Direcao)).ToArray();
                double paraFrenteMm = 0;
                TestarOrdens(fila);
                // No meio pode haver uma viga: tente também a profundidade em que a fila desceu.
                paraFrenteMm = ParaFrenteMm(local, tubos[0]);
                if (paraFrenteMm != 0) TestarOrdens(fila);

                void TestarOrdens(int[] ordem)
                {
                    Testar(ordem);
                    if (ordem.Length <= 1) return;
                    ordem = ordem.Reverse().ToArray();
                    Testar(ordem);
                    // Onde uma nervura separa dois vazios, tente os extremos da reserva.
                    if (nasPontas || !partida || lajes.Length == 0) return;
                    ordem = ordem.OrderBy(i => tubos[i].Rede == RedeDaPrumada.Pluvial ? 1 :
                        tubos[i].Rede == RedeDaPrumada.Ventilacao ? 0 : -1).ToArray();
                    if (Dot(Vetor(tubos[ordem[0]].Centro, tubos[ordem.Last()].Centro), local.Direcao) < 0)
                        Array.Reverse(ordem);
                    Esticar(ordem);
                    Array.Reverse(ordem);
                    Esticar(ordem);
                }

                void Esticar(int[] ordem)
                {
                    var nova = Distribuir(local, tubos, ordem, lajes, partida, paraFrenteMm, true).FirstOrDefault();
                    if (nova != null && !opcoes.Any(o => MesmaFila(o, nova))) opcoes.Add(nova);
                }

                void Testar(int[] ordem)
                {
                    foreach (var nova in Distribuir(local, tubos, ordem, lajes, partida, paraFrenteMm, nasPontas: nasPontas))
                        if (!opcoes.Any(o => MesmaFila(o, nova))) opcoes.Add(nova);
                }
            }
            if (!nasPontas && !opcoes.Any(o => MesmaFila(o, tubos))) opcoes.Add(tubos);
            return opcoes;
        }

        /// <summary>Do meio da profundidade até a fila junto da face, com lugar para a bolsa.</summary>
        internal static double AteAFaceMm(LocalDeShaft local, IReadOnlyList<TuboDaDescida> tubos) => local.Dimensoes.ProfundidadeMm / 2 -
            tubos.Max(t => Math.Max(RaioDaBolsaMm(t), t.ExternoMm / 2 + ArranjoDosTubos.FolgaMm));

        /// <summary>Do meio da profundidade até o eixo do tubo, para a frente do shaft.</summary>
        internal static double ParaFrenteMm(LocalDeShaft local, TuboDaDescida tubo) =>
            Medida.SemRuido(Dot(Vetor(local.Centro, tubo.Centro), LocalDeShaft.Frente(local.Direcao)));

        // Afasta a curva da parede de apoio sem tirar a bolsa do contorno ou encostar o tubo no fechamento.
        internal static IEnumerable<IReadOnlyList<TuboDaDescida>> AfastarDaParede(LocalDeShaft local,
            IReadOnlyList<TuboDaDescida> tubos)
        {
            if (tubos.Count == 0) yield break;
            var frente = LocalDeShaft.Frente(local.Direcao);
            double limite = AteAFaceMm(local, tubos);
            if (limite <= Medida.Epsilon) yield break;
            double sobra = limite - tubos.Max(t => Dot(Vetor(local.Centro, t.Centro), frente));
            if (sobra > Medida.Epsilon)
                yield return tubos.Select(t => new TuboDaDescida(t.Rede, t.DnMm, t.ExternoMm,
                    Somar(t.Centro, frente, sobra))).ToArray();
        }

        // Filas de profundidades distintas podem coincidir ao encostar na face.
        internal static IEnumerable<IReadOnlyList<TuboDaDescida>> NaFace(LocalDeShaft local,
            IEnumerable<IReadOnlyList<TuboDaDescida>> filas, PavimentoLido piso)
        {
            // Só aproxime as bolsas do limite da reserva quando houver vazios para conferir a passagem.
            if (!Vazadas(piso, false).Any()) yield break;
            var vistas = new List<IReadOnlyList<TuboDaDescida>>();
            foreach (var fila in filas.SelectMany(f => AfastarDaParede(local, f)))
            {
                if (vistas.Any(f => MesmaFila(f, fila))) continue;
                vistas.Add(fila);
                yield return fila;
            }
        }

        private static bool MesmaFila(IReadOnlyList<TuboDaDescida> a, IReadOnlyList<TuboDaDescida> b)
        {
            for (int i = 0; i < a.Count; i++)
                if (Medida.Horizontal(a[i].Centro, b[i].Centro) > Medida.Epsilon) return false;
            return true;
        }

        private static IEnumerable<IReadOnlyList<TuboDaDescida>> Distribuir(LocalDeShaft local, IReadOnlyList<TuboDaDescida> tubos,
            int[] ordem, Prisma[] lajes, bool partida, double paraFrenteMm, bool extremos = false, bool nasPontas = false)
        {
            var afastamentos = new double[tubos.Count];
            for (int i = 1; i < ordem.Length; i++)
                afastamentos[ordem[i]] = afastamentos[ordem[i - 1]] + EntreEixosMm(tubos[ordem[i - 1]], tubos[ordem[i]]);
            double metade = local.Dimensoes.LarguraMm / 2;
            double de = RaioDaBolsaMm(tubos[ordem[0]]) - metade;
            double ate = metade - RaioDaBolsaMm(tubos[ordem.Last()]) - afastamentos[ordem.Last()];
            if (ate < de - Medida.Epsilon) yield break;
            if (extremos)
            {
                for (int i = 1; i < ordem.Length; i++)
                    afastamentos[ordem[i]] += (ate - de) * i / (ordem.Length - 1);
                ate = de;
            }

            int ancora = Enumerable.Range(0, tubos.Count).FirstOrDefault(i =>
                tubos[i].Rede != RedeDaPrumada.Pluvial && tubos[i].Rede != RedeDaPrumada.Ventilacao);
            double inicio = Dot(Vetor(local.Centro, tubos[ancora].Centro), local.Direcao) - afastamentos[ancora];
            inicio = Math.Max(de, Math.Min(inicio, ate));
            Ponto meio = Somar(local.Centro, LocalDeShaft.Frente(local.Direcao), paraFrenteMm);
            Ponto Centro(double posicao, int i) => Somar(meio, local.Direcao, posicao + afastamentos[i]);
            TuboDaDescida[] Fila(double posicao, double avancar = 0) => tubos.Select((t, i) =>
                new TuboDaDescida(t.Rede, t.DnMm, t.ExternoMm,
                    Somar(Centro(posicao, i), LocalDeShaft.Frente(local.Direcao), avancar))).ToArray();

            int Custo(double posicao)
            {
                int custo = 0;
                foreach (int i in ordem)
                {
                    var p = Centro(posicao, i);
                    double raio = RaioDaBolsaMm(tubos[i]);
                    foreach (var laje in lajes)
                        if (laje.Regiao.Cobre(p, raio + ArranjoDosTubos.FolgaMm))
                            // Evitar uma nervura vale mais que todas as folgas adicionais da fila.
                            custo += laje.Regiao.Cobre(p, raio) ? 1 + ordem.Length * lajes.Length : 1;
                }
                return custo;
            }

            if (nasPontas)
            {
                yield return Fila(de);
                yield return Fila(ate);
                yield break;
            }
            double melhor = ProximoVazio(inicio, de, ate, Custo);
            yield return Fila(melhor);

            double recuo = local.Dimensoes.ProfundidadeMm / 2 - tubos.Max(t => t.ExternoMm) / 2 - GradeDeRotas.FolgaDeObstaculoMm;
            if (!partida && paraFrenteMm == 0 && recuo > Medida.Epsilon) yield return Fila(melhor, -recuo);
            if (Math.Abs(inicio - melhor) > Medida.Epsilon) yield return Fila(inicio);
            yield return Fila((de + ate) / 2);
        }

        // A região usa seu índice de furos. A busca parte do eixo atual e para no primeiro encaixe da fila toda.
        private static double ProximoVazio(double inicio, double de, double ate, Func<double, int> custo)
        {
            double melhor = inicio;
            int minimo = custo(inicio);
            double passo = Math.Max(ArranjoDosTubos.FolgaMm, (ate - de) / 64);
            for (int i = 1; i <= 64 && minimo > 0; i++)
            {
                double esquerda = inicio - i * passo, direita = inicio + i * passo;
                if (esquerda + passo > de) Tentar(Math.Max(de, esquerda));
                if (direita - passo < ate && minimo > 0) Tentar(Math.Min(ate, direita));
                if (esquerda <= de && direita >= ate) break;
            }
            return melhor;

            void Tentar(double posicao)
            {
                int atual = custo(posicao);
                if (atual >= minimo) return;
                melhor = posicao;
                minimo = atual;
            }
        }
    }
}
