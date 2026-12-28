using System;
using System.Collections.Generic;
using System.Globalization;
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
            var limites = LimitesDaTomada(dnRamalMm);
            if (!limites.HasValue)
                return $"Peça {pecaId}: o ramal DN {dnRamalMm.ToString("0.#", br)} não consta da tabela 1 da NBR 8160 para conferir a tomada de ventilação.";
            var (dn, distanciaMaxima) = limites.Value;
            if (aoLongoMm >= 2 * dn - 1e-6 && aoLongoMm <= distanciaMaxima + 1e-6) return null;
            return $"Peça {pecaId}: a tomada de ventilação fica a {aoLongoMm.ToString("0.##", br)} mm da saída, ao longo do tubo. " +
                $"No ramal DN {dn}, a NBR 8160 pede pelo menos {2 * dn} mm (2 DN), e o máximo adotado é {distanciaMaxima} mm (tabela 1).";
        }

        /// <summary>Confere cada tomada individual da rede e a bacia sem tomada própria ventilada pelo tê de outra peça. A tomada de
        /// circuito, sem peça, fica fora desta regra.</summary>
        public static string ConferirTomadas(IReadOnlyList<TrechoSanitario> trechos) => ConferirTomadas(trechos, null);

        internal static string ConferirTomadas(IReadOnlyList<TrechoSanitario> trechos, IReadOnlyList<PecaSanitaria> pecas)
        {
            var tomadas = ExtrairTomadasIndividuais(trechos, out bool temArIndividual, out bool temCircuito);
            if (!temArIndividual) return null;
            foreach (var v in tomadas)
            {
                var aoLongo = AoLongoDoRamal(trechos, v.PecaId.Value, v.InicioMm, out double dn);
                string motivo = aoLongo.HasValue ? ConferirTomada(v.PecaId.Value, dn, aoLongo.Value) :
                    $"Peça {v.PecaId}: a tomada de ventilação não está no ramal de descarga da peça.";
                if (motivo != null) return motivo;
            }
            var bacias = IdentificarBaciasNaRede(trechos, pecas);
            foreach (var v in tomadas)
            {
                if (!v.VentilaPecaId.HasValue) continue;
                var motivo = ConferirBaciaVentiladaPeloTe(trechos, v, bacias);
                if (motivo != null) return motivo;
            }
            if (!temCircuito)
                foreach (int bacia in bacias)
                    if (!TemVentilacaoDaBacia(trechos, bacia, tomadas))
                        return $"Peça {bacia}: a bacia não tem tomada de ventilação própria nem é ventilada pelo tê de outra peça (NBR 8160, 4.3.16).";
            return null;
        }

        private static List<TrechoSanitario> ExtrairTomadasIndividuais(IReadOnlyList<TrechoSanitario> trechos,
            out bool temArIndividual, out bool temCircuito)
        {
            if (trechos == null) throw new ArgumentNullException(nameof(trechos));
            var tomadas = new List<TrechoSanitario>();
            temArIndividual = temCircuito = false;
            for (int i = 0; i < trechos.Count; i++)
            {
                var v = trechos[i];
                if (v.Tipo != TipoTrechoSanitario.Ventilacao) continue;
                if (!v.PecaId.HasValue) { temCircuito = true; continue; }
                temArIndividual = true;
                // Uma alça refeita leva a marca em todos os trechos. Só o primeiro sai do tê.
                if (!TemTrechoAnteriorDeAr(trechos, v.PecaId.Value, v.InicioMm)) tomadas.Add(v);
            }
            return tomadas;
        }

        private static bool TemTrechoAnteriorDeAr(IReadOnlyList<TrechoSanitario> trechos, int pecaId, Ponto inicio)
        {
            for (int i = 0; i < trechos.Count; i++)
            {
                var t = trechos[i];
                if (t.Tipo == TipoTrechoSanitario.Ventilacao && t.PecaId == pecaId && Perto(t.FimMm, inicio)) return true;
            }
            return false;
        }

        private static List<int> IdentificarBaciasNaRede(IReadOnlyList<TrechoSanitario> trechos, IReadOnlyList<PecaSanitaria> pecas)
        {
            var bacias = new List<int>();
            for (int i = 0; i < trechos.Count; i++)
            {
                var t = trechos[i];
                if (t.Tipo != TipoTrechoSanitario.Ventilacao && t.PecaId.HasValue && !bacias.Contains(t.PecaId.Value) &&
                    EhBocaDeBacia(trechos, t, pecas)) bacias.Add(t.PecaId.Value);
            }
            return bacias;
        }

        private static bool EhBocaDeBacia(IReadOnlyList<TrechoSanitario> trechos, TrechoSanitario t, IReadOnlyList<PecaSanitaria> pecas)
        {
            int id = t.PecaId.Value;
            if (pecas != null)
                for (int i = 0; i < pecas.Count; i++)
                    if (pecas[i] != null && pecas[i].Id == id) return pecas[i].Tipo == TipoPecaSanitaria.Bacia;
            // Redes avulsas sem identificação da peça ainda usam o DN da boca.
            return t.DnMm >= 100 - TracadoRamal.ToleranciaDeDnMm && !TemTrechoAnteriorNoRamal(trechos, id, t.InicioMm);
        }

        private static bool TemTrechoAnteriorNoRamal(IReadOnlyList<TrechoSanitario> trechos, int pecaId, Ponto inicio)
        {
            for (int i = 0; i < trechos.Count; i++)
            {
                var t = trechos[i];
                if (t.Tipo != TipoTrechoSanitario.Ventilacao && t.PecaId == pecaId && Perto(t.FimMm, inicio)) return true;
            }
            return false;
        }

        private static string ConferirBaciaVentiladaPeloTe(IReadOnlyList<TrechoSanitario> trechos, TrechoSanitario v, List<int> bacias)
        {
            int bacia = v.VentilaPecaId.Value;
            if (TemVentilacaoDaBacia(trechos, bacia, null))
                return $"Peça {bacia}: a bacia ventilada pelo tê da peça {v.PecaId} não pode ter tomada própria.";
            foreach (int id in bacias)
                if (id != bacia)
                    return $"Peça {bacia}: só uma bacia no ramal pode ser ventilada pelo tê de outra peça (NBR 8160, 4.3.19).";
            int dnMinimo = DnVentilacao(v.Uhc, comBacia: true);
            if (v.DnMm < dnMinimo - TracadoRamal.ToleranciaDeDnMm)
                return $"Peça {bacia}: a ventilação DN {v.DnMm.ToString("0.#", CultureInfo.GetCultureInfo("pt-BR"))} da peça {v.PecaId} serve a bacia com " +
                    $"{v.Uhc.ToString("0.#", CultureInfo.GetCultureInfo("pt-BR"))} UHC. A tabela 8 da NBR 8160 pede DN {dnMinimo}.";
            var percurso = PercursoAteTeCompartilhado(trechos, bacia, v.PecaId.Value, v.InicioMm, out double dnBacia);
            if (!percurso.HasValue)
                return $"Peça {bacia}: o ramal da bacia não chega à junção com o ramal ventilado da peça {v.PecaId}.";
            return ConferirTomada(bacia, dnBacia, percurso.Value);
        }

        private static double? PercursoAteTeCompartilhado(IReadOnlyList<TrechoSanitario> trechos, int baciaId,
            int pecaVentId, Ponto inicioTe, out double dnBacia)
        {
            dnBacia = 0;
            var fim = FimDoRamalDaPeca(trechos, baciaId);
            var juncao = FimDoRamalDaPeca(trechos, pecaVentId);
            if (!fim.HasValue || !juncao.HasValue) return null;
            var ateJuncao = AoLongoDoRamal(trechos, baciaId, fim.Value, out dnBacia);
            var ponto = fim.Value;
            for (int passos = 0; !Perto(ponto, juncao.Value); passos++)
            {
                var comum = ProximoTrechoComum(trechos, ponto);
                if (comum == null || passos == trechos.Count) return null;
                ateJuncao += Medida.Comprimento(comum.InicioMm, comum.FimMm);
                ponto = comum.FimMm;
            }
            // Da junção até o tê, subindo o ramal da peça ventilada.
            return ateJuncao + AoLongoDoRamal(trechos, pecaVentId, juncao.Value, out _) -
                AoLongoDoRamal(trechos, pecaVentId, inicioTe, out _);
        }

        private static Ponto? FimDoRamalDaPeca(IReadOnlyList<TrechoSanitario> trechos, int id)
        {
            for (int i = 0; i < trechos.Count; i++)
            {
                var t = trechos[i];
                if (t.Tipo != TipoTrechoSanitario.Ventilacao && t.PecaId == id &&
                    !TemProximoTrechoNoRamal(trechos, id, t.FimMm)) return t.FimMm;
            }
            return null;
        }

        private static bool TemProximoTrechoNoRamal(IReadOnlyList<TrechoSanitario> trechos, int id, Ponto ponto) =>
            ProximoTrechoDoRamal(trechos, id, ponto) != null;

        private static TrechoSanitario ProximoTrechoComum(IReadOnlyList<TrechoSanitario> trechos, Ponto ponto) =>
            ProximoTrechoDoRamal(trechos, null, ponto);

        private static bool TemVentilacaoDaBacia(IReadOnlyList<TrechoSanitario> trechos, int id, List<TrechoSanitario> tomadas)
        {
            for (int i = 0; i < trechos.Count; i++)
                if (trechos[i].Tipo == TipoTrechoSanitario.Ventilacao && trechos[i].PecaId == id) return true;
            if (tomadas != null)
                foreach (var v in tomadas)
                    if (v.VentilaPecaId == id) return true;
            return false;
        }

        private static TrechoSanitario PrimeiroTrechoDoRamal(IReadOnlyList<TrechoSanitario> trechos, int id)
        {
            if (trechos == null) throw new ArgumentNullException(nameof(trechos));
            for (int i = 0; i < trechos.Count; i++)
            {
                var t = trechos[i];
                if (t.Tipo != TipoTrechoSanitario.Ventilacao && t.PecaId == id &&
                    !TemTrechoAnteriorNoRamal(trechos, id, t.InicioMm)) return t;
            }
            return null;
        }

        private static TrechoSanitario ProximoTrechoDoRamal(IReadOnlyList<TrechoSanitario> trechos, int? id, Ponto ponto)
        {
            for (int i = 0; i < trechos.Count; i++)
            {
                var t = trechos[i];
                if (t.Tipo != TipoTrechoSanitario.Ventilacao && t.PecaId == id && Perto(t.InicioMm, ponto)) return t;
            }
            return null;
        }

        /// <summary>Comprimento ao longo do ramal da peça, da boca (início do primeiro trecho) até o ponto, e o DN desse
        /// primeiro trecho. Null quando o ponto não está no ramal.</summary>
        public static double? AoLongoDoRamal(IReadOnlyList<TrechoSanitario> trechos, int pecaId, Ponto ponto, out double dnRamalMm)
        {
            var atual = PrimeiroTrechoDoRamal(trechos, pecaId);
            dnRamalMm = atual?.DnMm ?? 0;
            double percorrido = 0;
            for (int passos = 0; atual != null && passos < trechos.Count; passos++)
            {
                Ponto a = atual.InicioMm, b = atual.FimMm;
                double comprimento = Medida.Comprimento(a, b);
                double estacao = Math.Max(0, Math.Min(1, ((ponto.X - a.X) * (b.X - a.X) + (ponto.Y - a.Y) * (b.Y - a.Y) +
                    (ponto.Z - a.Z) * (b.Z - a.Z)) / (comprimento * comprimento)));
                if (Perto(new Ponto(a.X + (b.X - a.X) * estacao, a.Y + (b.Y - a.Y) * estacao, a.Z + (b.Z - a.Z) * estacao), ponto))
                    return percorrido + estacao * comprimento;
                percorrido += comprimento;
                atual = ProximoTrechoDoRamal(trechos, pecaId, b);
            }
            return null;
        }

        /// <summary>Acrescenta à mensagem final a recusa da tomada que ainda não aparece nela. A regra é conferida antes da
        /// chegada ao destino, então não se sabe se essas rotas chegariam.</summary>
        private static string ComRecusaDaTomada(string mensagem, string recusa) =>
            recusa == null || mensagem.Contains(recusa) ? mensagem :
                $"{mensagem} Também foram descartadas rotas pela distância da tomada de ventilação. {recusa}";

        private static bool Perto(Ponto a, Ponto b) => Medida.Comprimento(a, b) <= Medida.Epsilon;
    }
}
