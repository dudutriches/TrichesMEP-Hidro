using System;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    /// <summary>Altera o eixo de um tubo até o vértice de uma conexão. A bolsa da peça pode
    /// consumir parte do trecho pelo lado do encaixe. As ligações do restante do tubo são preservadas.</summary>
    internal sealed class TrechoParaEncaixe
    {
        private const double ToleranciaPes = TracadoRamal.ToleranciaDeLigacaoMm / Medida.MmPorPe;
        private readonly Pipe _tubo;
        private readonly LocationCurve _local;
        private readonly int _indiceMantido;
        private readonly int _idMantido;
        private readonly int _idBoca;
        private readonly XYZ _pontaMantida;
        private readonly XYZ _encontro;
        private readonly ElementId _tipo;
        private readonly ElementId _sistema;
        private readonly double _dn;
        private readonly LigacoesProtegidasDoTubo _ligacoes;
        private readonly XYZ _translacao;

        internal TrechoParaEncaixe(Pipe tubo, int indiceMantido, XYZ pontaMantida, XYZ encontro, bool protegerSistemasVizinhos = false,
            bool levarPontaLigada = false, double giroMaximoGraus = 1)
        {
            _tubo = tubo;
            _local = tubo.Location as LocationCurve;
            if (!(_local?.Curve is Line linha) || tubo.Pinned)
                throw new InvalidOperationException("O encaixe exige um tubo reto e desafixado.");
            if (pontaMantida.DistanceTo(encontro) <= tubo.Document.Application.ShortCurveTolerance)
                throw new InvalidOperationException("O trecho a manter é curto demais para o encaixe.");
            _indiceMantido = indiceMantido;
            _pontaMantida = pontaMantida;
            _encontro = encontro;
            _tipo = tubo.GetTypeId();
            _sistema = LeituraDeTubo.Sistema(tubo)?.Id;
            _dn = tubo.Diameter;
            var mantida = ConexoesDaPrevia.Ponta(tubo, linha.GetEndPoint(indiceMantido));
            _idMantido = mantida.Id;
            _idBoca = ConectoresRevit.Pontas(tubo).Single(c => c.Id != _idMantido).Id;
            if (Boca.IsConnected)
                throw new InvalidOperationException("A ponta do tubo que receberia a conexão já está ligada.");
            if (mantida.IsConnected && !levarPontaLigada && mantida.Origin.DistanceTo(pontaMantida) > ToleranciaPes)
                throw new InvalidOperationException("O alinhamento deslocaria uma ponta já ligada do tubo.");
            // Como no plugin de referência, o tubo translada até a ponta mantida e o Revit leva junto a peça ligada nela.
            bool acompanhar = levarPontaLigada && mantida.IsConnected;
            // A declividade só inclina a peça ligada. O giro em planta, que só o Tê pede, vai até a tolerância da junção: além dela, arrastaria a rede.
            // Medido como desvio lateral no espaço: no ramal quase nivelado é o próprio giro; na prumada fora do prumo é quase zero.
            XYZ eixo = linha.Direction;
            if (acompanhar && Math.Abs(eixo.CrossProduct((encontro - pontaMantida).Normalize()).Z) >
                Math.Sin(giroMaximoGraus * Math.PI / 180) * new XYZ(eixo.X, eixo.Y, 0).GetLength() + 1e-9)
                throw new InvalidOperationException("Para chegar ao ângulo da conexão, o ramal giraria em planta e arrastaria a peça já ligada a ele. " +
                    "Desconecte essa ponta ou acerte o ângulo do ramal antes.");
            if (acompanhar && !mantida.Origin.IsAlmostEqualTo(pontaMantida)) _translacao = pontaMantida - mantida.Origin;
            _ligacoes = new LigacoesProtegidasDoTubo(tubo, _idBoca, protegerSistemasVizinhos, acompanhar);
        }

        internal Connector Boca => ConectoresRevit.DoRevit(_tubo, _idBoca)
            ?? throw new InvalidOperationException("O Revit alterou a identificação da ponta de encaixe.");

        internal void Ajustar()
        {
            if (_translacao != null)
            {
                ElementTransformUtils.MoveElement(_tubo.Document, _tubo.Id, _translacao);
                _tubo.Document.Regenerate();
            }
            XYZ inicio = _indiceMantido == 0 ? _pontaMantida : _encontro;
            XYZ fim = _indiceMantido == 0 ? _encontro : _pontaMantida;
            Curve atual = _local.Curve;
            if (atual.GetEndPoint(0).DistanceTo(inicio) > 1e-8 || atual.GetEndPoint(1).DistanceTo(fim) > 1e-8)
                _local.Curve = Line.CreateBound(inicio, fim);
        }

        internal static void ConferirDirecao(Pipe tubo, XYZ direcaoAntes)
        {
            // Comparar em 3D inclusive em trechos curtos, nos quais uma pequena mudança de cota alteraria a inclinação.
            if (!((tubo.Location as LocationCurve)?.Curve is Line linha))
                throw new InvalidOperationException("A montagem alteraria o eixo reto de um tubo existente.");
            var agora = linha.Direction;
            if (Math.Min(agora.AngleTo(direcaoAntes), agora.AngleTo(-direcaoAntes)) > 1e-6)
                throw new InvalidOperationException("A montagem alteraria a direção ou a inclinação de um tubo existente.");
        }

        internal void Conferir(bool conferirSistema = true)
        {
            var mantida = ConectoresRevit.DoRevit(_tubo, _idMantido);
            var boca = Boca;
            XYZ eixo = (_encontro - _pontaMantida).Normalize();
            XYZ recuo = _encontro - boca.Origin;
            if (mantida == null || mantida.Origin.DistanceTo(_pontaMantida) > ToleranciaPes || !boca.IsConnected ||
                recuo.CrossProduct(eixo).GetLength() > ToleranciaPes || recuo.DotProduct(eixo) < -ToleranciaPes ||
                (boca.Origin - mantida.Origin).DotProduct(eixo) <= _tubo.Document.Application.ShortCurveTolerance ||
                _tubo.GetTypeId() != _tipo || (conferirSistema && LeituraDeTubo.Sistema(_tubo)?.Id != _sistema) ||
                Math.Abs(_tubo.Diameter - _dn) * Medida.MmPorPe > TracadoRamal.ToleranciaDeDnMm)
                throw new InvalidOperationException("O encaixe alterou a ponta mantida, o eixo, o tipo, o sistema ou o DN do tubo.");

            _ligacoes.Conferir(ToleranciaPes);
        }
    }
}
