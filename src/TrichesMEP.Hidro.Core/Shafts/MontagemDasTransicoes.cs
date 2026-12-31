using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    // A grade já escolheu as reservas compatíveis. Só as vencedoras pagam pela montagem contínua.
    internal static class MontagemDasTransicoes
    {
        // Quanto um desvio pode crescer em planta para ganhar uma montagem.
        private const double AcrescimoMm = 1000;

        internal static IReadOnlyList<OpcaoDeTransicao> Refinar(IReadOnlyList<OpcaoDeTransicao> escolhidas,
            List<LocalAnalisado> linhas, double? peDireito, double curva, RodadaDeTransicoes rodada,
            List<string> avisos, CancellationToken cancelar, bool fixarPartida = false, ReservaNaLaje revisao = null,
            Action<int, int> vincular = null, IProgress<double> progresso = null, IReadOnlyList<OpcaoDeTransicao> opcoes = null)
        {
            var resultado = escolhidas.ToArray();
            var retas = PlanejamentoDeShafts.DescidasRetas(linhas);
            var informadas = new AlturasInformadas(peDireito, null, false, false);
            var niveis = new AlturasDoPavimento[resultado.Length];
            var faltam = new Queue<int>(Enumerable.Range(0, resultado.Length).Where(n => !escolhidas[n].SemRota));
            var definidas = new HashSet<int>(Enumerable.Range(0, resultado.Length).Except(faltam));
            var barradas = new HashSet<(int Origem, int Vizinha)>();
            while (faltam.Count > 0)
            {
                cancelar.ThrowIfCancellationRequested();
                int n = faltam.Dequeue();
                progresso?.Report(0.5 * definidas.Count / resultado.Length);
                var anterior = escolhidas[n];
                AlturasDoPavimento alturas = null;
                // O traçado de quem ainda vai montar muda, e as bolsas dele não estão no lugar: por enquanto, basta não cruzar o tubo.
                bool Compativel(OpcaoDeTransicao candidata) => !retas.Any(candidata.AtingeVertical) &&
                    SemChoque(candidata, n, resultado, definidas, barradas);
                OpcaoDeTransicao nova = null;
                foreach (var opcao in OutrasOpcoes(anterior, opcoes).Prepend(anterior))
                {
                    bool Serve(OpcaoDeTransicao o) => Compativel(o) &&
                        (opcao == anterior || o.PercursoMm <= anterior.PercursoMm + AcrescimoMm);
                    if (opcao != anterior && !Serve(opcao)) continue;
                    alturas = rodada.NoNivel(opcao.Indice, opcao.Local.Descida.Caminho, informadas, curva).Alturas;
                    nova = MenorRebaixo(opcao, alturas, curva, cancelar, Serve, fixarPartida);
                    if (nova != null) break;
                }
                // Só depois de esgotar os lugares, tente outra profundidade na chegada original.
                if (nova == null && !anterior.NoModelo && !anterior.Local.Local.DoUsuario)
                {
                    alturas = rodada.NoNivel(anterior.Indice, anterior.Local.Descida.Caminho, informadas, curva).Alturas;
                    nova = Tentar(anterior, alturas, curva, cancelar, Compativel, fixarPartida, naFace: true);
                }
                var (antes, depois) = (resultado[n].Origens[0], (nova ?? anterior).Origens[0]);
                if (antes != depois) linhas[linhas.IndexOf(antes)] = depois;
                niveis[n] = nova == null ? null : alturas;
                resultado[n] = nova ?? anterior;
                // Sem montagem, o traçado inicial fica. Quem montou encostado nele procura outra.
                if (nova == null) foreach (int i in definidas.Where(i => niveis[i] != null && resultado[i].EncostaEm(anterior))) faltam.Enqueue(i);
                definidas.Add(n);
                RetomarBarradas(faltam, barradas, niveis);
            }
            AvisarIniciais(escolhidas.Where((o, n) => niveis[n] == null && !o.SemRota).ToList(), avisos);
            if (revisao != null && !fixarPartida)
            {
                revisao.Rever(resultado, niveis, linhas, retas, curva, avisos, cancelar, vincular, progresso);
                revisao.Compatibilizar(resultado, niveis, linhas, retas, curva, cancelar, escolhidas);
            }
            for (int n = 0; n < resultado.Length; n++)
            {
                if (niveis[n] == null) continue;
                var anterior = escolhidas[n];
                var nova = resultado[n];
                // A mesma grade pode ganhar outra montagem se mudou um vizinho. Reuse só depois da conferência.
                if (rodada.MontagensAnteriores != null &&
                    rodada.MontagensAnteriores.TryGetValue(anterior.Local, out var pronta) && MesmoTracado(pronta, nova.Local))
                    nova = new OpcaoDeTransicao(nova.Origens, nova.Indice, pronta, nova.Prumadas, curva);
                rodada.Montagens[anterior.Local] = nova.Local;
                resultado[n] = nova;
            }
            AvisarPassagens(resultado, avisos);
            return resultado;
        }

        // Com todas definidas, tente de novo só quem perdeu a passagem para um traçado inicial que mudou.
        private static void RetomarBarradas(Queue<int> faltam, HashSet<(int Origem, int Vizinha)> barradas,
            AlturasDoPavimento[] niveis)
        {
            if (faltam.Count > 0 || barradas.Count == 0) return;
            foreach (int i in barradas.Where(b => niveis[b.Origem] == null && niveis[b.Vizinha] != null)
                .Select(b => b.Origem).Distinct()) faltam.Enqueue(i);
            barradas.Clear();
        }

        private static bool SemChoque(OpcaoDeTransicao candidata, int n, OpcaoDeTransicao[] resultado,
            HashSet<int> definidas, HashSet<(int Origem, int Vizinha)> barradas)
        {
            for (int i = 0; i < resultado.Length; i++)
            {
                if (i == n) continue;
                if (definidas.Contains(i))
                {
                    if (candidata.EncostaEm(resultado[i])) return false;
                }
                else if (candidata.IncompativelCom(resultado[i]))
                {
                    barradas.Add((n, i));
                    return false;
                }
            }
            return true;
        }

        // O plano já calculou estas rotas para a mesma origem. Sem montagem na escolhida, tente as que não baixam mais o forro. A que
        // está no modelo não troca de lugar.
        private static IEnumerable<OpcaoDeTransicao> OutrasOpcoes(OpcaoDeTransicao escolhida, IReadOnlyList<OpcaoDeTransicao> opcoes) =>
            ((escolhida.NoModelo ? null : opcoes) ?? Array.Empty<OpcaoDeTransicao>()).Where(o => o != escolhida && o.Origens.SequenceEqual(escolhida.Origens) &&
                !o.Simulacao.TemInterferenciaInterna && o.RebaixoMm <= escolhida.RebaixoMm)
                .OrderBy(o => o.RebaixoMm).ThenBy(o => o.Alertas).ThenBy(o => o.Antecipada).ThenBy(o => o.PercursoMm);

        internal static void AvisarIniciais(IReadOnlyCollection<OpcaoDeTransicao> mantidas, List<string> avisos)
        {
            if (mantidas.Count > 0)
                avisos.Add("Conferir bolsas e ângulos no traçado inicial de " +
                    TextoDaDescida.Lista(mantidas.SelectMany(o => o.Origens).Select(l => l.Lugar.Nome)) + ".");
        }

        internal static void AvisarPassagens(IEnumerable<OpcaoDeTransicao> resultado, List<string> avisos)
        {
            var passagens = resultado.SelectMany(PosicoesNaLaje.Passagens).Distinct().ToList();
            if (passagens.Count > 0)
                avisos.Add("A seção reservada aos tubos ainda encontra material em " +
                    TextoDaDescida.Lista(passagens) + ". Confira as passagens em corte.");
        }

        internal static bool MesmoTracado(LocalAnalisado a, LocalAnalisado b) =>
            a.Simulacao != null && b.Simulacao != null &&
            a.Descida.Tubos.Select(t => (t.Rede, t.DnMm, t.ExternoMm))
                .SequenceEqual(b.Descida.Tubos.Select(t => (t.Rede, t.DnMm, t.ExternoMm))) &&
            MesmosPontos(a.Descida.Tubos.Select(t => t.Centro), b.Descida.Tubos.Select(t => t.Centro)) &&
            a.Simulacao.Eixos.Count == b.Simulacao.Eixos.Count &&
            a.Simulacao.Eixos.Zip(b.Simulacao.Eixos, (x, y) => MesmosPontos(x.Pontos, y.Pontos)).All(igual => igual);

        // A mesma posição, refeita por outro caminho da conta, difere na última casa: até o Epsilon é o mesmo ponto.
        internal static bool MesmosPontos(IEnumerable<Ponto> a, IEnumerable<Ponto> b) =>
            a.Count() == b.Count() && a.Zip(b, (p, q) => Medida.Comprimento(p, q) <= Medida.Epsilon).All(perto => perto);

        private static IEnumerable<DescidaReta> Filas(LocalAnalisado local, PavimentoLido piso, bool partida, bool fixa = false, bool afastar = false, bool naFace = false, bool nasPontas = false)
        {
            var antes = local.Descida;
            // O shaft do modelo não muda de lugar. Os tubos dentro dele não estão no modelo, e a fila ainda pode mudar.
            if (fixa || local.Local.DoUsuario)
            {
                if (PassagemComercial.CabeNaFila(local.Local, antes.Tubos)) yield return antes;
                yield break;
            }
            // O retângulo da linha é o proposto. O shaft que já está nele pode ter sido deslocado, e a fila nova também fica dentro dele.
            var inserido = local.Verificacao.SoPeloLugar?.Comporta(antes.Tubos) == true ? local.Verificacao.SoPeloLugar : null;
            // Só deslize a fila até a extremidade se todas as bolsas ficarem livres das nervuras.
            int limite = nasPontas ? 0 : PosicoesNaLaje.Interferencias(antes.Tubos, piso, partida);
            var filas = PosicoesNaLaje.Opcoes(local.Local, antes.Tubos, piso, partida, nasPontas);
            if (naFace) filas = PosicoesNaLaje.NaFace(local.Local, filas, piso);
            if (afastar) filas = PosicoesNaLaje.AfastarDaParede(local.Local, antes.Tubos).Concat(filas);
            foreach (var fila in filas)
            {
                if (!PassagemComercial.CabeNaFila(local.Local, fila) || inserido?.Comporta(fila) == false ||
                    PosicoesNaLaje.Interferencias(fila, piso, partida) > limite) continue;
                if (fila == antes.Tubos) { yield return antes; continue; }
                var nova = DescidaReta.Conferir(local.Local, fila, antes.Caminho);
                if (nova.Situacao == antes.Situacao && nova.Vencidos == antes.Vencidos && nova.DeFora.Count == 0 &&
                    nova.Avisos.Count <= antes.Avisos.Count && nova.VentilacaoAte == antes.VentilacaoAte)
                    yield return nova;
            }
        }

        /// <summary>O desvio ficou sem montagem só porque o shaft do modelo ocupa parte do lugar proposto: com a fila livre no lugar
        /// inteiro, ela existe e não atinge as descidas retas nem as outras do plano.</summary>
        internal static bool SoOShaftImpede(OpcaoDeTransicao semMontagem, IReadOnlyList<OpcaoDeTransicao> plano,
            IReadOnlyList<LocalAnalisado> retas, AlturasDoPavimento alturas, double curva, CancellationToken cancelar)
        {
            var origem = semMontagem.Origens[0];
            if (semMontagem.Origens.Count > 1 || origem.Verificacao.SoPeloLugar == null) return false;
            var livre = origem.ComoInserido(origem.Verificacao.JaInserido);
            var piso = semMontagem.Local.Descida.Caminho.Analisado.Pavimento;
            // Se o shaft não tirou nenhuma fila, a busca seria a mesma que já falhou.
            return Filas(livre, piso, true).Count() > Filas(origem, piso, true).Count() &&
                Tentar(semMontagem, alturas, curva, cancelar, nova => !retas.Any(nova.AtingeVertical) &&
                    !plano.Any(o => o != semMontagem && nova.IncompativelCom(o)), false, livre) != null;
        }

        /// <summary>A montagem que o plano mostrou, conferida com a leitura de agora. Nula quando ela não cabe mais.</summary>
        /// <param name="lugar">A mesma reserva, verificada na leitura de agora.</param>
        internal static OpcaoDeTransicao Repetir(OpcaoDeTransicao doPlano, LocalAnalisado lugar, IReadOnlyList<PrumadaDeEntrada> prumadas,
            AlturasDoPavimento alturas, double curva, CancellationToken cancelar)
        {
            var antes = doPlano.Local;
            var descida = DescidaReta.Conferir(lugar.Local, antes.Descida.Tubos, lugar.Descida.Caminho);
            if (!descida.ChegaAoFim || descida.DeFora.Count > 0) return null;
            var linha = new LocalAnalisado(lugar.Local, lugar.Verificacao, antes.Trecho1, null, Array.Empty<FatoDoShaft>(), 0, descida)
                { Simulacao = antes.Simulacao };
            return Tentar(new OpcaoDeTransicao(doPlano.Origens, doPlano.Indice, linha, prumadas, curva), alturas, curva, cancelar, _ => true,
                fixarPartida: true, recuoExtraEmDn: antes.RecuoExtraEmDn, repetir: true);
        }

        /// <summary>Entre as montagens simples que servem, a primeira que não baixa o forro. Sem ela, a que baixa menos e, no empate,
        /// a que o plano já mostra. O contorno desta opção só é tentado quando nenhuma montagem simples serve, mesmo que baixasse
        /// menos.</summary>
        internal static OpcaoDeTransicao MenorRebaixo(OpcaoDeTransicao opcao, AlturasDoPavimento alturas, double curva,
            CancellationToken cancelar, Func<OpcaoDeTransicao, bool> compativel, bool fixarPartida)
        {
            OpcaoDeTransicao menor = null;
            var contornos = new List<Func<OpcaoDeTransicao>>();
            return Tentar(opcao, alturas, curva, cancelar, SemBaixar, fixarPartida, adiarContornos: contornos) ?? menor ??
                contornos.FirstOrDefault()?.Invoke() ?? menor ??
                (opcao.NoModelo && !opcao.Local.Local.DoUsuario
                    ? Tentar(opcao, alturas, curva, cancelar, compativel, fixarPartida, naFace: true) : null) ?? Pontas();

            // Se o pluvial impede a curva de partida, deslize a fila inteira até as extremidades da reserva.
            OpcaoDeTransicao Pontas()
            {
                if (fixarPartida || opcao.Origens.Count != 1 || opcao.Origens[0].Local.DoUsuario ||
                    !opcao.Origens[0].Descida.Tubos.Any(t => t.Rede == RedeDaPrumada.Pluvial)) return null;
                var simples = Tentar(opcao, alturas, curva, cancelar, SemBaixar, false, nasPontas: true) ?? menor;
                // Com duas ou mais curvas lado a lado pode faltar espaço também na chegada.
                if (simples != null || opcao.Simulacao.Eixos.Count < 2 || opcao.Local.Local.DoUsuario) return simples;
                return Tentar(opcao, alturas, curva, cancelar, SemBaixar, false, naFace: true, nasPontas: true) ?? menor;
            }

            bool SemBaixar(OpcaoDeTransicao nova)
            {
                // No empate fica a montagem que o plano já mostra: refinar de novo não troca a rota por outra que baixa o mesmo. Entre
                // duas que a repetem vale a primeira, porque elas ainda diferem na fila dos tubos sem desvio.
                bool repete = menor?.RebaixoMm == nova.RebaixoMm && !MesmoTracado(menor.Local, opcao.Local) &&
                    MesmoTracado(nova.Local, opcao.Local);
                if (menor?.RebaixoMm <= nova.RebaixoMm && !repete || !compativel(nova)) return false;
                menor = nova;
                return nova.RebaixoMm <= 0;
            }
        }

        internal static OpcaoDeTransicao Tentar(OpcaoDeTransicao anterior, AlturasDoPavimento alturas,
            double curva, CancellationToken cancelar, Func<OpcaoDeTransicao, bool> compativel, bool fixarPartida,
            LocalAnalisado novaPartida = null, int recuoExtraEmDn = 0, bool compatibilizar = false,
            List<Func<OpcaoDeTransicao>> adiarContornos = null, bool repetir = false, bool naFace = false, bool nasPontas = false)
        {
            var local = anterior.Local;
            var caminho = local.Descida.Caminho;
            var piso = caminho.Analisado.Pavimento;
            var eixos = anterior.Simulacao.Eixos;
            if (eixos.Count == 0 || eixos.Count != local.Trecho1.Count || local.Trecho2 != null ||
                anterior.SemLugarParaAsBolsas) return null;
            var semTubo = ShaftExistente.SemTubo(caminho.AreasSemTubo, caminho.Existentes, novaPartida == null
                ? anterior.Prumadas.Select(p => p.Ponto) : TubosDaTransicao.NoAndar(novaPartida.Descida, anterior.Indice).Select(t => t.Centro));
            var dados = eixos.Select(e => new ObstaculosDoTubo(piso, alturas, semTubo,
                e.Prumada.DiametroExternoDoDesvioMm, curva, 0)).ToArray();
            var testes = dados.Select((d, i) => new PassagemComercial(anterior, i, d) { Repetir = repetir }).ToArray();
            var origem = novaPartida ?? anterior.Origens[0];
            var partidas = Filas(origem, piso, true, fixarPartida || anterior.Origens.Count > 1, nasPontas: nasPontas);
            // Na segunda passagem tente primeiro afastar a fila da parede. A reabertura repete a mesma busca.
            bool fixa = repetir || recuoExtraEmDn > 0 && !compatibilizar;
            var saidas = Filas(local, piso, false, fixa, compatibilizar, naFace).Select(s => (Descida: s,
                Custo: PosicoesNaLaje.Interferencias(s.Tubos, piso, false))).ToArray();
            var pares = from partida in partidas
                        let custo = PosicoesNaLaje.Interferencias(partida.Tubos, piso, true)
                        let continuam = TubosDaTransicao.NoAndar(partida, anterior.Indice).ToArray()
                        let ativas = PosicoesNaLaje.Interferencias(continuam, piso, true)
                        from saida in saidas
                        orderby custo + saida.Custo, ativas
                        select (partida, chegada: saida.Descida);
            int limite = compatibilizar ? (novaPartida == null ? 8 : 4) : int.MaxValue;
            var filas = pares.Take(limite).ToArray();
            // Os contornos têm as próprias tentativas. As simples não podem gastar o saldo deles.
            var simples = Enumerable.Repeat(96, filas.Length).ToArray();
            var contornos = simples.ToArray();
            return PriorizarSimples(eixos, Buscar, adiarContornos);

            OpcaoDeTransicao Buscar(int primeiroContorno)
            {
                var restantes = primeiroContorno < 0 ? simples : contornos;
                for (int i = 0; i < filas.Length; i++)
                {
                    cancelar.ThrowIfCancellationRequested();
                    if (restantes[i] <= 0) continue;
                    var nova = Experimentar(filas[i], primeiroContorno, ref restantes[i]);
                    if (nova != null) return nova;
                }
                return null;
            }

            OpcaoDeTransicao Experimentar((DescidaReta partida, DescidaReta chegada) par, int primeiroContorno, ref int saldo)
            {
                var origens = par.partida == anterior.Origens[0].Descida ? anterior.Origens : new[] { origem.ComDescida(par.partida) };
                var fila = origens.SelectMany(o => TubosDaTransicao.NoAndar(o.Descida, anterior.Indice)).ToArray();
                var entradas = fila.Zip(anterior.Prumadas, (t, p) => new PrumadaDeEntrada(p.Nome, t.Rede, t.Centro,
                    t.DnMm, t.ExternoMm, p.DeclividadePercentual)).ToArray();
                var prumadas = entradas.Where(p => p.TemRota).ToArray();
                var destinos = par.chegada.Tubos.Where(t => t.Rede != RedeDaPrumada.Pluvial &&
                    t.Rede != RedeDaPrumada.Ventilacao).ToArray();
                var rotas = Montar(local.Local, prumadas, destinos, piso, testes, curva, fila, par.chegada.Tubos,
                    cancelar, recuoExtraEmDn, primeiroContorno, ref saldo);
                if (rotas == null) return null;
                // Sem o aviso da partida: PassagemComercial.Conferir só aprova o trecho que tem a folga desde a prumada.
                var final = LocalEmAnalise.Fechar(local.Local, local.Verificacao, rotas, null, 0, par.chegada);
                final.RecuoExtraEmDn = recuoExtraEmDn;
                final.Simulacao = SimulacaoDoDesvio.De(final, entradas, curva);
                var nova = new OpcaoDeTransicao(origens, anterior.Indice, final, entradas, curva);
                return !nova.Simulacao.ComConflito && nova.RebaixoMm <= anterior.RebaixoMm && compativel(nova) ? nova : null;
            }
        }

        // Só passe aos contornos depois de esgotar as combinações simples de todos os eixos e filas.
        private static OpcaoDeTransicao PriorizarSimples(IReadOnlyList<EixoDoDesvio> eixos, Func<int, OpcaoDeTransicao> buscar,
            List<Func<OpcaoDeTransicao>> adiar)
        {
            var simples = buscar(-1);
            if (simples != null || !eixos.Any(e => e.Pontos.Count >= 4)) return simples;
            if (adiar == null) return Contornar();
            adiar.Add(Contornar);
            return null;

            OpcaoDeTransicao Contornar()
            {
                for (int i = 0; i < eixos.Count; i++)
                {
                    if (eixos[i].Pontos.Count < 4) continue;
                    var opcao = buscar(i);
                    if (opcao != null) return opcao;
                }
                return null;
            }
        }

        private static Rota[] Montar(LocalDeShaft local, PrumadaDeEntrada[] prumadas, TuboDaDescida[] destinos,
            PavimentoLido piso, PassagemComercial[] testes, double curva, TuboDaDescida[] fila,
            IReadOnlyList<TuboDaDescida> chegada, CancellationToken cancelar, int recuoExtraEmDn,
            int primeiroContorno, ref int saldo)
        {
            if (prumadas.Length != testes.Length || destinos.Length != testes.Length) return null;
            var rotas = new Rota[testes.Length];
            var montados = new List<EixoDoDesvio>();
            int tentativas = saldo;
            bool montou = Encaixar(0);
            saldo = tentativas;
            return montou ? rotas : null;

            bool Encaixar(int i)
            {
                if (i == testes.Length) return true;
                var p = prumadas[i];
                double recuo = testes.Length > 1 ? p.DnDoDesvioMm * (2 + testes.Length - i + recuoExtraEmDn) : 0;
                // Antes do primeiro contorno só entram simples. Depois dele ambas as opções servem.
                bool? contorno = primeiroContorno < 0 || i < primeiroContorno ? false : i == primeiroContorno ? true : (bool?)null;
                foreach (var pontos in testes[i].Opcoes(p.Ponto, destinos[i].Centro, local.Direcao, recuo, recuoExtraEmDn > 0, contorno))
                {
                    cancelar.ThrowIfCancellationRequested();
                    if (recuoExtraEmDn > 0 && pontos.Count < 4) continue;
                    if (--tentativas < 0) return false;
                    var rota = testes[i].Conferir(pontos);
                    if (rota == null) continue;
                    var notas = new List<string>();
                    var novo = new EixoDoDesvio(p, rota, destinos[i], piso, curva, notas, null, local, destinos);
                    if (notas.Count > 0 || montados.Any(outro => novo.InterfereCom(outro, true)) ||
                        PassagemComercial.InterceptaVertical(novo, fila, true) ||
                        PassagemComercial.InterceptaVertical(novo, chegada, false)) continue;
                    rotas[i] = rota;
                    montados.Add(novo);
                    if (Encaixar(i + 1)) return true;
                    montados.RemoveAt(i);
                }
                return false;
            }
        }
    }
}
