using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    /// <summary>A prumada de ventilação como a ligação a enxerga. Medidas em mm.</summary>
    internal sealed class PrumadaLida
    {
        internal Ponto EixoMm;                // só X e Y
        internal double DnMm, ZBaseMm, ZTopoMm;
        internal List<PecaNaPrumada> Pecas;
        internal List<Pipe> Trechos;          // tubos verticais colineares, de baixo para cima
    }

    /// <summary>Percorre a prumada a partir de um trecho: os tubos colineares e as peças que contam no espaçamento,
    /// na espera e no lado livre de <see cref="LigacaoNaPrumada"/>.</summary>
    internal static class LeituraPrumadaVentilacao
    {
        private const double Mm = Medida.MmPorPe;
        // A mesma folga de PrumadaDeDescarga: até 1° da vertical ainda é o eixo da prumada.
        private static readonly double VerticalZ = Math.Cos(Math.PI / 180);

        internal static bool Axial(Connector c) => Math.Abs(c.CoordinateSystem.BasisZ.Z) >= VerticalZ;

        internal static PrumadaLida Ler(Pipe trecho)
        {
            if (!PrumadaDeDescarga.Vertical(trecho)) throw new ArgumentException("Clique numa prumada vertical de ventilação.");
            var eixo = (Line)((LocationCurve)trecho.Location).Curve;
            XYZ origem = eixo.GetEndPoint(0), porZ = eixo.Direction / eixo.Direction.Z;
            bool NoEixo(XYZ p)
            {
                XYZ q = origem + (p.Z - origem.Z) * porZ;
                return Math.Sqrt(Math.Pow(p.X - q.X, 2) + Math.Pow(p.Y - q.Y, 2)) * Mm <= 0.5;
            }
            Connector[] Bocas(Element e) => DestinosDeDescarga.Portas(e)?.Connectors.Cast<Connector>()
                .Where(DestinosDeDescarga.PortaRedonda).ToArray() ?? new Connector[0];
            IEnumerable<Connector> Vizinhas(Connector porta) => !porta.IsConnected ? Enumerable.Empty<Connector>() :
                porta.AllRefs.Cast<Connector>().Where(c => c.Owner.Id != porta.Owner.Id && c.Domain == Domain.DomainPiping &&
                    c.ConnectorType == ConnectorType.End && porta.IsConnectedTo(c));
            // Segue na prumada quem tem duas portas axiais opostas; o tubo, além disso, no eixo do trecho clicado.
            bool Segue(Element e, Connector[] axiais) => axiais.Length == 2 &&
                axiais[0].CoordinateSystem.BasisZ.Z * axiais[1].CoordinateSystem.BasisZ.Z < 0 &&
                (!(e is Pipe) || axiais.All(c => NoEixo(c.Origin)));

            var lida = new PrumadaLida
            {
                EixoMm = eixo.Evaluate(0.5, true).EmMm(), DnMm = trecho.Diameter * Mm,
                Pecas = new List<PecaNaPrumada>(), Trechos = new List<Pipe>()
            };
            var visitados = new HashSet<int>();
            var fila = new Queue<Element>();
            fila.Enqueue(trecho);
            while (fila.Count != 0)
            {
                var e = fila.Dequeue();
                if (!visitados.Add(e.Id.IntegerValue)) continue;
                var bocas = Bocas(e);
                var axiais = bocas.Where(Axial).ToArray();
                if (e is Pipe tubo)
                {
                    lida.Trechos.Add(tubo);
                    // Tomada no corpo do tubo: a boca aponta para fora da prumada, o oposto da porta da peça encostada nele.
                    foreach (var tomada in tubo.ConnectorManager.Connectors.Cast<Connector>().Where(c => c.ConnectorType == ConnectorType.Curve))
                        foreach (var viz in Vizinhas(tomada))
                            lida.Pecas.Add(new PecaNaPrumada(viz.Owner.Id.IntegerValue, tomada.Origin.Z * Mm,
                                (-viz.CoordinateSystem.BasisZ).SemUnidade(), false, MontadorRamal.DnMm(viz), viz.Id));
                }
                else
                {
                    double z = axiais.Average(c => c.Origin.Z) * Mm;
                    // Centro da boca lateral: a cota em que o eixo dela encontra o eixo da prumada. Num Y de braço para
                    // baixo a média das axiais fica abaixo do centro; num tê a 90° dá a cota da própria boca.
                    double Centro(Connector lateral)
                    {
                        XYZ o = lateral.Origin, b = lateral.CoordinateSystem.BasisZ, q = origem + (o.Z - origem.Z) * porZ;
                        double bh = Math.Sqrt(b.X * b.X + b.Y * b.Y);
                        double distH = Math.Sqrt(Math.Pow(o.X - q.X, 2) + Math.Pow(o.Y - q.Y, 2));
                        return bh < 1e-6 ? z : (o.Z - distH / bh * b.Z) * Mm;
                    }
                    var laterais = bocas.Except(axiais).ToArray();
                    if (laterais.Length == 0) lida.Pecas.Add(new PecaNaPrumada(e.Id.IntegerValue, z, null, false, 0, -1));
                    // Boca livre entre tubos de outro sistema (um tubo de queda coaxial) conta como ocupada: não serve de espera.
                    bool deVentilacao = axiais.SelectMany(Vizinhas).Select(c => c.Owner).OfType<Pipe>().All(t =>
                        MontadorRamal.Sistema(t) is PipingSystemType sistema && MontadorVentilacaoRamal.EhDeVentilacao(sistema));
                    foreach (var lateral in laterais)
                        lida.Pecas.Add(new PecaNaPrumada(e.Id.IntegerValue, Centro(lateral), lateral.CoordinateSystem.BasisZ.SemUnidade(),
                            deVentilacao && !lateral.IsConnected, MontadorRamal.DnMm(lateral), lateral.Id));
                }
                foreach (var axial in axiais)
                    foreach (var viz in Vizinhas(axial))
                    {
                        var dono = viz.Owner;
                        if (visitados.Contains(dono.Id.IntegerValue)) continue;
                        if (Segue(dono, Bocas(dono).Where(Axial).ToArray())) fila.Enqueue(dono);
                        // Peça da ponta (um joelho, por exemplo): não segue na prumada, mas conta no espaçamento.
                        else if (dono is FamilyInstance && visitados.Add(dono.Id.IntegerValue))
                            lida.Pecas.Add(new PecaNaPrumada(dono.Id.IntegerValue, axial.Origin.Z * Mm, null, false, 0, -1));
                    }
            }
            double Base(Pipe t) => MontadorRamal.Pontas(t).Min(c => c.Origin.Z);
            lida.Trechos = lida.Trechos.OrderBy(Base).ToList();
            lida.ZBaseMm = lida.Trechos.Min(Base) * Mm;
            lida.ZTopoMm = lida.Trechos.Max(t => MontadorRamal.Pontas(t).Max(c => c.Origin.Z)) * Mm;
            return lida;
        }
    }
}
