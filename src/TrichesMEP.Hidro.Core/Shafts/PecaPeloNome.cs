using System.Text;
using System.Text.RegularExpressions;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>As peças que a leitura reconhece. Box é o vidro, e não o lugar do banho.</summary>
    public enum TipoDePeca { Nenhuma, Chuveiro, Pia, Tanque, Lavadora, Bacia, Lavatorio, Banheira, Bancada, Box, Armario }

    /// <summary>Diz o que a peça é pelo nome. A categoria não serve: no vínculo IFC, o chuveiro quase sempre chega como modelo
    /// genérico.</summary>
    public static class PecaPeloNome
    {
        // Vale a primeira linha que serve: a ordem é parte da regra. As de Nenhuma tiram o acessório e o móvel que levam o nome de
        // uma peça. O texto chega em minúsculas e sem acento.
        private static readonly (TipoDePeca Peca, Regex Sim, Regex Menos)[] Tabela =
        {
            Linha(TipoDePeca.Nenhuma,
                @"\bassento|\bcaixa (para bacia|acoplada (para|com))|\bcx\.? acoplada|\bcoluna (para|suspensa)|\bsifao|\bvalvula|" +
                @"\bpapeleira|\bpaper|\bbarra|grab rail|\bporta.?toalha|\bregistro d|hose bibb|\bponto de|\btirante|\babrigo|" +
                @"seat\b.*seat",
                // o que começa pelo nome da peça é a peça, com o acessório dela
                menos: @"\b(bacia|vaso)\b.*\bcom (caixa|barra)|(^|\| )(bacia|vaso|lavatorio|pia|cuba|tanque|chuveiro|ducha|banheira)\b"),
            Linha(TipoDePeca.Nenhuma,
                @"\bcama box|food ?box|\bh(obby|\.)? ?box|\bpingadeira|\bmontante|\bviga\b|\bmoldura|\breservatorio|caixa d.?agua|" +
                @"contrapiso|tanque de agua|\bralo\b"),
            Linha(TipoDePeca.Box, @"box\b|(porta|cabine) de chuveiro"),
            Linha(TipoDePeca.Nenhuma, @"ducha.?higienica"),
            // o espaço no fim conta: "chuveiro com desviador" é chuveiro, e "monocomando de chuveiro comum", não
            Linha(TipoDePeca.Nenhuma, @"monocomando.*(chuveiro|banho)|misturador.*banho|termostato", menos: @"\bducha\b|chuveiro.* com "),
            Linha(TipoDePeca.Chuveiro, @"chuveir|\bducha\b|\bshower\b", menos: @"automatic|sprinkler"),
            Linha(TipoDePeca.Banheira, @"banheira|jacuzzi|whirlpool|\bbath\b"),
            Linha(TipoDePeca.Nenhuma, @"torneira|misturador|monocomando|faucet|\bbica\b",
                menos: @"\bcuba\b|\bcom torneira|lavatorio e torneira"),
            Linha(TipoDePeca.Nenhuma, @"\bmictorio"),
            Linha(TipoDePeca.Bacia, @"\bbacia|\bvaso\b|toilet|privada", menos: @"cabine|cachepo|planta|\bflor|\bdecor"),
            Linha(TipoDePeca.Lavadora, @"lava.?roupa|\blavadora\b|\bmaquina (de )?lava|lava.?e.?seca|washing ?machine",
                menos: @"louca|dishwasher"),
            Linha(TipoDePeca.Nenhuma, @"\blava(r|dora)?[ -]?(de )?loucas?|dishwasher", menos: @"\bcuba|\bpia\b"),
            Linha(TipoDePeca.Tanque, @"\btanque\b"),
            Linha(TipoDePeca.Pia,
                @"\bpia\b|cuba.*(cozinha|\bcoz\b|embutir|\binox|stainless|\baco\b)|\bcoz(inha)?\b.*cuba|kitchen.*sink|sink.*kitchen",
                menos: @"\blavatorio|\bpia (de )?(banheiro|canto|parede)"),
            Linha(TipoDePeca.Lavatorio, @"lavator|lavabo mural|\bcubas?\b|cuba-|\bsink\b|basin|\bpia\b"),
            Linha(TipoDePeca.Nenhuma, @"\bfogao|\bcooktop|\bhob\b|\bgeladeira|\brefriger|\bfrigobar|\bcervejeira",
                menos: @"\bcozinha completa"),
            Linha(TipoDePeca.Bancada, @"\bbancadas?\d*\b|cozinha completa|leiaute cozinha"),
            Linha(TipoDePeca.Armario, @"\b(armarios?|roupeiros?|guarda[ -]?roupas?|wardrobes?|cabinets?)\b",
                menos: @"\b(aereo|suspens|superior|elevad|tecnic|eletric|hidrante|incendio|extintor|medidor|gas\b|quadro|rede\b|" +
                    @"telecom|dados|servidor|rack|espelho|puxador|dobradica|prateleira|gaveta\b|rodape|porta\b (d[eo]|para)|" +
                    @"de parede|wall\b|upper\b|overhead|fire|electri|power|data\b|network|medicine|mirror|handle|hinge|door\b)"),
        };

        private static readonly Regex Acento = new Regex(@"\p{Mn}"), Espacos = new Regex(@"[_\s]+");

        private static (TipoDePeca, Regex, Regex) Linha(TipoDePeca peca, string sim, string menos = null) =>
            (peca, new Regex(sim), menos == null ? null : new Regex(menos));

        /// <summary>A peça que o nome do elemento ou o do tipo dele diz. Cada um pode ser nulo ou vazio.</summary>
        public static TipoDePeca De(string nome, string tipo)
        {
            string n = Normalizar(nome ?? ""), t = Normalizar(tipo ?? "");
            string texto = n.Contains(t) ? n : $"{n} | {t}";
            foreach (var (peca, sim, menos) in Tabela)
                if (sim.IsMatch(texto) && (menos == null || !menos.IsMatch(texto))) return peca;
            return TipoDePeca.Nenhuma;
        }

        private static string Normalizar(string texto) =>
            Espacos.Replace(Acento.Replace(texto.ToLowerInvariant().Normalize(NormalizationForm.FormD), ""), " ").Trim();
    }
}
