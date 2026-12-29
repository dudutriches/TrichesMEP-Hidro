using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Tubo que desce no shaft, com o centro em planta.</summary>
    public sealed class TuboDaDescida
    {
        public TuboDaDescida(RedeDaPrumada rede, double dnMm, double externoMm, Ponto centro)
        {
            if (!Medida.Positivo(dnMm) || !Medida.Positivo(externoMm) || !Medida.Finito(centro))
                throw new ArgumentException("O tubo da descida precisa de DN e diâmetro externo positivos e de um centro finito.");
            Rede = rede; DnMm = dnMm; ExternoMm = externoMm; Centro = centro;
        }

        public RedeDaPrumada Rede { get; }
        public double DnMm { get; }
        public double ExternoMm { get; }
        public Ponto Centro { get; }
    }

    /// <summary>Tubo que procura lugar num shaft.</summary>
    public sealed class TuboPedido
    {
        public const double ExternoDoDn100Mm = 101.6;

        /// <param name="soSeCouber">Fica de fora do shaft curto. Os outros entram sempre.</param>
        public TuboPedido(RedeDaPrumada rede, double dnMm, double externoMm, bool soSeCouber)
        {
            if (!Medida.Positivo(dnMm) || !Medida.Positivo(externoMm))
                throw new ArgumentException("O tubo pedido precisa de DN e diâmetro externo positivos.");
            Rede = rede; DnMm = dnMm; ExternoMm = externoMm; SoSeCouber = soSeCouber;
        }

        public RedeDaPrumada Rede { get; }
        public double DnMm { get; }
        public double ExternoMm { get; }
        public bool SoSeCouber { get; }
    }

    /// <summary>NaoDesce é não passar da laje do pavimento analisado. NaoConferida é chegar, sem parar antes, a um pavimento sem
    /// arquitetura lida, ou não ter nenhum tubo na conta.</summary>
    public enum SituacaoDaDescida { ChegaAoFim, Para, NaoDesce, NaoConferida }

    /// <summary>Até onde os tubos de um shaft descem retos, o que os para e o que eles encontram antes disso.</summary>
    public sealed class DescidaReta
    {
        private const double AparelhoPertoMm = 3000;

        public DescidaReta(CaminhoDaDescida caminho, SituacaoDaDescida situacao, int vencidos, string pavimento,
            ObstaculoDaDescida obstaculo, IReadOnlyList<ObstaculoDaDescida> avisos, IReadOnlyList<TuboDaDescida> tubos, int ventilacaoAte,
            IReadOnlyList<TuboPedido> deFora, double comprimentoParaTodosMm)
        {
            Caminho = caminho; Situacao = situacao; Vencidos = vencidos; Pavimento = pavimento; Obstaculo = obstaculo;
            Avisos = avisos.ToList().AsReadOnly(); Tubos = tubos.ToList().AsReadOnly(); VentilacaoAte = ventilacaoAte;
            DeFora = deFora.ToList().AsReadOnly(); ComprimentoParaTodosMm = comprimentoParaTodosMm;
        }

        public CaminhoDaDescida Caminho { get; }
        public SituacaoDaDescida Situacao { get; }
        public bool ChegaAoFim => Situacao == SituacaoDaDescida.ChegaAoFim;
        /// <summary>Quantas barreiras os tubos cruzam: a laje do analisado e cada pavimento do caminho.</summary>
        public int Vencidos { get; }
        /// <summary>O pavimento em que a prumada para ou o primeiro sem arquitetura lida. Nulo em quem chega, em quem não desce e sem tubo
        /// na conta.</summary>
        public string Pavimento { get; }
        /// <summary>O que a para. Nulo em quem chega e em quem não foi conferido.</summary>
        public ObstaculoDaDescida Obstaculo { get; }
        /// <summary>Do que ela cruzou, na ordem do motivo e, em cada um, de cima para baixo.</summary>
        public IReadOnlyList<ObstaculoDaDescida> Avisos { get; }
        /// <summary>Os conferidos. A ventilação sem aparelho por perto fica de fora.</summary>
        public IReadOnlyList<TuboDaDescida> Tubos { get; }
        /// <summary>Quantos pavimentos do caminho a ventilação acompanha. Zero sem aparelho por perto.</summary>
        public int VentilacaoAte { get; }
        /// <summary>Os que não couberam no shaft, na ordem da lista. Vazia quando os tubos já vêm com a posição.</summary>
        public IReadOnlyList<TuboPedido> DeFora { get; }
        /// <summary>O comprimento de shaft em que cabem os que descem e os que ficaram de fora.</summary>
        public double ComprimentoParaTodosMm { get; }

        /// <summary>O que os tubos em fila pedem do shaft: a soma dos externos, com 10 mm entre eles e nas pontas.</summary>
        public static double ComprimentoMm(IEnumerable<double> externosMm) => externosMm.Aggregate(ArranjoDosTubos.FolgaMm,
            (somaMm, externoMm) => somaMm + externoMm + ArranjoDosTubos.FolgaMm);

        /// <summary>A fila fica no meio da profundidade ou, quando desce mais, junto de uma das faces. Entre posições que descem igual, valem as de menos avisos, menor falta de folga e menor distância ao ponto dado.
        /// Quem chama recusa antes o shaft em que os obrigatórios não cabem nem encostados.</summary>
        /// <param name="tubos">Na ordem em que entram e em que escolhem o lugar.</param>
        /// <param name="perto">O ponto do aparelho. Sem um, o centro do shaft.</param>
        public static DescidaReta NaMelhorPosicao(LocalDeShaft shaft, IReadOnlyList<TuboPedido> tubos, Ponto perto,
            CaminhoDaDescida caminho)
        {
            if (!Medida.Finito(perto))
                throw new ArgumentException("O ponto de que os tubos ficam perto precisa ser finito.", nameof(perto));
            int ventilacaoAte = PavimentosComVentilacao(shaft, caminho);
            List<TuboPedido> naConta = tubos.Where(t => EntraNaConta(t.Rede, ventilacaoAte)).ToList();
            // O obrigatório entra sempre: o lugar dele fica guardado, mesmo quando vem depois na lista.
            List<double> externosMm = naConta.Where(t => !t.SoSeCouber).Select(t => t.ExternoMm).ToList();
            // A conta de DimensoesDoShaft.DoTuboABordaMm, com que a análise recusa antes: 0,001 mm em cada folga.
            if ((shaft.Dimensoes.LarguraMm - externosMm.Sum()) / (externosMm.Count + 1) < -Medida.Epsilon)
                throw new ArgumentException("Os tubos obrigatórios não cabem no shaft, nem encostados.", nameof(tubos));
            List<TuboPedido> entram = new List<TuboPedido>(), deFora = new List<TuboPedido>();
            foreach (TuboPedido tubo in naConta)
            {
                bool entra = !tubo.SoSeCouber ||
                    ComprimentoMm(externosMm.Append(tubo.ExternoMm)) <= shaft.Dimensoes.LarguraMm + Medida.Epsilon;
                if (tubo.SoSeCouber && entra) externosMm.Add(tubo.ExternoMm);
                (entra ? entram : deFora).Add(tubo);
            }
            IReadOnlyList<BarreiraDaDescida> barreiras = BarreiraDaDescida.De(caminho, shaft);
            DescidaReta NaFila(double paraFrenteMm) => Conferir(shaft, entram.Zip(
                new ArranjoDosTubos(shaft, entram, perto, caminho, barreiras, ventilacaoAte, paraFrenteMm).Centros(),
                (t, centro) => new TuboDaDescida(t.Rede, t.DnMm, t.ExternoMm, centro)).ToList(), caminho, barreiras, ventilacaoAte, deFora);
            DescidaReta melhor = NaFila(0);
            // Só ajuda mudar a fila de profundidade quando um tubo dela bateu em algo.
            if (melhor.Obstaculo == null || melhor.Obstaculo.Motivo == MotivoDaDescida.LongeDaParede) return melhor;
            double ateAFaceMm = PosicoesNaLaje.AteAFaceMm(shaft, melhor.Tubos);
            if (ateAFaceMm <= Medida.Epsilon) return melhor;
            foreach (double paraFrenteMm in new[] { -ateAFaceMm, ateAFaceMm })
            {
                DescidaReta outra = NaFila(paraFrenteMm);
                if (outra.Vencidos > melhor.Vencidos) melhor = outra;
            }
            return melhor;
        }

        /// <summary>No shaft que já está no modelo. O usuário pode ter estreitado a família: o que não cabe sai como fora.</summary>
        internal static DescidaReta NoModelo(LocalDeShaft shaft, IReadOnlyList<TuboPedido> tubos, Ponto perto, CaminhoDaDescida caminho)
        {
            if (tubos.Where(t => !t.SoSeCouber).Sum(t => t.ExternoMm) > shaft.Dimensoes.LarguraMm + Medida.Epsilon)
                tubos = tubos.Select(t => new TuboPedido(t.Rede, t.DnMm, t.ExternoMm, soSeCouber: true)).ToList();
            return NaMelhorPosicao(shaft, tubos, perto, caminho);
        }

        /// <summary>A descida dos tubos nesta posição.</summary>
        public static DescidaReta Conferir(LocalDeShaft shaft, IReadOnlyList<TuboDaDescida> tubos, CaminhoDaDescida caminho) =>
            Conferir(shaft, tubos, caminho, BarreiraDaDescida.De(caminho, shaft), PavimentosComVentilacao(shaft, caminho),
                Array.Empty<TuboPedido>());

        private static DescidaReta Conferir(LocalDeShaft shaft, IReadOnlyList<TuboDaDescida> tubos, CaminhoDaDescida caminho,
            IReadOnlyList<BarreiraDaDescida> barreiras, int ventilacaoAte, IReadOnlyList<TuboPedido> deFora)
        {
            List<TuboDaDescida> naConta = tubos.Where(t => EntraNaConta(t.Rede, ventilacaoAte)).ToList();
            double comprimentoParaTodosMm = ComprimentoMm(tubos.Select(t => t.ExternoMm).Concat(deFora.Select(t => t.ExternoMm)));
            var avisos = new List<ObstaculoDaDescida>();
            DescidaReta Resultado(SituacaoDaDescida situacao, int vencidos, string pavimento, ObstaculoDaDescida obstaculo) =>
                new DescidaReta(caminho, situacao, vencidos, pavimento, obstaculo, avisos.OrderBy(a => a.Motivo).ToList(), naConta,
                    ventilacaoAte, deFora, comprimentoParaTodosMm);

            // Sem tubo na conta, nada foi conferido.
            if (naConta.Count == 0) return Resultado(SituacaoDaDescida.NaoConferida, 0, null, null);
            for (int i = 0; i < barreiras.Count; i++)
            {
                // A ventilação acaba no pavimento do aparelho mais baixo, com a laje dele.
                var dosTubos = naConta.Where(t => i <= ventilacaoAte || t.Rede != RedeDaPrumada.Ventilacao)
                    .Select(t => barreiras[i].DoTubo(t.Centro, t.ExternoMm)).ToList();
                // No mesmo motivo, vale o do primeiro tubo.
                ObstaculoDaDescida para = dosTubos.Select(t => t.Para).Append(barreiras[i].DoShaft).Where(o => o != null)
                    .OrderBy(o => o.Motivo).FirstOrDefault();
                if (para != null)
                    return i == 0 ? Resultado(SituacaoDaDescida.NaoDesce, 0, null, para)
                        : Resultado(SituacaoDaDescida.Para, i, para.Pavimento, para);
                if (i > 0)
                {
                    PavimentoDaDescida pavimento = caminho.Pavimentos[i - 1];
                    if (!pavimento.Pavimento.ArquiteturaLida) return Resultado(SituacaoDaDescida.NaoConferida, i, pavimento.Nome, null);
                    if (ForaDaLaje(shaft, pavimento.Pavimento))
                        avisos.Add(new ObstaculoDaDescida(MotivoDaDescida.ForaDaLaje, null, null, pavimento.Nome));
                }
                avisos.AddRange(dosTubos.SelectMany(t => t.Avisos));
            }
            avisos.AddRange(caminho.Pavimentos.Where(p => !p.Pavimento.EstruturaLida)
                .Select(p => new ObstaculoDaDescida(MotivoDaDescida.EstruturaNaoLida, null, null, p.Nome)));
            return Resultado(SituacaoDaDescida.ChegaAoFim, barreiras.Count, null, null);
        }

        private static bool EntraNaConta(RedeDaPrumada rede, int ventilacaoAte) => ventilacaoAte > 0 || rede != RedeDaPrumada.Ventilacao;

        private static bool ForaDaLaje(LocalDeShaft shaft, PavimentoLido pavimento) =>
            pavimento.LajesDoPiso.Count > 0 && !pavimento.SobreOPiso(Contato(shaft), aberturaConta: true);

        private static Ponto[] Contato(LocalDeShaft shaft) =>
            shaft.Recuado(GeradorDeCandidatos.RecuoDeContatoMm, GeradorDeCandidatos.RecuoDeContatoMm);

        /// <summary>A laje de piso de cada pavimento que os tubos cruzam, de cima para baixo, a do analisado inclusive.</summary>
        internal IReadOnlyList<(string Pavimento, LajeNoShaft Laje)> Lajes() =>
            (from andar in Caminho.Pavimentos.Prepend(Caminho.Analisado).Take(Vencidos).Select((p, i) => (p.Nome, p.Pavimento, Indice: i - 1))
             let tubos = TubosDaTransicao.NoAndar(this, andar.Indice).ToList()
             where tubos.Count > 0
             select (andar.Nome, tubos.Min(t => andar.Pavimento.LajeDoPiso(t.Centro, PosicoesNaLaje.RaioDaBolsaMm(t))))).ToList();

        /// <summary>Até o mais baixo do caminho com aparelho a até 3 m do shaft.</summary>
        private static int PavimentosComVentilacao(LocalDeShaft shaft, CaminhoDaDescida caminho)
        {
            var lados = new RegiaoEmPlanta(shaft.Retangulo).Lados.ToList();
            bool TemAparelho(PavimentoDaDescida pavimento) => pavimento.Pecas.Any(p => p.EhAparelho &&
                lados.Any(l => p.Corpo.Cobre(l.De, l.Ate, AparelhoPertoMm + Medida.Epsilon)));
            for (int ate = caminho.Pavimentos.Count; ate > 0; ate--)
                if (TemAparelho(caminho.Pavimentos[ate - 1])) return ate;
            return 0;
        }
    }
}
