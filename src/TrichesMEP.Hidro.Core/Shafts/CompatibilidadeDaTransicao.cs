using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Core.Shafts
{
    internal enum MontagemDoDesvio { Conferida, Pendente, SemEncaixe }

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

        private static bool LeituraIncompleta(PavimentoLido piso) =>
            !piso.EstruturaLida || !piso.ArquiteturaLida || !piso.LajesDoTeto.Any(l => l.Categoria == CategoriaDoPrisma.Laje) ||
            !piso.LajesDoPiso.Any(l => l.Categoria == CategoriaDoPrisma.Laje);

        internal ClassificacaoDeShaft Classificar(LocalAnalisado origem, string nota, bool conferido, MontagemDoDesvio montagem)
        {
            var o = _opcao;
            string nome = origem.Lugar.Nome;
            var piso = o.Local.Descida.Caminho.Analisado.Pavimento;
            var detalhes = new[] { nota }.Concat(o.Simulacao.Avisos).Concat(o.Local.Avisos).Concat(origem.Avisos)
                .Where(t => !string.IsNullOrWhiteSpace(t)).Distinct().ToList();
            if (montagem == MontagemDoDesvio.Pendente) detalhes.Add("Confira as bolsas e os ângulos do traçado inicial.");
            var avisos = o.AvisosDaPrumada(origem).ToList();
            detalhes.AddRange(TextoDaDescida.Avisos(avisos, true));
            var acima = ClassificacaoDeShaft.ConferirPisos(origem.Descida, -1, o.Indice - 1, detalhes);
            var abaixo = ClassificacaoDeShaft.ConferirPisos(o.Local.Descida, 0, o.Local.Descida.Vencidos - 1, detalhes);
            ClassificacaoDeShaft Resultado(ClasseDeShaft classe, string fato, string acao = null) =>
                new ClassificacaoDeShaft(nome, classe, fato, string.Join(Environment.NewLine, detalhes), acao: acao);
            if (o.Simulacao.TemInterferenciaInterna)
                return Resultado(ClasseDeShaft.Inviavel, "Os tubos se interceptam no desvio.");
            if (o.SemRota)
                return Resultado(ClasseDeShaft.Revisar, "Sem rota até a reserva inserida.", "Confira o desvio em corte ou o lugar do shaft.");
            // O refinamento já tentou montar. Enquanto o traçado não mudar, os outros motivos ficam nos detalhes.
            if (montagem == MontagemDoDesvio.SemEncaixe)
                return Resultado(ClasseDeShaft.Revisar, "Sem montagem com curvas de 45° e 90°.", "Refaça o traçado deste desvio.");
            if (o.Simulacao.Eixos.Count != o.Local.Trecho1.Count || o.Simulacao.ComConflito)
                return Resultado(ClasseDeShaft.Revisar, "A montagem 3D está incompleta ou tem avisos.");
            if (_paredes.CurvasEmParede > 0)
                return Resultado(ClasseDeShaft.Revisar, "Curva ou bolsa em parede leve.", "Confira o espaço para montagem e manutenção.");
            if (_arquitetura.Tubos > 0)
                return Resultado(ClasseDeShaft.Revisar, "Possível contato de tubo com bancada ou box.", "Confira em corte.");
            // O forro que baixa quase sempre fica também sem a folga: a frase dele diz as duas medidas.
            if (_paredes.Rebaixo != null) return Resultado(ClasseDeShaft.Revisar, _paredes.Rebaixo);
            if (_paredes.SemFolga > 0)
                return Resultado(ClasseDeShaft.Revisar, $"Faltam até {Math.Ceiling(_paredes.DeficitMm)} mm de folga estimada para montagem.");
            if (LeituraIncompleta(piso))
                return Resultado(ClasseDeShaft.Revisar, "Leitura incompleta no pavimento do desvio.", "Confira em corte.");
            if (acima.Incompleta || abaixo.Incompleta)
                return Resultado(ClasseDeShaft.Revisar, "A leitura não cobre toda a descida.");
            if (ClassificacaoDeShaft.Revisao(avisos) is string motivo)
                return Resultado(ClasseDeShaft.Revisar, motivo);
            if (montagem == MontagemDoDesvio.Pendente)
                return Resultado(ClasseDeShaft.Revisar, "Falta conferir bolsas e ângulos do traçado inicial.");
            if (acima.ComMaterial || abaixo.ComMaterial || _lajes.Count > 0)
                return Resultado(ClasseDeShaft.Compatibilizar, "Confirme a passagem nas lajes com a estrutura.");
            if (_paredes.Travessias > 0)
                return Resultado(ClasseDeShaft.Compatibilizar, "Combine a passagem do tubo pela parede leve com a arquitetura.");
            if (detalhes.Any(a => a != GeradorDeCandidatos.AvisoDeAbertura))
                return Resultado(ClasseDeShaft.Compatibilizar, "Confira as interferências indicadas com a arquitetura.");
            var pendencias = PendenciasDaAnalise.DoDesvio(piso).ToList();
            detalhes.AddRange(pendencias);
            return ClassificacaoDeShaft.SemContato(nome, conferido && pendencias.Count == 0, string.Join(Environment.NewLine, detalhes));
        }

        internal string Descrever()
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
            var pisos = piso.Elementos.Where(p => p.Categoria == CategoriaDoPrisma.Piso &&
                p.TopoMm > piso.NivelMm + Medida.Epsilon && p.FundoMm < piso.NivelAcimaMm - Medida.Epsilon &&
                _opcao.Simulacao.Eixos.Any(e => AtravessaPiso(p, e))).Select(p => RegrasDaLeitura.SemParte(p.Referencia)).Distinct().ToList();
            if (pisos.Count > 0) notas.Add("Confira o piso da arquitetura em " + TextoDaDescida.Lista(pisos) + ".");
            if (_opcao.Simulacao.Eixos.Count != _opcao.Local.Trecho1.Count)
                notas.Add("Traçado incompleto. Confira todas as travessias em corte.");
            string paredes = _paredes.Resumo;
            if (paredes.Length > 0) notas.Add(paredes);
            notas.AddRange(ContatosDaArquitetura.Descrever(_opcao));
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
