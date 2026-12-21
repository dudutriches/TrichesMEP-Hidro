using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    public sealed class BocaRaloCatalogo
    {
        internal BocaRaloCatalogo(FamilyInstance peca, Connector conector, Transform paraLocal, double dn, bool classeIndefinida)
        {
            Peca = peca;
            Conector = conector;
            IdConector = conector.Id;
            IdElemento = conector.Owner.Id.IntegerValue;
            DnMm = dn;
            ClasseIndefinida = classeIndefinida;
            PosicaoLocalMm = paraLocal.OfPoint(conector.Origin).EmMm();
            DirecaoLocal = paraLocal.OfVector(conector.CoordinateSystem.BasisZ).SemUnidade();
        }

        /// <summary>O ralo selecionado; a boca pode pertencer a um componente dentro dele.</summary>
        internal FamilyInstance Peca { get; }
        internal Connector Conector { get; }
        internal Ponto PosicaoNoModeloMm => Conector.Origin.EmMm();
        internal Ponto DirecaoNoModelo => Conector.CoordinateSystem.BasisZ.SemUnidade();
        public int IdConector { get; }
        public int IdElemento { get; }
        public double DnMm { get; }
        public bool ClasseIndefinida { get; }
        public Ponto PosicaoLocalMm { get; }
        public Ponto DirecaoLocal { get; }
        public string Descricao => string.Format(CultureInfo.CurrentCulture,
            "Saída {0} · elemento {1} · DN {2:0.#} mm{9}\nPosição local ({3:0.#}, {4:0.#}, {5:0.#}) mm · eixo ({6:0.##}, {7:0.##}, {8:0.##})",
            IdConector, IdElemento, DnMm, PosicaoLocalMm.X, PosicaoLocalMm.Y, PosicaoLocalMm.Z,
            DirecaoLocal.X, DirecaoLocal.Y, DirecaoLocal.Z, ClasseIndefinida ? " · classe indefinida" : "");
        /// <summary>Texto curto para a prévia 3D, onde a posição já aparece na peça.</summary>
        public string Resumo => string.Format(CultureInfo.CurrentCulture, "DN {0:0.#} mm · {1}{2}", DnMm,
            Conector.CoordinateSystem.BasisZ.Z < -0.7 ? "sai para baixo" : "sai pela lateral",
            ClasseIndefinida ? " · classe indefinida" : "");
    }

    public static partial class ColetorPecasSanitarias
    {
        internal static bool ClasseDeBocaElegivel(PipeSystemType atribuida, PipeSystemType efetiva, bool temRede, bool entrada)
        {
            if (temRede || entrada) return false;
            if (efetiva != PipeSystemType.UndefinedSystemType && efetiva != atribuida) return false;
            return atribuida == PipeSystemType.Fitting || atribuida == PipeSystemType.Sanitary || atribuida == PipeSystemType.UndefinedSystemType;
        }

        private static Connector[] PortasDeTubulacao(FamilyInstance f)
        {
            var cm = f?.MEPModel?.ConnectorManager;
            return cm == null ? Array.Empty<Connector>() : cm.Connectors.Cast<Connector>()
                .Where(c => c.Domain == Domain.DomainPiping && c.ConnectorType == ConnectorType.End).ToArray();
        }

        private static PecaSanitaria LerRaloCatalogo(FamilyInstance instancia, string nome,
            Func<string, TipoPecaSanitaria[], TipoPecaSanitaria> confirmar,
            Func<string, BocaRaloCatalogo[], int> escolherBoca, List<string> notas)
        {
            var portas = PortasDeTubulacao(instancia);
            if (portas.Count(c => ClasseTubulacao(c) == PipeSystemType.Sanitary &&
                c.AssignedFlowDirection == FlowDirectionType.Out) == 1)
                return null; // A família já definiu a saída sanitária e segue a leitura convencional.

            if (portas.Length == 0)
                portas = instancia.GetSubComponentIds().Select(id => instancia.Document.GetElement(id) as FamilyInstance)
                    .SelectMany(PortasDeTubulacao).ToArray();
            if (portas.Length == 0)
                throw new ArgumentException("O ralo linear precisa de pelo menos uma saída física de tubulação na instância ou em componente compartilhado.");
            if (portas.Any(c => c.IsConnected))
                throw new ArgumentException("O ralo linear já está ligado e a família não define uma saída sanitária única. Confira a rede existente antes de estudar outra boca.");
            var paraLocal = instancia.GetTransform().Inverse;
            var bocas = new List<BocaRaloCatalogo>();
            foreach (var c in portas.OrderBy(p => p.Owner.Id.IntegerValue).ThenBy(p => p.Id))
            {
                var classe = ClasseTubulacao(c);
                bool entrada = classe != PipeSystemType.Fitting && c.AssignedFlowDirection == FlowDirectionType.In;
                // Uma boca livre costuma nascer num sistema só dela: isso a tira da escolha apenas quando o sistema
                // é de ventilação ou de outra rede que não recebe descarga.
                var sistema = c.MEPSystem == null ? null : DestinosDeDescarga.Sistema(c);
                var rede = sistema == null ? null : TiposDeTuboDaPrevia.RedeDoSistema(sistema.SystemClassification, sistema.Name);
                bool outraRede = c.MEPSystem != null && (!rede.HasValue || rede == TipoTrechoSanitario.Ventilacao);
                if (!ClasseDeBocaElegivel(classe, c.PipeSystemType, outraRede, entrada)) continue;
                if (c.Shape != ConnectorProfileType.Round || !c.Origin.Finito() ||
                    !c.CoordinateSystem.BasisZ.Finito() || c.CoordinateSystem.BasisZ.Z > 0.015) continue;
                double dn = Unidades.DnMm(c);
                if (Medida.Positivo(dn)) bocas.Add(new BocaRaloCatalogo(instancia, c, paraLocal, dn, classe == PipeSystemType.UndefinedSystemType));
            }
            if (bocas.Count == 0)
                throw new ArgumentException("O ralo linear precisa de saída circular livre para descarga por gravidade, de esgoto, conexão (Fitting) ou classe indefinida no catálogo.");
            if (confirmar == null || escolherBoca == null)
                throw new ArgumentException("Confirme o uso seco ou sifonado e escolha a saída de descarga do ralo linear no comando.");
            string rotulo = "ID " + instancia.Id.IntegerValue + " — " + nome;
            var usos = new[] { TipoPecaSanitaria.RaloSeco, TipoPecaSanitaria.RaloSifonado };
            var tipo = confirmar(rotulo, usos);
            if (!usos.Contains(tipo)) throw new OperationCanceledException();
            int indice = escolherBoca(rotulo, bocas.ToArray());
            if (indice < 0 || indice >= bocas.Count) throw new OperationCanceledException();
            var boca = bocas[indice];
            notas.Add(string.Format(CultureInfo.CurrentCulture,
                "Ralo {0} confirmado como {1} com a saída {2} do elemento {3}, DN {4:0.#} mm. Conferir no catálogo e em obra a saída escolhida, o fechamento das demais saídas e o desconector.",
                instancia.Id.IntegerValue, tipo == TipoPecaSanitaria.RaloSeco ? "seco" : "sifonado",
                boca.IdConector, boca.IdElemento, boca.DnMm) + (boca.ClasseIndefinida
                    ? " A classificação do sistema não foi declarada na instância. Confirmar a destinação sanitária da saída no projeto." : ""));
            return new PecaSanitaria(instancia.Id.IntegerValue, tipo, boca.Conector.Origin.EmMm(), boca.DnMm)
            {
                DirecaoSaida = boca.Conector.CoordinateSystem.BasisZ.SemUnidade(),
                UhcInformada = LerUhc(instancia),
                UnidadeAutonoma = LerUnidade(instancia)
            };
        }
    }
}
