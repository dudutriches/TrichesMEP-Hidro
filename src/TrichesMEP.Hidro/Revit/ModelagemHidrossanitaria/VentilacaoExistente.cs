using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal static class VentilacaoExistente
    {
        internal static bool NomeDeVentilacaoComClasseSanitaria(PipingSystemType sistema)
        {
            if (sistema?.SystemClassification != MEPSystemClassification.Sanitary) return false;
            var palavras = ColetorPecasSanitarias.TextoComparavel(sistema.Name).Split(' ');
            return palavras.Any(n => n == "ventilacao" || n == "vent" || n == "ventilation") &&
                TiposDeTuboDaPrevia.RedeDoSistema(MEPSystemClassification.Vent, sistema.Name) == Core.ModelagemHidrossanitaria.TipoTrechoSanitario.Ventilacao;
        }

        private static Connector[] Bocas(Element e) => DestinosDeDescarga.Portas(e)?.Connectors.Cast<Connector>()
            .Where(DestinosDeDescarga.PortaRedonda).ToArray() ?? Array.Empty<Connector>();

        private static Connector Par(Connector p)
        {
            if (!p.IsConnected) return null;
            var pares = p.AllRefs.Cast<Connector>().Where(q => q.Owner.Id != p.Owner.Id &&
                DestinosDeDescarga.PortaRedonda(q) && p.IsConnectedTo(q) && q.IsConnectedTo(p)).Take(2).ToArray();
            return pares.Length == 1 ? pares[0] : null;
        }

        private static bool Conexao(Element e) => e.Category?.Id.IntegerValue == (int)BuiltInCategory.OST_PipeFitting;

        // Só entra no ramal nomeado a partir de uma tomada real com passagem de esgoto.
        internal static string Rastrear(Connector saida)
        {
            if (saida == null || !saida.IsConnected) return null;
            var visitados = new HashSet<int> { saida.Owner.Id.IntegerValue };
            var entrada = Par(saida);
            while (entrada != null && visitados.Count < 512 && visitados.Add(entrada.Owner.Id.IntegerValue))
            {
                var dono = entrada.Owner;
                if (!(dono is Pipe) && !Conexao(dono)) return null;
                var adiante = Bocas(dono).Where(p => p.Id != entrada.Id).ToArray();
                if (adiante.Length == 1) { entrada = Par(adiante[0]); continue; }
                if (adiante.Length != 2 || !Conexao(dono)) return null;
                var vizinhos = adiante.Select(Par).Select(p => p?.Owner as Pipe).ToArray();
                if (vizinhos.Any(p => p == null)) return null;
                var sistemas = vizinhos.Select(MontadorRamal.Sistema).ToArray();
                for (int i = 0; i < 2; i++)
                {
                    var esgoto = sistemas[1-i];
                    if (NomeDeVentilacaoComClasseSanitaria(sistemas[i]) && esgoto != null &&
                        TiposDeTuboDaPrevia.RedeDoSistema(esgoto.SystemClassification,esgoto.Name) == Core.ModelagemHidrossanitaria.TipoTrechoSanitario.Esgoto)
                        return SeguirRamal(dono, vizinhos[i], sistemas[i], visitados);
                }
                return null;
            }
            return null;
        }

        private static string SeguirRamal(Element tomada, Pipe ramal, PipingSystemType sistema, HashSet<int> visitados)
        {
            var fila = new Queue<Element>(); fila.Enqueue(ramal);
            Element espera = null;
            while (fila.Count > 0 && visitados.Count < 512)
            {
                var e = fila.Dequeue();
                if (!visitados.Add(e.Id.IntegerValue)) continue;
                if (e is Pipe tubo)
                {
                    if (MontadorRamal.Sistema(tubo)?.Id != sistema.Id) continue;
                }
                else if (!Conexao(e)) continue;
                var portas = Bocas(e);
                var pares = portas.Select(Par).ToArray();
                if (Conexao(e) && portas.Length == 3)
                {
                    if (pares.Any(p => p?.Owner is Pipe t && MontadorRamal.Sistema(t)?.Id != sistema.Id)) continue;
                    // Um joelho ou um pequeno tubo vertical aberto não comprovam uma coluna.
                    if (portas.Any(p => p.CoordinateSystem.BasisZ.Z < -.9998))
                    {
                        int cima = Array.FindIndex(portas, p => p.CoordinateSystem.BasisZ.Z > .9998);
                        if (cima >= 0 && pares[cima]?.Owner is Pipe subida && MontadorRamal.Sistema(subida)?.Id == sistema.Id &&
                            (subida.Location as LocationCurve)?.Curve is Line reta && Math.Abs(reta.Direction.Z) > .9998)
                            return $"A tomada {tomada.Id} tem percurso físico até a coluna {subida.Id}, DN {subida.Diameter * 304.8:0}. O sistema “{sistema.Name}” está classificado como esgoto no Revit. Confira sua classificação antes de ligar a nova ventilação.";
                    }
                }
                if (e is Pipe && portas.Any(p => !p.IsConnected)) espera = e;
                foreach (var par in pares.Where(p => p != null && !visitados.Contains(p.Owner.Id.IntegerValue)))
                    fila.Enqueue(par.Owner);
            }
            if (espera != null && fila.Count == 0)
                return $"A tomada {tomada.Id} alcança uma espera aberta no tubo {espera.Id}. O percurso conectado não comprovou uma coluna de ventilação.";
            return null;
        }
    }
}
