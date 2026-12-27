using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Core.Shafts
{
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
                    return $"{l.Referencia} ({(capa ? "possível capa, " : "")}{Numero(l.TopoMm - l.FundoMm)} mm, {eixos})";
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
            {
                double raio = eixo.Raio(i - 1, true);
                if (pontos[i].Z - raio < piso.TopoMm && pontos[i - 1].Z + raio > piso.FundoMm &&
                    piso.Regiao.Cobre(pontos[i - 1], pontos[i], raio)) return true;
            }
            return false;
        }
    }
}
