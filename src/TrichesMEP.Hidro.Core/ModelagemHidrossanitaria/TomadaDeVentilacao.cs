using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    public static partial class PlanejadorSanitario
    {
        /// <summary>A tomada de ventilação fica a pelo menos 2 DN da boca da peça (NBR 8160, 4.3.16 b4) e no máximo à
        /// distância da tabela 1, limite que a norma só exige em alguns casos e que aqui vale para toda rede. As duas
        /// medidas vão ao longo do tubo até o nó da tomada, pelo DN do ramal de descarga. Devolve null quando atende ou o
        /// motivo da recusa.</summary>
        public static string ConferirTomada(int pecaId, double dnRamalMm, double aoLongoMm)
        {
            var br = CultureInfo.GetCultureInfo("pt-BR");
            int i = Array.FindIndex(Diametros, d => Math.Abs(d - dnRamalMm) <= TracadoRamal.ToleranciaDeDnMm);
            if (i < 0)
                return $"Peça {pecaId}: o ramal DN {dnRamalMm.ToString("0.#", br)} não consta da tabela 1 da NBR 8160 para conferir a tomada de ventilação.";
            if (aoLongoMm >= 2 * Diametros[i] - 1e-6 && aoLongoMm <= DistanciaVentilada[i] + 1e-6) return null;
            return $"Peça {pecaId}: a tomada de ventilação fica a {aoLongoMm.ToString("0.##", br)} mm da saída, ao longo do tubo. " +
                $"No ramal DN {Diametros[i]}, a NBR 8160 pede pelo menos {2 * Diametros[i]} mm (2 DN), e o máximo adotado é {DistanciaVentilada[i]} mm (tabela 1).";
        }

        /// <summary>Confere cada tomada individual da rede e a bacia sem tomada própria ventilada pelo tê de outra peça. A tomada de
        /// circuito, sem peça, fica fora desta regra.</summary>
        public static string ConferirTomadas(IReadOnlyList<TrechoSanitario> trechos)
        {
            var ar = trechos.Where(t => t.Tipo == TipoTrechoSanitario.Ventilacao && t.PecaId.HasValue).ToArray();
            foreach (var v in ar.Where(v => !ar.Any(o => o.PecaId == v.PecaId && Perto(o.FimMm, v.InicioMm))))
            {
                var aoLongo = AoLongoDoRamal(trechos, v.PecaId.Value, v.InicioMm, out double dn);
                string motivo = aoLongo.HasValue ? ConferirTomada(v.PecaId.Value, dn, aoLongo.Value) :
                    $"Peça {v.PecaId}: a tomada de ventilação não está no ramal de descarga da peça.";
                if (motivo != null) return motivo;
            }
            // Só a bacia sai em DN 100 (tabela 3): a boca é o 1º trecho do ramal da peça.
            // shortcut: ralo ou caixa DN 100 conta como bacia (recusa à toa); trocar quando ConferirTomadas souber o tipo da peça.
            var bacias = trechos.Where(t => t.Tipo != TipoTrechoSanitario.Ventilacao && t.PecaId.HasValue && t.DnMm >= 100 - TracadoRamal.ToleranciaDeDnMm &&
                !trechos.Any(o => o.PecaId == t.PecaId && o.Tipo != TipoTrechoSanitario.Ventilacao && Perto(o.FimMm, t.InicioMm)))
                .Select(t => t.PecaId.Value).Distinct().ToArray();
            // Só o trecho que sai do tê: ComEixo leva a marca a todos os trechos da alça refeita (SaidasDaAlca).
            bool SaiDoTe(TrechoSanitario v) => !ar.Any(o => o.PecaId == v.PecaId && Perto(o.FimMm, v.InicioMm));
            foreach (var v in ar.Where(v => v.VentilaPecaId.HasValue && SaiDoTe(v)))
            {
                int bacia = v.VentilaPecaId.Value;
                if (ar.Any(o => o.PecaId == bacia))
                    return $"Peça {bacia}: a bacia ventilada pelo tê da peça {v.PecaId} não pode ter tomada própria.";
                // Com bacias em bateria vale a 4.3.19.
                if (bacias.Any(b => b != bacia))
                    return $"Peça {bacia}: só uma bacia no ramal pode ser ventilada pelo tê de outra peça (NBR 8160, 4.3.19).";
                int dnMinimo = v.Uhc > 17 ? 75 : 50;
                if (v.DnMm < dnMinimo - TracadoRamal.ToleranciaDeDnMm)
                    return $"Peça {bacia}: a ventilação DN {v.DnMm.ToString("0.#", CultureInfo.GetCultureInfo("pt-BR"))} da peça {v.PecaId} serve a bacia com " +
                        $"{v.Uhc.ToString("0.#", CultureInfo.GetCultureInfo("pt-BR"))} UHC. A tabela 8 da NBR 8160 pede DN {dnMinimo}.";
                // Pelo tubo, da saída da bacia até a junção (o trecho que chega nela é do ramal comum) e, dela, subindo o ramal da
                // peça até o tê (CK-C01).
                Ponto? Fim(int id)
                {
                    var ramal = trechos.Where(t => t.Tipo != TipoTrechoSanitario.Ventilacao && t.PecaId == id).ToArray();
                    return ramal.Where(t => !ramal.Any(o => Perto(o.InicioMm, t.FimMm))).Select(t => (Ponto?)t.FimMm).FirstOrDefault();
                }
                Ponto? fimBacia = Fim(bacia), juncao = Fim(v.PecaId.Value);
                double dnBacia = 0;
                var ateTe = AoLongoDoRamal(trechos, v.PecaId.Value, v.InicioMm, out _);
                var ateJuncao = fimBacia.HasValue ? AoLongoDoRamal(trechos, bacia, fimBacia.Value, out dnBacia) : null;
                var ramalPeca = juncao.HasValue ? AoLongoDoRamal(trechos, v.PecaId.Value, juncao.Value, out _) : null;
                var ponto = fimBacia;
                for (int passos = 0; ateJuncao.HasValue && juncao.HasValue && !Perto(ponto.Value, juncao.Value); passos++)
                {
                    var comum = trechos.FirstOrDefault(t => t.Tipo != TipoTrechoSanitario.Ventilacao && !t.PecaId.HasValue && Perto(t.InicioMm, ponto.Value));
                    if (comum == null || passos == trechos.Count) { ateJuncao = null; break; }
                    ateJuncao += Comprimento(comum.InicioMm, comum.FimMm);
                    ponto = comum.FimMm;
                }
                if (!ateTe.HasValue || !ateJuncao.HasValue || !ramalPeca.HasValue)
                    return $"Peça {bacia}: o ramal da bacia não chega à junção com o ramal ventilado da peça {v.PecaId}.";
                var motivo = ConferirTomada(bacia, dnBacia, ateJuncao.Value + ramalPeca.Value - ateTe.Value);
                if (motivo != null) return motivo;
            }
            // A bacia sem tomada própria só passa pela regra acima, não por omissão. Rede sem tomada individual ou com ventilação de
            // circuito (sem peça) fica de fora.
            if (ar.Length > 0 && !trechos.Any(t => t.Tipo == TipoTrechoSanitario.Ventilacao && !t.PecaId.HasValue))
                foreach (int bacia in bacias.Where(b => !ar.Any(v => v.PecaId == b || (v.VentilaPecaId == b && SaiDoTe(v)))))
                    return $"Peça {bacia}: a bacia não tem tomada de ventilação própria nem é ventilada pelo tê de outra peça (NBR 8160, 4.3.16).";
            return null;
        }

        /// <summary>Comprimento ao longo do ramal da peça, da boca (início do primeiro trecho) até o ponto, e o DN desse
        /// primeiro trecho. Null quando o ponto não está no ramal.</summary>
        public static double? AoLongoDoRamal(IReadOnlyList<TrechoSanitario> trechos, int pecaId, Ponto ponto, out double dnRamalMm)
        {
            var ramal = trechos.Where(t => t.Tipo != TipoTrechoSanitario.Ventilacao && t.PecaId == pecaId).ToArray();
            var atual = ramal.FirstOrDefault(t => !ramal.Any(o => Perto(o.FimMm, t.InicioMm)));
            dnRamalMm = atual?.DnMm ?? 0;
            double percorrido = 0;
            var vistos = new HashSet<TrechoSanitario>();
            while (atual != null && vistos.Add(atual))
            {
                Ponto a = atual.InicioMm, b = atual.FimMm;
                double comprimento = Comprimento(a, b);
                double estacao = Math.Max(0, Math.Min(1, ((ponto.X - a.X) * (b.X - a.X) + (ponto.Y - a.Y) * (b.Y - a.Y) +
                    (ponto.Z - a.Z) * (b.Z - a.Z)) / (comprimento * comprimento)));
                if (Perto(new Ponto(a.X + (b.X - a.X) * estacao, a.Y + (b.Y - a.Y) * estacao, a.Z + (b.Z - a.Z) * estacao), ponto))
                    return percorrido + estacao * comprimento;
                percorrido += comprimento;
                atual = ramal.FirstOrDefault(t => Perto(t.InicioMm, b));
            }
            return null;
        }

        /// <summary>Acrescenta à mensagem final a recusa da tomada que ainda não aparece nela. A regra é conferida antes da
        /// chegada ao destino, então não se sabe se essas rotas chegariam.</summary>
        private static string ComRecusaDaTomada(string mensagem, string recusa) =>
            recusa == null || mensagem.Contains(recusa) ? mensagem :
                $"{mensagem} Também foram descartadas rotas pela distância da tomada de ventilação. {recusa}";

        private static bool Perto(Ponto a, Ponto b) => Comprimento(a, b) <= Medida.Epsilon;
    }
}
