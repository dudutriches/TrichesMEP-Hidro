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

    /// <summary>NaoDesce é não passar da laje do pavimento analisado. NaoConferida é chegar, sem parar antes, a um pavimento sem
    /// arquitetura lida.</summary>
    public enum SituacaoDaDescida { ChegaAoFim, Para, NaoDesce, NaoConferida }

    /// <summary>Até onde os tubos de um shaft descem retos, o que os para e o que eles encontram antes disso.</summary>
    public sealed class DescidaReta
    {
        private const double AparelhoPertoMm = 3000;

        public DescidaReta(CaminhoDaDescida caminho, SituacaoDaDescida situacao, int vencidos, string pavimento,
            ObstaculoDaDescida obstaculo, IReadOnlyList<ObstaculoDaDescida> avisos, IReadOnlyList<TuboDaDescida> tubos, int ventilacaoAte)
        {
            Caminho = caminho; Situacao = situacao; Vencidos = vencidos; Pavimento = pavimento; Obstaculo = obstaculo;
            Avisos = avisos.ToList().AsReadOnly(); Tubos = tubos.ToList().AsReadOnly(); VentilacaoAte = ventilacaoAte;
        }

        public CaminhoDaDescida Caminho { get; }
        public SituacaoDaDescida Situacao { get; }
        public bool ChegaAoFim => Situacao == SituacaoDaDescida.ChegaAoFim;
        /// <summary>Quantas barreiras os tubos cruzam: a laje do analisado e cada pavimento do caminho.</summary>
        public int Vencidos { get; }
        /// <summary>O pavimento em que a prumada para ou o primeiro sem arquitetura lida. Nulo em quem chega e em quem não desce.</summary>
        public string Pavimento { get; }
        /// <summary>O que a para. Nulo em quem chega e em quem não foi conferido.</summary>
        public ObstaculoDaDescida Obstaculo { get; }
        /// <summary>Do que ela cruzou, na ordem do motivo e, em cada um, de cima para baixo.</summary>
        public IReadOnlyList<ObstaculoDaDescida> Avisos { get; }
        /// <summary>Os conferidos. A ventilação sem aparelho por perto fica de fora.</summary>
        public IReadOnlyList<TuboDaDescida> Tubos { get; }
        /// <summary>Quantos pavimentos do caminho a ventilação acompanha. Zero sem aparelho por perto.</summary>
        public int VentilacaoAte { get; }

        /// <summary>A descida dos tubos nesta posição.</summary>
        public static DescidaReta Conferir(LocalDeShaft shaft, IReadOnlyList<TuboDaDescida> tubos, CaminhoDaDescida caminho)
        {
            int ventilacaoAte = PavimentosComVentilacao(shaft, caminho);
            List<TuboDaDescida> naConta = tubos.Where(t => ventilacaoAte > 0 || t.Rede != RedeDaPrumada.Ventilacao).ToList();
            var avisos = new List<ObstaculoDaDescida>();
            DescidaReta Resultado(SituacaoDaDescida situacao, int vencidos, string pavimento, ObstaculoDaDescida obstaculo) =>
                new DescidaReta(caminho, situacao, vencidos, pavimento, obstaculo, avisos.OrderBy(a => a.Motivo).ToList(), naConta,
                    ventilacaoAte);

            IReadOnlyList<BarreiraDaDescida> barreiras = BarreiraDaDescida.De(caminho, shaft);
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

        private static bool ForaDaLaje(LocalDeShaft shaft, PavimentoLido pavimento) =>
            pavimento.LajesDoPiso.Count > 0 && !pavimento.SobreOPiso(
                shaft.Recuado(GeradorDeCandidatos.RecuoDeContatoMm, GeradorDeCandidatos.RecuoDeContatoMm), aberturaConta: true);

        /// <summary>Até o mais baixo do caminho com aparelho a até 3 m do shaft. A bancada e o vidro de box não são aparelhos.</summary>
        private static int PavimentosComVentilacao(LocalDeShaft shaft, CaminhoDaDescida caminho)
        {
            var lados = new RegiaoEmPlanta(shaft.Retangulo).Lados.ToList();
            bool TemAparelho(PavimentoDaDescida pavimento) => pavimento.Pecas.Any(p => !(p.Tipo is TipoDePeca.Bancada or TipoDePeca.Box) &&
                lados.Any(l => p.Corpo.Cobre(l.De, l.Ate, AparelhoPertoMm + Medida.Epsilon)));
            for (int ate = caminho.Pavimentos.Count; ate > 0; ate--)
                if (TemAparelho(caminho.Pavimentos[ate - 1])) return ate;
            return 0;
        }
    }
}
