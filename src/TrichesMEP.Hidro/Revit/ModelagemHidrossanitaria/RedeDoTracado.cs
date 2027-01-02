using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal static partial class MontadorRamal
    {
        private static ResultadoMontagemRamal PreservarRedeDoTracado(Document doc, ElementId tuboId, int? destino,
            Func<Action, ResultadoMontagemRamal> montar, int porta = 0, ElementId tipoDeTubo = null)
        {
            var origem = tuboId == null ? null : doc?.GetElement(tuboId);
            var rede = RedeNaOrigem(origem, porta);
            if (rede == null) return montar(null);
            ElementId tipo = tipoDeTubo ?? origem.GetTypeId();
            var alvo = destino.HasValue ? doc.GetElement(new ElementId(destino.Value)) as Pipe : null;
            var redeAlvo = alvo?.MEPSystem?.Id;
            var transferencia = redeAlvo != null && redeAlvo != rede ? new RedeDeDestino(alvo, redeAlvo, rede) : null;
            for (int tentativa = 0; tentativa < (transferencia == null ? 1 : 2); tentativa++)
            {
                using (var grupo = new TransactionGroup(doc, "Traçar Ramal"))
                {
                    if (grupo.Start() != TransactionStatus.Started) throw new InvalidOperationException(NaoIniciou);
                    try
                    {
                        // A preferência do Revit entre duas redes só se conhece depois do commit.
                        // Repetir a geometria sobre o estado original se ele transferir a origem para o destino.
                        var resultado = montar(tentativa == 0 ? (Action)null : transferencia.Liberar);
                        var trechos = resultado.TubosIds.Select(id => doc.GetElement(id) as Pipe);
                        var redeAtual = doc.GetElement(rede) as PipingSystem;
                        // As metades de uma principal dividida pertencem à junção, mas não à lista do traçado.
                        var tubosDasLigacoes = resultado.ConexoesIds.Distinct().SelectMany(id =>
                            ConectoresDaPeca(doc.GetElement(id)).Connectors.Cast<Connector>()
                                .Where(c => c.Domain == Domain.DomainPiping && c.ConnectorType == ConnectorType.End)
                                .SelectMany(VizinhasFisicas).Select(c => c.Owner).OfType<Pipe>());
                        if (redeAtual != null && RedeNaOrigem(doc.GetElement(tuboId), porta) == rede &&
                            trechos.All(t => t != null && t.GetTypeId() == tipo && t.MEPSystem?.Id == rede) &&
                            tubosDasLigacoes.All(t => t.MEPSystem?.Id == rede) &&
                            (transferencia == null || transferencia.Conferir(redeAtual)))
                        {
                            if (grupo.Assimilate() != TransactionStatus.Committed)
                                throw new InvalidOperationException("O Revit não confirmou a rede do ramal.");
                            return resultado;
                        }
                    }
                    finally { if (grupo.GetStatus() == TransactionStatus.Started) grupo.RollBack(); }
                }
            }
            throw new InvalidOperationException("O Revit não manteve a rede do tubo selecionado. O traçado foi desfeito.");
        }

        // Um aparelho pode reunir sistemas diferentes. Apenas a porta selecionada governa o ramal.
        private static ElementId RedeNaOrigem(Element origem, int porta) => origem is Pipe tubo
            ? tubo.MEPSystem?.Id : ConectoresDaPeca(origem)?.Lookup(porta)?.MEPSystem?.Id;

        private sealed class RedeDeDestino
        {
            private readonly Document _doc;
            private readonly ElementId _rede, _redeDaOrigem, _tipoSistema, _tuboAlvo;
            private readonly HashSet<ElementId> _tubosEPecas, _terminais, _outros;
            private readonly (ElementId Dono, int Porta)? _baseOrigem, _baseTransferida;
            private readonly List<(ElementId Dono, int Porta)> _portasDosTerminais = new List<(ElementId, int)>();
            private readonly List<(ElementId Dono, int Porta, ElementId Rede)> _portasDeOutrasRedes =
                new List<(ElementId, int, ElementId)>();

            internal RedeDeDestino(Pipe destino, ElementId rede, ElementId redeDaOrigem)
            {
                _doc = destino.Document;
                _rede = rede;
                _redeDaOrigem = redeDaOrigem;
                _tuboAlvo = destino.Id;
                var sistema = (PipingSystem)_doc.GetElement(rede);
                _tipoSistema = sistema.GetTypeId();
                _baseOrigem = RetratoDaBase((PipingSystem)_doc.GetElement(redeDaOrigem));
                var redeFisica = Ids(sistema.PipingNetwork);
                var terminais = Ids(sistema.Elements);
                if (sistema.BaseEquipment != null) terminais.Add(sistema.BaseEquipment.Id);
                var todos = new HashSet<ElementId>(redeFisica.Concat(terminais));
                var ligados = new HashSet<ElementId> { destino.Id };
                var fila = new Queue<ElementId>(ligados);
                while (fila.Count != 0)
                {
                    Element membro = _doc.GetElement(fila.Dequeue());
                    var gerente = ConectoresDaPeca(membro);
                    if (gerente == null) continue;
                    foreach (Connector porta in gerente.Connectors)
                    {
                        if (porta.ConnectorType == ConnectorType.Logical || porta.Domain != Domain.DomainPiping) continue;
                        var redeDaPorta = porta.MEPSystem?.Id;
                        if (terminais.Contains(membro.Id) && redeDaPorta == rede)
                            _portasDosTerminais.Add((membro.Id, porta.Id));
                        if (membro is FamilyInstance && redeDaPorta != rede)
                            _portasDeOutrasRedes.Add((membro.Id, porta.Id, redeDaPorta));
                        if (!porta.IsConnected || (redeDaPorta != null && redeDaPorta != rede)) continue;
                        foreach (var vizinha in VizinhasFisicas(porta))
                            if (todos.Contains(vizinha.Owner.Id) && ligados.Add(vizinha.Owner.Id)) fila.Enqueue(vizinha.Owner.Id);
                    }
                }
                _tubosEPecas = new HashSet<ElementId>(ligados.Where(redeFisica.Contains));
                _terminais = new HashSet<ElementId>(ligados.Where(terminais.Contains));
                _outros = new HashSet<ElementId>(todos.Except(ligados));
                var equipamento = RetratoDaBase(sistema);
                if (equipamento.HasValue && ligados.Contains(equipamento.Value.Dono)) _baseTransferida = equipamento;
                if (_baseOrigem.HasValue && _baseTransferida.HasValue)
                    throw new InvalidOperationException("As redes físicas têm equipamentos-base distintos. A união deixaria de preservar uma das atribuições.");
            }

            internal void Liberar()
            {
                // Apenas a parte fisicamente ligada ao destino participa da união.
                // Confirmar a liberação antes de criar a luva deixa a origem governar a união
                // sem trocar a rede de uma caixa ou de outro componente que ficou separado.
                var sistema = (PipingSystem)_doc.GetElement(_rede);
                if (_outros.Count == 0)
                {
                    // Remove(ICollection<ElementId>) não libera todos os terminais de um sistema.
                    // Como não há componente separado, podemos liberar a instância inteira após
                    // conferir as portas, os vínculos físicos e os dependentes.
                    ApagarSistemaDoDestino(sistema);
                    Executar("Repor o tipo de sistema do destino", () =>
                    {
                        ReporBaseTransferida();
                        ReporTipoDoDestino();
                    });
                    return;
                }
                if (_portasDosTerminais.Count == 0)
                {
                    Executar("Preparar a união das redes", () => sistema.Remove(_tubosEPecas.ToList()));
                    return;
                }
                if (TentarTransferenciaLogica(sistema)) return;
                TransferirTerminaisDesligados();
            }

            private bool TentarTransferenciaLogica(PipingSystem destino)
            {
                // A troca lógica da porta na mesma transação leva sua tubulação física consigo.
                // Assim o sistema antigo continua existindo para seus componentes separados.
                try
                {
                    Executar("Transferir os terminais", () =>
                    {
                        if (_baseTransferida.HasValue) destino.BaseEquipmentConnector = null;
                        RemoverPortasDosTerminais(destino);
                        _doc.Regenerate();
                        AdicionarPortasNaOrigem();
                    });
                    return true;
                }
                catch (TransferenciaRevertida) { return false; }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException ex) when (
                    !(ex is Autodesk.Revit.Exceptions.RegenerationFailedException) &&
                    !(ex is Autodesk.Revit.Exceptions.ModificationForbiddenException)) { return false; }
                catch (Autodesk.Revit.Exceptions.ArgumentException) { return false; }
            }

            private void TransferirTerminaisDesligados()
            {
                // O Revit pode manter a atribuição enquanto as portas estiverem ligadas.
                // Transfira as portas depois de confirmar a separação, então reponha os pares.
                var vinculos = _portasDosTerminais.SelectMany(p =>
                {
                    var conector = Porta(p.Dono, p.Porta);
                    return VizinhasFisicas(conector).Select(v => new VinculoTerminal(this, conector, v));
                }).ToArray();
                Executar("Desligar temporariamente os terminais", () =>
                {
                    var sistema = (PipingSystem)_doc.GetElement(_rede);
                    if (_baseTransferida.HasValue) sistema.BaseEquipmentConnector = null;
                    foreach (var vinculo in vinculos) vinculo.Desligar();
                });
                Executar("Transferir os terminais separados", () =>
                {
                    RemoverPortasDosTerminais((PipingSystem)_doc.GetElement(_rede));
                    _doc.Regenerate();
                    AdicionarPortasNaOrigem();
                });
                Executar("Restaurar a ligação dos terminais", () =>
                {
                    foreach (var vinculo in vinculos) vinculo.Religar();
                });
                foreach (var vinculo in vinculos) vinculo.Conferir();
            }

            private void ApagarSistemaDoDestino(PipingSystem sistema) =>
                FerramentasMep.FluxoApagarSistema.Apagar(_doc, new Element[] { sistema });

            private void ReporTipoDoDestino()
            {
                var alvo = (Pipe)_doc.GetElement(_tuboAlvo);
                if (SistemaId(alvo) != _tipoSistema.IntegerValue) alvo.SetSystemType(_tipoSistema);
            }

            private void AdicionarPortasNaOrigem()
            {
                var disponiveis = new ConnectorSet();
                ReporBaseTransferida();
                foreach (var p in _portasDosTerminais)
                {
                    var porta = Porta(p.Dono, p.Porta);
                    if (_baseTransferida.HasValue && p == _baseTransferida.Value) continue;
                    if (porta.MEPSystem?.Id == _redeDaOrigem) continue;
                    disponiveis.Insert(porta);
                }
                if (!disponiveis.IsEmpty)
                    ObterRedeDaOrigem().Add(disponiveis);
            }

            private void Executar(string nome, Action operacao)
            {
                using (var tx = new Transaction(_doc, nome))
                {
                    if (tx.Start() != TransactionStatus.Started) throw new InvalidOperationException(NaoIniciou);
                    var falhas = new ErrosMontagem();
                    falhas.Configurar(tx);
                    try
                    {
                        operacao();
                        if (tx.Commit() != TransactionStatus.Committed)
                        {
                            string mensagem = falhas.Mensagem ?? "O Revit não confirmou a transferência da rede.";
                            if (tx.GetStatus() == TransactionStatus.RolledBack)
                                throw new TransferenciaRevertida(mensagem);
                            throw new InvalidOperationException(mensagem);
                        }
                    }
                    finally { if (tx.GetStatus() == TransactionStatus.Started) tx.RollBack(); }
                }
            }

            private sealed class TransferenciaRevertida : InvalidOperationException
            {
                internal TransferenciaRevertida(string mensagem) : base(mensagem) { }
            }

            private void RemoverPortasDosTerminais(PipingSystem destino)
            {
                var portas = new ConnectorSet();
                foreach (var p in _portasDosTerminais)
                {
                    var porta = Porta(p.Dono, p.Porta);
                    if (porta.MEPSystem?.Id == _rede) portas.Insert(porta);
                }
                if (!portas.IsEmpty) destino.Remove(portas);
            }

            private Connector Porta(ElementId dono, int porta) =>
                ConectoresDaPeca(_doc.GetElement(dono))?.Lookup(porta) ??
                    throw new InvalidOperationException("A porta de um terminal mudou durante a união.");

            private static (ElementId Dono, int Porta)? RetratoDaBase(PipingSystem sistema)
            {
                var porta = sistema.BaseEquipmentConnector;
                return porta == null ? ((ElementId, int)?)null : (porta.Owner.Id, porta.Id);
            }

            private void ReporBaseTransferida()
            {
                if (!_baseTransferida.HasValue) return;
                var p = _baseTransferida.Value;
                var origem = ObterRedeDaOrigem();
                if (RetratoDaBase(origem) != _baseTransferida)
                    origem.BaseEquipmentConnector = Porta(p.Dono, p.Porta);
            }

            private PipingSystem ObterRedeDaOrigem() => _doc.GetElement(_redeDaOrigem) as PipingSystem ??
                throw new InvalidOperationException("O Revit removeu a rede do tubo selecionado durante a união.");

            private sealed class VinculoTerminal
            {
                private readonly RedeDeDestino _rede;
                private readonly ElementId _terminal, _vizinho;
                private readonly int _portaTerminal, _portaVizinho;
                private readonly XYZ _pontoTerminal, _pontoVizinho;

                internal VinculoTerminal(RedeDeDestino rede, Connector terminal, Connector vizinho)
                {
                    _rede = rede;
                    _terminal = terminal.Owner.Id;
                    _vizinho = vizinho.Owner.Id;
                    _portaTerminal = terminal.Id;
                    _portaVizinho = vizinho.Id;
                    _pontoTerminal = terminal.Origin;
                    _pontoVizinho = vizinho.Origin;
                }

                private Connector Terminal => _rede.Porta(_terminal, _portaTerminal);
                private Connector Vizinho => _rede.Porta(_vizinho, _portaVizinho);

                internal void Desligar()
                {
                    Connector a = Terminal, b = Vizinho;
                    if (a.IsConnectedTo(b)) a.DisconnectFrom(b);
                }

                internal void Religar()
                {
                    Connector a = Terminal, b = Vizinho;
                    ConferirPosicao(a, b);
                    if (a.IsConnectedTo(b)) return;
                    if (a.IsConnected || b.IsConnected)
                        throw new InvalidOperationException("Um vínculo do terminal passou a usar outra porta.");
                    a.ConnectTo(b);
                }

                internal void Conferir()
                {
                    Connector a = Terminal, b = Vizinho;
                    ConferirPosicao(a, b);
                    if (!a.IsConnectedTo(b) || !b.IsConnectedTo(a))
                        throw new InvalidOperationException("A união não repôs um vínculo do terminal.");
                }

                private void ConferirPosicao(Connector a, Connector b)
                {
                    if (!Perto(a.Origin, _pontoTerminal) || !Perto(b.Origin, _pontoVizinho))
                        throw new InvalidOperationException("A união deslocaria uma ligação do terminal.");
                }
            }

            internal bool Conferir(PipingSystem origem)
            {
                var equipamento = _baseOrigem ?? _baseTransferida;
                if (equipamento.HasValue && RetratoDaBase(origem) != equipamento) return false;
                if (!_tubosEPecas.IsSubsetOf(Ids(origem.PipingNetwork))) return false;
                foreach (var p in _portasDosTerminais)
                    if (ConectoresDaPeca(_doc.GetElement(p.Dono))?.Lookup(p.Porta)?.MEPSystem?.Id != origem.Id)
                        return false;
                foreach (var p in _portasDeOutrasRedes)
                {
                    var porta = ConectoresDaPeca(_doc.GetElement(p.Dono))?.Lookup(p.Porta);
                    if (porta == null || porta.MEPSystem?.Id != p.Rede) return false;
                }
                var terminais = Ids(origem.Elements);
                if (origem.BaseEquipment != null) terminais.Add(origem.BaseEquipment.Id);
                if (!_terminais.IsSubsetOf(terminais)) return false;
                if (_outros.Count == 0) return true;
                var anterior = _doc.GetElement(_rede) as PipingSystem;
                if (anterior == null) return false;
                var membros = Ids(anterior.PipingNetwork);
                membros.UnionWith(Ids(anterior.Elements));
                if (anterior.BaseEquipment != null) membros.Add(anterior.BaseEquipment.Id);
                return _outros.IsSubsetOf(membros);
            }

            private static HashSet<ElementId> Ids(ElementSet elementos) =>
                new HashSet<ElementId>(elementos.Cast<Element>().Select(e => e.Id));
        }
    }
}
