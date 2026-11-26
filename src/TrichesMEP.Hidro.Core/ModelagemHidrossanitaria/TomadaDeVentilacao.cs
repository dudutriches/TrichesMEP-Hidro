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

        /// <summary>Confere cada tomada individual da rede. A tomada de circuito, sem peça, fica fora desta regra.</summary>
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
