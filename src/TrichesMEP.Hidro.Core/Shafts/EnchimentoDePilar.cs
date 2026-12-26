using System;
using System.Collections.Generic;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>O fundo ou a ponta inteira do shaft acompanha uma face do pilar, inclusive sob o acabamento da parede.</summary>
    internal sealed class EnchimentoDePilar
    {
        private const double AcabamentoMm = 30; // só reconhece o alinhamento, sem descontar nada do obstáculo
        private const double ContatoMm = GeradorDeCandidatos.RecuoDeContatoMm;

        private EnchimentoDePilar(FaceDeApoio pilar, bool lateral, int? ponta)
        {
            Pilar = pilar.Apoio; Lateral = lateral; Ponta = ponta;
            Normal = LocalDeShaft.Frente(pilar.Direcao);
        }

        internal string Pilar { get; }
        internal bool Lateral { get; }
        internal Ponto Normal { get; }
        // Vértice do fundo alinhado com a quina. No meio da face ainda se exige um apoio na ponta.
        internal int? Ponta { get; }

        // Projeta a face estrutural sobre a parede acabada. Uma parede longa pode esconder os dois limites do pilar.
        internal static IEnumerable<double> Inicios(FaceDeApoio parede, IReadOnlyList<FaceDeApoio> pilares, double larguraMm)
        {
            if (parede.EhPilar) yield break;
            foreach (var pilar in pilares)
            {
                if (pilar.ComprimentoMm < larguraMm - Medida.Epsilon || Dot(pilar.Direcao, parede.Direcao) <= 0) continue;
                var v = Vetor(pilar.Inicio, parede.Inicio);
                double recuo = Dot(v, LocalDeShaft.Frente(pilar.Direcao));
                if (recuo < -ContatoMm || recuo > AcabamentoMm + Medida.Epsilon ||
                    Math.Abs(Cross(pilar.Direcao, parede.Direcao)) * pilar.ComprimentoMm > ContatoMm) continue;
                double inicio = -Dot(v, parede.Direcao);
                yield return inicio;
                yield return inicio + pilar.ComprimentoMm - larguraMm;
            }
        }

        internal static EnchimentoDePilar Ler(LocalDeShaft local, IReadOnlyList<FaceDeApoio> pilares)
        {
            var r = local.Retangulo;
            foreach (var pilar in pilares)
            {
                var normal = LocalDeShaft.Frente(pilar.Direcao);
                var meio = Vetor(pilar.Inicio, local.Centro);
                double fora = Dot(meio, normal);
                if (fora <= 0) continue;
                bool lateral = Math.Abs(Dot(local.Direcao, normal)) > 0.5;
                double ateFace = (lateral ? local.Dimensoes.LarguraMm : local.Dimensoes.ProfundidadeMm) / 2;
                if (Math.Abs(fora - ateFace) > AcabamentoMm + Medida.Epsilon) continue;
                int a = lateral && Dot(local.Direcao, normal) < 0 ? 1 : 0;
                Ponto de = Vetor(pilar.Inicio, r[a]), ate = Vetor(pilar.Inicio, r[lateral ? 3 - a : 1]);
                double inicio = Dot(de, pilar.Direcao), fim = Dot(ate, pilar.Direcao);
                double distancia = Dot(de, normal), outra = Dot(ate, normal);
                if (Math.Abs(distancia - outra) > ContatoMm || Math.Min(distancia, outra) < -ContatoMm ||
                    Math.Max(distancia, outra) > AcabamentoMm + Medida.Epsilon || Math.Min(inicio, fim) < -ContatoMm ||
                    Math.Max(inicio, fim) > pilar.ComprimentoMm + ContatoMm) continue;
                bool NaQuina(double x) => x <= ContatoMm || x >= pilar.ComprimentoMm - ContatoMm;
                int? ponta = NaQuina(inicio) ? a : !lateral && NaQuina(fim) ? 1 : (int?)null;
                return new EnchimentoDePilar(pilar, lateral, ponta);
            }
            return null;
        }
    }
}
