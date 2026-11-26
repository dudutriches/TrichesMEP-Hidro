using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.FerramentasMep
{
    public enum MotivoSemEixo { Nenhum, Travada, Solta }

    /// <summary>Eixo em torno do qual a conexão gira; origem e direção zeradas quando há motivo.</summary>
    public sealed class EixoDeGiro
    {
        public EixoDeGiro(Ponto origemMm, Ponto direcao, MotivoSemEixo motivo)
        {
            OrigemMm = origemMm; Direcao = direcao; Motivo = motivo;
        }

        public Ponto OrigemMm { get; }
        public Ponto Direcao { get; }
        public MotivoSemEixo Motivo { get; }
    }

    public static class GiroDeConexao
    {
        /// <summary>Com exatamente uma ponta ligada, o eixo é a origem e a direção dela.</summary>
        public static EixoDeGiro Eixo(IReadOnlyList<ConectorMep> conectores)
        {
            var ligados = conectores.Where(c => c.Ligado).ToList();
            if (ligados.Count == 0) return new EixoDeGiro(default, default, MotivoSemEixo.Solta);
            if (ligados.Count > 1) return new EixoDeGiro(default, default, MotivoSemEixo.Travada);
            return new EixoDeGiro(ligados[0].OrigemMm, Vetor.Unitario(ligados[0].Direcao), MotivoSemEixo.Nenhum);
        }

        /// <summary>Vira o eixo para quem olha a vista, para positivo ser anti-horário na tela. Vista paralela ao eixo
        /// (corte que o mostra deitado) não dá sentido na tela e mantém o eixo.</summary>
        public static Ponto OrientarPelaVista(Ponto eixo, Ponto direcaoDaVista) =>
            Vetor.Produto(eixo, direcaoDaVista) < -1e-6 ? Vetor.Escalar(eixo, -1) : eixo;

        public const double LimiteGraus = 360;

        /// <summary>Ângulo digitado no Girar livre, com vírgula ou ponto; só vale de −360° a 360°.</summary>
        public static bool TentarLerGraus(string texto, out double graus) =>
            double.TryParse((texto ?? "").Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out graus)
            && Math.Abs(graus) <= LimiteGraus;

        /// <summary>Texto do aviso; nulo quando há eixo.</summary>
        public static string Texto(MotivoSemEixo m)
        {
            switch (m)
            {
                case MotivoSemEixo.Travada: return "A conexão tem as duas pontas ligadas e não pode girar. Desligue uma das pontas e tente de novo.";
                case MotivoSemEixo.Solta: return "A conexão não está ligada a nenhum tubo, então não há eixo para girar.";
                default: return null;
            }
        }
    }
}
