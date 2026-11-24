using System;
using System.Collections.Generic;
using System.Linq;

namespace TrichesMEP.Hidro.Core.Geometria
{
    /// <summary>Câmera ortográfica que orbita um alvo, com Z para cima. A mesma conta orienta a câmera 3D da janela
    /// e posiciona os marcadores 2D desenhados sobre ela.</summary>
    public sealed class CameraOrbital
    {
        // Abaixo de 90° para o vetor "para cima" nunca ficar paralelo à direção de visada.
        private const double LimiteElevacao = Math.PI / 2 - 0.05;

        public Ponto Alvo { get; private set; }
        public double Azimute { get; private set; } = -Math.PI / 3;
        public double Elevacao { get; private set; } = Math.PI / 7;
        /// <summary>Menor que 1 aproxima além do enquadramento; maior afasta.</summary>
        public double Zoom { get; private set; } = 1;
        /// <summary>Extensão do modelo, em milímetros, que cabe na largura da tela.</summary>
        public double LarguraMm => Math.Max(1, _ajusteMm * Zoom);
        private double _ajusteMm = 1000;

        public Ponto Direcao => new Ponto(-Math.Cos(Elevacao) * Math.Cos(Azimute), -Math.Cos(Elevacao) * Math.Sin(Azimute), -Math.Sin(Elevacao));
        public Ponto Cima => new Ponto(-Math.Sin(Elevacao) * Math.Cos(Azimute), -Math.Sin(Elevacao) * Math.Sin(Azimute), Math.Cos(Elevacao));
        public Ponto Direita => new Ponto(-Math.Sin(Azimute), Math.Cos(Azimute), 0);

        public void Girar(double azimute, double elevacao)
        {
            Azimute += azimute;
            Elevacao = Math.Max(-LimiteElevacao, Math.Min(LimiteElevacao, Elevacao + elevacao));
        }

        /// <summary>Fator menor que 1 aproxima; maior afasta.</summary>
        public void Aproximar(double fator)
        {
            if (fator > 0 && !double.IsInfinity(fator)) Zoom = Math.Max(0.02, Math.Min(4, Zoom * fator));
        }

        /// <summary>Centraliza os pontos e ajusta a largura para caberem na tela, com a margem pedida, no giro atual.
        /// Refazer depois de cada giro mantém a peça ocupando a cena; o zoom do usuário é preservado.</summary>
        public void Enquadrar(IEnumerable<Ponto> pontos, double larguraPx, double alturaPx, double margemPx = 0)
        {
            var lista = pontos as IReadOnlyList<Ponto> ?? pontos.ToList();
            double utilX = larguraPx - 2 * margemPx, utilY = alturaPx - 2 * margemPx;
            if (lista.Count == 0 || !(utilX > 0) || !(utilY > 0)) return;
            Alvo = new Ponto((lista.Min(p => p.X) + lista.Max(p => p.X)) / 2, (lista.Min(p => p.Y) + lista.Max(p => p.Y)) / 2,
                (lista.Min(p => p.Z) + lista.Max(p => p.Z)) / 2);
            Ponto r = Direita, c = Cima;
            double meiaX = 0, meiaY = 0;
            foreach (var p in lista)
            {
                double dx = p.X - Alvo.X, dy = p.Y - Alvo.Y, dz = p.Z - Alvo.Z;
                meiaX = Math.Max(meiaX, Math.Abs(dx * r.X + dy * r.Y + dz * r.Z));
                meiaY = Math.Max(meiaY, Math.Abs(dx * c.X + dy * c.Y + dz * c.Z));
            }
            _ajusteMm = Math.Max(1, Math.Max(2 * meiaX * larguraPx / utilX, 2 * meiaY * larguraPx / utilY));
        }

        /// <summary>X e Y em pixels a partir do canto superior esquerdo; Z é a profundidade em milímetros além do alvo.</summary>
        public Ponto Projetar(Ponto p, double larguraPx, double alturaPx)
        {
            double dx = p.X - Alvo.X, dy = p.Y - Alvo.Y, dz = p.Z - Alvo.Z, escala = larguraPx / LarguraMm;
            Ponto r = Direita, c = Cima, d = Direcao;
            return new Ponto(larguraPx / 2 + (dx * r.X + dy * r.Y + dz * r.Z) * escala,
                alturaPx / 2 - (dx * c.X + dy * c.Y + dz * c.Z) * escala, dx * d.X + dy * d.Y + dz * d.Z);
        }
    }
}
