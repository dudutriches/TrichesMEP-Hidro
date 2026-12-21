using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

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

        // A tomada pode ter um joelho ou uma luva diretamente acoplada, antes do primeiro tubo.
        private static Pipe PrimeiroTubo(Connector boca)
        {
            var vistos = new HashSet<int>();
            var entrada = Par(boca);
            while (entrada != null && vistos.Count < 32 && vistos.Add(entrada.Owner.Id.IntegerValue))
            {
                if (entrada.Owner is Pipe tubo) return tubo;
                if (!Conexao(entrada.Owner)) break;
                var adiante = Bocas(entrada.Owner).Where(p => p.Id != entrada.Id).ToArray();
                if (adiante.Length != 1) break;
                entrada = Par(adiante[0]);
            }
            return null;
        }

        internal static string DiagnosticarRamalDaCaixa(Connector saida)
        {
            if (saida == null || !saida.IsConnected) return null;
            var visitados = new HashSet<int> { saida.Owner.Id.IntegerValue };
            var entrada = Par(saida);
            string ventilacao = null, declividade = null;
            double maiorDeficit = 0;
            while (entrada != null && visitados.Count < 512 && visitados.Add(entrada.Owner.Id.IntegerValue))
            {
                var dono = entrada.Owner;
                if (!(dono is Pipe) && !Conexao(dono)) break;
                var adiante = Bocas(dono).Where(p => p.Id != entrada.Id).ToArray();
                if (dono is Pipe tubo)
                {
                    var sistema = LeituraDeTubo.Sistema(tubo);
                    if (adiante.Length != 1 || sistema == null ||
                        TiposDeTuboDaPrevia.RedeDoSistema(sistema.SystemClassification,sistema.Name) != TipoTrechoSanitario.Esgoto) break;
                    if ((tubo.Location as LocationCurve)?.Curve is Line)
                    {
                        var delta = (entrada.Origin - adiante[0].Origin) * Medida.MmPorPe;
                        double horizontal = Math.Sqrt(delta.X * delta.X + delta.Y * delta.Y);
                        double dn = tubo.Diameter * Medida.MmPorPe, minimo = DeclividadeRamal.MinimoUsual(dn);
                        double falta = horizontal * minimo / 100 - delta.Z;
                        if (horizontal > 0.001 && falta > 0.001 && falta > maiorDeficit)
                        {
                            maiorDeficit = falta;
                            declividade = $"No ramal existente da caixa, o tubo {tubo.Id} (DN {dn:0}) tem {100*delta.Z/horizontal:0.###}% no sentido do escoamento. O mínimo adotado para esse trecho é {minimo:0.#}%.";
                        }
                    }
                }
                if (adiante.Length == 1) { entrada = Par(adiante[0]); continue; }
                if (adiante.Length != 2 || !Conexao(dono)) break;
                var vizinhos = adiante.Select(PrimeiroTubo).ToArray();
                if (vizinhos.Any(p => p == null)) break;
                var sistemas = vizinhos.Select(LeituraDeTubo.Sistema).ToArray();
                int vent = Array.FindIndex(sistemas,s => s != null &&
                    (NomeDeVentilacaoComClasseSanitaria(s) ||
                    TiposDeTuboDaPrevia.RedeDoSistema(s.SystemClassification,s.Name) == TipoTrechoSanitario.Ventilacao));
                if (vent < 0) break;
                var esgoto = sistemas[1-vent];
                if (esgoto == null || TiposDeTuboDaPrevia.RedeDoSistema(esgoto.SystemClassification,esgoto.Name) != TipoTrechoSanitario.Esgoto) break;
                if (ventilacao == null && NomeDeVentilacaoComClasseSanitaria(sistemas[vent]))
                    ventilacao = SeguirRamal(dono, vizinhos[vent], sistemas[vent], new HashSet<int>(visitados));
                entrada = Par(adiante[1-vent]);
            }
            return declividade != null && ventilacao != null ? declividade + " " + ventilacao : declividade ?? ventilacao;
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
                    if (LeituraDeTubo.Sistema(tubo)?.Id != sistema.Id) continue;
                }
                else if (!Conexao(e)) continue;
                var portas = Bocas(e);
                var pares = portas.Select(Par).ToArray();
                if (Conexao(e) && portas.Length == 3)
                {
                    if (pares.Any(p => p?.Owner is Pipe t && LeituraDeTubo.Sistema(t)?.Id != sistema.Id)) continue;
                    // Um joelho ou um pequeno tubo vertical aberto não comprovam uma coluna.
                    if (portas.Any(p => p.CoordinateSystem.BasisZ.Z < -.9998))
                    {
                        int cima = Array.FindIndex(portas, p => p.CoordinateSystem.BasisZ.Z > .9998);
                        if (cima >= 0 && pares[cima]?.Owner is Pipe subida && LeituraDeTubo.Sistema(subida)?.Id == sistema.Id &&
                            (subida.Location as LocationCurve)?.Curve is Line reta && Math.Abs(reta.Direction.Z) > .9998)
                            return $"A tomada {tomada.Id} tem percurso físico até a coluna {subida.Id}, DN {subida.Diameter * Medida.MmPorPe:0}. O sistema “{sistema.Name}” está classificado como esgoto no Revit. Confira sua classificação antes de ligar a nova ventilação.";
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
