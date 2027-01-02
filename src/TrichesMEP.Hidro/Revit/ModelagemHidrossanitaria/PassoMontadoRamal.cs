using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal static partial class MontadorRamal
    {
        // A luva recua a boca e pode girar o tubo. A rota calculada não guarda a linha que havia antes dela.
        internal sealed class PassoMontadoRamal
        {
            internal readonly ElementId TuboId;
            internal readonly int ConectorId;
            internal readonly double Declividade;
            internal readonly bool ContraEscoamento;
            private readonly double _dnMm;
            private readonly XYZ _inicio, _fim, _boca;
            private readonly int _fixaId, _sistemaId;
            private readonly ElementId _tipo, _rede;
            private readonly MontanteDoTubo _montante;
            private readonly Dictionary<int, MontanteDoTubo.RetratoDaPorta> _portas;
            private ResultadoMontagemRamal _montagem;

            internal PassoMontadoRamal(Pipe tubo, int conectorId, double declividade, double dnMm, bool contraEscoamento)
            {
                if (!TuboDeOrigem(tubo)) throw new OrigemRecusada(OrigemMudou);
                TuboId = tubo.Id;
                ConectorId = conectorId;
                Declividade = declividade;
                ContraEscoamento = contraEscoamento;
                _dnMm = dnMm;
                _sistemaId = SistemaId(tubo);
                _tipo = tubo.GetTypeId();
                _rede = tubo.MEPSystem?.Id;
                var linha = ((LocationCurve)tubo.Location).Curve;
                _inicio = linha.GetEndPoint(0);
                _fim = linha.GetEndPoint(1);
                Connector livre = tubo.ConnectorManager.Lookup(conectorId);
                if (livre == null || !Livre(livre)) throw new OrigemRecusada(OrigemMudou);
                _boca = livre.Origin;
                var fixa = LeituraDeTubo.Pontas(tubo).Single(c => c.Id != conectorId);
                _fixaId = fixa.Id;
                if (!TentarLerVizinha(fixa, out Connector vizinha))
                    throw new OrigemRecusada("Não foi possível identificar a ligação da ponta fixa para preservá-la ao desfazer.");
                _montante = new MontanteDoTubo(tubo.Document, vizinha?.Owner.Id.IntegerValue ?? -1, vizinha?.Id ?? -1);
                _portas = MontanteDoTubo.Fotografar(tubo);
            }

            internal void Registrar(ResultadoMontagemRamal montagem)
            {
                if (montagem.Conectado || montagem.TubosIds.Contains(TuboId) || _montagem != null)
                    throw new InvalidOperationException("Este lance não é uma continuação por ponta livre.");
                _montagem = montagem;
            }

            internal void Desfazer(Document doc, Action prepararRetomada)
            {
                const string nome = "Desfazer trecho do ramal";
                AlterarComConferencia(doc, nome, nome, null, () => Restaurar(doc), () =>
                {
                    Conferir(doc);
                    prepararRetomada();
                }, "O Revit reverteu a retirada do trecho.", "O Revit não confirmou a retirada do trecho.");
            }

            private Pipe Origem(Document doc) => doc.GetElement(TuboId) as Pipe
                ?? throw new InvalidOperationException("O tubo de origem não está mais disponível.");

            private void Restaurar(Document doc)
            {
                var origem = Origem(doc);
                var boca = origem.ConnectorManager.Lookup(ConectorId);
                if (boca == null || !VizinhasFisicas(boca).Any(p => p.Owner.Id == _montagem.ConexoesIds[0]))
                    throw new InvalidOperationException("A luva do último trecho não está mais na ponta de origem.");
                RetirarPecas(doc);
                doc.Regenerate();

                origem = Origem(doc);
                var fixa = origem.ConnectorManager.Lookup(_fixaId);
                var vizinha = _montante.Porta;
                if (vizinha != null && fixa.IsConnectedTo(vizinha)) fixa.DisconnectFrom(vizinha);
                ((LocationCurve)origem.Location).Curve = Line.CreateBound(_inicio, _fim);
                doc.Regenerate();
                _montante.Religar(Origem(doc).ConnectorManager.Lookup(_fixaId));
                Conferir(doc);
            }

            private void RetirarPecas(Document doc)
            {
                var ids = _montagem.ConexoesIds.Concat(_montagem.TubosIds).ToList();
                var permitidos = new HashSet<ElementId>(ids);
                foreach (var id in ids)
                {
                    Element elemento = doc.GetElement(id);
                    if (elemento == null || id == TuboId)
                        throw new InvalidOperationException("Os elementos do último trecho mudaram.");
                    permitidos.UnionWith(elemento.GetDependentElements(null));
                }
                if (doc.Delete(ids).Any(id => !permitidos.Contains(id)))
                    throw new InvalidOperationException("A retirada do trecho afetaria elementos fora do ramal.");
            }

            private void Conferir(Document doc)
            {
                if (_montagem.TubosIds.Concat(_montagem.ConexoesIds).Any(id => doc.GetElement(id) != null))
                    throw new InvalidOperationException("O Revit manteve peças do último trecho.");
                Pipe tubo = Origem(doc);
                if (tubo.GetTypeId() != _tipo || SistemaId(tubo) != _sistemaId || (_rede != null && tubo.MEPSystem?.Id != _rede))
                    throw new InvalidOperationException("A origem perdeu o tipo ou a rede original.");
                Curve linha = ((LocationCurve)tubo.Location).Curve;
                Connector boca = tubo.ConnectorManager.Lookup(ConectorId);
                const double tolerancia = Medida.Epsilon / Medida.MmPorPe;
                if (!(linha is Line) || linha.GetEndPoint(0).DistanceTo(_inicio) > tolerancia ||
                    linha.GetEndPoint(1).DistanceTo(_fim) > tolerancia || boca == null || !Livre(boca) ||
                    boca.Origin.DistanceTo(_boca) > tolerancia || Math.Abs(Unidades.DnMm(boca) - _dnMm) > TracadoRamal.ToleranciaDeDnMm)
                    throw new InvalidOperationException("A ponta livre não recuperou a posição ou o DN original.");
                _montante.Conferir(tubo.ConnectorManager.Lookup(_fixaId));
                if (!MontanteDoTubo.MesmasPortas(tubo, _portas))
                    throw new InvalidOperationException("O Revit alterou uma ligação do tubo de origem.");
            }
        }
    }
}
