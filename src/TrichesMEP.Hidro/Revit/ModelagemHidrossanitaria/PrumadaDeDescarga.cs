using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal static class PrumadaDeDescarga
    {
        private const double Mm = Medida.MmPorPe;
        // Um eixo a até 1° da vertical continua sendo identificado como a passagem da coluna.
        private static readonly double VerticalZ = Math.Cos(Math.PI/180);
        internal static bool Vertical(Pipe tubo) => (tubo.Location as LocationCurve)?.Curve is Line linha &&
            Math.Abs(linha.Direction.Z) >= VerticalZ;

        private static Connector[] Bocas(Element e) => DestinosDeDescarga.Portas(e).Connectors.Cast<Connector>()
            .Where(DestinosDeDescarga.PortaRedonda).ToArray();

        private static IEnumerable<Connector> Vizinhas(Connector porta) => !porta.IsConnected ? Enumerable.Empty<Connector>() :
            porta.AllRefs.Cast<Connector>().Where(c => c.Owner.Id != porta.Owner.Id && c.Domain == Domain.DomainPiping &&
                (c.ConnectorType == ConnectorType.End || c.ConnectorType == ConnectorType.Curve) && porta.IsConnectedTo(c));

        private static Level Nivel(Document doc,Element e) => e == null ? null : doc.GetElement(e.LevelId) as Level ??
            (e is Pipe t ? t.ReferenceLevel : null);

        internal static DestinoSanitario Resolver(Document doc,Pipe coluna,XYZ clique,IReadOnlyList<PecaSanitaria> pecas,
            Func<string,string[],int> escolher)
        {
            var sistema = LeituraDeTubo.Sistema(coluna);
            var rede = sistema == null ? null : TiposDeTuboDaPrevia.RedeDoSistema(sistema.SystemClassification,sistema.Name);
            if (!rede.HasValue || rede == TipoTrechoSanitario.Ventilacao)
                throw new ArgumentException($"A coluna {coluna.Id} precisa pertencer ao sistema de descarga das peças.");
            var origens = pecas.Where(p => PlanejadorSanitario.Rede(p) == rede).ToArray();
            double dnMinimo = PlanejadorSanitario.DiametroColetorMinimo(pecas,rede.Value) ??
                throw new ArgumentException($"A seleção não tem descarga para o sistema {sistema.Name} da coluna {coluna.Id}.");
            var naFase = DestinosDeDescarga.NaFaseEOpcao(doc,pecas);
            if (!naFase(coluna)) throw new ArgumentException($"A coluna {coluna.Id} está fora da fase ou da opção de projeto das peças.");
            var niveis = origens.Select(p => Nivel(doc,doc.GetElement(new ElementId(p.Id)))).Where(l => l != null)
                .GroupBy(l => l.Id.IntegerValue).Select(g => g.First()).ToArray();
            if (niveis.Length > 1) throw new ArgumentException("Indique as peças que descarregam no mesmo pavimento.");
            var pavimentos = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().ToArray();
            double zSaida = origens.Min(p => p.SaidaMm.Z)/Mm;
            var andares = pavimentos.Where(l => l.get_Parameter(BuiltInParameter.LEVEL_IS_BUILDING_STORY)?.AsInteger() == 1).ToArray();
            if (andares.Length == 0) andares = pavimentos;
            var nivel = niveis.FirstOrDefault() ?? andares.OrderBy(l => Math.Abs(l.ProjectElevation-zSaida)).FirstOrDefault();
            if (nivel == null) throw new ArgumentException("Não foi possível identificar o pavimento das peças.");
            var cotas = andares.Select(l => l.ProjectElevation).ToArray();
            double zNivel = nivel.ProjectElevation;
            var inferior = cotas.Where(z => z < zNivel-1/Mm).OrderByDescending(z=>z).Cast<double?>().FirstOrDefault();
            var superior = cotas.Where(z => z > zNivel+1/Mm).OrderBy(z=>z).Cast<double?>().FirstOrDefault();
            double? altura = inferior.HasValue ? zNivel-inferior : superior-zNivel;
            // Níveis de setores distintos podem se sobrepor na mesma obra. Quando o nível MEP
            // coincide, considerar também a cota das descargas com queda até a coluna e a reserva
            // de duas bolsas usada pelo ensaio. Assim, o nível base de um tubo de vários andares
            // não autoriza automaticamente uma espera em um piso distante.
            double? LimiteDoPavimento(Element e,XYZ pos,double dn)
            {
                double? piso = zNivel-altura/2;
                if (Nivel(doc,e)?.Id != nivel.Id) return piso;
                double zInstalacao = origens.Min(p => p.SaidaMm.Z/Mm -
                    Math.Sqrt(Math.Pow(p.SaidaMm.X/Mm-pos.X,2)+Math.Pow(p.SaidaMm.Y/Mm-pos.Y,2)) *
                    DeclividadeRamal.MinimoUsual(dn)/100) - 2*dn/Mm;
                return Math.Min(piso ?? zInstalacao,zInstalacao);
            }
            var entradas = new Dictionary<(int,int),DestinoSanitario>();
            bool MesmoSistema(Connector c) => DestinosDeDescarga.Sistema(c)?.Id == sistema.Id;
            void Considerar(Connector c)
            {
                if (c.IsConnected || Math.Abs(c.CoordinateSystem.BasisZ.Z) >= VerticalZ ||
                    c.CoordinateSystem.BasisZ.Z < -0.0001 || !MesmoSistema(c) ||
                    c.Owner is FamilyInstance && c.AssignedFlowDirection == FlowDirectionType.Out) return;
                var ponto = c.Origin.EmMm();
                double dn = Unidades.DnMm(c);
                // Tubos pendurados na laje podem referenciar o próprio pavimento ou o inferior.
                // Quando o nível declarado diverge, apenas a faixa em torno do pavimento é inequívoca.
                var cotaInferior = LimiteDoPavimento(c.Owner,c.Origin,dn);
                if (dn+0.5 < dnMinimo || !cotaInferior.HasValue || c.Origin.Z < cotaInferior.Value-0.001/Mm) return;
                // Queda geométrica mínima até esta boca. O planejador e o ensaio de famílias
                // verificam a queda ao longo do traçado real com bolsas, desvios e reduções.
                double minimo = DeclividadeRamal.MinimoUsual(dn)/100;
                if (origens.Any(p => p.SaidaMm.Z-ponto.Z+0.001 <
                    Math.Sqrt(Math.Pow(p.SaidaMm.X-ponto.X,2)+Math.Pow(p.SaidaMm.Y-ponto.Y,2))*minimo)) return;
                entradas[(c.Owner.Id.IntegerValue,c.Id)] = new DestinoSanitario(c.Owner.Id.IntegerValue,c.Id,rede.Value,ponto,
                    c.CoordinateSystem.BasisZ.Normalize().SemUnidade(),dn){BocaDeTubo=c.Owner is Pipe};
            }
            void SeguirEspera(Connector boca)
            {
                var vistos = new HashSet<int>{boca.Owner.Id.IntegerValue};
                while (true)
                {
                    if (!boca.IsConnected) { Considerar(boca); return; }
                    var vizinhas = Vizinhas(boca).ToArray();
                    if (vizinhas.Length != 1) return;
                    var entrada = vizinhas[0];
                    var dono = entrada.Owner;
                    if (!vistos.Add(dono.Id.IntegerValue) || !naFase(dono) || !DestinosDeDescarga.AceitaElemento(dono) ||
                        !MesmoSistema(entrada) || dono is Pipe t && Vertical(t)) return;
                    var bocas = Bocas(dono);
                    if (bocas.Length != 2 || !bocas.Any(c => c.Id == entrada.Id)) return;
                    boca = bocas.First(c => c.Id != entrada.Id);
                }
            }
            var segmentos = new List<Pipe>();
            var visitados = new HashSet<int>();
            var fila = new Queue<Element>();
            fila.Enqueue(coluna);
            while (fila.Count != 0)
            {
                var e = fila.Dequeue();
                if (!visitados.Add(e.Id.IntegerValue) || !naFase(e)) continue;
                var bocas = Bocas(e);
                var axiais = bocas.Where(c => Math.Abs(c.CoordinateSystem.BasisZ.Z) >= VerticalZ).ToArray();
                if (axiais.Length != 2 || axiais[0].CoordinateSystem.BasisZ.Z * axiais[1].CoordinateSystem.BasisZ.Z >= 0) continue;
                if (e is Pipe tubo)
                {
                    segmentos.Add(tubo);
                    // Tomadas nativas podem usar um conector no corpo do tubo, entre as duas pontas.
                    foreach (var lateral in tubo.ConnectorManager.Connectors.Cast<Connector>().Where(c => c.ConnectorType == ConnectorType.Curve))
                        foreach (var derivacao in Vizinhas(lateral).Where(c => c.Owner is FamilyInstance &&
                            DestinosDeDescarga.AceitaElemento(c.Owner) && naFase(c.Owner) && MesmoSistema(c)))
                            foreach (var saida in Bocas(derivacao.Owner).Where(c => c.Id != derivacao.Id)) SeguirEspera(saida);
                }
                else foreach (var lateral in bocas.Except(axiais)) SeguirEspera(lateral);
                foreach (var axial in axiais)
                    foreach (var viz in Vizinhas(axial).Where(c => DestinosDeDescarga.AceitaElemento(c.Owner) && MesmoSistema(c)))
                        fila.Enqueue(viz.Owner);
            }
            var opcoes = entradas.Values.OrderBy(d => clique == null ? 0 : d.PontoMm.EmPes().DistanceTo(clique))
                .ThenByDescending(d => d.PontoMm.Z).ThenBy(d => d.ElementoId).ThenBy(d => d.ConectorId).ToArray();
            if (opcoes.Length == 0)
            {
                var proposta = DerivacaoNaPrumada.Ensaiar(doc,segmentos,origens,rede.Value,dnMinimo,
                    LimiteDoPavimento,clique,out string motivo);
                if (proposta != null) return proposta;
                throw new ArgumentException($"A prumada {coluna.Id} não ofereceu entrada compatível em {nivel.Name}, DN {dnMinimo:0}. {motivo} Indique uma espera desta coluna ou instale uma derivação no pavimento.");
            }
            if (opcoes.Length == 1) return opcoes[0];
            if (escolher == null) throw new ArgumentException($"A prumada {coluna.Id} tem {opcoes.Length} entradas compatíveis. Indique a espera desejada.");
            int escolhida = escolher($"Prumada {coluna.Id} · {sistema.Name} · {nivel.Name}",opcoes.Select(d =>
                $"ID {d.ElementoId} · boca {d.ConectorId} · DN {d.DnMm:0} · X {d.PontoMm.X:0}, Y {d.PontoMm.Y:0}, Z {d.PontoMm.Z:0} mm").ToArray());
            if (escolhida < 0 || escolhida >= opcoes.Length) throw new OperationCanceledException();
            return opcoes[escolhida];
        }
    }
}
