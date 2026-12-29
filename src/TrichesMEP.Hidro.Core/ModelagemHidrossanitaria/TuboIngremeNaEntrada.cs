using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    // Com menos de 2 DN de sobra não cabem as duas curvas de 90° da descida, e o ramal chega torto à boca horizontal da caixa. O acerto é feito
    // na rede pronta: troca só esse ramal, e só quando o novo não interfere com o resto. Assim nenhuma alternativa se perde.
    public static partial class PlanejadorSanitario
    {
        // Em %, com a folga do arredondamento da conta.
        private const double TetoNaEntrada = DeclividadeMaximaDaCaixa + 1e-6;

        // O ramal que chega a uma entrada das caixas. O último tubo na vertical não tem declividade.
        private sealed class ChegadaNaCaixa
        {
            public PecaSanitaria Peca, Caixa;
            public EntradaCaixaSanitaria Entrada;
            public double? Percentual;
            public bool Ingreme => Percentual > TetoNaEntrada;
        }

        private static IReadOnlyList<AlternativaSanitaria> SemTuboIngreme(IReadOnlyList<PecaSanitaria> pecas, IReadOnlyList<AlternativaSanitaria> redes) =>
            redes.Select(rede => SemTuboIngreme(pecas, rede)).ToList().AsReadOnly();

        // O ramal que continua íngreme fica como estava e ganha a pendência.
        private static AlternativaSanitaria SemTuboIngreme(IReadOnlyList<PecaSanitaria> pecas, AlternativaSanitaria rede)
        {
            if (!Chegadas(pecas, rede.Trechos).Any(c => c.Ingreme)) return rede;
            var trechos = TrocarRamaisIngremes(pecas, rede.Trechos);
            var avisos = Chegadas(pecas, trechos).Where(c => c.Ingreme).Select(c => AvisoDeTuboIngreme(pecas, trechos, c)).ToArray();
            var acertada = rede.ComTrechos(rede.Nome, trechos, rede.Pendencias.Concat(avisos).ToList());
            acertada.DeficitBolsasMm = rede.DeficitBolsasMm;
            acertada.ReducaoNaJuncao = rede.ReducaoNaJuncao;
            acertada.AvisosDeTuboIngreme = avisos;
            return acertada;
        }

        private static IEnumerable<ChegadaNaCaixa> Chegadas(IReadOnlyList<PecaSanitaria> pecas, IReadOnlyList<TrechoSanitario> trechos) =>
            pecas.Where(p => p.Tipo == TipoPecaSanitaria.CaixaSifonada).SelectMany(caixa => caixa.Entradas.SelectMany(entrada =>
                pecas.Join(trechos.Where(t => t.FimMm.Equals(entrada.PontoMm)), p => p.Id, t => t.PecaId, (p, t) => new ChegadaNaCaixa
                    { Peca = p, Caixa = caixa, Entrada = entrada, Percentual = t.DeclividadePercentual })));

        // A ligação sem tubo íngreme vem antes da íngreme, na ordem de sempre: a descida a 45° na mesma entrada ou outra entrada livre da caixa.
        private static List<TrechoSanitario> TrocarRamaisIngremes(IReadOnlyList<PecaSanitaria> pecas, IReadOnlyList<TrechoSanitario> rede)
        {
            var trechos = rede.ToList();
            foreach (var c in Chegadas(pecas, rede).Where(c => c.Ingreme))
            {
                var resto = trechos.Where(t => t.PecaId != c.Peca.Id).ToList();
                var nova = EmOrdem(EntradasQueServem(c).Select(e => AteAEntrada(c.Peca, c.Caixa, e, Diametro(c.Peca), TetoNaEntrada).Ligacao)
                    .Where(l => l != null && !(l.Trechos.Last().DeclividadePercentual > TetoNaEntrada) &&
                        !InterferenciaSanitaria.TemChoque(resto.Concat(l.Trechos).ToArray(), resto.Count))).FirstOrDefault();
                if (nova == null) continue;
                resto.InsertRange(trechos.FindIndex(t => t.PecaId == c.Peca.Id), nova.Trechos);
                trechos = resto;
            }
            return trechos;
        }

        // A ligação que já existe no modelo não troca de entrada. A entrada ocupada cai no ensaio de interferência.
        private static IEnumerable<EntradaCaixaSanitaria> EntradasQueServem(ChegadaNaCaixa c) =>
            c.Entrada.FontesLigadas?.Count > 0 ? new[] { c.Entrada } : c.Caixa.Entradas.Where(e => e.DnMm + TracadoRamal.ToleranciaDeDnMm >= Diametro(c.Peca));

        // As medidas vão em milímetros inteiros, cada uma conferida nesse valor.
        private static string AvisoDeTuboIngreme(IReadOnlyList<PecaSanitaria> pecas, IReadOnlyList<TrechoSanitario> trechos, ChegadaNaCaixa c)
        {
            int dn = Diametro(c.Peca);
            var entradas = EntradasQueServem(c).Select(e => AteAEntrada(c.Peca, c.Caixa, e, dn)).ToArray();
            // Subir também pode dar queda até uma entrada que hoje a peça não alcança.
            int? Menor(int sentido) => entradas.SelectMany(e => e.Ligacao != null ? MudancasDeCota(e.Ligacao.Trechos, dn, sentido)
                    : sentido > 0 && e.Falta.HasValue ? new[] { e.Falta.Value.Mm } : new double[0]).Select(mm => (int?)Math.Ceiling(mm - 1e-6))
                .Where(mm => mm > 0).Distinct().OrderBy(mm => mm).FirstOrDefault(mm => DeixaDeSerIngreme(pecas, trechos, c.Peca, sentido * mm.Value));
            int? suba = Menor(1), baixe = Menor(-1);
            string aparelho = c.Peca.Tipo == TipoPecaSanitaria.Lavatorio ? "Lavatório" : c.Peca.Tipo == TipoPecaSanitaria.Chuveiro ? "Chuveiro" : "Ralo seco";
            // O décimo mais próximo, e nunca 5, para o texto não dizer "5%, acima de 5%".
            double percentual = Math.Max(Math.Round(c.Percentual.Value, 1), DeclividadeMaximaDaCaixa + 0.1);
            return $"{aparelho} {c.Peca.Id}: o tubo chega à entrada da caixa com {TextoTracadoRamal.Numero(percentual)}%, " +
                $"acima de {DeclividadeMaximaDaCaixa}%. " + (suba.HasValue && baixe.HasValue ? $"Suba a saída da peça {suba} mm ou baixe {baixe} mm."
                : suba.HasValue ? $"Suba a saída da peça {suba} mm." : baixe.HasValue ? $"Baixe a saída da peça {baixe} mm."
                : "Nenhuma mudança de cota da peça foi confirmada. Confira o encaixe na entrada.");
        }

        // Quanto falta para o ramal de uma declividade só mudar de forma. Para cima (1), até a sobra pedir a descida a 45° ou a vertical. Para baixo
        // (-1), até ela caber na descida a 45° do maior trecho ou no teto.
        private static double[] MudancasDeCota(TrechoSanitario[] ramal, int dn, int sentido)
        {
            double percentual = ramal.Last().DeclividadePercentual.Value;
            // O começo de uma saída inclinada segue o eixo dela e fica fora da conta.
            var retos = ramal.Where(t => Math.Abs((t.DeclividadePercentual ?? 0) - percentual) < 1e-6).Select(t => Medida.Horizontal(t.InicioMm, t.FimMm)).ToArray();
            double sobra = retos.Sum() * (percentual - DeclividadeRamal.MinimoUsual(dn)) / 100;
            var (minima, maxima) = LigacaoCaixaSanitaria.SobraA45(retos.Max(), dn);
            return sentido > 0 ? new[] { minima - sobra, 2 * dn - sobra } : new[] { sobra - maxima, retos.Sum() * (percentual - DeclividadeMaximaDaCaixa) / 100 };
        }

        // A conta das entradas refeita com a peça na cota nova, contra o resto desta rede. As peças precisam continuar nas mesmas caixas.
        private static bool DeixaDeSerIngreme(IReadOnlyList<PecaSanitaria> pecas, IReadOnlyList<TrechoSanitario> trechos, PecaSanitaria peca, int mm)
        {
            var novas = pecas.Select(p => p == peca ? MaisAlta(p, mm) : p).ToArray();
            IReadOnlyList<Ligacao> ligacoes;
            try { ligacoes = LigarEntradas(novas); }
            catch (ArgumentException) { return false; } // LigarEntradas recusa quando um aparelho obrigatório não chega à caixa.
            var resto = trechos.Where(t => ligacoes.All(l => l.Fonte.Id != t.PecaId)).ToList();
            var rede = resto.Concat(ligacoes.SelectMany(l => l.Trechos)).ToList();
            var hoje = Chegadas(pecas, trechos).Select(c => (c.Peca.Id, c.Caixa.Id)).OrderBy(c => c);
            return ligacoes.Select(l => (l.Fonte.Id, l.Caixa.Id)).SequenceEqual(hoje) && !InterferenciaSanitaria.TemChoque(rede, resto.Count) &&
                !Chegadas(novas, TrocarRamaisIngremes(novas, rede)).Any(c => c.Ingreme && c.Peca.Id == peca.Id);
        }
    }
}
