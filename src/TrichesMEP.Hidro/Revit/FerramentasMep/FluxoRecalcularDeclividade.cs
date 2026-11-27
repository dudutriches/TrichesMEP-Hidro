using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    internal sealed class FluxoRecalcularDeclividade
    {
        private const string Titulo = "Recalcular Declividade";
        private const double ToleranciaPes = 0.5 / Medida.MmPorPe;
        private const double ToleranciaAngular = 1e-4;
        private readonly Document _documento;
        private readonly Dictionary<ElementId, Estado> _antes;
        private readonly (ElementId Elemento, int Porta) _referencia;
        private readonly XYZ _saida;
        private readonly XYZ _eixo;
        private readonly double _anguloAtual;

        internal static bool Permite(Element elemento) => elemento is Pipe || (elemento is FamilyInstance
            && elemento.Category?.Id.IntegerValue == (int)BuiltInCategory.OST_PipeFitting);

        internal FluxoRecalcularDeclividade(Document documento, ICollection<ElementId> ids, ElementId tuboReferencia, int portaFixa)
        {
            _documento = documento;
            var elementos = ids.Distinct().ToDictionary(id => id, documento.GetElement);
            if (!elementos.TryGetValue(tuboReferencia, out var referencia) || !(referencia is Pipe tubo))
                throw new InvalidOperationException("Escolha a ponta fixa em um tubo da seleção.");
            if (elementos.Values.Any(e => !Permite(e) || e.Pinned || e.GroupId != ElementId.InvalidElementId))
                throw new InvalidOperationException("Selecione somente tubos e conexões sem fixação e fora de grupos.");

            var pontas = ConectoresRevit.Pontas(tubo).ToArray();
            var fixa = pontas.SingleOrDefault(c => c.Id == portaFixa);
            if (pontas.Length != 2 || fixa == null || fixa.IsConnected)
                throw new InvalidOperationException("Escolha uma ponta de saída livre, a jusante, para manter a cota.");
            _referencia = (tuboReferencia, portaFixa);
            _saida = fixa.Origin;
            var vetor = pontas.Single(c => c.Id != portaFixa).Origin - _saida;
            var emPlanta = new XYZ(vetor.X, vetor.Y, 0);
            if (emPlanta.GetLength() <= ToleranciaPes)
                throw new InvalidOperationException("Escolha um tubo de referência com extensão em planta.");
            var rumo = emPlanta.Normalize();
            _eixo = rumo.CrossProduct(XYZ.BasisZ);
            _anguloAtual = Math.Atan2(vetor.Z, emPlanta.GetLength());

            foreach (var trecho in elementos.Values.OfType<Pipe>())
            {
                if (!((trecho.Location as LocationCurve)?.Curve is Line linha))
                    throw new InvalidOperationException("O ajuste requer tubos retos.");
                XYZ trechoVetor = linha.GetEndPoint(1) - linha.GetEndPoint(0);
                if (new XYZ(trechoVetor.X, trechoVetor.Y, 0).GetLength() <= ToleranciaPes)
                    throw new InvalidOperationException("A seleção contém uma prumada. Girar a rede tiraria esse tubo da vertical.");
            }

            _antes = elementos.ToDictionary(par => par.Key, par => new Estado(par.Value));
            var pendentes = new Queue<ElementId>();
            var visitados = new HashSet<ElementId> { tuboReferencia };
            pendentes.Enqueue(tuboReferencia);
            while (pendentes.Count != 0)
            {
                foreach (var vizinho in _antes[pendentes.Dequeue()].Portas.Values.SelectMany(p => p.Ligacoes))
                {
                    if (!_antes.ContainsKey(vizinho.Elemento))
                        throw new InvalidOperationException("A seleção tem ligação externa. Inclua os tubos e conexões ligados até as pontas livres.");
                    if (visitados.Add(vizinho.Elemento)) pendentes.Enqueue(vizinho.Elemento);
                }
            }
            if (visitados.Count != _antes.Count)
                throw new InvalidOperationException("Selecione apenas tubos e conexões da mesma rede física.");
            ConferirLinhaPrincipal(rumo);
        }

        private void ConferirLinhaPrincipal(XYZ rumo)
        {
            var entrada = _referencia;
            var visitados = new HashSet<ElementId>();
            while (visitados.Add(entrada.Elemento))
            {
                var atual = _antes[entrada.Elemento];
                var porta = atual.Portas[entrada.Porta];
                var continuacoes = atual.Portas.Where(p => p.Key != entrada.Porta && p.Value.Ponta).Select(p => p.Value).ToArray();
                if (continuacoes.Length == 0) return; // tampa no fim da linha
                if (continuacoes.Length > 1)
                    continuacoes = continuacoes.Where(p => p.Normal.AngleTo(-porta.Normal) <= ToleranciaAngular).ToArray();
                if (continuacoes.Length != 1)
                    throw new InvalidOperationException("Não foi possível identificar uma continuação reta na conexão da linha principal.");
                var seguinte = continuacoes[0];
                if (atual.Tubo)
                {
                    XYZ vetor = seguinte.Origem - porta.Origem;
                    double avanco = vetor.DotProduct(rumo);
                    if (avanco <= ToleranciaPes || Math.Abs((porta.Origem - _saida).DotProduct(_eixo)) > ToleranciaPes
                        || Math.Abs((seguinte.Origem - _saida).DotProduct(_eixo)) > ToleranciaPes)
                        throw new InvalidOperationException("A linha principal deve seguir reta no mesmo eixo em planta.");
                    if (Math.Abs(Math.Atan2(vetor.Z, avanco) - _anguloAtual) > ToleranciaAngular)
                        throw new InvalidOperationException("Os tubos da linha principal devem ter a mesma declividade inicial.");
                }
                if (seguinte.Ligacoes.Count == 0) return;
                if (seguinte.Ligacoes.Count > 1)
                    throw new InvalidOperationException("A linha principal tem mais de uma ligação na mesma boca.");
                entrada = seguinte.Ligacoes.Single();
            }
            throw new InvalidOperationException("A linha principal retorna a um elemento já percorrido.");
        }

        internal IEnumerable<(int Elemento, bool Saida, double AntesMm, double DepoisMm)> CotasDasPontas(double percentual)
        {
            var giro = Rotacao(percentual);
            foreach (var par in _antes)
            foreach (var ponta in par.Value.Portas.Where(p => p.Value.Ponta && p.Value.Ligacoes.Count == 0))
            {
                XYZ origem = ponta.Value.Origem;
                yield return (par.Key.IntegerValue, (par.Key, ponta.Key) == _referencia,
                    origem.Z * Medida.MmPorPe, giro.OfPoint(origem).Z * Medida.MmPorPe);
            }
        }

        internal static void Aplicar(Document documento, ICollection<ElementId> ids, ElementId tuboReferencia, int portaFixa,
            double declividadePercentual) => new FluxoRecalcularDeclividade(documento, ids, tuboReferencia, portaFixa)
                .Aplicar(declividadePercentual);

        internal void Aplicar(double declividadePercentual)
        {
            var giro = Rotacao(declividadePercentual);
            double angulo = Angulo(declividadePercentual);
            if (Math.Abs(angulo) < 1e-9) return;

            // Confere depois do Commit, quando o Revit já aplicou as restrições, antes de fechar o grupo de desfazer.
            using (var grupo = new TransactionGroup(_documento, Titulo))
            {
                if (grupo.Start() != TransactionStatus.Started) throw new InvalidOperationException("O Revit não abriu a operação.");
                OperacoesMep.EmTransacao(_documento, Titulo, () => OperacoesMep.Girar(_documento, _antes.Keys.ToArray(),
                    _saida.EmMm(), _eixo.SemUnidade(), angulo));
                Conferir(giro);
                if (grupo.Assimilate() != TransactionStatus.Committed) throw new InvalidOperationException("O Revit reverteu o ajuste.");
            }
        }

        private double Angulo(double percentual) => Math.Atan(percentual / 100) - _anguloAtual;

        private Transform Rotacao(double percentual)
        {
            if (percentual <= 0 || double.IsNaN(percentual) || double.IsInfinity(percentual))
                throw new InvalidOperationException("Digite um percentual de declividade positivo.");
            return Transform.CreateRotationAtPoint(_eixo, Angulo(percentual), _saida);
        }

        private void Conferir(Transform giro)
        {
            const string mensagem = "O Revit não manteve a geometria, as ligações ou os tipos previstos. O ajuste foi revertido.";
            foreach (var par in _antes)
            {
                var elemento = _documento.GetElement(par.Key);
                if (elemento == null) throw new InvalidOperationException(mensagem);
                var antes = par.Value;
                var atual = new Estado(elemento);
                if (antes.Tipo != atual.Tipo || antes.Rede != atual.Rede || antes.TipoDeSistema != atual.TipoDeSistema
                    || antes.Diametro != atual.Diametro || antes.Portas.Count != atual.Portas.Count)
                    throw new InvalidOperationException(mensagem);
                foreach (var porta in antes.Portas)
                {
                    var original = porta.Value;
                    if (!atual.Portas.TryGetValue(porta.Key, out var depois) || !original.Ligacoes.SetEquals(depois.Ligacoes)
                        || giro.OfPoint(original.Origem).DistanceTo(depois.Origem) > ToleranciaPes
                        || giro.OfVector(original.Normal).AngleTo(depois.Normal) > ToleranciaAngular)
                        throw new InvalidOperationException(mensagem);
                }
            }
        }

        private sealed class Estado
        {
            internal readonly ElementId Tipo, Rede, TipoDeSistema;
            internal readonly double Diametro;
            internal readonly bool Tubo;
            internal readonly Dictionary<int, Porta> Portas;

            internal Estado(Element elemento)
            {
                Tipo = elemento.GetTypeId();
                var tubo = elemento as Pipe;
                Tubo = tubo != null;
                Rede = tubo?.MEPSystem?.Id;
                TipoDeSistema = tubo == null ? null : MontadorRamal.Sistema(tubo)?.Id;
                Diametro = tubo?.Diameter ?? 0;
                var gerente = tubo?.ConnectorManager ?? (elemento as FamilyInstance)?.MEPModel?.ConnectorManager;
                Portas = gerente?.Connectors.Cast<Connector>().Where(Fisica).ToDictionary(c => c.Id, c => new Porta(c));
                if (Portas == null || Portas.Count == 0)
                    throw new InvalidOperationException("A seleção contém uma peça sem conectores físicos de tubulação.");
            }
        }

        private static bool Fisica(Connector c) => c.Domain == Domain.DomainPiping && c.ConnectorType != ConnectorType.Logical;

        private sealed class Porta
        {
            internal readonly XYZ Origem, Normal;
            internal readonly bool Ponta;
            internal readonly HashSet<(ElementId Elemento, int Porta)> Ligacoes;

            internal Porta(Connector conector)
            {
                Origem = conector.Origin;
                Normal = conector.CoordinateSystem.BasisZ;
                Ponta = conector.ConnectorType == ConnectorType.End;
                Ligacoes = new HashSet<(ElementId, int)>();
                foreach (Connector vizinha in conector.AllRefs)
                {
                    if (!Fisica(vizinha) || vizinha.Owner.Id == conector.Owner.Id || vizinha.Owner is MEPSystem
                        || !conector.IsConnectedTo(vizinha)) continue;
                    if (!vizinha.IsConnectedTo(conector)) throw new InvalidOperationException("Há uma ligação de tubulação sem reciprocidade.");
                    Ligacoes.Add((vizinha.Owner.Id, vizinha.Id));
                }
            }
        }
    }
}
