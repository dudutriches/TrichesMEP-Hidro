using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.Shafts
{
    /// <summary>Um pedaço do elemento: uma região em planta, do fundo ao topo, em cotas do projeto aberto.</summary>
    internal sealed class Bloco
    {
        private readonly double _minimoX, _maximoX, _minimoY, _maximoY;

        internal Bloco(RegiaoEmPlanta regiao, double fundoMm, double topoMm, bool aproximado)
        {
            Regiao = regiao; FundoMm = fundoMm; TopoMm = topoMm; Aproximado = aproximado;
            _minimoX = regiao.Contorno.Min(p => p.X); _maximoX = regiao.Contorno.Max(p => p.X);
            _minimoY = regiao.Contorno.Min(p => p.Y); _maximoY = regiao.Contorno.Max(p => p.Y);
        }

        internal RegiaoEmPlanta Regiao { get; }
        internal double FundoMm { get; }
        internal double TopoMm { get; }
        /// <summary>De uma face inclinada, que vale pela cota mais baixa, ou com a envoltória no lugar do contorno.</summary>
        internal bool Aproximado { get; }

        /// <summary>A caixa em planta deste contém a do outro. É a conta barata que vem antes da cara.</summary>
        internal bool CaixaContem(Bloco outro, double folgaMm) =>
            _minimoX <= outro._minimoX + folgaMm && _maximoX >= outro._maximoX - folgaMm &&
            _minimoY <= outro._minimoY + folgaMm && _maximoY >= outro._maximoY - folgaMm;

        /// <summary>O contorno com a cota do fundo em Z.</summary>
        internal IReadOnlyList<Ponto> NoFundo() => Regiao.Contorno.Select(p => new Ponto(p.X, p.Y, FundoMm)).ToList();
    }

    /// <summary>A geometria do elemento em blocos. Mudam de posição os pontos, nunca os sólidos.</summary>
    internal static class PrismaDoElemento
    {
        private const double NormalDeFaceVertical = 0.01; // a componente Z, em módulo
        private const double MesmaCotaMm = 1, MesmaBordaMm = 1, PassoDaBordaMm = 100;

        /// <summary>Um bloco por face virada para baixo, com o contorno e os furos dela, do fundo da face ao topo do volume. A
        /// face curva e a malha entram pela envoltória.</summary>
        internal static IReadOnlyList<Bloco> PelasFaces(GeometryElement geometria, Transform paraHost) =>
            Volumes(geometria, paraHost).SelectMany(v => DoVolume(v.Volume, v.ParaHost))
                .Concat(Malhas(geometria, paraHost).SelectMany(Envolver)).ToList();

        /// <summary>Um bloco por volume ou malha, pela envoltória.</summary>
        internal static IReadOnlyList<Bloco> PelaEnvoltoria(GeometryElement geometria, Transform paraHost) =>
            Volumes(geometria, paraHost).Select(v => Pontos(v.Volume, v.ParaHost)).Concat(Malhas(geometria, paraHost))
                .SelectMany(Envolver).ToList();

        /// <summary>Um bloco pela caixa do elemento. Vazio quando o Revit não tem a caixa.</summary>
        internal static IReadOnlyList<Bloco> PelaCaixa(Element elemento, Transform paraHost)
        {
            using (BoundingBoxXYZ caixa = elemento.get_BoundingBox(null))
                return caixa == null ? Array.Empty<Bloco>() : Envolver(VigasDaPrevia.Cantos(caixa.Min, caixa.Max)
                    .Select(canto => paraHost.OfPoint(canto).EmMm()).ToList()).ToArray();
        }

        /// <summary>Um bloco só em volta de todos, que são um ou mais.</summary>
        internal static Bloco Juntar(IReadOnlyList<Bloco> blocos) =>
            EnvolverAte(blocos.Max(bloco => bloco.TopoMm), blocos.SelectMany(bloco => bloco.NoFundo()).ToList()).Single();

        /// <summary>As camadas da mesma parede num bloco só, antes de cada uma virar uma parte dela. Uma camada aproximada basta
        /// para a parede ser.</summary>
        internal static IReadOnlyList<Bloco> JuntarCamadas(IReadOnlyList<Bloco> blocos)
        {
            if (blocos.Count < 2) return blocos;
            bool aproximado = blocos.Any(bloco => bloco.Aproximado);
            return CamadasDaParede.Juntar(blocos.Select(bloco => (bloco.Regiao, bloco.FundoMm, bloco.TopoMm)).ToList())
                .Select(pedaco => new Bloco(pedaco.Regiao, pedaco.FundoMm, pedaco.TopoMm, aproximado)).ToList();
        }

        private static IReadOnlyList<Bloco> DoVolume(Solid volume, Transform paraHost)
        {
            List<Ponto> pontos = Pontos(volume, paraHost);
            double topoMm = pontos.Max(p => p.Z);
            var faces = volume.Faces.Cast<Face>().Select(face => (Face: face, ParaCima: ParaCima(face, paraHost))).ToList();
            var viradas = faces.Where(f => f.ParaCima < -NormalDeFaceVertical).ToList();
            // Sem face para baixo, é uma superfície solta, como a do forro sem espessura: vale a que está virada para cima.
            if (viradas.Count == 0) viradas = faces.Where(f => f.ParaCima > NormalDeFaceVertical).ToList();
            List<Bloco> blocos = viradas.SelectMany(f => DaFace(f.Face, paraHost, topoMm)).ToList();
            // Exists, e não Any, que leva o dobro do tempo: a laje nervurada num sólido só compara milhares de blocos entre si.
            return blocos.Count == 0 ? Envolver(pontos).ToList()
                : blocos.Where(bloco => !blocos.Exists(outro => Cobre(outro, bloco))).ToList();
        }

        private static double ParaCima(Face face, Transform paraHost)
        {
            if (face is PlanarFace plana) return paraHost.OfVector(plana.FaceNormal).Z;
            using (BoundingBoxUV caixa = face.GetBoundingBox())
                return paraHost.OfVector(face.ComputeNormal((caixa.Min + caixa.Max) / 2)).Z;
        }

        private static IEnumerable<Bloco> DaFace(Face face, Transform paraHost, double topoMm)
        {
            List<List<Ponto>> lacos = face.GetEdgesAsCurveLoops().Select(laco => Laco(laco, paraHost)).ToList();
            List<Ponto> pontos = lacos.SelectMany(laco => laco).ToList();
            if (!(face is PlanarFace)) return EnvolverAte(topoMm, pontos);
            double fundoMm = pontos.Min(p => p.Z);
            bool inclinada = pontos.Max(p => p.Z) - fundoMm > MesmaCotaMm;
            return ContornosEmPlanta.Separar(lacos.Select(EmPlanta))
                .Select(regiao => new Bloco(regiao, fundoMm, topoMm, inclinada));
        }

        // O último ponto de cada curva é o primeiro da seguinte.
        internal static List<Ponto> Laco(CurveLoop laco, Transform paraHost) => laco.Select(curva => curva.Tessellate())
            .SelectMany(pontos => pontos.Take(pontos.Count - 1)).Select(p => paraHost.OfPoint(p).EmMm()).ToList();

        internal static IReadOnlyList<Ponto> EmPlanta(List<Ponto> laco) => laco.Select(p => new Ponto(p.X, p.Y, 0)).ToList();

        /// <summary>O outro desce mais e já ocupa o lugar do bloco, como a mesa de baixo do perfil I sob a de cima e a parede sob
        /// a verga da janela. No rebaixo da laje, a borda também coincide, mas o outro tem ali um furo.</summary>
        private static bool Cobre(Bloco outro, Bloco bloco) => outro.FundoMm < bloco.FundoMm - MesmaCotaMm &&
            outro.CaixaContem(bloco, MesmaBordaMm) && CobreABorda(outro.Regiao, bloco.Regiao);

        // À parte: o que captura variável aloca a cada chamada, mesmo quando a cota ou a caixa já recusa.
        internal static bool CobreABorda(RegiaoEmPlanta outro, RegiaoEmPlanta bloco) => !outro.Furos.Any(bloco.Sobrepoe) &&
            Borda(bloco.Contorno).All(ponto => outro.Cobre(ponto, MesmaBordaMm));

        // Só os cantos não bastam: a verga entre as pernas de um núcleo em U encosta nele pelos quatro.
        private static IEnumerable<Ponto> Borda(IReadOnlyList<Ponto> contorno)
        {
            for (int i = 0; i < contorno.Count; i++)
            {
                Ponto de = contorno[i], ate = contorno[(i + 1) % contorno.Count];
                double dx = ate.X - de.X, dy = ate.Y - de.Y;
                int trechos = 2 + (int)(Math.Max(Math.Abs(dx), Math.Abs(dy)) / PassoDaBordaMm);
                for (int j = 0; j < trechos; j++) yield return new Ponto(de.X + dx * j / trechos, de.Y + dy * j / trechos, 0);
            }
        }

        private static IEnumerable<Bloco> Envolver(IReadOnlyList<Ponto> pontos) => EnvolverAte(pontos.Max(p => p.Z), pontos);

        // Nada quando os pontos não têm área em planta.
        private static IEnumerable<Bloco> EnvolverAte(double topoMm, IReadOnlyList<Ponto> pontos) =>
            ContornosEmPlanta.Separar(new[] { CorpoImplantacao.Envoltoria(pontos, 0) })
                .Select(regiao => new Bloco(regiao, pontos.Min(p => p.Z), topoMm, true));

        /// <summary>Um sólido do IFC pode ter volumes soltos, cada um com o seu topo.</summary>
        private static IEnumerable<(Solid Volume, Transform ParaHost)> Volumes(GeometryElement geometria, Transform paraHost)
        {
            foreach (Tuple<Solid, Transform> solido in CorpoImplantacao.Solidos(geometria, paraHost))
            {
                IList<Solid> partes = Separar(solido.Item1);
                try
                {
                    foreach (Solid volume in partes.DefaultIfEmpty(solido.Item1)) yield return (volume, solido.Item2);
                }
                finally
                {
                    // São cópias. O sólido inteiro é do Revit, e não entra aqui.
                    foreach (Solid parte in partes) parte.Dispose();
                }
            }
        }

        // Vazio quando não se separa, como pode acontecer com o sólido aberto: ele fica inteiro.
        private static IList<Solid> Separar(Solid solido)
        {
            try { return SolidUtils.SplitVolumes(solido); }
            catch (Exception ex) when (VigasDaPrevia.FalhaGeometrica(ex)) { return Array.Empty<Solid>(); }
        }

        private static List<Ponto> Pontos(Solid volume, Transform paraHost) => volume.Edges.Cast<Edge>()
            .SelectMany(aresta => aresta.Tessellate()).Select(p => paraHost.OfPoint(p).EmMm()).ToList();

        // Os sólidos vêm de CorpoImplantacao, que não lê malha.
        private static IEnumerable<List<Ponto>> Malhas(GeometryElement geometria, Transform paraHost)
        {
            if (geometria == null) yield break;
            foreach (GeometryObject objeto in geometria)
            {
                if (objeto is Mesh malha && malha.NumTriangles > 0)
                    yield return malha.Vertices.Select(p => paraHost.OfPoint(p).EmMm()).ToList();
                if (!(objeto is GeometryInstance instancia)) continue;
                foreach (List<Ponto> daInstancia in
                    Malhas(instancia.GetSymbolGeometry(), paraHost.Multiply(instancia.Transform))) yield return daInstancia;
            }
        }
    }
}
