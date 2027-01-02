using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal static partial class MontadorRamal
    {
        private static bool EncaixeDireto(Connector tubo, Connector boca) =>
            tubo.IsConnected && boca.IsConnected && tubo.IsConnectedTo(boca) && boca.IsConnectedTo(tubo) &&
            Perto(tubo.Origin, boca.Origin) && TemDn(tubo, Unidades.DnMm(boca)) &&
            tubo.CoordinateSystem.BasisZ.AngleTo(-boca.CoordinateSystem.BasisZ) <=
                TracadoRamal.LimiteDeAlinhamentoEmPecaGraus * Math.PI / 180 + 1e-12;

        // A peça preexistente nunca entra nos IDs da montagem. Só a vizinhança da boca usada pode mudar.
        private sealed class BocaFixa
        {
            private readonly Document _doc;
            private readonly ElementId _id, _tipo;
            private readonly int _porta;
            private readonly Transform _posicao;
            private readonly Dictionary<int, ElementId> _outrasRedes;
            private readonly Dictionary<int, MontanteDoTubo.RetratoDaPorta> _portas;

            internal BocaFixa(FamilyInstance peca, int porta)
            {
                _doc = peca.Document;
                _id = peca.Id;
                _tipo = peca.GetTypeId();
                _porta = porta;
                _posicao = peca.GetTransform();
                _portas = MontanteDoTubo.Fotografar(peca);
                if (!_portas.ContainsKey(porta) || !Livre(ConectoresDaPeca(peca).Lookup(porta)))
                    throw new InvalidOperationException("A boca selecionada deixou de estar livre.");
                // A rede ligada pode se unir à do ramal. As demais (por exemplo, água de um aparelho) são independentes.
                var rede = Obter().MEPSystem?.Id;
                _outrasRedes = Portas(peca).Where(c => c.Id != porta && _portas.ContainsKey(c.Id))
                    .Select(c => (c.Id, Rede: c.MEPSystem?.Id)).Where(p => p.Rede != null && p.Rede != rede)
                    .ToDictionary(p => p.Id, p => p.Rede);
            }

            internal Connector Obter() => ConectoresDaPeca(_doc.GetElement(_id))?.Lookup(_porta)
                ?? throw new InvalidOperationException("A boca da peça não está mais disponível.");

            internal Connector Conferir(bool livre = false)
            {
                var peca = _doc.GetElement(_id) as FamilyInstance;
                if (peca == null || peca.GetTypeId() != _tipo || !_posicao.AlmostEqual(peca.GetTransform()) ||
                    !MontanteDoTubo.MesmasPortas(peca, _portas, livre ? (int?)null : _porta))
                    throw new InvalidOperationException("A ligação alterou a posição, o tipo ou outra porta da peça existente.");
                var conectores = ConectoresDaPeca(peca);
                if (_outrasRedes.Any(p => conectores.Lookup(p.Key)?.MEPSystem?.Id != p.Value))
                    throw new InvalidOperationException("O Revit alterou outra rede da peça existente.");
                Connector boca = Obter();
                if (livre ? !Livre(boca) : VizinhasFisicas(boca).Count() != 1)
                    throw new InvalidOperationException("A boca da peça não ficou com a ligação esperada.");
                return boca;
            }

            internal void ConferirEncaixe(Connector ponta)
            {
                if (!EncaixeDireto(ponta, Conferir()))
                    throw new InvalidOperationException("O ramal não ficou encaixado diretamente na boca da peça.");
            }
        }
    }
}
