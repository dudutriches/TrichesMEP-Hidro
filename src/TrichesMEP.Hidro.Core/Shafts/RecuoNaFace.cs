using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Trecho de uma face entre dois retornos ou atrás de um armário com frente conhecida.</summary>
    internal sealed class RecuoNaFace
    {
        private const double ContatoMm = GeradorDeCandidatos.RecuoDeContatoMm;
        private const double RodapeMaximoMm = 200;

        private RecuoNaFace(double inicio, double fim, double fundo, PecaLida armario = null)
        {
            InicioMm = inicio; FimMm = fim; FundoMm = fundo; Armario = armario;
        }

        internal double InicioMm { get; }
        internal double FimMm { get; }
        internal double FundoMm { get; }
        internal PecaLida Armario { get; }

        // Só as pontas evitam deixar duas tiras sem uso. A metade da frente do móvel fica reservada à marcenaria.
        internal int? Ponta(double centro, DimensoesDoShaft tamanho)
        {
            double esquerda = centro - tamanho.LarguraMm / 2 - InicioMm, direita = FimMm - centro - tamanho.LarguraMm / 2;
            if (Math.Min(esquerda, direita) < -ContatoMm ||
                (Armario != null && 2 * tamanho.ProfundidadeMm > FundoMm + Medida.Epsilon)) return null;
            return esquerda <= ContatoMm ? 0 : direita <= ContatoMm ? 1 : (int?)null;
        }

        internal static IEnumerable<RecuoNaFace> Ler(FaceDeApoio fundo, IReadOnlyList<FaceDeApoio> faces,
            PavimentoLido andar, IReadOnlyList<PecaLida> pecas)
        {
            Ponto frente = LocalDeShaft.Frente(fundo.Direcao);
            var lados = new List<(double X, double Avanco, bool Inicio)>();
            foreach (var lado in faces)
            {
                // Só conta a face perpendicular que chega ao fundo e olha para dentro do recuo.
                if (Math.Abs(Dot(lado.Direcao, fundo.Direcao)) * lado.ComprimentoMm > Tolerancia) continue;
                var v = Vetor(fundo.Inicio, lado.Inicio);
                double x = Dot(v, fundo.Direcao);
                if (x < -ContatoMm || x > fundo.ComprimentoMm + ContatoMm) continue;
                double a = Dot(v, frente), b = a + Dot(lado.Direcao, frente) * lado.ComprimentoMm;
                if (Math.Min(a, b) > ContatoMm || Math.Max(a, b) <= ContatoMm) continue;
                lados.Add((x, Math.Max(a, b), Dot(LocalDeShaft.Frente(lado.Direcao), fundo.Direcao) > 0));
            }
            lados.Sort((a, b) => a.X.CompareTo(b.X));
            for (int i = 1; i < lados.Count; i++)
            {
                var a = lados[i - 1]; var b = lados[i];
                if (!a.Inicio || b.Inicio) continue;
                double largura = b.X - a.X, profundidade = Math.Min(a.Avanco, b.Avanco);
                double area = Medida.SemRuido(largura * profundidade);
                if (largura > MedidaDoVao.LadoMaximoMm + Medida.Epsilon || profundidade > largura + Medida.Epsilon ||
                    area < MedidaDoVao.AreaMinimaMm2 || area > MedidaDoVao.AreaMaximaMm2) continue;
                var recuo = new RecuoNaFace(a.X, b.X, profundidade);
                if (recuo.Livre(fundo, andar, pecas)) yield return recuo;
            }
            foreach (var peca in pecas)
            {
                if (peca.Tipo != TipoDePeca.Armario || !peca.Frente.HasValue || peca.TopoMm <= andar.NivelMm ||
                    peca.FundoMm > andar.NivelMm + RodapeMaximoMm || Dot(peca.Frente.Value, frente) <= 0 ||
                    Math.Abs(Cross(peca.Frente.Value, frente)) > Medida.Epsilon) continue;
                var recuo = FundoDoArmario(fundo, frente, peca);
                if (recuo != null && recuo.Livre(fundo, andar, pecas)) yield return recuo;
            }
        }

        private static RecuoNaFace FundoDoArmario(FaceDeApoio fundo, Ponto frente, PecaLida peca)
        {
            if (peca.Corpo.Furos.Count != 0) return null;
            var cantos = FaceDeApoio.Cantos(peca.Corpo.Contorno).Select(p => Vetor(fundo.Inicio, p))
                .Select(v => (X: Dot(v, fundo.Direcao), Y: Dot(v, frente))).ToList();
            if (cantos.Count != 4 || Math.Abs(cantos.Min(c => c.Y)) > ContatoMm) return null;
            double a = cantos.Min(c => c.X), b = cantos.Max(c => c.X), profundidade = cantos.Max(c => c.Y);
            if (a < -ContatoMm || b > fundo.ComprimentoMm + ContatoMm || profundidade <= ContatoMm) return null;
            foreach (double x in new[] { a, b })
                foreach (double y in new[] { 0.0, profundidade })
                    if (!cantos.Any(c => Math.Abs(c.X - x) <= ContatoMm && Math.Abs(c.Y - y) <= ContatoMm)) return null;
            return new RecuoNaFace(a, b, profundidade, peca);
        }

        private bool Livre(FaceDeApoio face, PavimentoLido andar, IReadOnlyList<PecaLida> pecas)
        {
            // Ultrapassa a boca em 1 mm para distinguir um recuo aberto de uma caixa fechada.
            var tamanho = new DimensoesDoShaft(FimMm - InicioMm, FundoMm + 2 * ContatoMm);
            var area = face.Local((InicioMm + FimMm) / 2, tamanho, false).Recuado(ContatoMm, ContatoMm);
            return !andar.Apoios.Any(a => a.Regiao.Sobrepoe(area)) &&
                !andar.Da(CategoriaDoPrisma.PortaOuJanela, CategoriaDoPrisma.Escada, CategoriaDoPrisma.NaoClassificado)
                    .Any(a => a.Regiao.Sobrepoe(area)) && !pecas.Any(p => p != Armario && p.Corpo.Sobrepoe(area));
        }
    }
}
