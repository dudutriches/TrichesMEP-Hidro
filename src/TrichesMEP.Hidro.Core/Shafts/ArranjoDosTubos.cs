using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Procura onde os tubos de um shaft descem mais. Eles ficam em fila, na profundidade dada, e cada um avança para a
    /// direita de 25 em 25 mm, até a sobra, nunca menos que o anterior. Cada posição é conferida uma vez; depois, as filas são
    /// comparadas.</summary>
    internal sealed class ArranjoDosTubos
    {
        internal const double FolgaMm = 10; // entre os tubos e nas pontas; no shaft justo, a que houver
        private const double PassoMm = 25;
        private const double NmPorMm = 1e6;

        private readonly IReadOnlyList<BarreiraDaDescida> _barreiras;
        private readonly int _ventilacaoAte, _naoLida; // em pavimentos; a barreira do primeiro sem arquitetura lida
        private readonly Ponto _perto;
        private readonly double _paraFrenteMm;
        private readonly List<double> _avancosMm = new List<double>();
        private readonly List<Especie> _especies = new List<Especie>();
        private readonly IReadOnlyList<Especie> _especieDoTubo; // na ordem da lista
        // O estado diz quantos tubos de cada espécie já entraram na fila, num número só, de zero a este.
        private readonly int _todosNaFila;
        private readonly Posicao[,,] _posicoes; // do próximo tubo: pelo estado, pela espécie dele e pelo avanço

        /// <param name="tubos">Os que entram no shaft, na ordem em que escolhem o lugar.</param>
        /// <param name="perto">Com a mesma descida, número de avisos e falta de folga, vale a fila mais perto daqui.</param>
        /// <param name="ventilacaoAte">Quantos pavimentos do caminho a ventilação acompanha.</param>
        /// <param name="paraFrenteMm">Do meio da profundidade até a fila.</param>
        internal ArranjoDosTubos(LocalDeShaft shaft, IReadOnlyList<TuboPedido> tubos, Ponto perto, CaminhoDaDescida caminho,
            IReadOnlyList<BarreiraDaDescida> barreiras, int ventilacaoAte, double paraFrenteMm)
        {
            _paraFrenteMm = paraFrenteMm;
            _barreiras = barreiras; _ventilacaoAte = ventilacaoAte; _perto = perto;
            _naoLida = 1 + caminho.Pavimentos.TakeWhile(p => p.Pavimento.ArquiteturaLida).Count();
            foreach (TuboPedido tubo in tubos)
            {
                if (_especies.Any(e => e.EhDe(tubo))) continue;
                var especie = new Especie(tubo, tubos, peso: _todosNaFila + 1);
                _especies.Add(especie);
                _todosNaFila += especie.Quantos * especie.Peso;
            }
            _especieDoTubo = tubos.Select(t => _especies.First(e => e.EhDe(t))).ToList();

            double livreMm = shaft.Dimensoes.LarguraMm - tubos.Sum(t => t.ExternoMm);
            double folgaMm = Math.Min(FolgaMm, livreMm / (tubos.Count + 1));
            double sobraMm = Medida.SemRuido(livreMm - folgaMm * (tubos.Count + 1));
            for (double avancoMm = 0; avancoMm < sobraMm; avancoMm += PassoMm) _avancosMm.Add(avancoMm);
            _avancosMm.Add(sobraMm);
            _posicoes = Posicoes(shaft, folgaMm);
        }

        /// <summary>O centro de cada tubo, na ordem da lista.</summary>
        internal IReadOnlyList<Ponto> Centros()
        {
            int cruzadas = _barreiras.Count;
            Custo[,] doResto = CustoDoResto(cruzadas);
            // Sem barreira a cruzar, toda fila serve.
            while (!doResto[0, 0].Passa) doResto = CustoDoResto(--cruzadas);
            return Distribuir(MaisAEsquerda(cruzadas, doResto));
        }

        private Posicao[,,] Posicoes(LocalDeShaft shaft, double folgaMm)
        {
            var posicoes = new Posicao[_todosNaFila, _especies.Count, _avancosMm.Count];
            // O mesmo lugar se repete quando a ventilação e outro tubo trocam de vez.
            var conferidas = new Dictionary<(double DaPontaMm, double ExternoMm), Posicao>();
            for (int estado = 0; estado < _todosNaFila; estado++)
            {
                double ocupadoMm = _especies.Sum(e => e.Entraram(estado) * (e.ExternoMm + folgaMm)) + folgaMm;
                for (int i = 0; i < _especies.Count; i++)
                {
                    if (!_especies[i].Falta(estado)) continue;
                    double externoMm = _especies[i].ExternoMm;
                    for (int avanco = 0; avanco < _avancosMm.Count; avanco++)
                    {
                        double daPontaMm = Medida.SemRuido(ocupadoMm + externoMm / 2 + _avancosMm[avanco]);
                        if (!conferidas.TryGetValue((daPontaMm, externoMm), out Posicao posicao))
                            conferidas[(daPontaMm, externoMm)] = posicao = Conferida(shaft, daPontaMm, externoMm);
                        posicoes[estado, i, avanco] = posicao;
                    }
                }
            }
            return posicoes;
        }

        private Posicao Conferida(LocalDeShaft shaft, double daPontaMm, double externoMm)
        {
            Ponto centro = Somar(Somar(shaft.Centro, shaft.Direcao, daPontaMm - shaft.Dimensoes.LarguraMm / 2),
                LocalDeShaft.Frente(shaft.Direcao), _paraFrenteMm);
            var custos = new List<Custo> { new Custo(0, 0, (long)Math.Round(Medida.Horizontal(centro, _perto) * NmPorMm)) };
            for (int i = 0; i < _barreiras.Count && i <= _naoLida && _barreiras[i].DoShaft == null; i++)
            {
                var (para, doTubo) = _barreiras[i].DoTubo(centro, externoMm);
                if (para != null) break;
                // Os do pavimento não lido não contam: a prumada não o venceu.
                custos.Add(i < _naoLida && doTubo.Count > 0 ? custos[i].ComAvisos(doTubo) : custos[i]);
            }
            return new Posicao(centro, daPontaMm, custos);
        }

        private Custo CustoDe(Posicao posicao, Especie especie, int cruzadas)
        {
            // A ventilação acaba no pavimento do aparelho mais baixo, com a laje dele.
            int doTubo = especie.Ventilacao ? Math.Min(cruzadas, _ventilacaoAte + 1) : cruzadas;
            return doTubo < posicao.Custos.Count ? posicao.Custos[doTubo] : Custo.NaoPassa;
        }

        /// <summary>O menor custo dos tubos que faltam, pelo estado e pelo avanço do último que entrou.</summary>
        private Custo[,] CustoDoResto(int cruzadas)
        {
            var doResto = new Custo[_todosNaFila + 1, _avancosMm.Count];
            for (int estado = _todosNaFila - 1; estado >= 0; estado--)
            {
                Custo menor = Custo.NaoPassa;
                for (int avanco = _avancosMm.Count - 1; avanco >= 0; avanco--)
                {
                    for (int i = 0; i < _especies.Count; i++)
                    {
                        if (!_especies[i].Falta(estado)) continue;
                        Custo comEle = CustoDe(_posicoes[estado, i, avanco], _especies[i], cruzadas) +
                            doResto[estado + _especies[i].Peso, avanco];
                        if (comEle.EhMenorQue(menor)) menor = comEle;
                    }
                    doResto[estado, avanco] = menor;
                }
            }
            return doResto;
        }

        /// <summary>Das filas de menor custo, as de primeiro centro mais à esquerda; dessas, as de segundo; e assim até o último. As que
        /// sobram têm os mesmos centros e só diferem em que tubo fica em cada um.</summary>
        // shortcut: uma fila por ordem das espécies, e o tempo quadruplica a cada par de tubos iguais, um deles de ventilação: 6 e 6
        // em 50 ms, 9 e 9 em 0,6 s, 11 e 11 em 10 s. Guardar por estado quando um shaft passar de 12 tubos.
        private IReadOnlyList<Fila> MaisAEsquerda(int cruzadas, Custo[,] doResto)
        {
            var filas = new List<Fila> { new Fila(0, 0, default, new (Especie, Posicao)[0]) };
            for (int entraram = 0; entraram < _especieDoTubo.Count; entraram++)
            {
                List<Fila> comMaisUm = filas.SelectMany(f => ComMaisUm(f, cruzadas, doResto)).ToList();
                double daPontaMm = comMaisUm.Min(f => f.Ultima.DaPontaMm);
                filas = comMaisUm.Where(f => f.Ultima.DaPontaMm == daPontaMm).ToList();
            }
            return filas;
        }

        /// <summary>Com mais um tubo, de cada espécie que falta, no primeiro lugar em que a fila ainda termina no menor custo.</summary>
        private IEnumerable<Fila> ComMaisUm(Fila fila, int cruzadas, Custo[,] doResto)
        {
            for (int i = 0; i < _especies.Count; i++)
            {
                if (!_especies[i].Falta(fila.Estado)) continue;
                int estado = fila.Estado + _especies[i].Peso;
                for (int avanco = fila.Avanco; avanco < _avancosMm.Count; avanco++)
                {
                    Posicao posicao = _posicoes[fila.Estado, i, avanco];
                    Custo custo = fila.Custo + CustoDe(posicao, _especies[i], cruzadas);
                    if (!(custo + doResto[estado, avanco]).Empata(doResto[0, 0])) continue;
                    yield return new Fila(estado, avanco, custo, fila.Lugares.Append((_especies[i], posicao)).ToArray());
                    break;
                }
            }
        }

        /// <summary>Na ordem da lista, cada tubo fica no lugar mais perto em que a espécie dele serve. Saem as filas em que esse lugar é
        /// de outra espécie.</summary>
        private IReadOnlyList<Ponto> Distribuir(IReadOnlyList<Fila> filas)
        {
            var escolhidas = new List<Posicao>();
            foreach (Especie especie in _especieDoTubo)
            {
                Posicao maisPerto = filas.SelectMany(f => f.Lugares).Where(l => l.Especie == especie).Select(l => l.Posicao)
                    .Except(escolhidas).OrderBy(p => Arredondada(p.DistanciaNm)).ThenBy(p => p.DaPontaMm).First();
                escolhidas.Add(maisPerto);
                filas = filas.Where(f => f.Lugares.Contains((especie, maisPerto))).ToList();
            }
            return escolhidas.Select(p => p.Centro).ToList();
        }

        /// <summary>A distância em milímetros, a 0,1 mm.</summary>
        private static double Arredondada(long nm) => Math.Round(nm / NmPorMm, 1);

        /// <summary>Tubos que a conta não distingue: os de mesmo externo, separados os de ventilação.</summary>
        private sealed class Especie
        {
            public Especie(TuboPedido tubo, IEnumerable<TuboPedido> tubos, int peso)
            {
                ExternoMm = tubo.ExternoMm; Ventilacao = tubo.Rede == RedeDaPrumada.Ventilacao;
                Quantos = tubos.Count(EhDe); Peso = peso;
            }

            public double ExternoMm { get; }
            public bool Ventilacao { get; }
            public int Quantos { get; }
            /// <summary>Quanto um tubo dela soma ao estado.</summary>
            public int Peso { get; }

            public bool EhDe(TuboPedido tubo) => tubo.ExternoMm == ExternoMm && (tubo.Rede == RedeDaPrumada.Ventilacao) == Ventilacao;
            public int Entraram(int estado) => estado / Peso % (Quantos + 1);
            public bool Falta(int estado) => Entraram(estado) < Quantos;
        }

        /// <summary>Um lugar da fila para tubos de um externo, já conferido em cada barreira.</summary>
        private sealed class Posicao
        {
            public Posicao(Ponto centro, double daPontaMm, IReadOnlyList<Custo> custos)
            {
                Centro = centro; DaPontaMm = daPontaMm; Custos = custos;
            }

            public Ponto Centro { get; }
            /// <summary>Da ponta esquerda do shaft ao centro.</summary>
            public double DaPontaMm { get; }
            public long DistanciaNm => Custos[0].DistanciaNm;
            /// <summary>O custo de cruzar zero, uma, duas barreiras, até a última que o tubo cruza.</summary>
            public IReadOnlyList<Custo> Custos { get; }
        }

        /// <summary>Menos avisos, depois menos folga faltando em micrômetros e por fim a distância em nanômetros.
        /// As somas inteiras evitam que a ordem dos tubos decida um empate.</summary>
        private readonly struct Custo
        {
            public static readonly Custo NaoPassa = new Custo(1_000_000, 0, 0); // mais avisos que os de qualquer descida

            private readonly int _avisos;
            private readonly long _faltaUm;
            public long DistanciaNm { get; }

            public Custo(int avisos, long faltaUm, long distanciaNm)
            {
                _avisos = avisos; _faltaUm = faltaUm; DistanciaNm = distanciaNm;
            }

            public Custo ComAvisos(IReadOnlyList<ObstaculoDaDescida> avisos)
            {
                long faltaUm = _faltaUm;
                foreach (var aviso in avisos)
                    if (aviso.Motivo == MotivoDaDescida.PoucaFolga)
                        faltaUm += (long)Math.Round((GradeDeRotas.FolgaDeObstaculoMm - aviso.MedidaMm.Value) * 1000);
                return new Custo(_avisos + avisos.Count, faltaUm, DistanciaNm);
            }

            public bool Passa => _avisos < NaoPassa._avisos;
            public bool EhMenorQue(Custo outro) =>
                _avisos != outro._avisos ? _avisos < outro._avisos :
                _faltaUm != outro._faltaUm ? _faltaUm < outro._faltaUm : DistanciaNm < outro.DistanciaNm;
            public bool Empata(Custo outro) =>
                _avisos == outro._avisos && _faltaUm == outro._faltaUm && Arredondada(DistanciaNm) == Arredondada(outro.DistanciaNm);
            public static Custo operator +(Custo a, Custo b) =>
                new Custo(a._avisos + b._avisos, a._faltaUm + b._faltaUm, a.DistanciaNm + b.DistanciaNm);
        }

        /// <summary>Os tubos que já entraram, da esquerda para a direita.</summary>
        private sealed class Fila
        {
            public Fila(int estado, int avanco, Custo custo, (Especie Especie, Posicao Posicao)[] lugares)
            { Estado = estado; Avanco = avanco; Custo = custo; Lugares = lugares; }

            public int Estado { get; }
            public int Avanco { get; }
            public Custo Custo { get; }
            public (Especie Especie, Posicao Posicao)[] Lugares { get; }
            public Posicao Ultima => Lugares[Lugares.Length - 1].Posicao;
        }
    }
}
