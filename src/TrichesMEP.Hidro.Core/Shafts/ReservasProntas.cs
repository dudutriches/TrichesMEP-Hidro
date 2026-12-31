using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>As reservas de transição que já estão no modelo. O lugar, a descida e as origens de cada uma não mudam. A rota até ela é do
    /// plano, que escolhe entre as que servem ali.</summary>
    internal sealed class ReservasProntas
    {
        private readonly CaminhoDaDescida _caminho;
        private readonly Dictionary<ShaftExistente, int> _niveis = new();
        private readonly List<Reserva> _reservas = new();
        private readonly Func<int, CaminhoDaDescida, GradesDaTransicao> _grades;
        private readonly Func<OpcaoDeTransicao, AlturasDoPavimento> _alturas;
        private readonly bool _fixarPartida;
        private readonly double _curvaMm;

        /// <param name="retomar">Leva a linha ao lugar do tipo de onde sai a reserva, no pavimento deste índice. Nulo quando as linhas são
        /// fixas.</param>
        internal ReservasProntas(IReadOnlyList<LocalAnalisado> linhas, IReadOnlyList<Aparelho> aparelhos, CaminhoDaDescida caminho,
            IReadOnlyList<IReadOnlyList<ShaftExistente>> existentes, double? peDireitoMm, double? declividade, double curvaMm,
            RodadaDeTransicoes rodada, CancellationToken cancelar,
            Func<LocalAnalisado, IReadOnlyList<Ponto>, int, LocalAnalisado> retomar = null)
        {
            Faltam = linhas;
            _fixarPartida = retomar == null;
            _curvaMm = curvaMm;
            _alturas = opcao => rodada.Alturas(opcao, peDireitoMm);
            if (caminho == null) return;
            _caminho = caminho;
            for (int i = 0; i < existentes.Count; i++)
                foreach (var shaft in existentes[i]) _niveis[shaft] = i;
            rodada.Continuacoes = _niveis.Where(n => n.Key.Atende(caminho.Analisado.Pavimento.NivelMm, 2)).Select(n => (n.Value, n.Key)).ToList();
            var inseridas = new ShaftsInseridos(_niveis.Keys, aparelhos, caminho.Analisado.Pavimento, 1, Array.Empty<LugaresDoAparelho>());
            Avisos = inseridas.Avisos;
            var origens = OrigensDe(inseridas, linhas, aparelhos, retomar);
            var alturas = new AlturasInformadas(peDireitoMm, null, false, false);
            _grades = (i, restante) => rodada.NoNivel(i, restante, alturas, curvaMm);
            // Do pavimento mais baixo para cima, como a busca: as grades de um nível servem a todas as reservas dele.
            foreach (var (shaft, daReserva) in origens.OrderByDescending(p => _niveis[p.Key]).Select(p => (p.Key, p.Value)))
            {
                cancelar.ThrowIfCancellationRequested();
                int i = _niveis[shaft];
                // As grades do nível levam todos os shafts aprovados. Só o caminho até este entra no lugar dele.
                var restante = AnaliseDasTransicoes.Restante(caminho, i).ComExistentes(existentes[i]);
                var local = LocalDeShaft.De(shaft.Retangulo);
                var pedido = AnaliseDasTransicoes.Pedido(daReserva, i, restante, alturas, declividade, curvaMm,
                    existentes[i].Where(s => s != shaft).ToList(), local.Dimensoes);
                var reserva = new Reserva(shaft.Codigo, daReserva, i, pedido, local);
                if (!reserva.Descida.ChegaAoFim || reserva.Descida.DeFora.Count > 0)
                    Avisos.Add(TextoDosInseridos.ParaAntes(shaft.Codigo, reserva.Descida));
                reserva.MaisCurta = MaisCurta(reserva, _grades(i, restante), cancelar, out string motivo);
                if (reserva.MaisCurta == null)
                    Avisos.Add(TextoDosInseridos.SemRota(shaft, TextoDaDescida.Lista(daReserva.Select(o => o.Lugar.Nome)), motivo));
                _reservas.Add(reserva);
            }
            Faltam = linhas.Except(_reservas.SelectMany(r => r.Origens)).ToList();
            rodada.Prontas = _reservas.Select(r => r.SemRota).ToList();
        }

        internal List<string> Avisos { get; } = new();
        /// <summary>Cada reserva sem a rota, que é o que não muda nela, e a rota mais curta até ela. O plano fica com uma das duas ou procura
        /// outra em volta das vizinhas.</summary>
        internal IEnumerable<OpcaoDeTransicao> Opcoes => _reservas.SelectMany(r => new[] { r.SemRota, r.MaisCurta }).Where(o => o != null);
        internal IEnumerable<OpcaoDeTransicao> SemRota => _reservas.Select(r => r.SemRota);
        /// <summary>As linhas sem as origens que já têm a transição.</summary>
        internal IReadOnlyList<LocalAnalisado> Faltam { get; }

        internal bool AdmiteMontagem(OpcaoDeTransicao opcao, Func<OpcaoDeTransicao, bool> compativel, CancellationToken cancelar)
        {
            return MontagemDasTransicoes.Tentar(opcao, _alturas(opcao), _curvaMm, cancelar, compativel, _fixarPartida) != null;
        }

        /// <summary>O que não muda numa reserva do modelo.</summary>
        private sealed class Reserva
        {
            internal readonly string Codigo;
            internal readonly IReadOnlyList<LocalAnalisado> Origens;
            internal readonly int Indice;
            internal readonly PedidoDeAnalise Pedido;
            internal readonly LocalDeShaft Local;
            internal readonly DescidaReta Descida;
            /// <summary>O lugar, a descida e a prumada até ela. É obstáculo para as outras com qualquer rota, e também sem nenhuma.</summary>
            internal readonly OpcaoDeTransicao SemRota;
            /// <summary>A que ela teria sozinha no andar. Nula sem caminho nenhum.</summary>
            internal OpcaoDeTransicao MaisCurta;

            internal Reserva(string codigo, IReadOnlyList<LocalAnalisado> origens, int indice, PedidoDeAnalise pedido, LocalDeShaft local)
            {
                (Codigo, Origens, Indice, Pedido, Local) = (codigo, origens, indice, pedido, local);
                Descida = DescidaReta.NoModelo(local, AnaliseDeShafts.TubosDaDescida(pedido.Prumadas), local.Centro, pedido.Descida);
                SemRota = Com(new LocalAnalisado(local, new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, null, Array.Empty<string>()),
                    Array.Empty<Rota>(), null, Array.Empty<string>(), 0, Descida));
            }

            internal OpcaoDeTransicao Com(LocalAnalisado rota) =>
                new OpcaoDeTransicao(Origens, Indice, rota.ComoInserido(Codigo), Pedido.Prumadas, Pedido.DescidaDaCurvaMm);
        }

        private static OpcaoDeTransicao MaisCurta(Reserva reserva, GradesDaTransicao grades, CancellationToken cancelar, out string motivo)
        {
            motivo = null;
            try
            {
                var resultado = DesviosCalculados.AteOShaft(reserva.Pedido, reserva.Local, reserva.Descida, grades, cancelar);
                if (resultado.Locais.Count > 0) return reserva.Com(resultado.Locais[0]);
                motivo = TextoDeShafts.DoMotivo(resultado.Descartados[0]);
            }
            catch (InvalidOperationException recusa)
            {
                motivo = recusa.Message;
            }
            return null;
        }

        /// <summary>Outra rota até o mesmo lugar, em volta do que o plano escolheu. Nula quando nenhuma serve.</summary>
        /// <param name="outras">As opções das outras origens.</param>
        internal OpcaoDeTransicao EmVolta(OpcaoDeTransicao pronta, IReadOnlyList<OpcaoDeTransicao> outras, IReadOnlyList<LocalAnalisado> retas,
            CancellationToken cancelar)
        {
            var reserva = _reservas.Single(r => r.Origens[0] == pronta.Origens[0]);
            if (reserva.MaisCurta == null) return null;
            bool Livre(LocalAnalisado local)
            {
                var opcao = reserva.Com(local);
                return !retas.Any(opcao.AtingeVertical) && !outras.Any(opcao.IncompativelCom);
            }
            if (Serve(reserva.MaisCurta)) return reserva.MaisCurta;
            var grades = _grades(reserva.Indice, reserva.Pedido.Descida)
                .EmVolta(BuscaDasPendentes.TubosNoAndar(reserva.Indice, outras, retas));
            var rota = MaisCurta(reserva, grades, cancelar, out _) ?? reserva.MaisCurta;
            if (Serve(rota)) return rota;
            return rota.Simulacao.TemInterferenciaInterna &&
                VoltaNoOutroTubo.Tracar(new[] { rota.Local }, reserva.Pedido, grades, Livre, cancelar) is LocalAnalisado volta
                    ? reserva.Com(volta) : null;

            bool Serve(OpcaoDeTransicao o) => o.Simulacao.Monta(o.Local) && Livre(o.Local);
        }

        /// <summary>A reserva pode ter saído do refinamento, com as curvas comerciais. Quando a rota da grade até ela não serve ou baixa o
        /// forro, vale a montagem que resolve. Sem nenhuma que sirva, fica a mais curta, e o plano diz com quem ela cruza.</summary>
        /// <param name="linhas">A dos tubos que mudam de posição dentro do shaft do tipo é trocada.</param>
        internal PlanoDeTransicoes Concluir(PlanoDeTransicoes escolhido, List<LocalAnalisado> linhas, CancellationToken cancelar)
        {
            var plano = escolhido.Escolhidas.ToArray();
            var retas = PlanejamentoDeShafts.DescidasRetas(linhas);
            foreach (var reserva in _reservas.Where(r => r.MaisCurta != null))
            {
                cancelar.ThrowIfCancellationRequested();
                int n = Array.FindIndex(plano, o => o.NoModelo && o.Origens[0] == reserva.Origens[0]);
                var atual = plano[n];
                if (!atual.SemRota && atual.RebaixoMm <= 0) continue;
                var montada = MontagemDasTransicoes.MenorRebaixo(atual.SemRota ? reserva.MaisCurta : atual,
                    _grades(reserva.Indice, reserva.Pedido.Descida).Alturas, reserva.Pedido.DescidaDaCurvaMm, cancelar,
                    o => (atual.SemRota || o.RebaixoMm < atual.RebaixoMm) && !retas.Any(o.AtingeVertical) &&
                        !plano.Any(outra => outra != atual && o.IncompativelCom(outra)), _fixarPartida);
                plano[n] = montada ?? (atual.SemRota ? reserva.MaisCurta : atual);
                if (montada != null && montada.Origens[0] != reserva.Origens[0])
                    linhas[linhas.IndexOf(reserva.Origens[0])] = montada.Origens[0];
            }
            return new PlanoDeTransicoes(linhas, plano, Array.Empty<string>());
        }

        // Uma reserva pode atender várias origens. A origem de um grupo está pronta mesmo quando só parte dele foi inserida.
        private Dictionary<ShaftExistente, List<LocalAnalisado>> OrigensDe(ShaftsInseridos inseridas,
            IReadOnlyList<LocalAnalisado> linhas, IReadOnlyList<Aparelho> aparelhos,
            Func<LocalAnalisado, IReadOnlyList<Ponto>, int, LocalAnalisado> retomar)
        {
            var origens = new Dictionary<ShaftExistente, List<LocalAnalisado>>();
            void SemUso(IEnumerable<ShaftExistente> shafts, string nome, DescidaReta descida) => Avisos.AddRange(shafts.Select(s =>
                TextoDosInseridos.SemUso(s, _caminho.Pavimentos[_niveis[s]].Nome, nome, descida)));

            var principais = linhas.Where(ClassificacaoDeShaft.Principal).ToList();
            foreach (var atual in principais)
            {
                var grupo = atual.Lugar.Aparelhos;
                var shafts = grupo.SelectMany(a => inseridas.De(a) ?? Array.Empty<ShaftExistente>()).Distinct().ToList();
                var linha = atual;
                if (retomar != null && shafts.Count > 0 && inseridas.Partida(shafts[0], grupo) is IReadOnlyList<Ponto> partida)
                    linha = retomar(atual, partida, _niveis[shafts[0]]);
                if (linha != atual)
                    Avisos.Add(RevisaoDoTipo.Descrever(atual, linha, "chegar à reserva " + TextoDosInseridos.Codigo(shafts[0].Codigo)));
                var shaft = TubosDaTransicao.DoTipo(linha) ? shafts.FirstOrDefault(s => _niveis[s] < linha.Descida.Vencidos) : null;
                if (shaft == null) { SemUso(shafts, linha.Lugar.Nome, linha.Descida); continue; }
                if (!origens.TryGetValue(shaft, out var daReserva)) origens.Add(shaft, daReserva = new List<LocalAnalisado>());
                daReserva.Add(linha);
                var parte = linha.Lugar.Aparelhos.ToLookup(a => inseridas.De(a)?.Contains(shaft) == true);
                if (parte[false].Any()) Avisos.Add(TextoDosInseridos.SoParte(shaft, parte[true], parte[false]));
            }
            foreach (var semLinha in aparelhos.Except(principais.SelectMany(l => l.Lugar.Aparelhos)))
                SemUso(inseridas.De(semLinha) ?? Array.Empty<ShaftExistente>(), semLinha.Nome, null);
            return origens;
        }
    }
}
