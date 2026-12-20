using System;
using System.Collections.Generic;
using System.Linq;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    public static partial class PlanejadorSanitario
    {
        // NBR 8160:1999, tabela 5 (capacidade do ramal) e tabela 1 (distância à tomada, em mm).
        private static readonly (int Dn, int CapacidadeUhc, int DistanciaVentiladaMm)[] Ramais =
        {
            (40,   3, 1000),
            (50,   6, 1200),
            (75,  20, 1800),
            (100, 160, 2400)
        };

        private static (int Dn, int DistanciaMaximaMm)? LimitesDaTomada(double dnRamalMm)
        {
            foreach (var faixa in Ramais)
                if (Math.Abs(faixa.Dn - dnRamalMm) <= TracadoRamal.ToleranciaDeDnMm)
                    return (faixa.Dn, faixa.DistanciaVentiladaMm);
            return null;
        }

        private static int DistanciaVentilada(int dn) => LimitesDaTomada(dn).Value.DistanciaMaximaMm;

        // Tabela 8. A faixa de carga se aplica antes de escolher o DN da ventilação.
        private const int MaximoUhcComBacia = 60;
        private const int MaximoUhcSemBacia = 36;

        private static int DnVentilacao(double uhc, bool comBacia)
        {
            if (comBacia) return uhc > 17 ? 75 : 50;
            return uhc <= 12 ? 40 : uhc <= 18 ? 50 : 75;
        }

        private static double Carga(PecaSanitaria p)
        {
            double minimo;
            switch (p.Tipo) // Tabela 3; estimativas de lavagem de piso são discriminadas na prévia.
            {
                case TipoPecaSanitaria.MictorioValvula:
                case TipoPecaSanitaria.Bacia: minimo = 6; break;
                case TipoPecaSanitaria.MictorioCaixa: minimo = 5; break;
                case TipoPecaSanitaria.MictorioAutomatico:
                case TipoPecaSanitaria.MaquinaLavarLouca: minimo = 2; break;
                case TipoPecaSanitaria.PiaCozinha:
                case TipoPecaSanitaria.Tanque:
                case TipoPecaSanitaria.MaquinaLavarRoupa: minimo = 3; break;
                case TipoPecaSanitaria.Chuveiro: minimo = p.UhcInformada.HasValue ? 2 : 4; break;
                case TipoPecaSanitaria.Lavatorio: minimo = p.UhcInformada.HasValue ? 1 : 2; break;
                default: return p.UhcInformada ?? 2;
            }
            return Math.Max(minimo, p.UhcInformada.GetValueOrDefault());
        }

        /// <summary>DN calculado na reunião de todas as descargas da rede, em mm. Sem descarga retorna null.</summary>
        public static double? DiametroColetorMinimo(IReadOnlyList<PecaSanitaria> pecas,TipoTrechoSanitario rede)
        {
            if(pecas==null || pecas.Any(p=>p==null)) throw new ArgumentException("Seleção de aparelhos inválida.");
            var fontes=pecas.Where(p=>Rede(p)==rede).ToArray();
            if(fontes.Length==0) return null;
            // Entradas de uma caixa contribuem com suas UHC uma vez; seu DN individual termina na caixa.
            var ligadas=new HashSet<PecaSanitaria>(LigarEntradas(fontes).Select(l=>l.Fonte));
            return DnRamal(fontes.Sum(Carga),fontes.Where(p=>!ligadas.Contains(p)).Max(Diametro));
        }

        public static TipoTrechoSanitario Rede(PecaSanitaria p)
        {
            if (p.Tipo == TipoPecaSanitaria.PiaCozinha || p.Tipo == TipoPecaSanitaria.MaquinaLavarLouca) return TipoTrechoSanitario.Gordura;
            if (p.Tipo == TipoPecaSanitaria.Tanque || p.Tipo == TipoPecaSanitaria.MaquinaLavarRoupa) return TipoTrechoSanitario.Servico;
            return TipoTrechoSanitario.Esgoto;
        }

        private const int DnMinimoBacia = 100;

        private static int Diametro(PecaSanitaria p)
        {
            int minimo = p.Tipo == TipoPecaSanitaria.Bacia ? DnMinimoBacia : p.Tipo == TipoPecaSanitaria.MictorioValvula ? 75 :
                Rede(p) == TipoTrechoSanitario.Gordura || p.Tipo == TipoPecaSanitaria.MaquinaLavarRoupa || p.Tipo == TipoPecaSanitaria.MictorioCaixa ? 50 : 40;
            return DnRamal(0, Math.Max(minimo, p.DnMm));
        }

        private static int DnRamal(double carga, double minimo)
        {
            foreach (var faixa in Ramais)
                if (carga <= faixa.CapacidadeUhc && faixa.Dn + TracadoRamal.ToleranciaDeDnMm >= minimo)
                    return faixa.Dn;
            throw new ArgumentException("A contribuição ou o diâmetro excede o intervalo de ramais previsto na tabela 5 da NBR 8160.");
        }

        private static bool PrecisaDeCaixa(PecaSanitaria p) =>
            p.Tipo == TipoPecaSanitaria.Chuveiro || p.Tipo == TipoPecaSanitaria.RaloSeco;

        // ABNT NBR 8160:1999, 5.1.1.2. O DN do corpo é independente do DN da saída.
        private const int MaximoUhcDaCaixa = 15;
        private static readonly (int Dn, int CapacidadeUhc)[] CorposDeCaixa =
        {
            (100, 6),
            (125, 10),
            (150, MaximoUhcDaCaixa)
        };

        private static int CorpoMinimo(double carga) => CorposDeCaixa.First(c => carga <= c.CapacidadeUhc).Dn;

        private static int CapacidadeDaCaixa(PecaSanitaria caixa)
        {
            // Faixas de UHC do corpo e da saída, limitadas a 15 UHC por caixa.
            int saida = Ramais.Where(r => r.Dn <= caixa.DnMm + TracadoRamal.ToleranciaDeDnMm)
                .Select(r => r.CapacidadeUhc).DefaultIfEmpty(0).Max();
            int corpo = CorposDeCaixa.Where(c => !caixa.DiametroCorpoMm.HasValue || caixa.DiametroCorpoMm.Value + 1e-7 >= c.Dn)
                .Select(c => c.CapacidadeUhc).DefaultIfEmpty(0).Max();
            return Math.Min(saida, corpo);
        }
    }
}
