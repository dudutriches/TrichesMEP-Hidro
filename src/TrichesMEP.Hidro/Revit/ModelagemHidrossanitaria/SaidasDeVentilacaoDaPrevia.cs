using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal static class SaidasDeVentilacaoDaPrevia
    {
        // A conexão pode ter uma luva ou uma redução entre o primeiro tubo de ar e a lateral do tê.
        internal static Connector ChegarAoTe(Connector inicio, List<int> conjunto)
        {
            var atual = inicio;
            while (true)
            {
                var vizinha = Ligacao(atual);
                if (!(vizinha.Owner is FamilyInstance f) || !(f.MEPModel is MechanicalFitting mecanica) ||
                    conjunto.Contains(f.Id.IntegerValue))
                    throw new InvalidOperationException("O tubo de ventilação não chega à tomada por uma conexão do projeto.");
                conjunto.Add(f.Id.IntegerValue);
                if (mecanica.PartType == PartType.Tee) return vizinha;
                if (mecanica.PartType != PartType.Union && mecanica.PartType != PartType.Transition)
                    throw new InvalidOperationException("A saída ensaiada tem uma conexão intermediária incompatível com o tê.");
                atual = ConexoesDaPrevia.PortasFisicas(f).Single(p => p.Id != vizinha.Id);
            }
        }

        private static Connector Ligacao(Connector porta)
        {
            var vizinhas = porta.AllRefs.Cast<Connector>().Where(c => c.Owner.Id != porta.Owner.Id &&
                c.ConnectorType == ConnectorType.End && c.Domain == Domain.DomainPiping &&
                porta.IsConnectedTo(c) && c.IsConnectedTo(porta) && c.Origin.DistanceTo(porta.Origin)*Medida.MmPorPe <= .5).ToArray();
            if (vizinhas.Length != 1)
                throw new InvalidOperationException("Uma das bocas da alça de ventilação ficou sem encaixe físico recíproco.");
            return vizinhas[0];
        }

        internal static void Conferir(Document doc, TopologiaConexoesSanitarias topologia, Pipe[] tubos, int indice)
        {
            var segmento = topologia.Segmentos[indice];
            var modo = segmento.Trecho.SaidaVentilacao;
            var tubo = tubos[indice];
            if (tubo == null) throw new InvalidOperationException("Falta o primeiro tubo da alça de ventilação.");
            var eixo = new EixoTuboDaPrevia(segmento,tubo);
            var conjunto = new List<int>();
            var lateral = ChegarAoTe(ConexoesDaPrevia.Ponta(tubo,eixo.Inicio),conjunto);
            var perfil = MontagemLateralMedida.Perfil((FamilyInstance)lateral.Owner,true);
            if (!perfil.HasValue || perfil.Value.Lateral.Id != lateral.Id)
                throw new InvalidOperationException("A alça não está ligada à boca lateral de um tê a 90°.");
            var tronco = perfil.Value.Saida.CoordinateSystem.BasisZ.Normalize();
            var topo = XYZ.BasisZ - tronco*tronco.Z;
            var direcao = lateral.CoordinateSystem.BasisZ.Normalize();
            var previsto = (segmento.Trecho.FimMm.EmPes()-segmento.Trecho.InicioMm.EmPes()).Normalize();
            if (topo.GetLength()<1e-7 || direcao.AngleTo(previsto)>2*Math.PI/180)
                throw new InvalidOperationException("A boca da tomada de ventilação não segue o lado e a orientação da saída proposta.");
            if ((eixo.Fim-eixo.Inicio).AngleTo(direcao)>2*Math.PI/180)
                throw new InvalidOperationException("O tubo aparado da ventilação ficou desalinhado com a boca da tomada.");
            if (modo == SaidaDeVentilacao.PeloTopo && direcao.AngleTo(topo)>2*Math.PI/180)
                throw new InvalidOperationException("A boca do tê não está orientada pelo topo do tubo de esgoto.");
            if (modo == SaidaDeVentilacao.TeInclinadoComJoelho45)
            {
                double angulo = direcao.AngleTo(XYZ.BasisZ)*180/Math.PI;
                if (Math.Abs(angulo-45)>2)
                    throw new InvalidOperationException($"A boca da alça inclinada está a {angulo:0.#}° da vertical. A montagem requer 45°.");
                var boca = Ligacao(ConexoesDaPrevia.Ponta(tubo,eixo.Fim));
                if (!(boca.Owner is FamilyInstance curva) || !(curva.MEPModel is MechanicalFitting f) || f.PartType != PartType.Elbow)
                    throw new InvalidOperationException("A alça inclinada exige um joelho de 45° na extremidade do primeiro tubo.");
                ConexoesDaPrevia.ConferirAnguloDoJoelho(curva,45);
                var saida = ConexoesDaPrevia.PortasFisicas(curva).Single(p => p.Id != boca.Id);
                var continuacao = Ligacao(saida);
                var indiceSeguinte = Array.FindIndex(tubos, t => t != null && t.Id == continuacao.Owner.Id);
                if (indiceSeguinte<0 || topologia.Segmentos[indiceSeguinte].Trecho.Tipo != TipoTrechoSanitario.Ventilacao ||
                    !topologia.Segmentos[indiceSeguinte].Trecho.InicioMm.Equals(segmento.Trecho.FimMm))
                    throw new InvalidOperationException("O joelho de 45° não está ligado ao tubo de continuação da própria alça.");
                var subida = new EixoTuboDaPrevia(topologia.Segmentos[indiceSeguinte],tubos[indiceSeguinte]);
                if (saida.CoordinateSystem.BasisZ.AngleTo(XYZ.BasisZ)>2*Math.PI/180 ||
                    (subida.Fim-subida.Inicio).AngleTo(XYZ.BasisZ)>2*Math.PI/180)
                    throw new InvalidOperationException("O joelho inclinado não termina em uma subida vertical ligada à ventilação.");
                conjunto.Add(curva.Id.IntegerValue);
            }
            InflexaoDaVentilacao.ConferirConjuntos(doc,conjunto);
        }
    }
}
