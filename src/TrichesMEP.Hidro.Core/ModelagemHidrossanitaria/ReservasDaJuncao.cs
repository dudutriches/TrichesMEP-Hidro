using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    public static partial class PlanejadorSanitario
    {
        private static double ReservaLateralMm(double dn) => 2.75 * dn;

        // Folga da montagem para o joelho encostado na boca (CurvaNaBocaDoColetor, no add-in).
        private const double ToleranciaDoJoelhoNaBocaMm = 0.5;

        // Com o joelho medido, o último trecho tem de comportar o recuo dele: menor que isso, não monta.
        private static double ReservaNaBocaMm(int dn, double? recuoCurva) =>
            recuoCurva - ToleranciaDoJoelhoNaBocaMm ?? 0.25 * dn;

        private sealed class ReservasDaJuncao
        {
            private const double ReservaNormalMm = LigacaoCaixaSanitaria.ReservaNormalEmDn * DnMinimoBacia;
            private const double ReservaCurtaMm = LigacaoCaixaSanitaria.ReservaCompactaEmDn * DnMinimoBacia;
            private static readonly double[] ReservasMm = { ReservaNormalMm, ReservaCurtaMm };

            // A junção medida no catálogo já alcança a boca, sem reserva estimada.
            // A bacia ventilada pela caixa tem chave e nome próprios: fica como opção ao lado da com tê.
            private readonly Dictionary<(bool CaixaEmLinha, double? ReservaMm, bool BaciaPelaCaixa),
                (List<TrechoSanitario> Trechos, (double Deficit, int Desvios, int Caixas, int Total, double Comprimento) Custo)>
                _melhores = new();

            public bool TemAlternativas => _melhores.Count != 0;

            public void Avaliar(List<TrechoSanitario> candidata, PecaSanitaria caixa, PecaSanitaria[] saidas,
                DestinoSanitario destino, RecusasDeChegada recusas)
            {
                if (InspecionarCandidata(candidata, caixa, out bool emLinha, out bool baciaPelaCaixa))
                {
                    if (ChegaAoDestino(candidata, destino) && !InterferenciaSanitaria.TemChoque(candidata))
                        Considerar((false, null, false), candidata, saidas, 0);
                    return;
                }

                int idxTerminal = UltimoColetorDaRede(candidata, destino.Rede);
                if (idxTerminal < 0) return;
                var terminal = candidata[idxTerminal];
                double deficit = DeficitBolsas(candidata, caixa.Id, emLinha, terminal.InicioMm);
                int afastamentos = CalcularAfastamentosDasCaixas(candidata, saidas);
                var tronco = TroncoPassanteNaSaida(candidata, terminal);
                bool conferida = false;
                foreach (double reserva in ReservasMm)
                {
                    var chave = (emLinha, (double?)reserva, baciaPelaCaixa);
                    if (JaDominadaAntesDeLigar(chave, deficit, afastamentos) ||
                        recusas.ChegadaJaRecusada(terminal, tronco, reserva)) continue;
                    if (!conferida && InterferenciaSanitaria.TemChoqueExceto(candidata, idxTerminal)) return;
                    conferida = true;
                    var completa = new List<TrechoSanitario>(candidata);
                    if (LigarDestino(completa, destino, recusas, compacto: true, reservaInicial: reserva, montanteSemChoque: true))
                        Considerar(chave, completa, saidas, deficit);
                }
            }

            private void Considerar((bool, double?, bool) chave, List<TrechoSanitario> trechos, PecaSanitaria[] saidas, double falta)
            {
                var c = CustoDeRota(trechos, saidas);
                var custo = (falta, c.Desvios, c.CurvasCaixa, c.CurvasTotais, c.Comprimento);
                if (!_melhores.TryGetValue(chave, out var anterior) || custo.CompareTo(anterior.Custo) < 0)
                    _melhores[chave] = (trechos, custo);
            }

            private static bool InspecionarCandidata(List<TrechoSanitario> trechos, PecaSanitaria caixa,
                out bool emLinha, out bool baciaPelaCaixa)
            {
                emLinha = baciaPelaCaixa = false;
                for (int i = 0; i < trechos.Count; i++)
                {
                    var t = trechos[i];
                    if (t.JuncaoMedida != null) return true;
                    if (t.PecaId == caixa.Id && t.Tipo == TipoTrechoSanitario.Esgoto && t.DnMm > caixa.DnMm + 1)
                        emLinha = true;
                    if (t.VentilaPecaId.HasValue) baciaPelaCaixa = true;
                }
                return false;
            }

            private static bool ChegaAoDestino(List<TrechoSanitario> trechos, DestinoSanitario destino)
            {
                for (int i = 0; i < trechos.Count; i++)
                    if (trechos[i].Tipo == destino.Rede && trechos[i].FimMm.Equals(destino.PontoMm)) return true;
                return false;
            }

            private bool JaDominadaAntesDeLigar((bool, double?, bool) chave, double deficit, int afastamentos)
            {
                if (!_melhores.TryGetValue(chave, out var anterior)) return false;
                // Ligar o coletor não encurta o ramal da caixa. Cada joelho só pode aumentar o custo.
                return deficit > anterior.Custo.Deficit ||
                    (deficit == anterior.Custo.Deficit && afastamentos > anterior.Custo.Desvios);
            }

            private static double DeficitBolsas(List<TrechoSanitario> trechos, int caixaId, bool emLinha, Ponto juncao)
            {
                TrechoSanitario braco = null, lateral = null;
                for (int i = 0; i < trechos.Count; i++)
                {
                    var t = trechos[i];
                    if (!MesmasCoordenadas(t.FimMm, juncao)) continue;
                    if (t.PecaId == caixaId) lateral ??= t;
                    else if (t.Tipo == TipoTrechoSanitario.Esgoto) braco ??= t;
                }
                // O tê de ventilação e a junção compartilham a perna da bacia. Seus
                // corpos podem consumir mais de dois diâmetros mesmo com a caixa na lateral.
                double falta = Math.Max(0, 2.1 * braco.DnMm - Medida.Comprimento(braco.InicioMm, juncao));
                if (!emLinha)
                {
                    falta += Math.Max(0, ReservaLateralMm(lateral.DnMm) - Medida.Comprimento(lateral.InicioMm, juncao));
                }
                return Math.Round(falta, 1);
            }

            public IEnumerable<AlternativaSanitaria> Alternativas(string nome, IReadOnlyList<DestinoSanitario> alvos, List<string> pendencias)
            {
                foreach (var entrada in _melhores.OrderBy(e => e.Key.CaixaEmLinha)
                    .ThenByDescending(e => e.Key.ReservaMm).ThenBy(e => e.Key.BaciaPelaCaixa))
                {
                    var (emLinha, reserva, compartilhada) = entrada.Key;
                    var (trechos, custo) = entrada.Value;
                    if (reserva == ReservaCurtaMm && _melhores.TryGetValue((emLinha, ReservaNormalMm, compartilhada), out var longa) &&
                        longa.Trechos.Select(t => t.FimMm).SequenceEqual(trechos.Select(t => t.FimMm))) continue;

                    string montante = !reserva.HasValue ? "junção do catálogo" : emLinha ? "caixa em linha" : "caixa na lateral";
                    string folga = reserva == ReservaCurtaMm ? ", bolsas aproximadas" : "";
                    string bacia = compartilhada ? ", bacia ventilada pela caixa" : "";
                    yield return new AlternativaSanitaria($"{nome} ({montante}{folga}{bacia})", trechos, pendencias)
                    {
                        DestinosAtendidos = alvos,
                        DeficitBolsasMm = custo.Deficit,
                        ReducaoNaJuncao = emLinha
                    };
                }
            }
        }
    }
}
