using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    /// <summary>Uma peça da prumada vista pela ligação: onde está e se tem boca lateral livre.</summary>
    public sealed class PecaNaPrumada
    {
        public int ElementoId { get; }
        /// <summary>Centro da peça no eixo da prumada.</summary>
        public double ZMm { get; }
        /// <summary>Direção unitária da boca lateral; null = sem boca lateral (luva, redução, peça da ponta).</summary>
        public Ponto? Boca { get; }
        public bool BocaLivre { get; }
        public double DnBocaMm { get; }
        /// <summary>Conector da boca lateral; −1 sem boca.</summary>
        public int ConectorId { get; }

        public PecaNaPrumada(int elementoId, double zMm, Ponto? boca, bool bocaLivre, double dnBocaMm, int conectorId)
        {
            ElementoId = elementoId; ZMm = zMm; Boca = boca; BocaLivre = bocaLivre; DnBocaMm = dnBocaMm; ConectorId = conectorId;
        }
    }

    /// <summary>Decisões puras da ligação de um tubo de ventilação na prumada: piso, altura da junção, espera e lado livre.</summary>
    public static class LigacaoNaPrumada
    {
        public const double AlturaPadraoMm = 1200, AlturaMinimaMm = 300, AlturaMaximaMm = 3000;
        private const double FolgaMm = 1e-6, FolgaAngular = 1e-9;

        /// <summary>Lê a altura digitada em metros (vírgula ou ponto) e devolve em mm; só aceita de 0,30 a 3,00 m.</summary>
        public static bool LerAltura(string texto, out double alturaMm)
        {
            alturaMm = 0;
            if (!double.TryParse((texto ?? "").Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var m)) return false;
            var mm = m * 1000;
            if (!(mm >= AlturaMinimaMm - FolgaMm && mm <= AlturaMaximaMm + FolgaMm)) return false; // o !() recusa NaN
            alturaMm = mm;
            return true;
        }

        /// <summary>Piso é o nível de referência; se a ponta está na altura pedida ou acima, vale o pavimento de cima; o teto é o 1º nível acima de piso + altura.</summary>
        public static bool Piso(double zReferenciaMm, IReadOnlyCollection<double> niveisMm, IReadOnlyCollection<double> pavimentosMm,
            double zPontaMm, double alturaMm, out double pisoMm, out double? seguinteMm)
        {
            var lista = pavimentosMm.Count > 0 ? pavimentosMm : niveisMm;
            var piso = zReferenciaMm;
            pisoMm = piso; seguinteMm = null;
            if (zPontaMm >= piso + alturaMm - FolgaMm)
            {
                var acima = lista.Where(n => n > zPontaMm).ToList();
                if (acima.Count == 0) return false;
                piso = acima.Min();
            }
            pisoMm = piso;
            var seguintes = lista.Where(n => n > piso + alturaMm).ToList();
            if (seguintes.Count > 0) seguinteMm = seguintes.Min();
            return true;
        }

        private static double Teto(double? zSeguinteMm, double zTopoMm, double dnPrumadaMm) =>
            Math.Min(zTopoMm, zSeguinteMm ?? double.PositiveInfinity) - 2 * dnPrumadaMm;

        /// <summary>Menor altura a partir do pedido que fica a 3 DN de toda peça e a 2 DN das pontas; null se não cabe.</summary>
        public static double? Altura(double zPedidoMm, double? zSeguinteMm, double zBaseMm, double zTopoMm, double dnPrumadaMm,
            IEnumerable<PecaNaPrumada> pecas)
        {
            var lista = pecas.ToList();
            var lo = Math.Max(zPedidoMm, zBaseMm + 2 * dnPrumadaMm);
            var hi = Teto(zSeguinteMm, zTopoMm, dnPrumadaMm);
            var candidatos = new[] { lo }.Concat(lista.Select(p => p.ZMm + 3 * dnPrumadaMm).Where(z => z > lo)).OrderBy(z => z);
            foreach (var z in candidatos)
            {
                if (z > hi) break;
                if (lista.All(p => Math.Abs(z - p.ZMm) >= 3 * dnPrumadaMm - FolgaMm)) return z;
            }
            return null;
        }

        /// <summary>Boca livre, do DN da ventilação e a 45° para baixo.</summary>
        public static bool ServeDeEspera(PecaNaPrumada peca, double dnVentMm)
        {
            if (!peca.Boca.HasValue || !peca.BocaLivre || Math.Abs(peca.DnBocaMm - dnVentMm) > 0.5) return false;
            var b = peca.Boca.Value;
            var norma = Math.Sqrt(b.X * b.X + b.Y * b.Y + b.Z * b.Z);
            if (norma < FolgaMm) return false;
            var graus = Math.Acos(Math.Max(-1, Math.Min(1, -b.Z / norma))) * 180 / Math.PI;
            return Math.Abs(graus - 45) <= PlanoInspecao.ToleranciaAngularGraus;
        }

        /// <summary>A espera mais baixa que serve, entre a altura pedida (menos 0,5 mm) e o teto da prumada; null se não há.</summary>
        public static PecaNaPrumada Espera(IEnumerable<PecaNaPrumada> pecas, double zPedidoMm, double? zSeguinteMm,
            double zTopoMm, double dnPrumadaMm, double dnVentMm)
        {
            var hi = Teto(zSeguinteMm, zTopoMm, dnPrumadaMm);
            return pecas.Where(p => ServeDeEspera(p, dnVentMm) && p.ZMm >= zPedidoMm - 0.5 && p.ZMm <= hi)
                        .OrderBy(p => p.ZMm).FirstOrDefault();
        }

        private static bool NoPavimento(PecaNaPrumada p, double zPisoMm, double? zSeguinteMm) =>
            p.ZMm >= zPisoMm && (!zSeguinteMm.HasValue || p.ZMm < zSeguinteMm.Value);

        /// <summary>O lado (horizontal) está livre se nenhuma boca do pavimento aponta para menos de 90° dele.</summary>
        public static bool LadoLivre(Ponto lado, IEnumerable<PecaNaPrumada> pecas, double zPisoMm, double? zSeguinteMm)
        {
            var nLado = Math.Sqrt(lado.X * lado.X + lado.Y * lado.Y);
            foreach (var p in pecas)
            {
                if (!p.Boca.HasValue || !NoPavimento(p, zPisoMm, zSeguinteMm)) continue;
                var b = p.Boca.Value;
                var h = Math.Sqrt(b.X * b.X + b.Y * b.Y);
                if (h < 0.1) continue;
                // folga numérica: 90° exatos dá produto ~0 e conta como livre
                if ((b.X * lado.X + b.Y * lado.Y) / (h * nLado) > FolgaAngular) return false;
            }
            return true;
        }

        private static string Metros(double cm) =>
            (cm / 100).ToString("0.00", CultureInfo.InvariantCulture).Replace('.', ',');

        /// <summary>Avisa de espera que serve abaixo da altura pedida e de bocas livres que não servem; null se nada a avisar.</summary>
        public static string Aviso(IEnumerable<PecaNaPrumada> pecas, double zPisoMm, double zPedidoMm, double? zSeguinteMm,
            double dnVentMm, PecaNaPrumada usada)
        {
            var doPavimento = pecas.Where(p => !ReferenceEquals(p, usada) && NoPavimento(p, zPisoMm, zSeguinteMm)).ToList();
            var frases = new List<string>();
            var abaixo = doPavimento.Where(p => ServeDeEspera(p, dnVentMm) && p.ZMm < zPedidoMm - 0.5).OrderByDescending(p => p.ZMm).FirstOrDefault();
            // Trunca para o centímetro de baixo: a cota informada nunca passa da espera, então Espera acerta.
            var cmAbaixo = abaixo == null ? 0 : Math.Floor((abaixo.ZMm - zPisoMm) / 10 + FolgaMm);
            if (abaixo != null && cmAbaixo * 10 >= AlturaMinimaMm)
            {
                var h = Metros(cmAbaixo);
                frases.Add($"Há uma espera livre na prumada a {h} m, abaixo da altura pedida. Para usá-la, informe {h} m.");
            }
            var alturas = doPavimento.Where(p => p.Boca.HasValue && p.BocaLivre && !ServeDeEspera(p, dnVentMm))
                                     .OrderBy(p => p.ZMm).Select(p => Metros(Math.Round((p.ZMm - zPisoMm) / 10)) + " m").ToList();
            if (alturas.Count > 0)
            {
                var lista = alturas.Count == 1 ? alturas[0] : string.Join(", ", alturas.Take(alturas.Count - 1)) + " e " + alturas.Last();
                frases.Add($"A prumada tem boca livre que não serve de espera (tê, braço para cima ou outro DN) a {lista}.");
            }
            return frases.Count == 0 ? null : string.Join(" ", frases);
        }
    }
}
