using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>As reservas de transição que já estão no modelo, com o desvio de cada origem até onde elas estão agora.</summary>
    internal sealed class ReservasProntas
    {
        private readonly CaminhoDaDescida _caminho;
        private readonly Dictionary<ShaftExistente, int> _niveis = new();

        /// <param name="retomar">Leva a linha ao lugar do tipo de onde sai a reserva, no pavimento deste índice. Nulo quando as linhas são
        /// fixas.</param>
        internal ReservasProntas(IReadOnlyList<LocalAnalisado> linhas, IReadOnlyList<Aparelho> aparelhos, CaminhoDaDescida caminho,
            IReadOnlyList<IReadOnlyList<ShaftExistente>> existentes, double? peDireitoMm, double? declividade, double curvaMm,
            RodadaDeTransicoes rodada, CancellationToken cancelar,
            Func<LocalAnalisado, IReadOnlyList<Ponto>, int, LocalAnalisado> retomar = null)
        {
            Faltam = linhas;
            if (caminho == null) return;
            _caminho = caminho;
            for (int i = 0; i < existentes.Count; i++)
                foreach (var shaft in existentes[i]) _niveis[shaft] = i;
            rodada.Continuacoes = _niveis.Where(n => n.Key.Atende(caminho.Analisado.Pavimento.NivelMm, 2)).Select(n => (n.Value, n.Key)).ToList();
            var inseridas = new ShaftsInseridos(_niveis.Keys, aparelhos, caminho.Analisado.Pavimento, 1, Array.Empty<LugaresDoAparelho>());
            Avisos = inseridas.Avisos;
            var origens = OrigensDe(inseridas, linhas, aparelhos, retomar);
            var alturas = new AlturasInformadas(peDireitoMm, null, false, false);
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
                var analisado = NoLugar(shaft, daReserva, pedido, local, rodada.NoNivel(i, restante, alturas, curvaMm), cancelar);
                if (!analisado.Descida.ChegaAoFim || analisado.Descida.DeFora.Count > 0)
                    Avisos.Add(TextoDosInseridos.ParaAntes(shaft.Codigo, analisado.Descida));
                Opcoes.Add(new OpcaoDeTransicao(daReserva, i, analisado.ComoInserido(shaft.Codigo), pedido.Prumadas, curvaMm));
            }
            Faltam = linhas.Except(Opcoes.SelectMany(o => o.Origens)).ToList();
            rodada.Prontas = Opcoes;
        }

        internal List<string> Avisos { get; } = new();
        internal List<OpcaoDeTransicao> Opcoes { get; } = new();
        /// <summary>As linhas sem as origens que já têm a transição.</summary>
        internal IReadOnlyList<LocalAnalisado> Faltam { get; }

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

        private LocalAnalisado NoLugar(ShaftExistente shaft, List<LocalAnalisado> origens, PedidoDeAnalise pedido, LocalDeShaft local,
            GradesDaTransicao grades, CancellationToken cancelar)
        {
            var descida = DescidaReta.NoModelo(local, AnaliseDeShafts.TubosDaDescida(pedido.Prumadas), local.Centro, pedido.Descida);
            string motivo;
            try
            {
                var resultado = DesviosCalculados.AteOShaft(pedido, local, descida, grades, cancelar);
                if (resultado.Locais.Count > 0) return resultado.Locais[0];
                motivo = TextoDeShafts.DoMotivo(resultado.Descartados[0]);
            }
            catch (InvalidOperationException recusa)
            {
                motivo = recusa.Message;
            }
            // Sem rota, a reserva continua no conjunto: o lugar e a descida dela são obstáculo para as outras.
            Avisos.Add(TextoDosInseridos.SemRota(shaft, TextoDaDescida.Lista(origens.Select(o => o.Lugar.Nome)), motivo));
            return new LocalAnalisado(local, new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, null, Array.Empty<string>()),
                Array.Empty<Rota>(), null, Array.Empty<string>(), 0, descida);
        }
    }
}
