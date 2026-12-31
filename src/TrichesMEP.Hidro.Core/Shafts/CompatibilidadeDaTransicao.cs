using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Sem encaixe no shaft é o desvio que só não monta porque o shaft do modelo ocupa parte do lugar proposto.</summary>
    internal enum MontagemDoDesvio { Conferida, Pendente, SemEncaixe, SemEncaixeNoShaft }

    // Compara somente montagens já viáveis. Não compensa uma nova interferência com a redução de outra.
    internal sealed class CompatibilidadeDaTransicao
    {
        private readonly OpcaoDeTransicao _opcao;
        private readonly Dictionary<(bool Teto, Prisma Laje), int> _lajes = new();
        private readonly (int Reservas, int Tubos) _arquitetura;
        private readonly TravessiasDoDesvio _paredes;

        internal CompatibilidadeDaTransicao(OpcaoDeTransicao opcao)
        {
            _opcao = opcao;
            _paredes = TravessiasDoDesvio.Conferir(opcao);
            _arquitetura = ContatosDaArquitetura.Contar(opcao);
            var piso = opcao.Local.Descida.Caminho.Analisado.Pavimento;
            foreach (bool teto in new[] { true, false })
            {
                var tubos = Tubos(opcao, teto);
                foreach (var laje in teto ? piso.LajesDoTeto : piso.LajesDoPiso)
                {
                    if (laje.Categoria != CategoriaDoPrisma.Laje) continue;
                    int quantidade = tubos.Count(t => Toca(laje, t));
                    if (quantidade > 0) _lajes.Add((teto, laje), quantidade);
                }
            }
        }

        private static bool Toca(Prisma laje, TuboDaDescida t) => laje.Regiao.Cobre(t.Centro, PosicoesNaLaje.RaioDaBolsaMm(t));

        private static IReadOnlyList<TuboDaDescida> Tubos(OpcaoDeTransicao o, bool teto) => teto
            ? o.Origens.SelectMany(a => TubosDaTransicao.NoAndar(a.Descida, o.Indice)).ToArray()
            : o.Local.Descida.Tubos;

        internal bool ReverReserva => _arquitetura != (0, 0) ||
            _lajes.Keys.Any(p => p.Teto && p.Laje.Regiao.Furos.Count == 0);

        internal bool ReverFila => _arquitetura != (0, 0) || _paredes.Travessias > 0 || _paredes.SemFolga > 0 ||
            _lajes.Count > 0;

        internal int CurvasEmParede => _paredes.CurvasEmParede;

        internal bool Melhora(CompatibilidadeDaTransicao antes)
        {
            if (_lajes.Any(p => !antes._lajes.TryGetValue(p.Key, out int n) || p.Value > n) ||
                _arquitetura.Tubos > antes._arquitetura.Tubos || _arquitetura.Reservas > antes._arquitetura.Reservas)
                return false;
            var a = antes._paredes;
            var b = _paredes;
            if (b.CurvasEmParede > a.CurvasEmParede || b.Travessias > a.Travessias ||
                b.SemFolga > a.SemFolga || Math.Ceiling(b.DeficitMm) > Math.Ceiling(a.DeficitMm)) return false;
            return _lajes.Values.Sum() < antes._lajes.Values.Sum() || _arquitetura != antes._arquitetura ||
                b.CurvasEmParede < a.CurvasEmParede || b.Travessias < a.Travessias || b.SemFolga < a.SemFolga;
        }

        // Mostra também as compensações da proposta quando o risco principal muda e a classe continua igual.
        internal string CompararCom(CompatibilidadeDaTransicao antes)
        {
            var mudancas = new List<string>();
            void Comparar(string nome, double de, double para, string unidade = "")
            {
                if (de != para) mudancas.Add($"{nome} de {Numero(de)} para {Numero(para)}{unidade}.");
            }
            Comparar("Travessias com curva ou bolsa", antes._paredes.CurvasEmParede, _paredes.CurvasEmParede);
            Comparar("Contatos de tubos com bancada ou box", antes._arquitetura.Tubos, _arquitetura.Tubos);
            Comparar("Projeções sobre material de laje", antes._lajes.Values.Sum(), _lajes.Values.Sum());
            Comparar("Eixos sem folga de montagem", antes._paredes.SemFolga, _paredes.SemFolga);
            Comparar("Rebaixo do forro", antes._opcao.RebaixoMm, _opcao.RebaixoMm, " mm");
            return mudancas.Count == 0 ? null : string.Join(" ", mudancas);
        }

        /// <summary>Os fatos do lugar com este desvio: a prumada até ele, o desvio e a descida abaixo dele.</summary>
        /// <param name="alturas">As do andar do desvio.</param>
        /// <param name="continuacao">O código da reserva que continua a descida desta. Nulo sem nenhuma.</param>
        internal IReadOnlyList<FatoDoShaft> Fatos(LocalAnalisado origem, bool conferido, MontagemDoDesvio montagem, AlturasDoPavimento alturas,
            string continuacao)
        {
            var o = _opcao;
            var andar = o.Local.Descida.Caminho.Analisado;
            // A sobra e o rebaixo da rota viram os fatos do forro, que separam o lido do suposto.
            var fatos = o.Local.Fatos.Where(f => f.Motivo != MotivoDoFato.QuedaDaRota).Concat(origem.Fatos)
                .Concat(ContatosDaArquitetura.Fatos(origem, o)).Concat(FatosDoLugar.AbaixoDoDesvio(o.Local.Descida, continuacao))
                .Concat(FatosDoLugar.DaVertical(o.AvisosDaPrumada(origem), (origem.Descida, o.Indice + 1), (o.Local.Descida, o.Local.Descida.Vencidos)))
                .ToList();
            void Fato(MotivoDoFato motivo, string texto, string acao = null, string detalhe = null) =>
                fatos.Add(new FatoDoShaft(motivo, texto, acao, string.IsNullOrEmpty(detalhe) ? null : detalhe));

            if (!conferido) fatos.Add(FatosDoLugar.PendenciasDaLeitura);
            string pendencias = string.Join(" ", PendenciasDaAnalise.DoDesvio(andar.Pavimento));
            // Na frente do que só diz o andar: dos fatos iguais fica o primeiro, e este traz o que faltou.
            if (pendencias.Length > 0) fatos.Insert(0, FatosDoLugar.LeituraIncompleta(andar.Nome, pendencias));
            // O teto do andar do desvio pode ter uma laje que a leitura do andar de cima não trouxe.
            if (_lajes.Count > 0 && fatos.All(f => f.Motivo != MotivoDoFato.LajeSemFuro))
                fatos.Add(FatosDoLugar.LajeSemFuro(andar.Nome, _lajes.Keys.Select(p => p.Laje.Referencia).Distinct()));

            string conferencia = string.Join(" ", o.Simulacao.Avisos);
            if (o.Simulacao.TemInterferenciaInterna)
                Fato(MotivoDoFato.TubosSeCruzam, "Os tubos se interceptam no desvio.",
                    o.NoModelo ? $"Mova {TextoDosInseridos.Codigo(o)}." : null, conferencia);
            else if (!o.SemRota && (o.Simulacao.Eixos.Count != o.Local.Trecho1.Count || o.Simulacao.ComConflito))
                Fato(MotivoDoFato.MontagemComAviso, "A montagem 3D está incompleta ou tem avisos.", detalhe: conferencia);
            if (o.SemRota)
                Fato(MotivoDoFato.SemRotaAteAReserva, "Sem rota até a reserva inserida.", "Confira o desvio em corte ou o lugar do shaft.");
            else if (montagem == MontagemDoDesvio.SemEncaixe)
                Fato(MotivoDoFato.SemMontagem, "Sem montagem com curvas de 45° e 90°.", "Refaça o traçado deste desvio.");
            else if (montagem == MontagemDoDesvio.SemEncaixeNoShaft)
                fatos.Add(TextoDosInseridos.SemMontagem(origem.Verificacao.SoPeloLugar, origem));
            else if (montagem == MontagemDoDesvio.Pendente)
                Fato(MotivoDoFato.TracadoInicial, "As bolsas e os ângulos do traçado inicial ainda não foram conferidos.", "Use Refinar soluções.");

            var noCaminho = _paredes.CurvasNoCaminho(o);
            if (noCaminho.Count > 0)
                Fato(MotivoDoFato.CurvaEmParede, "Curva ou bolsa em parede leve no meio do caminho.",
                    "Confira o espaço para montagem e manutenção.", TextoDaDescida.Lista(noCaminho) + ".");
            if (_paredes.Travessias > 0)
                Fato(MotivoDoFato.PassagemEmParede, "O desvio atravessa parede leve.", "Combine a passagem com a arquitetura.");
            var pisos = PisosAtravessados();
            if (pisos.Count > 0)
                Fato(MotivoDoFato.PisoDaArquitetura, "O desvio atravessa piso da arquitetura.", "Combine a passagem com a arquitetura.",
                    TextoDaDescida.Lista(pisos) + ".");
            if (!o.SemRota) fatos.AddRange(DoForro(alturas));
            return fatos;
        }

        private IEnumerable<FatoDoShaft> DoForro(AlturasDoPavimento alturas)
        {
            string andar = _opcao.Local.Descida.Caminho.Analisado.Nome;
            var (lido, suposto, semLeitura, baixa) = ForroNoDesvio.Sobras(_opcao, alturas);
            double falta = semLeitura ? LocalEmAnalise.SobraQueAvisaMm - lido : _paredes.DeficitMm;
            if (baixa > 0)
                yield return new FatoDoShaft(MotivoDoFato.ForroBaixa, semLeitura ? $"Baixa o forro {Numero(baixa)} mm em {andar}." : _paredes.Rebaixo,
                    "Combine com a arquitetura.");
            else if (falta > Medida.Epsilon)
                yield return new FatoDoShaft(MotivoDoFato.FolgaCurta, $"Faltam até {Math.Ceiling(falta)} mm de folga estimada para montagem.",
                    "Confira o espaço das abraçadeiras.");
            if (!semLeitura) yield break;
            double abaixo = Math.Max(_opcao.RebaixoMm, Math.Ceiling(-suposto));
            string pede = abaixo > 0 ? $"Pelo pé-direito informado, o tubo passaria {Numero(abaixo)} mm abaixo do forro." :
                _paredes.SemFolga > 0 ? $"Pelo pé-direito informado, faltariam até {Math.Ceiling(_paredes.DeficitMm)} mm de folga para montagem." : null;
            yield return new FatoDoShaft(MotivoDoFato.ForroSuposto, $"Forro não lido no ponto crítico do desvio em {andar}.",
                "Meça o forro nesse trecho.", pede);
        }

        // Degrau ou enchimento acima do nível, no caminho do tubo.
        private List<string> PisosAtravessados()
        {
            var piso = _opcao.Local.Descida.Caminho.Analisado.Pavimento;
            return piso.Elementos.Where(p => p.Categoria == CategoriaDoPrisma.Piso &&
                p.TopoMm > piso.NivelMm + Medida.Epsilon && p.FundoMm < piso.NivelAcimaMm - Medida.Epsilon &&
                _opcao.Simulacao.Eixos.Any(e => AtravessaPiso(p, e))).Select(p => RegrasDaLeitura.SemParte(p.Referencia)).Distinct().ToList();
        }

        /// <param name="alturas">As do andar do desvio.</param>
        internal string Descrever(AlturasDoPavimento alturas)
        {
            var andar = _opcao.Local.Descida.Caminho.Analisado;
            var piso = andar.Pavimento;
            var notas = new List<string>();
            foreach (bool teto in new[] { true, false })
            {
                var lajes = teto ? piso.LajesDoTeto : piso.LajesDoPiso;
                var tubos = Tubos(_opcao, teto);
                var lado = teto ? "Partida" : "Chegada";
                var contatos = _lajes.Where(p => p.Key.Teto == teto).Select(p =>
                {
                    var l = p.Key.Laje;
                    // A capa pode ter aberturas em outro lugar. Interessa o que há sob a bolsa neste ponto.
                    bool capa = lajes.Any(v => v.Categoria == CategoriaDoPrisma.Laje && v.Regiao.Furos.Count > 0 &&
                        Math.Abs(v.TopoMm - l.FundoMm) <= Medida.Epsilon && tubos.Any(t => Toca(l, t) &&
                            v.Regiao.ContemNoContorno(t.Centro) && !Toca(v, t)));
                    string eixos = p.Value == 1 ? "1 eixo" : $"{p.Value} eixos";
                    var redes = tubos.Where(t => Toca(l, t)).Select(t => t.Rede).Distinct()
                        .Select(r => TextoDeShafts.DaRede(r) +
                            (r is RedeDaPrumada.Pluvial or RedeDaPrumada.Ventilacao ? " em projeção" : ""));
                    return $"{l.Referencia} ({(capa ? "possível capa, " : "")}{Numero(l.TopoMm - l.FundoMm)} mm, " +
                        $"{eixos} · {TextoDaDescida.Lista(redes)})";
                }).ToArray();
                if (contatos.Length > 0)
                    notas.Add($"{lado} · confirmar furação com a estrutura em {TextoDaDescida.Lista(contatos)}.");
                if (!lajes.Any(l => l.Categoria == CategoriaDoPrisma.Laje))
                    notas.Add($"{lado} · sem laje estrutural lida. Confira em corte.");
            }
            var pisos = PisosAtravessados();
            if (pisos.Count > 0) notas.Add("Confira o piso da arquitetura em " + TextoDaDescida.Lista(pisos) + ".");
            if (_opcao.Simulacao.Eixos.Count != _opcao.Local.Trecho1.Count)
                notas.Add("Traçado incompleto. Confira todas as travessias em corte.");
            notas.Add(_paredes.NasParedes);
            // A folga da montagem não separa o forro lido do suposto. Os fatos separam.
            notas.Add(ForroNoDesvio.Sobras(_opcao, alturas).SemLeitura
                ? string.Join(" ", DoForro(alturas).Select(f => f.Detalhe == null ? f.Texto : f.Texto + " " + f.Detalhe)) : _paredes.NoForro);
            notas.AddRange(ContatosDaArquitetura.Descrever(_opcao));
            notas.RemoveAll(string.IsNullOrEmpty);
            return notas.Count == 0 ? "" : $"{andar.Nome} · " + string.Join(" ", notas);
        }

        private static bool AtravessaPiso(Prisma piso, EixoDoDesvio eixo)
        {
            var pontos = eixo.Tracado3D;
            for (int i = 1; i < pontos.Count; i++)
                if (TravessiasDoDesvio.Atinge(piso, pontos[i - 1], pontos[i], eixo.Raio(i - 1, true))) return true;
            return false;
        }
    }
}
