using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using TrichesMEP.Hidro.Revit.FerramentasMep;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal sealed class ConexaoMontada
    {
        internal int Forma, QuantasFormas;
        internal double AlturaMm;             // centro da junção acima do piso
        internal string Piso;                 // nome do nível usado como piso
        internal bool Subiu, NaEspera;
        internal string Aviso;                // LigacaoNaPrumada.Aviso, ou null
    }

    /// <summary>Liga a ponta livre de um tubo de ventilação à prumada: L a 1% desde a ponta, joelho do pé, subida ao lado
    /// da prumada, joelho de 45° e junção Y de 45° na altura pedida, ou a espera livre que já estiver na prumada.
    /// Só lança <see cref="RecusaVentilacao"/>, e depois dela o modelo fica como estava.</summary>
    internal static class MontadorConexaoPrumada
    {
        private const string Titulo = "Conectar prumada";
        private const string LigacaoEmConexao = "Ligação em Conexão";
        private const double Mm = Medida.MmPorPe;
        private const RoutingPreferenceRuleGroupType Juncoes = RoutingPreferenceRuleGroupType.Junctions;
        private static readonly double Meio = Math.Sqrt(0.5);   // sen 45° = cos 45°

        internal static ConexaoMontada Montar(Document doc, Pipe tubo, XYZ clique, View vista, Pipe prumada,
            double alturaMm, int forma)
        {
            try
            {
                return MontarOuFalhar(doc, tubo, clique, vista, prumada, alturaMm, forma);
            }
            catch (Exception ex) when (FalhaDeMontagem(ex))
            {
                // A recusa só leva a mensagem: o tipo e a pilha ficam no log.
                Log.Info("Conectar Prumada: falha convertida em recusa. " + ex);
                throw new RecusaVentilacao(ex.Message);
            }
        }

        // As recusas do Core e as falhas de encaixe já trazem o motivo para o usuário. Erro de programação sobe como veio.
        private static bool FalhaDeMontagem(Exception ex) =>
            !(ex is ArgumentNullException) && !(ex is Autodesk.Revit.Exceptions.ArgumentNullException) &&
            (ex is InvalidOperationException || ex is ArgumentException ||
             ex is Autodesk.Revit.Exceptions.InvalidOperationException || ex is Autodesk.Revit.Exceptions.ArgumentException);

        private static string Metros(double mm) => (mm / 1000).ToString("0.00", CultureInfo.InvariantCulture).Replace('.', ',');

        private static void ConferirPrumadaEditavel(Pipe trecho)
        {
            if (trecho.Pinned) throw new RecusaVentilacao("A prumada está fixada. Desafixe para ligar.");
            if (trecho.GroupId != ElementId.InvalidElementId) throw new RecusaVentilacao("A prumada está dentro de um grupo.");
        }

        private static ConexaoMontada MontarOuFalhar(Document doc, Pipe tubo, XYZ clique, View vista, Pipe prumada,
            double alturaMm, int forma)
        {
            // 1. Conferências de entrada.
            var (sistemaTubo, sistemaPrumada) = ConferirEntrada(doc, tubo, prumada);

            // 2. Ponta: a livre; com as duas livres, a mais perto do clique (em planta, só X e Y).
            var (idPonta, ponta, presa) = EscolherPonta(tubo, clique, vista);
            Ponto pontaMm = ponta.EmMm(), direcao = (ponta - presa).SemUnidade();

            // 3. Prumada e piso.
            var lida = LeituraPrumadaVentilacao.Ler(prumada);
            double dnVent = tubo.Diameter * Mm;
            if (lida.DnMm < dnVent - 0.5)
                throw new RecusaVentilacao($"A prumada (DN {lida.DnMm:0}) é menor que a ventilação (DN {dnVent:0}).");
            var niveis = IdentificarPiso(doc, tubo, pontaMm, alturaMm);
            var (pisoMm, seguinteMm, piso, _) = niveis;
            double zPedidoMm = pisoMm + alturaMm;

            // 4. Espera: a junção dela tem de estar entre dois tubos da prumada, o coletor e o acesso das conferências.
            var espera = LigacaoNaPrumada.Espera(lida.Pecas, zPedidoMm, seguinteMm, lida.ZTopoMm, lida.DnMm, dnVent);
            var (idJuncaoDaEspera, idAcimaDaEspera, idAbaixoDaEspera) = TrechosDaEspera(doc, lida, espera, pisoMm);

            ElementId idTubo = tubo.Id, idPrumada = prumada.Id, idTipoDaPrumada = prumada.GetTypeId();
            ElementId idSistemaTubo = sistemaTubo.Id, idSistemaPrumada = sistemaPrumada.Id;
            var idsDosTrechos = lida.Trechos.Select(t => t.Id).ToList();
            var regrasAntes = RegrasDeJuncao(doc, idTipoDaPrumada);

            return Tentar(false) ?? Tentar(true) ??
                throw new RecusaVentilacao("A ligação alteraria uma tomada da prumada ou a documentação dela.");

            // Uma tentativa é um grupo: qualquer falha o desfaz inteiro. Devolve null quando o corte nativo perde
            // uma tomada da prumada, para tentar de novo mantendo o tubo hospedeiro.
            ConexaoMontada Tentar(bool manterHospedeiro)
            {
                using (var grupo = new TransactionGroup(doc, Titulo))
                {
                    if (grupo.Start() != TransactionStatus.Started)
                        throw new InvalidOperationException("O Revit não iniciou a ligação na prumada.");
                    try
                    {
                        var t = (Pipe)doc.GetElement(idTubo);
                        var montagem = new Montagem(doc, t);
                        int quantas = 0, indice = 0;
                        double zMm = 0;
                        try
                        {
                            OperacoesMep.EmTransacao(doc, "Ligar a ventilação na prumada", () =>
                            {
                                var molde = (Pipe)doc.GetElement(idPrumada);
                                var juncaoDaEspera = espera == null ? null : (FamilyInstance)doc.GetElement(idJuncaoDaEspera);

                                // 5. Medição das peças, sempre desfeita. Sem "Ligação em Conexão" de instância, Sim/Não e
                                // editável no joelho, entra um tubo de 2 DN entre as peças.
                                // shortcut: parâmetro só de tipo também cai no tubo entre peças; duplicar o tipo como o
                                // Ventilar Ramal se o ensaio pedir.
                                var (topoMedido, dMm, queda, direto) = MedirEncaixe(t, molde, juncaoDaEspera, espera);

                                // 6. Rotas.
                                var rotas = TracarRotas(pontaMm, direcao, lida, dnVent, espera,
                                    topoMedido, dMm, pisoMm, seguinteMm);
                                quantas = rotas.Count;
                                indice = (forma % quantas + quantas) % quantas;
                                var rota = rotas[indice];
                                XYZ lado = new XYZ(rota.Lado.X, rota.Lado.Y, 0), pe = rota.PeMm.EmPes();

                                // 7. Altura: o corte cai no trecho que contém a cota; na espera, o topo medido já é o real.
                                XYZ centro = null, topo = topoMedido;
                                Pipe trecho = null;
                                zMm = espera?.ZMm ?? 0;
                                if (espera == null)
                                {
                                    (trecho, centro, zMm) = montagem.LocalizarCorte(lida, idsDosTrechos, idTipoDaPrumada,
                                        niveis, alturaMm, zPedidoMm);
                                    topo = centro + dMm / Mm * lado - queda * XYZ.BasisZ;
                                }

                                // 8. Folga da subida, entre o joelho do pé e o de 45°.
                                if ((topo.Z - pe.Z) * Mm < TracadoAtePrumada.MinimoEntreJoelhosMm(dnVent) - 1e-6)
                                    throw new RecusaVentilacao($"A ponta está alta demais para ligar a {Metros(zMm - pisoMm)} m: aumente a altura.");

                                // 9. Junção: corta a prumada, com o braço para baixo e para o lado da subida, ou usa a espera.
                                if (espera == null)
                                    montagem.CriarJuncao(trecho, centro, lado, manterHospedeiro, direto);
                                else
                                    montagem.UsarEspera(juncaoDaEspera, espera, idAcimaDaEspera, idAbaixoDaEspera, direto);

                                // 10. Subida, do pé até a bolsa do joelho de 45°.
                                montagem.MontarSubida(pe, topo, direto);

                                // 11. Horizontais: o 1º trecho é o tubo esticado, um tubo novo com luva ou um tubo novo com joelho.
                                montagem.MontarHorizontais(rota, ponta, presa, pe);
                                montagem.AplicarFase(espera);
                            });
                        }
                        catch (MontadorRamal.TomadaPerdidaNoCorte) when (!manterHospedeiro)
                        {
                            Reverter(grupo);
                            return null;
                        }

                        // 12. Conferências depois do commit, quando o Revit já conciliou sistemas e tomadas.
                        if (!montagem.ConferirPrumada(lida, idsDosTrechos, idPrumada, idSistemaTubo, idSistemaPrumada))
                        {
                            Reverter(grupo);
                            return null;
                        }
                        montagem.ConferirLigacao(idPonta, idSistemaTubo, idSistemaPrumada);
                        if (!regrasAntes.SequenceEqual(RegrasDeJuncao(doc, idTipoDaPrumada)))
                            throw new InvalidOperationException("A montagem mudou a ordem das junções nas preferências de roteamento da prumada.");
                        if (grupo.Assimilate() != TransactionStatus.Committed)
                            throw new InvalidOperationException("O Revit não confirmou a ligação na prumada.");

                        // 13. Retorno.
                        return new ConexaoMontada
                        {
                            Forma = indice, QuantasFormas = quantas, AlturaMm = zMm - pisoMm, Piso = piso,
                            Subiu = zMm > zPedidoMm + 0.5, NaEspera = espera != null,
                            Aviso = LigacaoNaPrumada.Aviso(lida.Pecas, pisoMm, zPedidoMm, seguinteMm, dnVent, espera)
                        };
                    }
                    catch
                    {
                        if (grupo.GetStatus() == TransactionStatus.Started) grupo.RollBack();
                        throw;
                    }
                }
            }
        }

        private static (PipingSystemType Tubo, PipingSystemType Prumada) ConferirEntrada(Document doc, Pipe tubo, Pipe prumada)
        {
            var sistemaTubo = LeituraDeTubo.Sistema(tubo);
            if (!((tubo.Location as LocationCurve)?.Curve is Line) || tubo.IsPlaceholder || sistemaTubo == null ||
                !MontadorVentilacaoRamal.EhDeVentilacao(sistemaTubo) || PrumadaDeDescarga.Vertical(tubo))
                throw new RecusaVentilacao("Clique num tubo reto de ventilação.");
            if (tubo.Pinned) throw new RecusaVentilacao("O tubo de ventilação está fixado. Desafixe para ligar.");
            if (tubo.GroupId != ElementId.InvalidElementId) throw new RecusaVentilacao("O tubo de ventilação está dentro de um grupo.");
            if (tubo.ReferenceLevel == null) throw new RecusaVentilacao("O tubo de ventilação não tem nível de referência.");
            var sistemaPrumada = LeituraDeTubo.Sistema(prumada);
            if (!PrumadaDeDescarga.Vertical(prumada) || prumada.IsPlaceholder || sistemaPrumada == null ||
                !MontadorVentilacaoRamal.EhDeVentilacao(sistemaPrumada))
                throw new RecusaVentilacao("Clique numa prumada vertical de ventilação.");
            ConferirPrumadaEditavel(prumada);
            var ajustes = PipeSettings.GetPipeSettings(doc);
            if (ajustes.FittingAngleUsage == FittingAngleUsage.UseSpecificAngles && !ajustes.GetSpecificFittingAngleStatus(45))
                throw new RecusaVentilacao("Habilite 45° nas configurações de tubulação do projeto.");
            return (sistemaTubo, sistemaPrumada);
        }

        private static (int Id, XYZ Livre, XYZ Presa) EscolherPonta(Pipe tubo, XYZ clique, View vista)
        {
            var pontas = LeituraDeTubo.Pontas(tubo);
            var livres = pontas.Where(c => !c.IsConnected).ToArray();
            if (pontas.Length != 2 || livres.Length == 0)
                throw new RecusaVentilacao("As duas pontas do tubo já estão ligadas: clique num tubo com ponta livre.");
            double DoClique(XYZ p) => clique == null ? 0 : vista is ViewPlan
                ? Math.Sqrt(Math.Pow(p.X - clique.X, 2) + Math.Pow(p.Y - clique.Y, 2)) : p.DistanceTo(clique);
            var livre = livres.OrderBy(c => DoClique(c.Origin)).First();
            int idPonta = livre.Id;
            XYZ ponta = livre.Origin, presa = pontas.First(c => c.Id != idPonta).Origin;
            return (idPonta, ponta, presa);
        }

        private static (double PisoMm, double? SeguinteMm, string Piso, string NivelSeguinte) IdentificarPiso(
            Document doc, Pipe tubo, Ponto pontaMm, double alturaMm)
        {
            var niveis = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().ToArray();
            var pavimentos = niveis.Where(l => l.get_Parameter(BuiltInParameter.LEVEL_IS_BUILDING_STORY)?.AsInteger() == 1).ToArray();
            double[] Cotas(Level[] lista) => lista.Select(l => l.ProjectElevation * Mm).ToArray();
            double zReferencia = tubo.ReferenceLevel.ProjectElevation * Mm;
            if (!LigacaoNaPrumada.Piso(zReferencia, Cotas(niveis), Cotas(pavimentos), pontaMm.Z, alturaMm,
                out double pisoMm, out double? seguinteMm))
                throw new RecusaVentilacao("Não há pavimento acima da ponta para medir a altura.");
            string piso = Math.Abs(pisoMm - zReferencia) < 0.001 ? tubo.ReferenceLevel.Name
                : (pavimentos.Length > 0 ? pavimentos : niveis).OrderBy(l => Math.Abs(l.ProjectElevation * Mm - pisoMm)).First().Name;
            // O nível que limita a altura por cima, para a recusa dizer de onde vem o limite.
            string nivelSeguinte = !seguinteMm.HasValue ? null : (pavimentos.Length > 0 ? pavimentos : niveis)
                .OrderBy(l => Math.Abs(l.ProjectElevation * Mm - seguinteMm.Value)).First().Name;
            return (pisoMm, seguinteMm, piso, nivelSeguinte);
        }

        private static (ElementId Juncao, ElementId Acima, ElementId Abaixo) TrechosDaEspera(
            Document doc, PrumadaLida lida, PecaNaPrumada espera, double pisoMm)
        {
            if (espera == null) return (null, null, null);
            var idJuncaoDaEspera = new ElementId(espera.ElementoId);
            Pipe TrechoLigado(Connector boca) => boca.AllRefs.Cast<Connector>()
                .Where(r => r.ConnectorType == ConnectorType.End && r.Owner is Pipe && boca.IsConnectedTo(r))
                .Select(r => (Pipe)r.Owner).FirstOrDefault(t => lida.Trechos.Any(p => p.Id == t.Id));
            var axiais = doc.GetElement(idJuncaoDaEspera) is FamilyInstance juncao
                ? ConexoesDaPrevia.PortasFisicas(juncao).Where(LeituraPrumadaVentilacao.Axial).ToArray() : new Connector[0];
            var acima = axiais.Where(c => c.CoordinateSystem.BasisZ.Z > 0).Select(TrechoLigado).ToArray();
            var abaixo = axiais.Where(c => c.CoordinateSystem.BasisZ.Z < 0).Select(TrechoLigado).ToArray();
            if (acima.Length != 1 || abaixo.Length != 1 || acima[0] == null || abaixo[0] == null)
                throw new RecusaVentilacao($"A espera livre a {Metros(espera.ZMm - pisoMm)} m não está entre dois tubos da prumada.");
            return (idJuncaoDaEspera, acima[0].Id, abaixo[0].Id);
        }

        private static (XYZ Topo, double AfastamentoMm, double Queda, bool Direto) MedirEncaixe(
            Pipe tubo, Pipe molde, FamilyInstance juncaoDaEspera, PecaNaPrumada espera)
        {
            var medida = Medir(tubo, molde, juncaoDaEspera, espera?.ConectorId ?? -1, true);
            bool direto = medida.Direta;
            if (!direto) medida = Medir(tubo, molde, juncaoDaEspera, espera?.ConectorId ?? -1, false);
            double dMm = Math.Sqrt(Math.Pow(medida.Topo.X - medida.Centro.X, 2) +
                Math.Pow(medida.Topo.Y - medida.Centro.Y, 2)) * Mm;
            double queda = medida.Centro.Z - medida.Topo.Z;
            return (medida.Topo, dMm, queda, direto);
        }

        private static IReadOnlyList<RotaAtePrumada> TracarRotas(Ponto pontaMm, Ponto direcao, PrumadaLida lida,
            double dnVent, PecaNaPrumada espera, XYZ topo, double dMm, double pisoMm, double? seguinteMm)
        {
            IReadOnlyList<RotaAtePrumada> rotas;
            if (espera == null)
            {
                // shortcut: o eixo vem do meio do trecho clicado; numa prumada fora do prumo (até 1°) a
                // subida pode não fechar no joelho e a ligação é recusada. Ler o eixo na cota se aparecer.
                rotas = TracadoAtePrumada.Rotas(pontaMm, direcao, lida.EixoMm, dMm, lida.DnMm, dnVent);
                if (rotas.Count == 0)
                    throw new RecusaVentilacao("Nenhum L cabe entre a ponta e a prumada: afaste ou aproxime a ponta.");
                rotas = rotas.Where(r => LigacaoNaPrumada.LadoLivre(r.Lado, lida.Pecas, pisoMm, seguinteMm)).ToList();
                if (rotas.Count == 0)
                    throw new RecusaVentilacao("Os lados da prumada que os L alcançam já têm outra ligação neste pavimento.");
            }
            else
            {
                rotas = TracadoAtePrumada.RotasAteOPe(pontaMm, direcao, lida.EixoMm, topo.EmMm(), lida.DnMm, dnVent);
                if (rotas.Count == 0)
                    throw new RecusaVentilacao($"Nenhum L chega à espera livre a {Metros(espera.ZMm - pisoMm)} m sem passar pela prumada.");
            }
            return rotas;
        }

        // Cada tentativa guarda as peças que precisam ser conferidas após o commit. Depois de um rollback,
        // a nova tentativa relê o tubo e monta seu próprio conjunto de peças.
        private sealed class Montagem
        {
            private readonly Document _doc;
            private readonly Pipe _tubo;
            private MontadorRamal.PrincipalDividida _divisao;
            private DocumentacaoDasTomadas _documentos;
            private EncaixeDiretoDaInspecao _encaixe;
            private Pipe _subida, _coletor, _acesso;
            private FamilyInstance _joelhoDoPe;
            private ElementId _idTrecho, _redeDoTrecho;
            private readonly List<FamilyInstance> _cantos = new List<FamilyInstance>();
            private readonly List<ElementId> _novos = new List<ElementId>();
            private double _grausDoPe = 90;

            internal Montagem(Document doc, Pipe tubo)
            {
                _doc = doc;
                _tubo = tubo;
            }

            internal (Pipe Trecho, XYZ Centro, double ZMm) LocalizarCorte(PrumadaLida lida, List<ElementId> idsDosTrechos,
                ElementId idTipoDaPrumada, (double PisoMm, double? SeguinteMm, string Piso, string NivelSeguinte) niveis,
                double alturaMm, double zPedidoMm)
            {
                var (pisoMm, seguinteMm, piso, nivelSeguinte) = niveis;
                Pipe trecho = null;
                double? z = LigacaoNaPrumada.Altura(zPedidoMm, seguinteMm, lida.ZBaseMm, lida.ZTopoMm, lida.DnMm, lida.Pecas);
                if (z.HasValue)
                    trecho = idsDosTrechos.Select(id => (Pipe)_doc.GetElement(id)).FirstOrDefault(p =>
                        LeituraDeTubo.Pontas(p).Min(c => c.Origin.Z) * Mm <= z.Value &&
                        LeituraDeTubo.Pontas(p).Max(c => c.Origin.Z) * Mm >= z.Value);
                if (trecho == null)
                {
                    double limiteMm = Math.Min(lida.ZTopoMm, seguinteMm ?? double.PositiveInfinity) - 2 * lida.DnMm;
                    throw new RecusaVentilacao($"Não há altura livre na prumada entre {Metros(alturaMm)} m e o limite de " +
                        $"{Metros(limiteMm - pisoMm)} m acima de {piso}." +
                        (seguinteMm <= lida.ZTopoMm ? $" O limite vem do nível {nivelSeguinte}." : ""));
                }
                ConferirPrumadaEditavel(trecho);
                // A leitura segue coaxiais de qualquer sistema; o sistema, o molde da medição e o DN
                // vêm do trecho clicado.
                var sistemaDoTrecho = LeituraDeTubo.Sistema(trecho);
                if (sistemaDoTrecho == null || !MontadorVentilacaoRamal.EhDeVentilacao(sistemaDoTrecho) ||
                    trecho.GetTypeId() != idTipoDaPrumada || Math.Abs(trecho.Diameter * Mm - lida.DnMm) > 0.5)
                    throw new RecusaVentilacao("Na altura da junção, a prumada não é de ventilação ou muda de " +
                        "tipo ou DN em relação ao trecho clicado.");
                _idTrecho = trecho.Id;
                _redeDoTrecho = trecho.MEPSystem?.Id;
                double zMm = z.Value;
                var eixo = ((LocationCurve)trecho.Location).Curve;
                XYZ a = eixo.GetEndPoint(0), b = eixo.GetEndPoint(1);
                XYZ centro = a + (zMm / Mm - a.Z) / (b.Z - a.Z) * (b - a);
                return (trecho, centro, zMm);
            }

            internal void CriarJuncao(Pipe trecho, XYZ centro, XYZ lado, bool manterHospedeiro, bool direto)
            {
                XYZ braco = Meio * lado - Meio * XYZ.BasisZ;
                _divisao = new MontadorRamal.PrincipalDividida(trecho, centro, centro + braco, 45,
                    PlanoInspecao.ToleranciaAngularGraus);
                _documentos = new DocumentacaoDasTomadas(_doc, _divisao.Tomadas);
                _divisao.Dividir(manterHospedeiro);
                // O coletor é a metade de cima, a jusante do ar: a mesma ordem das portas da medição.
                bool trechoEmCima = ((LocationCurve)trecho.Location).Curve.Evaluate(0.5, true).Z > centro.Z;
                _coletor = trechoEmCima ? trecho : _divisao.NovaMetade;
                _acesso = trechoEmCima ? _divisao.NovaMetade : trecho;
                _encaixe = EncaixeDiretoDaInspecao.Preparar(_tubo, _coletor, _acesso, centro, centro + braco, -XYZ.BasisZ,
                    45, false, direto, aceitarReducao: false);
                _divisao.RegistrarJuncao(_encaixe.Juncao);
            }

            internal void UsarEspera(FamilyInstance juncaoDaEspera, PecaNaPrumada espera,
                ElementId idAcimaDaEspera, ElementId idAbaixoDaEspera, bool direto)
            {
                _coletor = (Pipe)_doc.GetElement(idAcimaDaEspera);
                _acesso = (Pipe)_doc.GetElement(idAbaixoDaEspera);
                _encaixe = EncaixeDiretoDaInspecao.NaEspera(_tubo, juncaoDaEspera,
                    ConectoresRevit.DoRevit(juncaoDaEspera, espera.ConectorId), -XYZ.BasisZ, direto);
            }

            internal void MontarSubida(XYZ pe, XYZ topo, bool direto)
            {
                _subida = FluxoInspecao.Tubo(_tubo, pe, topo);
                _doc.Regenerate();
                _encaixe.Ligar(_subida, 0, null, direto ? 0 : 2 * _tubo.Diameter);
            }

            internal void MontarHorizontais(RotaAtePrumada rota, XYZ ponta, XYZ presa, XYZ pe)
            {
                var vertices = rota.VerticesMm.Select(p => p.EmPes()).ToArray();
                Pipe Novo(XYZ de, XYZ ate)
                {
                    var novo = FluxoInspecao.Tubo(_tubo, de, ate);
                    _doc.Regenerate();
                    _novos.Add(novo.Id);
                    return novo;
                }
                Pipe anterior = _tubo;
                if (rota.EsticaOTubo)
                {
                    var local = (LocationCurve)_tubo.Location;
                    bool pontaNoFim = local.Curve.GetEndPoint(1).DistanceTo(ponta) < local.Curve.GetEndPoint(0).DistanceTo(ponta);
                    local.Curve = pontaNoFim ? Line.CreateBound(presa, vertices[1]) : Line.CreateBound(vertices[1], presa);
                    _doc.Regenerate();
                }
                else
                {
                    anterior = Novo(vertices[0], vertices[1]);
                    if (rota.ComLuva)
                    {
                        var luva = _doc.Create.NewUnionFitting(ConexoesDaPrevia.Ponta(_tubo, vertices[0]),
                            ConexoesDaPrevia.Ponta(anterior, vertices[0])) ??
                            throw new InvalidOperationException("O tipo do tubo de ventilação não montou a luva na ponta.");
                        _doc.Regenerate();
                        _novos.Add(luva.Id);
                    }
                    else _cantos.Add(FluxoInspecao.Joelho(_tubo, anterior, vertices[0], 90));
                }
                for (int i = 2; i < vertices.Length; i++)
                {
                    var seguinte = Novo(vertices[i - 1], vertices[i]);
                    _cantos.Add(FluxoInspecao.Joelho(anterior, seguinte, vertices[i - 1], 90));
                    anterior = seguinte;
                }
                // O pé fecha 90° menos a inclinação do último trecho: 89,43° a 1%, menos no tubo esticado mais inclinado.
                Ponto penultimo = rota.VerticesMm[rota.VerticesMm.Count - 2];
                _grausDoPe = 90 - Math.Atan2(rota.PeMm.Z - penultimo.Z, Math.Sqrt(Math.Pow(rota.PeMm.X - penultimo.X, 2) +
                    Math.Pow(rota.PeMm.Y - penultimo.Y, 2))) * 180 / Math.PI;
                _joelhoDoPe = FluxoInspecao.Joelho(anterior, _subida, pe, _grausDoPe);
            }

            internal void AplicarFase(PecaNaPrumada espera)
            {
                _novos.Add(_subida.Id);
                _novos.AddRange(_cantos.Select(c => c.Id));
                _novos.Add(_joelhoDoPe.Id);
                // Na espera, a junção já era do modelo: fica na fase dela.
                _novos.AddRange(_encaixe.Conferir(_subida, _coletor, _acesso).Where(id => id != espera?.ElementoId)
                    .Select(id => new ElementId(id)));
                if (_encaixe.TuboEntrePecas != null) _novos.Add(_encaixe.TuboEntrePecas.Id);
                foreach (var id in _novos) OperacoesMep.AplicarFaseDaVista(_doc, _doc.GetElement(id));
                _doc.Regenerate();
            }

            internal bool ConferirPrumada(PrumadaLida lida, List<ElementId> idsDosTrechos, ElementId idPrumada,
                ElementId idSistemaTubo, ElementId idSistemaPrumada)
            {
                if (_divisao != null)
                {
                    if (!_documentos.Preservada(_doc)) return false;
                    // A metade nova pode sair numa rede independente no commit: volta para a rede do trecho cortado.
                    // Com o mesmo tipo de sistema o Revit funde a rede da prumada com a do ramal e o id que fica pode ser o do ramal (sonda de 16/12).
                    if (_redeDoTrecho != null)
                        FluxoTe.PreservarRede(_doc, _idTrecho, idSistemaTubo == idSistemaPrumada
                            ? ((Pipe)_doc.GetElement(_idTrecho)).MEPSystem?.Id ?? _redeDoTrecho : _redeDoTrecho, _divisao, _documentos, Titulo);
                    // Prumada de outro sistema de ventilação liga mesmo assim, sem a conferência de sistema mantido.
                    _divisao.Conferir(_encaixe.PortaDoRamo, conferirSistema: idSistemaTubo == idSistemaPrumada);
                }
                else if (!MesmaPrumada(lida, idsDosTrechos, LeituraPrumadaVentilacao.Ler((Pipe)_doc.GetElement(idPrumada))))
                    throw new InvalidOperationException("A ligação na espera alterou os trechos ou as peças da prumada.");
                return true;
            }

            internal void ConferirLigacao(int idPonta, ElementId idSistemaTubo, ElementId idSistemaPrumada)
            {
                _encaixe.Conferir(_subida, _coletor, _acesso);
                var sistemaAtual = LeituraDeTubo.Sistema(_tubo)?.Id;
                if (sistemaAtual != idSistemaTubo && sistemaAtual != idSistemaPrumada)
                    throw new InvalidOperationException("A ligação atribuiu ao tubo de ventilação um sistema alheio ao dele e ao da prumada.");
                ConexoesDaPrevia.ConferirAnguloDoJoelho(_joelhoDoPe, _grausDoPe, 0.5);
                foreach (var canto in _cantos) ConexoesDaPrevia.ConferirAnguloDoJoelho(canto, 90, 0.5);
                var eixoDaSubida = ((LocationCurve)_subida.Location).Curve as Line;
                if (eixoDaSubida == null || Math.Abs(eixoDaSubida.Direction.Z) < Math.Cos(0.5 * Math.PI / 180))
                    throw new InvalidOperationException("A subida ao lado da prumada saiu do prumo.");
                if (ConectoresRevit.DoRevit(_tubo, idPonta)?.IsConnected != true || _novos.Any(id =>
                    !(_doc.GetElement(id) is Element peca) || ConectoresRevit.Pontas(peca).Any(c => !c.IsConnected)))
                    throw new InvalidOperationException("A montagem deixou uma ponta solta entre o tubo de ventilação e a prumada.");
            }
        }

        private static void Reverter(TransactionGroup grupo)
        {
            if (grupo.RollBack() != TransactionStatus.RolledBack)
                throw new InvalidOperationException("O Revit não conseguiu desfazer a tentativa de ligação na prumada.");
        }

        private static List<ElementId> RegrasDeJuncao(Document doc, ElementId tipo)
        {
            var preferencias = ((PipeType)doc.GetElement(tipo)).RoutingPreferenceManager;
            return Enumerable.Range(0, preferencias.GetNumberOfRules(Juncoes)).Select(i =>
            {
                using (var regra = preferencias.GetRule(Juncoes, i)) return regra.MEPPartId;
            }).ToList();
        }

        // Na espera nada da prumada muda: os mesmos trechos e as mesmas peças, nas mesmas cotas.
        private static bool MesmaPrumada(PrumadaLida antes, List<ElementId> trechosAntes, PrumadaLida depois)
        {
            (int, int, double)[] Pecas(PrumadaLida p) => p.Pecas.OrderBy(x => x.ElementoId).ThenBy(x => x.ConectorId)
                .Select(x => (x.ElementoId, x.ConectorId, x.ZMm)).ToArray();
            var a = Pecas(antes);
            var d = Pecas(depois);
            return trechosAntes.SequenceEqual(depois.Trechos.Select(t => t.Id)) &&
                Math.Abs(antes.ZBaseMm - depois.ZBaseMm) <= 0.5 && Math.Abs(antes.ZTopoMm - depois.ZTopoMm) <= 0.5 &&
                a.Length == d.Length && a.Zip(d, (x, y) => x.Item1 == y.Item1 && x.Item2 == y.Item2 &&
                    Math.Abs(x.Item3 - y.Item3) <= 0.5).All(igual => igual);
        }

        // Os dois tubos verticais provisórios da medição, no molde do trecho da prumada, longe da montagem.
        private static void Gabarito(Pipe molde, out XYZ centro, out XYZ braco, out double folga, out Pipe cima, out Pipe baixo)
        {
            folga = FluxoInspecao.FolgaDeEnsaio(molde);
            centro = ((LocationCurve)molde.Location).Curve.Evaluate(0.5, true) + 5 * folga * XYZ.BasisX;
            braco = new XYZ(Meio, 0, -Meio);
            cima = FluxoInspecao.Tubo(molde, centro, centro + folga * XYZ.BasisZ);
            baixo = FluxoInspecao.Tubo(molde, centro - folga * XYZ.BasisZ, centro);
            molde.Document.Regenerate();
        }

        // Mede, em peças provisórias, onde fica o topo da subida em relação ao centro da junção (ou à boca da espera).
        // shortcut: o molde é o trecho clicado; o corte num trecho de outro tipo, DN ou sistema é recusado na
        // conferência do trecho. Medir no trecho do corte se for preciso ligar numa prumada que muda de tipo.
        private static (XYZ Centro, XYZ Topo, bool Direta) Medir(Pipe tubo, Pipe molde, FamilyInstance juncaoDaEspera,
            int bocaDaEspera, bool ligacaoDireta)
        {
            var doc = tubo.Document;
            using (var sonda = new SubTransaction(doc))
            {
                if (sonda.Start() != TransactionStatus.Started)
                    throw new InvalidOperationException("O Revit não iniciou a medição das peças.");
                try
                {
                    EncaixeDiretoDaInspecao encaixe;
                    XYZ centro, braco;
                    if (juncaoDaEspera != null)
                    {
                        var boca = ConectoresRevit.DoRevit(juncaoDaEspera, bocaDaEspera);
                        centro = boca.Origin;
                        braco = boca.CoordinateSystem.BasisZ;
                        encaixe = EncaixeDiretoDaInspecao.NaEspera(tubo, juncaoDaEspera, boca, -XYZ.BasisZ, ligacaoDireta);
                    }
                    else
                    {
                        Gabarito(molde, out centro, out braco, out _, out var cima, out var baixo);
                        try
                        {
                            encaixe = EncaixeDiretoDaInspecao.Preparar(tubo, cima, baixo, centro, centro + braco, -XYZ.BasisZ,
                                45, false, ligacaoDireta, aceitarReducao: false);
                        }
                        catch (Exception ex) when (FalhaDeMontagem(ex))
                        {
                            if (sonda.RollBack() != TransactionStatus.RolledBack || JuncaoMonta(tubo, molde)) throw;
                            Log.Info($"Conectar Prumada: junção recusada na medição. {ex.Message}");
                            double dnVent = tubo.Diameter * Mm;
                            throw new RecusaVentilacao(Math.Abs(dnVent - 40) <= 0.5
                                ? "A prumada não tem junção Y de 45° para ventilação DN 40 nas preferências de roteamento. A VENT-L01 pede ventilação Ø50."
                                : $"O tipo {doc.GetElement(molde.GetTypeId()).Name} da prumada não tem junção Y de 45° no par DN " +
                                  $"{molde.Diameter * Mm:0} × {dnVent:0} nas preferências de roteamento.");
                        }
                    }
                    XYZ topo = centro + encaixe.DeslocamentoBoca(centro);
                    if (!ligacaoDireta) topo += 2 * tubo.Diameter * braco;
                    var parametro = encaixe.Joelho.LookupParameter(LigacaoEmConexao);
                    bool direta = parametro != null && parametro.StorageType == StorageType.Integer && !parametro.IsReadOnly &&
                        parametro.Definition.GetDataType().Equals(SpecTypeId.Boolean.YesNo);
                    if (sonda.RollBack() != TransactionStatus.RolledBack)
                        throw new InvalidOperationException("O Revit não desfez a medição das peças.");
                    return (centro, topo, direta);
                }
                catch
                {
                    if (sonda.GetStatus() == TransactionStatus.Started) sonda.RollBack();
                    throw;
                }
            }
        }

        // Diz se a falha da medição veio da junção: monta só ela, sem o joelho, e exige o braço no DN da ventilação,
        // sem redução nem bucha. Sempre desfeita.
        private static bool JuncaoMonta(Pipe tubo, Pipe molde)
        {
            var doc = tubo.Document;
            using (var sonda = new SubTransaction(doc))
            {
                if (sonda.Start() != TransactionStatus.Started) return true;
                try
                {
                    Gabarito(molde, out var centro, out var braco, out double folga, out var cima, out var baixo);
                    var lateral = FluxoInspecao.Tubo(tubo, centro + folga * braco, centro);
                    doc.Regenerate();
                    var juncao = JuncaoDaInspecao.Montar(cima, baixo, lateral, centro, centro + braco);
                    return ConexoesDaPrevia.ConferirLigacoes(juncao, new[] { cima, baixo, lateral }).Count == 1;
                }
                catch (Exception ex) when (FalhaDeMontagem(ex))
                {
                    return false;
                }
                finally
                {
                    if (sonda.GetStatus() == TransactionStatus.Started) sonda.RollBack();
                }
            }
        }
    }
}
