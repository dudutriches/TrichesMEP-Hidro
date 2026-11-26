using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal static partial class MontadorRamal
    {
        internal static UltimoTrechoRamal UltimoTrecho(Pipe tubo, int portaLivre)
        {
            if (!TuboDeOrigem(tubo)) return null;
            Connector[] pontas = Pontas(tubo);
            if (pontas.Length != 2) return null;
            Connector livre = pontas.FirstOrDefault(c => c.Id == portaLivre);
            if (livre == null || !PontaDeSaida(livre)) return null;
            Connector fixa = pontas.Single(c => c.Id != portaLivre);
            if (tubo.ConnectorManager.Connectors.Cast<Connector>().Any(c => c.ConnectorType != ConnectorType.End &&
                c.ConnectorType != ConnectorType.Logical && c.Domain == Domain.DomainPiping && c.IsConnected)) return null;
            Connector[] remotas = VizinhasFisicas(fixa).ToArray();
            if (remotas.Length > 1 || fixa.IsConnected != (remotas.Length == 1)) return null;
            Connector vizinha = remotas.FirstOrDefault();
            if (vizinha != null && ConectoresDaPeca(vizinha.Owner) == null) return null;
            XYZ eixo = vizinha?.CoordinateSystem.BasisZ ?? (livre.Origin - fixa.Origin).Normalize();
            double dn = DnMm(livre);
            return new UltimoTrechoRamal(tubo.Id.IntegerValue, portaLivre, fixa.Origin.EmMm(), livre.Origin.EmMm(),
                eixo.SemUnidade(), dn, SistemaId(tubo),
                TracadoRamal.ComprimentoMinimoMm(dn, tubo.Document.Application.ShortCurveTolerance * Medida.MmPorPe),
                vizinha?.Owner.Id.IntegerValue ?? -1, vizinha?.Id ?? -1);
        }

        private static IEnumerable<Connector> VizinhasFisicas(Connector porta) => porta.AllRefs.Cast<Connector>()
            .Where(c => c.Owner.Id != porta.Owner.Id && c.ConnectorType != ConnectorType.Logical &&
                c.Domain == Domain.DomainPiping && c.IsConnectedTo(porta) && porta.IsConnectedTo(c));

        private static ConnectorManager ConectoresDaPeca(Element e) =>
            (e as MEPCurve)?.ConnectorManager ?? (e as FamilyInstance)?.MEPModel?.ConnectorManager;

        internal static ResultadoMontagemRamal MontarReaproveitando(Document doc, ReaproveitamentoRamal plano, AlternativaRamal alternativa)
        {
            if (plano == null || alternativa == null || !plano.Alternativas.Contains(alternativa))
                throw new InvalidOperationException("Escolha uma alternativa válida para reaproveitar a afluente.");
            return PreservarRedeDoTracado(doc, new ElementId(plano.Tubo.TuboId), plano.Destino.TuboId,
                liberarDestino => Reaproveitar(doc, plano, alternativa, liberarDestino));
        }

        private static ResultadoMontagemRamal Reaproveitar(Document doc, ReaproveitamentoRamal plano,
            AlternativaRamal alternativa, Action liberarDestino)
        {
            RotaRamal rota = alternativa.Rota;
            bool desvioVertical = alternativa.Id == ReaproveitamentoRamal.IdDesvioVertical;
            XYZ[] pontos;
            if (desvioVertical)
            {
                foreach (var trecho in plano.TrechosDoDesvioVertical(alternativa)) ValidarRota(doc, trecho);
                pontos = rota.EmPes();
            }
            else pontos = ValidarRota(doc, rota);
            var previsto = plano.Tubo;
            var tuboId = new ElementId(previsto.TuboId);
            var original = doc.GetElement(tuboId) as Pipe;
            var atual = UltimoTrecho(original, previsto.PortaLivre);
            if (atual == null || atual.VizinhoId != previsto.VizinhoId || atual.PortaVizinha != previsto.PortaVizinha ||
                atual.SistemaId != previsto.SistemaId || Math.Abs(atual.DiametroMm - previsto.DiametroMm) > TracadoRamal.ToleranciaDeDnMm ||
                !Perto(atual.FixaMm.EmPes(), previsto.FixaMm.EmPes()) || !Perto(atual.LivreMm.EmPes(), previsto.LivreMm.EmPes()) ||
                !Perto(pontos[0], atual.FixaMm.EmPes()) || !Perto(pontos.Last(), plano.Destino.PontoMm.EmPes()))
                throw new InvalidOperationException("O tubo afluente ou sua ligação de montante mudou. Escolha o destino novamente.");

            var chegada = new PrincipalDividida(doc, plano.Destino, pontos.Last(), pontos[pontos.Length - 2], rota, false,
                confirmarSistemaAposUniao: liberarDestino != null);
            int idFixa = Pontas(original).Single(c => c.Id != atual.PortaLivre).Id;
            var montante = new MontanteDoTubo(doc, atual);
            ElementId tipo = original.GetTypeId(), nivel = original.ReferenceLevel.Id;
            ElementId[] ids = new ElementId[pontos.Length - 1];
            var curvas = new List<ElementId>();
            ids[0] = tuboId;
            int idFim;
            using (var grupo = new TransactionGroup(doc, "Ligar o último tubo à principal"))
            {
                if (grupo.Start() != TransactionStatus.Started) throw new InvalidOperationException(NaoIniciou);
                try
                {
                    liberarDestino?.Invoke();
                    using (var tx = new Transaction(doc, "Reaproveitar a tubulação afluente"))
                    {
                        if (tx.Start() != TransactionStatus.Started) throw new InvalidOperationException(NaoIniciou);
                        var falhas = new ErrosMontagem();
                        tx.SetFailureHandlingOptions(tx.GetFailureHandlingOptions().SetClearAfterRollback(true)
                            .SetFailuresPreprocessor(falhas).SetForcedModalHandling(true));
                        try
                        {
                            // Isola a ponta fixa para que o Revit não arraste o cotovelo, aparelho ou rede a montante
                            // ao editar a linha. Ela volta exatamente à mesma porta da mesma peça, no mesmo lugar.
                            Connector fixa = original.ConnectorManager.Lookup(idFixa);
                            if (montante.Porta != null) fixa.DisconnectFrom(montante.Porta);
                            var local = (LocationCurve)original.Location;
                            bool crescente = local.Curve.GetEndPoint(0).DistanceTo(pontos[0]) < local.Curve.GetEndPoint(1).DistanceTo(pontos[0]);
                            local.Curve = crescente ? Line.CreateBound(pontos[0], pontos[1]) : Line.CreateBound(pontos[1], pontos[0]);
                            for (int i = 1; i < ids.Length; i++)
                            {
                                Pipe novo = Pipe.Create(doc, new ElementId(atual.SistemaId), tipo, nivel, pontos[i], pontos[i + 1]);
                                if (!novo.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM).Set(rota.DiametroMm / Medida.MmPorPe))
                                    throw new InvalidOperationException("O tipo de tubo recusou o DN da afluente.");
                                ids[i] = novo.Id;
                            }
                            doc.Regenerate();
                            for (int i = 1; i < ids.Length; i++)
                            {
                                Connector antes = Ponta((Pipe)doc.GetElement(ids[i - 1]), pontos[i]);
                                Connector depois = Ponta((Pipe)doc.GetElement(ids[i]), pontos[i]);
                                // Na segunda curva, o primeiro joelho já recuou a boca inicial da diagonal.
                                // Registrar o comprimento disponível antes da tentativa, ainda que a API recuse a peça.
                                Pipe diagonal = desvioVertical ? (Pipe)doc.GetElement(ids[1]) : null;
                                double restante = diagonal == null ? 0 : ((LocationCurve)diagonal.Location).Curve.Length * Medida.MmPorPe;
                                try { curvas.Add(doc.Create.NewElbowFitting(antes, depois).Id); }
                                catch (Exception ex) when (desvioVertical && (ex is ArgumentException ||
                                    ex is InvalidOperationException || ex is Autodesk.Revit.Exceptions.ArgumentException ||
                                    ex is Autodesk.Revit.Exceptions.InvalidOperationException))
                                {
                                    throw new InvalidOperationException($"O Revit recusou o joelho {i} do desvio vertical de 45°. " +
                                        $"A diagonal tinha {Centimetros(restante)} disponíveis antes de inserir essa peça. " + ex.Message, ex);
                                }
                                doc.Regenerate();
                            }
                            chegada.Ligar((Pipe)doc.GetElement(ids.Last()));
                            fixa = ((Pipe)doc.GetElement(tuboId)).ConnectorManager.Lookup(idFixa);
                            if (montante.Porta != null && !fixa.IsConnectedTo(montante.Porta))
                            {
                                if (fixa.IsConnected || montante.Porta.IsConnected || !Perto(fixa.Origin, montante.Porta.Origin))
                                    throw new InvalidOperationException("A porta fixa não pode ser religada sem deslocar a rede de montante.");
                                fixa.ConnectTo(montante.Porta);
                                doc.Regenerate();
                            }
                            idFim = ConferirReaproveitamento(doc, ids, curvas, idFixa, montante, chegada, pontos, rota, tipo, nivel, atual.SistemaId, desvioVertical).Id;
                            if (tx.Commit() != TransactionStatus.Committed)
                                throw new InvalidOperationException(falhas.Mensagem ?? "O Revit reverteu a ligação da afluente.");
                        }
                        catch
                        {
                            if (tx.GetStatus() == TransactionStatus.Started) tx.RollBack();
                            throw;
                        }
                    }
                    var fim = ConferirReaproveitamento(doc, ids, curvas, idFixa, montante, chegada, pontos, rota, tipo, nivel, atual.SistemaId, desvioVertical);
                    if (fim.Id != idFim) throw new InvalidOperationException("A extremidade da afluente mudou depois da montagem.");
                    var resultado = new ResultadoMontagemRamal(ids.Last(), fim.Id, curvas.Concat(chegada.Pecas).ToArray(), true, ids);
                    if (grupo.Assimilate() != TransactionStatus.Committed) throw new InvalidOperationException("O Revit não confirmou o reaproveitamento.");
                    return resultado;
                }
                catch
                {
                    if (grupo.GetStatus() == TransactionStatus.Started) grupo.RollBack();
                    throw;
                }
            }
        }

        private static Connector ConferirReaproveitamento(Document doc, ElementId[] ids, List<ElementId> curvas,
            int idFixa, MontanteDoTubo montante, PrincipalDividida chegada, XYZ[] pontos, RotaRamal rota,
            ElementId tipo, ElementId nivel, int sistema, bool desvioVertical)
        {
            Connector anterior = null;
            for (int i = 0; i < ids.Length; i++)
            {
                var tubo = (Pipe)doc.GetElement(ids[i]);
                Connector[] portas = Pontas(tubo);
                if (tubo.GetTypeId() != tipo || tubo.ReferenceLevel.Id != nivel || SistemaId(tubo) != sistema ||
                    portas.Length != 2 || portas.Any(c => !MesmoDn(c, rota)))
                    throw new InvalidOperationException("Um tubo da afluente perdeu seu tipo, diâmetro, nível ou sistema.");
                Connector inicio = portas.OrderBy(c => c.Origin.DistanceTo(pontos[i])).First();
                Connector fim = portas.Single(c => c.Id != inicio.Id);
                XYZ eixo = (pontos[i + 1] - pontos[i]).Normalize();
                if (desvioVertical)
                {
                    double entreEixos = pontos[i].DistanceTo(pontos[i + 1]);
                    double recuoInicio = (inicio.Origin - pontos[i]).DotProduct(eixo);
                    double recuoFim = (pontos[i + 1] - fim.Origin).DotProduct(eixo);
                    double util = entreEixos - recuoInicio - recuoFim;
                    if (recuoInicio < -ToleranciaPes || recuoFim < -ToleranciaPes ||
                        util <= doc.Application.ShortCurveTolerance || Math.Abs(util - inicio.Origin.DistanceTo(fim.Origin)) > ToleranciaPes)
                        throw new InvalidOperationException($"O trecho {i + 1} do desvio tem {Centimetros(entreEixos * Medida.MmPorPe)} entre eixos " +
                            $"e recuos de {Centimetros(recuoInicio * Medida.MmPorPe)} e {Centimetros(recuoFim * Medida.MmPorPe)}. " +
                            $"O tubo disponível entre as bocas ({Centimetros(util * Medida.MmPorPe)}) não permite a montagem.");
                }
                if ((fim.Origin - inicio.Origin).DotProduct(eixo) <= doc.Application.ShortCurveTolerance ||
                    fim.Origin.Z >= inicio.Origin.Z || DistanciaDoEixo(inicio.Origin, pontos[i], eixo) > ToleranciaPes ||
                    DistanciaDoEixo(fim.Origin, pontos[i], eixo) > ToleranciaPes)
                    throw new InvalidOperationException("O ramal reaproveitado saiu do eixo ou da queda mostrada na prévia.");
                if (i == 0)
                {
                    if (inicio.Id != idFixa || inicio.Origin.DistanceTo(pontos[0]) > 1e-5)
                        throw new InvalidOperationException("A montagem moveu a ponta fixa da afluente.");
                    montante.Conferir(inicio);
                }
                else
                {
                    var curva = doc.GetElement(curvas[i - 1]) as FamilyInstance;
                    if (!LigadaEntre(curva, anterior, inicio, rota) || Math.Abs(Dobra(curva) - Math.PI / 4) > ToleranciaDeAngulo)
                        throw new InvalidOperationException("A curva da afluente não ligou os tubos a 45°.");
                }
                anterior = fim;
            }
            chegada.Conferir(anterior);
            return anterior;
        }

        /// <summary>Guarda a geometria e a vizinhança da peça à qual o extremo fixo estava ligado.
        /// O recuo ocorre no lado da junção. A montagem nunca leva a outra peça junto com o tubo.</summary>
        private sealed class MontanteDoTubo
        {
            private readonly Document _doc;
            private readonly UltimoTrechoRamal _ultimo;
            private readonly Dictionary<int, RetratoDaPorta> _portas;
            private readonly ElementId _tipo;

            internal MontanteDoTubo(Document doc, UltimoTrechoRamal ultimo)
            {
                _doc = doc; _ultimo = ultimo;
                if (ultimo.VizinhoId == -1) return;
                Element vizinho = doc.GetElement(new ElementId(ultimo.VizinhoId));
                _tipo = vizinho.GetTypeId();
                _portas = Fotografar(vizinho);
            }

            internal Connector Porta => _ultimo.VizinhoId == -1 ? null :
                ConectoresDaPeca(_doc.GetElement(new ElementId(_ultimo.VizinhoId)))?.Lookup(_ultimo.PortaVizinha);

            private static Dictionary<int, RetratoDaPorta> Fotografar(Element e) =>
                ConectoresDaPeca(e).Connectors.Cast<Connector>()
                    .Where(c => c.Domain == Domain.DomainPiping && c.ConnectorType != ConnectorType.Logical)
                    .ToDictionary(c => c.Id, c => new RetratoDaPorta(c));

            internal void Conferir(Connector fixa)
            {
                if (_ultimo.VizinhoId == -1)
                {
                    if (fixa.IsConnected) throw new InvalidOperationException("A ponta de montante deveria continuar livre.");
                    return;
                }
                Element vizinho = _doc.GetElement(new ElementId(_ultimo.VizinhoId));
                Connector porta = Porta;
                if (vizinho == null || vizinho.GetTypeId() != _tipo || porta == null || !Ligados(fixa, porta))
                    throw new InvalidOperationException("A ligação de montante da afluente não se manteve.");
                var agora = Fotografar(vizinho);
                if (agora.Count != _portas.Count || _portas.Any(p => !agora.TryGetValue(p.Key, out var v) || !p.Value.Igual(v)))
                    throw new InvalidOperationException("O Revit alterou a geometria ou outra ligação da peça a montante.");
            }

            private sealed class RetratoDaPorta
            {
                private readonly XYZ _p, _eixo;
                private readonly string[] _vizinhas;
                private readonly double _raio;

                internal RetratoDaPorta(Connector c)
                {
                    _p = c.Origin; _eixo = c.CoordinateSystem.BasisZ;
                    _raio = c.Shape == ConnectorProfileType.Round ? c.Radius : 0;
                    _vizinhas = VizinhasFisicas(c).Select(v => v.Owner.Id.IntegerValue + ":" + v.Id).OrderBy(s => s).ToArray();
                }

                internal bool Igual(RetratoDaPorta outra) => _p.DistanceTo(outra._p) < 1e-5 &&
                    _eixo.AngleTo(outra._eixo) < ToleranciaDeAngulo && Math.Abs(_raio - outra._raio) < 1e-6 &&
                    _vizinhas.SequenceEqual(outra._vizinhas);
            }
        }
    }
}
