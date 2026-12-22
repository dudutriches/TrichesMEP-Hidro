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
                if (candidata.Any(t => t.JuncaoMedida != null))
                {
                    if (candidata.Any(t => t.Tipo == destino.Rede && t.FimMm.Equals(destino.PontoMm)) &&
                        !InterferenciaSanitaria.TemChoque(candidata))
                        Considerar((false, null, false), candidata, 0);
                    return;
                }

                bool emLinha = candidata.Any(t => t.PecaId == caixa.Id && t.Tipo == TipoTrechoSanitario.Esgoto && t.DnMm > caixa.DnMm + 1);
                bool baciaPelaCaixa = candidata.Any(t => t.VentilaPecaId.HasValue);
                double deficit = DeficitBolsas(candidata, caixa.Id, emLinha);
                foreach (double reserva in ReservasMm)
                {
                    var chave = (emLinha, (double?)reserva, baciaPelaCaixa);
                    if (_melhores.TryGetValue(chave, out var anterior) && deficit > anterior.Custo.Deficit) continue;
                    var completa = new List<TrechoSanitario>(candidata);
                    if (LigarDestino(completa, destino, recusas, compacto: true, reservaInicial: reserva))
                        Considerar(chave, completa, deficit);
                }

                void Considerar((bool, double?, bool) chave, List<TrechoSanitario> trechos, double falta)
                {
                    var c = CustoDeRota(trechos, saidas);
                    var custo = (falta, c.Desvios, c.CurvasCaixa, c.CurvasTotais, c.Comprimento);
                    if (!_melhores.TryGetValue(chave, out var anterior) || custo.CompareTo(anterior.Custo) < 0)
                        _melhores[chave] = (trechos, custo);
                }
            }

            private static double DeficitBolsas(List<TrechoSanitario> trechos, int caixaId, bool emLinha)
            {
                var juncao = trechos.Last(t => t.Tipo == TipoTrechoSanitario.Esgoto && !t.PecaId.HasValue).InicioMm;
                var braco = trechos.First(t => t.Tipo == TipoTrechoSanitario.Esgoto && t.FimMm.Equals(juncao) && t.PecaId != caixaId);
                // O tê de ventilação e a junção compartilham a perna da bacia. Seus
                // corpos podem consumir mais de dois diâmetros mesmo com a caixa na lateral.
                double falta = Math.Max(0, 2.1 * braco.DnMm - Medida.Comprimento(braco.InicioMm, juncao));
                if (!emLinha)
                {
                    var lateral = trechos.First(t => t.PecaId == caixaId && t.FimMm.Equals(juncao));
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
