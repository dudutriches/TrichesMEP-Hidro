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
        internal sealed class TomadaPerdidaNoCorte : InvalidOperationException
        {
            internal TomadaPerdidaNoCorte() : base("O corte perdeu uma tomada existente da principal.") { }
        }

        internal static TrechoPrincipalRamal[] TrechosPrincipais(Document doc, ElementId vistaId, ElementId excluirId) =>
            new FilteredElementCollector(doc, vistaId).OfClass(typeof(Pipe)).Cast<Pipe>()
                .Where(t => t.Id != excluirId).Select(LerPrincipal).Where(t => t != null).ToArray();

        internal static TrechoPrincipalRamal TrechoDeOrigem(Pipe tubo) => LerPrincipal(tubo)
            ?? throw new OrigemRecusada(TuboInvalido);

        private static TrechoPrincipalRamal LerPrincipal(Pipe tubo)
        {
            if (!TuboDeOrigem(tubo)) return null;
            Connector[] pontas = LeituraDeTubo.Pontas(tubo);
            if (pontas.Length != 2 || pontas.Any(c => c.Shape != ConnectorProfileType.Round)) return null;
            XYZ eixo = (pontas[1].Origin - pontas[0].Origin).Normalize();
            if (Math.Sqrt(eixo.X * eixo.X + eixo.Y * eixo.Y) < TracadoRamal.HorizontalMinimo) return null;
            return new TrechoPrincipalRamal(tubo.Id.IntegerValue, pontas[0].Origin.EmMm(), pontas[1].Origin.EmMm(),
                Unidades.DnMm(pontas[0]), SistemaId(tubo));
        }

        internal sealed class PrincipalDividida
        {
            private readonly Document _doc;
            private readonly ElementId _principalId, _tipoId, _nivelId;
            private readonly int _sistemaId;
            private readonly bool _confirmarSistemaAposUniao;
            private readonly bool _sinalizarPerdaDeTomada;
            private readonly bool _entradaNaPrumada;
            private readonly double _dnMm, _angulo, _anguloDoToco;
            private readonly double _toleranciaNominal = ToleranciaDeAngulo;
            private readonly XYZ _centro, _inicio, _fim, _eixo, _braco;
            private readonly Vizinho[] _vizinhos;
            private ElementId _outraId, _juncaoId;
            private ElementId _reducaoId;

            internal IEnumerable<ElementId> Tomadas => _vizinhos.Where(v => v.TipoLocal != ConnectorType.End)
                .Select(v => new ElementId(v.Elemento)).Distinct();

            internal IEnumerable<ElementId> Pecas
            {
                get
                {
                    yield return _juncaoId;
                    if (_reducaoId != null) yield return _reducaoId;
                }
            }

            internal PrincipalDividida(Document doc, DerivacaoRamal captura, XYZ centro, XYZ adjacente, RotaRamal rota, bool origem,
                bool confirmarSistemaAposUniao = false)
                : this(PrincipalDaCaptura(doc, captura, centro), centro, adjacente, true)
            {
                _confirmarSistemaAposUniao = confirmarSistemaAposUniao;
                if (Math.Abs(_dnMm - captura.DiametroMm) > TracadoRamal.ToleranciaDeDnMm ||
                    rota.DiametroMm > _dnMm + TracadoRamal.ToleranciaDeDnMm)
                    throw new InvalidOperationException($"A principal é DN {Numero(_dnMm)}, a captura previa DN {Numero(captura.DiametroMm)} e o ramal é DN {Numero(rota.DiametroMm)}.");
                XYZ escoamento = _inicio.Z >= _fim.Z ? _eixo : -_eixo;
                double angulo = (origem ? _braco : -_braco).AngleTo(escoamento);
                _angulo = Math.Abs(angulo - Math.PI / 4) < Math.Abs(angulo - Math.PI / 2) ? Math.PI / 4 : Math.PI / 2;
                _anguloDoToco = _angulo;
                if (Math.Abs(angulo - _angulo) > TracadoRamal.LimiteDeAlinhamentoGraus * Math.PI / 180)
                    throw new InvalidOperationException("O ramal precisa encontrar a principal a 45° no sentido da queda ou a 90°.");
            }

            private static Pipe PrincipalDaCaptura(Document doc, DerivacaoRamal captura, XYZ centro)
            {
                Pipe principal = doc.GetElement(new ElementId(captura.TuboId)) as Pipe;
                if (LerPrincipal(principal) == null || SistemaId(principal) != captura.SistemaId ||
                    !Perto(centro, captura.PontoMm.EmPes()))
                    throw new InvalidOperationException("O trecho principal mudou. Escolha o ponto novamente.");
                return principal;
            }

            internal PrincipalDividida(Pipe principal, XYZ centro, XYZ pontaMantida, double anguloGraus, double toleranciaGraus)
                : this(principal, centro, pontaMantida, anguloGraus, toleranciaGraus, null) { }

            internal PrincipalDividida(Pipe coluna, XYZ centro, XYZ direcao, int anguloGraus, bool confirmarSistemaAposUniao)
                : this(coluna, centro, centro + direcao, true)
            {
                _angulo = _anguloDoToco = anguloGraus * Math.PI / 180;
                _entradaNaPrumada = _sinalizarPerdaDeTomada = true;
                _confirmarSistemaAposUniao = confirmarSistemaAposUniao;
            }

            private PrincipalDividida(Pipe principal, XYZ centro, XYZ pontaMantida, double anguloGraus, double toleranciaGraus, Pipe continuacao)
                : this(principal, centro, pontaMantida, false, continuacao)
            {
                _sinalizarPerdaDeTomada = true;
                _angulo = anguloGraus * Math.PI / 180;
                _toleranciaNominal = Math.Max(ToleranciaDeAngulo, toleranciaGraus * Math.PI / 180);
                // O comando Tê preserva o eixo do ramal existente dentro da tolerância do projeto.
                _anguloDoToco = Math.Acos(Math.Min(1, Math.Abs(_braco.DotProduct(_eixo))));
            }

            private PrincipalDividida(Pipe principal, XYZ centro, XYZ adjacente, bool usarFolgaDoTracado, Pipe continuacao = null)
            {
                _doc = principal.Document;
                _principalId = principal.Id;
                Connector[] extremidades = LeituraDeTubo.Pontas(principal);
                _inicio = continuacao == null ? extremidades[0].Origin : extremidades.OrderByDescending(c => c.Origin.DistanceTo(centro)).First().Origin;
                _fim = continuacao == null ? extremidades[1].Origin : LeituraDeTubo.Pontas(continuacao).OrderByDescending(c => c.Origin.DistanceTo(centro)).First().Origin;
                _outraId = continuacao?.Id;
                _eixo = (_fim - _inicio).Normalize();
                _dnMm = Unidades.DnMm(extremidades[0]);
                _tipoId = principal.GetTypeId();
                _nivelId = principal.ReferenceLevel.Id;
                _sistemaId = SistemaId(principal);
                RoutingPreferenceManager preferencias = ((PipeType)_doc.GetElement(_tipoId)).RoutingPreferenceManager;
                if (preferencias.PreferredJunctionType == PreferredJunctionType.Tap ||
                    preferencias.GetNumberOfRules(RoutingPreferenceRuleGroupType.Junctions) == 0)
                    throw new InvalidOperationException("O tipo da principal precisa de uma regra de roteamento para tê ou junção.");
                _braco = (adjacente - centro).Normalize();
                double distancia = (centro - _inicio).DotProduct(_eixo);
                _centro = _inicio + distancia * _eixo;
                double minimo = _doc.Application.ShortCurveTolerance;
                if (usarFolgaDoTracado) minimo = TracadoRamal.ComprimentoMinimoMm(_dnMm, minimo * Medida.MmPorPe) / Medida.MmPorPe;
                if (!Perto(_centro, centro))
                    throw new InvalidOperationException($"O centro calculado está {Centimetros(_centro.DistanceTo(centro) * Medida.MmPorPe, "0.####")} fora do eixo da principal.");
                double sobra = Math.Min(distancia, _inicio.DistanceTo(_fim) - distancia);
                if (sobra < -ToleranciaPes)
                    throw new InvalidOperationException($"O encontro com a principal cai {Centimetros(-sobra * Medida.MmPorPe, "0.####")} além da extremidade dela. A junção precisa ficar no meio do tubo.");
                if (sobra < minimo - 1e-9)
                    throw new InvalidOperationException($"Restam {Centimetros(Math.Max(0, sobra) * Medida.MmPorPe, "0.####")} até a extremidade e a junção requer {Centimetros(minimo * Medida.MmPorPe, "0.####")}.");
                _vizinhos = continuacao == null ? LerVizinhos(principal).ToArray() : LerVizinhos(principal).Concat(LerVizinhos(continuacao)).ToArray();
                if (_vizinhos.Any(v => v.TipoLocal != ConnectorType.End &&
                    Math.Abs((v.PosicaoLocal - _centro).DotProduct(_eixo)) <= ToleranciaPes))
                    throw new InvalidOperationException("Já existe uma tomada no ponto de divisão da principal. Escolha outro ponto.");
            }

            private Pipe Tubo(ElementId id) => _doc.GetElement(id) as Pipe;
            internal FamilyInstance Juncao => _doc.GetElement(_juncaoId) as FamilyInstance;
            internal Pipe NovaMetade => Tubo(_outraId);

            internal FamilyInstance Ligar(Pipe ramo, bool manterHospedeiroDasTomadas = false)
            {
                ElementId ramoId = ramo.Id;
                Dividir(manterHospedeiroDasTomadas);
                return LigarAsTresPontas(ramoId, !manterHospedeiroDasTomadas);
            }

            internal void Dividir(bool manterHospedeiroDasTomadas)
            {
                _outraId = manterHospedeiroDasTomadas ? DividirMantendoHospedeiro() : PlumbingUtils.BreakCurve(_doc, _principalId, _centro);
                if (_outraId == ElementId.InvalidElementId) throw new InvalidOperationException("O Revit não dividiu o tubo principal.");
                _doc.Regenerate();
                ReporLigacoesDoCorte(manterHospedeiroDasTomadas);
            }

            // A montagem composta cria a junção entre as duas pontas do corte e conserva
            // este registro anterior ao corte para a conferência das tomadas e da passagem.
            internal void RegistrarJuncao(FamilyInstance juncao) => _juncaoId = juncao.Id;

            // O prolongamento para inspeção já fornece a segunda boca da passagem.
            // As tentativas de roteamento e a conferência das ligações são as mesmas do tubo dividido.
            internal static FamilyInstance MontarEntreTrechos(Pipe principal, Pipe continuacao, Pipe ramo, XYZ centro,
                XYZ adjacente, double anguloGraus, double toleranciaGraus, Action<FamilyInstance> conferir)
            {
                var passagem = new PrincipalDividida(principal, centro, adjacente, anguloGraus, toleranciaGraus, continuacao);
                // A inspeção confere os tipos da passagem inteira depois que o Revit confirma a união das redes.
                return passagem.LigarAsTresPontas(ramo.Id, true, conferir, conferirSistema: false);
            }

            private FamilyInstance LigarAsTresPontas(ElementId ramoId, bool estacoesDefinitivas, Action<FamilyInstance> conferir = null,
                bool conferirSistema = true)
            {
                var recusas = new List<string>();
                double dnRamo = Unidades.DnMm(LeituraDeTubo.Pontas(Tubo(ramoId))[0]);
                var diametrosDoToco = new List<double?> { null, dnRamo };
                if (Math.Abs(dnRamo - _dnMm) > TracadoRamal.ToleranciaDeDnMm) diametrosDoToco.Add(_dnMm);
                // A ordem das duas bocas principais determina para qual lado abre a junção de algumas famílias.
                // A família fixa pode aceitar o próprio ramal. A parametrizada pode exigir um tê a 90° antes de ajustar o braço.
                foreach (double? dnToco in diametrosDoToco)
                {
                    bool provisoria = dnToco.HasValue;
                    foreach (bool inverter in new[] { false, true })
                    {
                        using (var tentativa = new SubTransaction(_doc))
                        {
                            if (tentativa.Start() != TransactionStatus.Started) throw new InvalidOperationException(NaoIniciou);
                            try
                            {
                                Pipe primeiro = Tubo(inverter ? _outraId : _principalId);
                                Pipe segundo = Tubo(inverter ? _principalId : _outraId);
                                Pipe tuboDoBraco = provisoria ? CriarToco(dnToco.Value) : Tubo(ramoId);
                                var dependentesDoToco = provisoria ? DependentesDoToco(tuboDoBraco) : null;
                                Connector bocaRamo = Ponta(tuboDoBraco, _centro);
                                FamilyInstance peca = _doc.Create.NewTeeFitting(Ponta(primeiro, _centro), Ponta(segundo, _centro), bocaRamo);
                                if (peca == null) throw new InvalidOperationException("A regra de roteamento não produziu uma junção.");
                                _juncaoId = peca.Id;
                                _doc.Regenerate();
                                if (provisoria) AjustarBraco(tuboDoBraco.Id, ramoId, dependentesDoToco);
                                Pipe ramal = Tubo(ramoId);
                                Conferir(Ponta(ramal, _centro), estacoesDefinitivas, conferirSistema);
                                double desvio = LeituraDeTubo.Pontas(ramal).Max(c => DesvioDaBoca(c.Origin));
                                if (desvio > ToleranciaPes)
                                    throw new InvalidOperationException($"A peça afastou o ramal {Centimetros(desvio * Medida.MmPorPe, "0.####")} do eixo da prévia.");
                                conferir?.Invoke(Juncao);
                                if (tentativa.Commit() != TransactionStatus.Committed)
                                    throw new InvalidOperationException("O Revit recusou a junção.");
                                return Juncao;
                            }
                            catch (Exception ex) when (!(ex is TomadaPerdidaNoCorte) && !(ex is Autodesk.Revit.Exceptions.RegenerationFailedException) &&
                                !(ex is Autodesk.Revit.Exceptions.ModificationForbiddenException) &&
                                (ex is InvalidOperationException || ex is ArgumentException ||
                                 ex is Autodesk.Revit.Exceptions.InvalidOperationException || ex is Autodesk.Revit.Exceptions.ArgumentException))
                            {
                                recusas.Add((provisoria ? $"Com toco DN {Numero(dnToco.Value)}" : "Direta") + (inverter ? ", ordem invertida: " : ": ") + ex.Message);
                                if (tentativa.GetStatus() != TransactionStatus.Started || tentativa.RollBack() != TransactionStatus.RolledBack)
                                    throw;
                            }
                        }
                    }
                }
                throw new InvalidOperationException("O tipo de tubo não montou a junção no ângulo, posição e diâmetros da prévia. " + string.Join(" | ", recusas));
            }

            private ElementId DividirMantendoHospedeiro()
            {
                Pipe principal = Tubo(_principalId);
                var local = (LocationCurve)principal.Location;
                XYZ inicio = local.Curve.GetEndPoint(0), fim = local.Curve.GetEndPoint(1);
                var lados = _vizinhos.Where(v => v.TipoLocal != ConnectorType.End)
                    .Select(v => (v.PosicaoLocal - _centro).DotProduct(fim - inicio) < 0).Distinct().ToArray();
                if (lados.Length != 1)
                    throw new InvalidOperationException("O corte substituiria uma tomada. Há tomadas nas duas metades e o Tê foi desfeito.");

                // Manter o ID do tubo de hospedagem mantém a instância da tomada e todas as suas referências.
                // A boca externa transferida é religada após posicionar os dois trechos.
                bool manterInicio = lados[0];
                XYZ pontaTransferida = manterInicio ? fim : inicio;
                foreach (var vizinho in _vizinhos.Where(v => v.TipoLocal == ConnectorType.End && Perto(v.PosicaoLocal, pontaTransferida)))
                {
                    Connector ponta = Ponta(principal, vizinho.PosicaoLocal);
                    Connector remoto = PortaDoVizinho(vizinho);
                    if (remoto == null || !ponta.IsConnectedTo(remoto))
                        throw new InvalidOperationException("Uma ligação da extremidade da principal mudou antes do corte.");
                    ponta.DisconnectFrom(remoto);
                }
                local.Curve = manterInicio ? Line.CreateBound(inicio, _centro) : Line.CreateBound(_centro, fim);
                _doc.Regenerate();

                // Copiar o trecho conserva parâmetros de instância e isolamento. O afastamento temporário
                // evita sobrepor as bocas da cópia às do original antes de definir o eixo definitivo.
                XYZ afastamento = (Math.Abs(_eixo.Z) < 0.9 ? XYZ.BasisZ : XYZ.BasisX) * Math.Max(1, 2 * principal.Diameter);
                var ids = ElementTransformUtils.CopyElement(_doc, _principalId, afastamento);
                Pipe outra = ids.Count == 1 ? Tubo(ids.Single()) : null;
                if (outra == null || LerVizinhos(outra).Any())
                    throw new InvalidOperationException("O Revit não produziu uma metade livre da principal.");
                ((LocationCurve)outra.Location).Curve = manterInicio ? Line.CreateBound(_centro, fim) : Line.CreateBound(inicio, _centro);
                return outra.Id;
            }

            private Connector PortaDoVizinho(Vizinho antes)
            {
                Element vizinho = _doc.GetElement(new ElementId(antes.Elemento));
                ConnectorManager cm = (vizinho as MEPCurve)?.ConnectorManager ?? (vizinho as FamilyInstance)?.MEPModel?.ConnectorManager;
                return cm?.Lookup(antes.Conector);
            }

            private Pipe CriarToco(double dnToco)
            {
                XYZ normal = (_braco - _braco.DotProduct(_eixo) * _eixo).Normalize();
                Pipe toco = Pipe.Create(_doc, new ElementId(_sistemaId), _tipoId, _nivelId, _centro,
                    _centro + normal * Math.Max(1, 8 * _dnMm / Medida.MmPorPe));
                if (!toco.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM).Set(dnToco / Medida.MmPorPe))
                    throw new InvalidOperationException("O tipo de tubo recusou o DN do toco de ensaio da junção.");
                _doc.Regenerate();
                return toco;
            }

            private void ReporLigacoesDoCorte(bool manteveHospedeiro)
            {
                // Ao partir um tubo ligado, uma ponta passa a pertencer ao novo ID. Algumas famílias exigem
                // religar essa ponta. Só se repõe a mesma ligação, no mesmo lugar e sem tirar o vizinho de outra porta.
                foreach (Vizinho antes in _vizinhos)
                {
                    Pipe[] metades = { Tubo(_principalId), Tubo(_outraId) };
                    if (metades.SelectMany(LerVizinhos).Any(v => antes.Igual(v, !manteveHospedeiro))) continue;
                    Connector remoto = PortaDoVizinho(antes);
                    var locais = metades.Where(t => antes.TipoLocal == ConnectorType.End || ContemEstacao(t, antes.PosicaoLocal))
                        .SelectMany(t => t.ConnectorManager.Connectors.Cast<Connector>())
                        .Where(c => c.ConnectorType == antes.TipoLocal && c.Domain == Domain.DomainPiping &&
                            Perto(c.Origin, antes.PosicaoLocal) && !c.IsConnected).ToArray();
                    if (remoto == null || remoto.IsConnected || !Perto(remoto.Origin, antes.PosicaoRemota) || locais.Length != 1)
                    {
                        // O corte nativo pode apagar ou desanexar a tomada antes mesmo do commit.
                        // Uma ligação intacta que mudou de posição continua sendo uma falha geométrica.
                        if (_sinalizarPerdaDeTomada && !manteveHospedeiro && TomadaDesligada(antes, remoto, metades))
                            throw new TomadaPerdidaNoCorte();
                        throw new InvalidOperationException("O corte não preservou uma ligação existente da principal.");
                    }
                    locais[0].ConnectTo(remoto);
                    _doc.Regenerate();
                }
            }

            private static HashSet<ElementId> DependentesDoToco(Pipe tubo) =>
                new HashSet<ElementId>(tubo.GetDependentElements(null)) { tubo.Id };

            // A mesma montagem nas duas passagens mede a porta de entrada inclusive quando o Revit interpõe uma redução.
            internal Connector AbrirBocaDaPrumada(PerfilRamal perfil, double dn, bool manterHospedeiro)
            {
                // O tipo da coluna pode não oferecer o diâmetro menor do ramal.
                var toco = perfil.Criar(_doc, _centro, _centro + _braco * Math.Max(1, 8 * _dnMm / Medida.MmPorPe), dn);
                _doc.Regenerate();
                ElementId id = toco.Id;
                var dependentes = DependentesDoToco(toco);
                Ligar(toco, manterHospedeiro);
                var boca = VizinhasFisicas(Ponta(Tubo(id), _centro)).Single();
                if (boca.Owner.Id != (_reducaoId ?? _juncaoId) || !TemDn(boca, dn))
                    throw new InvalidOperationException("A entrada da prumada não conservou o DN do ramal.");
                return RetirarToco(id, dependentes, boca, regenerar: true);
            }

            private Connector RetirarToco(ElementId tocoId, HashSet<ElementId> dependentesDoToco, Connector boca, bool regenerar = false)
            {
                int porta = boca.Id;
                var peca = boca.Owner.Id;
                boca.DisconnectFrom(Ponta(Tubo(tocoId), _centro));
                if (_doc.Delete(tocoId).Any(id => !dependentesDoToco.Contains(id)))
                    throw new InvalidOperationException("A retirada do toco provisório afetaria outro elemento.");
                if (regenerar) _doc.Regenerate();
                return ConectoresDaPeca(_doc.GetElement(peca))?.Lookup(porta)
                    ?? throw new InvalidOperationException("A conexão perdeu a porta após retirar o tubo provisório.");
            }

            private void AjustarBraco(ElementId tocoId, ElementId ramoId, HashSet<ElementId> dependentesDoToco)
            {
                Connector boca = Portas(Juncao).Single(c => Ligados(c, Ponta(Tubo(tocoId), _centro)));
                int idBoca = boca.Id;
                boca = RetirarToco(tocoId, dependentesDoToco, boca);
                // O Revit só permite alterar Angle quando a família liga o ângulo a um parâmetro gravável.
                if (Math.Abs(Math.Acos(Math.Min(1, Math.Abs(boca.CoordinateSystem.BasisZ.DotProduct(_eixo)))) - _anguloDoToco) > ToleranciaDeAngulo)
                    boca.Angle = _anguloDoToco;
                _doc.Regenerate();
                boca = Juncao.MEPModel.ConnectorManager.Lookup(idBoca);
                XYZ atual = boca.CoordinateSystem.BasisZ;
                // O parâmetro de algumas famílias é referido ao primeiro conector da linha. Quando a junção
                // precisa abrir para o outro lado da principal, o suplementar conserva os 45° entre eixos.
                if (_anguloDoToco < Math.PI / 2 && atual.DotProduct(_eixo) * _braco.DotProduct(_eixo) < 0)
                {
                    boca.Angle = Math.PI - _anguloDoToco;
                    _doc.Regenerate();
                    boca = Juncao.MEPModel.ConnectorManager.Lookup(idBoca);
                    atual = boca.CoordinateSystem.BasisZ;
                }
                XYZ radial = (atual - atual.DotProduct(_eixo) * _eixo).Normalize();
                XYZ desejada = (_braco - _braco.DotProduct(_eixo) * _eixo).Normalize();
                double giro = Math.Atan2(_eixo.DotProduct(radial.CrossProduct(desejada)), radial.DotProduct(desejada));
                if (Math.Abs(giro) > 1e-8)
                {
                    ElementTransformUtils.RotateElement(_doc, _juncaoId, Line.CreateBound(_inicio, _fim), giro);
                    _doc.Regenerate();
                }
                boca = Juncao.MEPModel.ConnectorManager.Lookup(idBoca);
                double diferenca = boca.CoordinateSystem.BasisZ.AngleTo(_braco) * 180 / Math.PI;
                double afastamento = DesvioDaBoca(boca.Origin);
                if (diferenca > TracadoRamal.LimiteDeAlinhamentoGraus || afastamento > ToleranciaPes)
                    throw new InvalidOperationException($"O braço da junção divergiu {Numero(diferenca, "0.###")}° e {Centimetros(afastamento * Medida.MmPorPe, "0.####")} do eixo da prévia.");
                Pipe ramo = Tubo(ramoId);
                var local = (LocationCurve)ramo.Location;
                Curve linha = local.Curve;
                int proximo = linha.GetEndPoint(0).DistanceTo(_centro) < linha.GetEndPoint(1).DistanceTo(_centro) ? 0 : 1;
                XYZ extremo = linha.GetEndPoint(1 - proximo);
                if ((extremo - boca.Origin).DotProduct(_braco) <= _doc.Application.ShortCurveTolerance)
                    throw new InvalidOperationException("O braço da junção ocupa todo o trecho do ramal.");
                local.Curve = proximo == 0 ? Line.CreateBound(boca.Origin, extremo) : Line.CreateBound(extremo, boca.Origin);
                _doc.Regenerate();
                boca = Juncao.MEPModel.ConnectorManager.Lookup(idBoca);
                Connector ponta = Ponta(Tubo(ramoId), boca.Origin);
                if (Math.Abs(Unidades.DnMm(ponta) - Unidades.DnMm(boca)) <= TracadoRamal.ToleranciaDeDnMm) ponta.ConnectTo(boca);
                else _doc.Create.NewTransitionFitting(ponta, boca);
                _doc.Regenerate();
            }

            internal void Conferir(Connector ramo, bool estacoesDefinitivas = true, bool conferirSistema = true)
            {
                Pipe[] metades = { Tubo(_principalId), Tubo(_outraId) };
                if (metades.Any(t => t == null || t.GetTypeId() != _tipoId || t.ReferenceLevel?.Id != _nivelId ||
                    LeituraDeTubo.Pontas(t).Length != 2 || LeituraDeTubo.Pontas(t).Any(c =>
                        c.Shape != ConnectorProfileType.Round || Math.Abs(Unidades.DnMm(c) - _dnMm) > TracadoRamal.ToleranciaDeDnMm ||
                        DistanciaDoEixo(c.Origin, _inicio, _eixo) > ToleranciaPes)))
                    throw new InvalidOperationException("A divisão alterou o tipo, DN, nível ou eixo da principal.");
                foreach (var metade in metades)
                {
                    int sistema = SistemaId(metade);
                    // Na união dirigida, o Revit pode atribuir o sistema à metade só no commit.
                    // A chamada após confirmar a transação exige sempre o tipo original.
                    if (conferirSistema && sistema != _sistemaId && !(_confirmarSistemaAposUniao && _doc.IsModifiable && sistema == -1))
                        throw new InvalidOperationException($"A metade {metade.Id} recebeu o tipo de sistema {sistema}. Era esperado {_sistemaId}.");
                }
                Connector[] portas = Portas(Juncao);
                if (portas == null || portas.Length != 3 || portas.Any(c => c.Shape != ConnectorProfileType.Round))
                    throw new InvalidOperationException("A peça de roteamento não formou uma junção circular de três bocas.");
                var principais = new List<int>();
                var extremos = new List<XYZ>();
                foreach (Pipe metade in metades)
                {
                    Connector[] ligadas = LeituraDeTubo.Pontas(metade).Where(c => portas.Any(p => Ligados(p, c))).ToArray();
                    if (ligadas.Length != 1) throw new InvalidOperationException("A junção não ficou ligada às duas metades da principal.");
                    Connector interna = ligadas[0];
                    Connector externa = LeituraDeTubo.Pontas(metade).Single(c => c.Id != interna.Id);
                    if (Math.Abs(Unidades.DnMm(interna) - _dnMm) > TracadoRamal.ToleranciaDeDnMm ||
                        (interna.Origin - externa.Origin).DotProduct(_centro - externa.Origin) <= 0 ||
                        (_centro - interna.Origin).DotProduct(interna.Origin - externa.Origin) < -ToleranciaPes * interna.Origin.DistanceTo(externa.Origin))
                        throw new InvalidOperationException("Uma metade da principal ultrapassou o centro da junção.");
                    extremos.Add(externa.Origin);
                    Connector naPeca = portas.Single(p => Ligados(p, interna));
                    if (Math.Abs(Unidades.DnMm(naPeca) - _dnMm) > TracadoRamal.ToleranciaDeDnMm)
                        throw new InvalidOperationException("A junção alterou o DN da principal.");
                    principais.Add(naPeca.Id);
                }
                if (!extremos.Any(p => Perto(p, _inicio)) || !extremos.Any(p => Perto(p, _fim)))
                    throw new InvalidOperationException("A divisão deslocou uma extremidade original da principal.");
                if (principais.Distinct().Count() != 2)
                    throw new InvalidOperationException("As duas metades da principal precisam de bocas distintas da junção.");
                Connector braco = portas.Single(p => !principais.Contains(p.Id));
                XYZ direcao = braco.CoordinateSystem.BasisZ;
                double angulo = Math.Acos(Math.Min(1, Math.Abs(direcao.DotProduct(_eixo))));
                if (Math.Abs(angulo - _angulo) > _toleranciaNominal ||
                    direcao.AngleTo(_braco) > Math.PI / 180 || DesvioDaBoca(braco.Origin) > ToleranciaPes ||
                    !BracoLigado(braco, ramo))
                    throw new InvalidOperationException("O ângulo, o sentido ou a ligação física da junção diverge da prévia.");
                var atuais = metades.SelectMany(LerVizinhos).Where(v => v.Elemento != _juncaoId.IntegerValue).ToList();
                foreach (Vizinho original in _vizinhos)
                {
                    int indice = atuais.FindIndex(v => original.Igual(v, estacoesDefinitivas));
                    if (indice < 0) throw FalhaDeLigacao(original, metades);
                    atuais.RemoveAt(indice);
                }
                if (atuais.Count != 0) throw new InvalidOperationException("A divisão acrescentou uma ligação imprevista à principal.");
            }

            private InvalidOperationException FalhaDeLigacao(Vizinho original, Pipe[] metades)
            {
                if (_entradaNaPrumada && TomadaDesligada(original, PortaDoVizinho(original), metades))
                    return new TomadaPerdidaNoCorte();
                return new InvalidOperationException("Uma ligação existente da principal mudou.");
            }

            private static bool TomadaDesligada(Vizinho antes, Connector remoto, Pipe[] metades) =>
                antes.TipoLocal != ConnectorType.End && (remoto == null || !remoto.AllRefs.Cast<Connector>().Any(c =>
                    c.ConnectorType == antes.TipoLocal && metades.Any(t => c.Owner.Id == t.Id) && Ligados(c, remoto)));

            // No tê da coluna o catálogo fornece a cota da boca. O ramal inclinado termina nessa cota.
            private double DesvioDaBoca(XYZ boca) => DistanciaDoEixo(boca,
                _entradaNaPrumada && _angulo == Math.PI / 2 ? new XYZ(_centro.X, _centro.Y, boca.Z) : _centro, _braco);

            private bool EncaixeDoBraco(Connector boca, Connector tubo) =>
                _entradaNaPrumada ? EncaixeDireto(tubo, boca) : Ligados(boca, tubo);

            private bool BracoLigado(Connector braco, Connector ramo)
            {
                _reducaoId = null;
                if (EncaixeDoBraco(braco, ramo)) return Math.Abs(Unidades.DnMm(braco) - Unidades.DnMm(ramo)) <= TracadoRamal.ToleranciaDeDnMm;
                // NewTeeFitting pode acrescentar uma redução que não aparece no seu valor de retorno.
                if (Unidades.DnMm(braco) <= Unidades.DnMm(ramo) + TracadoRamal.ToleranciaDeDnMm) return false;
                foreach (Connector r in braco.AllRefs)
                {
                    if (r.Owner is FamilyInstance && r.ConnectorType == ConnectorType.End && Ligados(braco, r) &&
                        Math.Abs(Unidades.DnMm(braco) - Unidades.DnMm(r)) <= TracadoRamal.ToleranciaDeDnMm &&
                        Portas((FamilyInstance)r.Owner) is Connector[] bocas && bocas.Length == 2 &&
                        bocas.Any(c => c.Id != r.Id && EncaixeDoBraco(c, ramo) &&
                            Math.Abs(Unidades.DnMm(c) - Unidades.DnMm(ramo)) <= TracadoRamal.ToleranciaDeDnMm))
                    {
                        _reducaoId = r.Owner.Id;
                        return true;
                    }
                }
                return false;
            }

            private static IEnumerable<Vizinho> LerVizinhos(Pipe tubo)
            {
                // Inclui conectores de curva (ex.: derivação lateral), além das duas extremidades.
                foreach (Connector local in tubo.ConnectorManager.Connectors)
                {
                    if (local.ConnectorType == ConnectorType.Logical || local.Domain != Domain.DomainPiping) continue;
                    foreach (Connector remoto in local.AllRefs)
                        if (remoto.Owner.Id != tubo.Id && remoto.ConnectorType != ConnectorType.Logical &&
                            remoto.Domain == Domain.DomainPiping && local.IsConnectedTo(remoto) && remoto.IsConnectedTo(local))
                        {
                            if (local.ConnectorType != ConnectorType.End && !ContemEstacao(tubo, local.Origin))
                                throw new InvalidOperationException("Uma tomada está fora do trecho de tubo ao qual o Revit a ligou.");
                            yield return new Vizinho(local, remoto);
                        }
                }
            }

            // A origem de uma tomada pode estar na superfície do tubo. Sua projeção longitudinal
            // deve estar entre as bocas físicas da metade que passou a hospedá-la após o corte.
            private static bool ContemEstacao(Pipe tubo, XYZ ponto)
            {
                Curve linha = ((LocationCurve)tubo.Location).Curve;
                XYZ a = linha.GetEndPoint(0), b = linha.GetEndPoint(1);
                double estacao = (ponto - a).DotProduct((b - a).Normalize());
                return estacao >= -ToleranciaPes && estacao <= a.DistanceTo(b) + ToleranciaPes;
            }

            private sealed class Vizinho
            {
                internal readonly int Elemento;
                internal readonly int Conector;
                internal readonly ConnectorType TipoLocal;
                internal readonly XYZ PosicaoLocal, PosicaoRemota;
                private readonly XYZ _direcao;

                internal Vizinho(Connector local, Connector c)
                {
                    Elemento = c.Owner.Id.IntegerValue;
                    Conector = c.Id;
                    TipoLocal = local.ConnectorType;
                    PosicaoLocal = local.Origin;
                    PosicaoRemota = c.Origin;
                    _direcao = c.CoordinateSystem.BasisZ;
                }

                // Ao encurtar o hospedeiro, a estação do conector de curva pode acompanhar temporariamente
                // o comprimento do tubo. A boca física da tomada deve permanecer no lugar o tempo todo.
                internal bool Igual(Vizinho outro, bool estacoesDefinitivas) => Elemento == outro.Elemento && Conector == outro.Conector &&
                    TipoLocal == outro.TipoLocal && ((!estacoesDefinitivas && TipoLocal == ConnectorType.Curve) || Perto(PosicaoLocal, outro.PosicaoLocal)) &&
                    Perto(PosicaoRemota, outro.PosicaoRemota) && _direcao.AngleTo(outro._direcao) <= ToleranciaDeAngulo;
            }
        }
    }
}
