using System;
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
        // Entre prévias, guardar só os dados resolvidos. O tipo da família nunca é o PipeType do ramal.
        internal sealed class PerfilRamal
        {
            internal readonly ElementId Sistema, Tipo, Nivel;
            internal readonly Color Cor;
            internal readonly double NivelMm;

            internal readonly bool Ventilacao;

            internal PerfilRamal(PipingSystemType sistema, ElementId tipo, Level nivel)
            {
                Sistema = sistema.Id;
                Ventilacao = sistema.SystemClassification == MEPSystemClassification.Vent;
                Tipo = tipo;
                Nivel = nivel.Id;
                Cor = sistema.LineColor;
                NivelMm = nivel.ProjectElevation * Medida.MmPorPe;
            }

            internal static PerfilRamal Ler(Element origem, int porta)
            {
                if (origem is FamilyInstance peca)
                    return ResolverOrigem(peca, ConectoresDaPeca(peca)?.Lookup(porta));
                if (!(origem is Pipe tubo) || !TuboDeOrigem(tubo)) throw new OrigemRecusada(OrigemMudou);
                return new PerfilRamal(LeituraDeTubo.Sistema(tubo), tubo.GetTypeId(), tubo.ReferenceLevel);
            }

            internal SaidaRamal SaidaDeElemento(Element origem, int porta, double queda, bool contra)
            {
                if (origem is Pipe tubo)
                    return contra ? SaidaContraEscoamento(tubo, porta, queda) : Saida(tubo, porta, queda);
                var boca = ConectoresDaPeca(origem)?.Lookup(porta);
                if (!PecaElegivel(origem as FamilyInstance) || !BocaCandidata(boca)) throw new OrigemRecusada(OrigemMudou);
                string recusa = TracadoRamal.RecusaDeFluxo(Fluxo(boca), true, contra);
                if (recusa != null) throw new OrigemRecusada(recusa);
                XYZ eixo = boca.CoordinateSystem.BasisZ;
                if (!TracadoRamal.SaidaDePecaAlinhada(eixo.X, eixo.Y, contra ? -eixo.Z : eixo.Z, queda, out double real))
                    throw new OrigemRecusada(SaidaDePecaDesalinhada(real, queda));
                double dn = Unidades.DnMm(boca);
                return SaidaRamal.DePeca(boca.Origin.EmMm(), eixo.X, eixo.Y, Sistema.IntegerValue, dn, queda,
                    TracadoRamal.ComprimentoMinimoMm(dn, origem.Document.Application.ShortCurveTolerance * Medida.MmPorPe));
            }

            internal Pipe Criar(Document doc, XYZ alto, XYZ baixo, double dn)
            {
                Pipe novo = Pipe.Create(doc, Sistema, Tipo, Nivel, alto, baixo);
                Parameter diametro = novo.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM);
                if (diametro == null || diametro.IsReadOnly || !diametro.Set(dn / Medida.MmPorPe))
                    throw new InvalidOperationException($"O tipo de tubo recusou o ramal DN {Numero(dn)}.");
                return novo;
            }

            internal bool Confere(Pipe tubo) => tubo.GetTypeId() == Tipo && tubo.ReferenceLevel?.Id == Nivel &&
                SistemaId(tubo) == Sistema.IntegerValue;
        }

        private sealed class OrigemDaMontagem
        {
            private readonly Document _doc;
            private readonly ElementId _id;
            private readonly int _porta;
            private readonly XYZ _outraPonta;
            private readonly BocaFixa _boca;
            internal readonly PrincipalDividida Lateral;
            internal readonly PerfilRamal Perfil;
            internal bool ExigeConferencia => _boca != null || Lateral != null;

            internal OrigemDaMontagem(Element elemento, int porta, PerfilRamal perfil, DerivacaoRamal corte,
                XYZ[] pontos, RotaRamal rota, bool contra)
            {
                _doc = elemento.Document;
                _id = elemento.Id;
                _porta = porta;
                Perfil = perfil;
                if (elemento is FamilyInstance peca)
                {
                    var saida = perfil.SaidaDeElemento(peca, porta, rota.DeclividadePercentual, contra);
                    if (corte != null || !Perto(saida.OrigemMm.EmPes(), pontos[0]) ||
                        Math.Abs(saida.DiametroMm - rota.DiametroMm) > TracadoRamal.ToleranciaDeDnMm)
                        throw new OrigemRecusada(OrigemMudou);
                    _boca = new BocaFixa(peca, porta);
                    return;
                }
                if (!(elemento is Pipe tubo) || !TuboDeOrigem(tubo) || !perfil.Confere(tubo))
                    throw new OrigemRecusada(OrigemMudou);
                var pontas = LeituraDeTubo.Pontas(tubo);
                if (pontas.Length != 2) throw new OrigemRecusada(OrigemMudou);
                if (corte != null)
                {
                    if (_id.IntegerValue != corte.TuboId) throw new OrigemRecusada(OrigemMudou);
                    Lateral = new PrincipalDividida(_doc, corte, pontos[0], pontos[1], rota, !contra);
                    return;
                }
                var origem = tubo.ConnectorManager.Lookup(porta);
                if (origem == null || !PontaDeSaida(origem) || !Perto(origem.Origin, pontos[0]) || !MesmoDn(origem, rota))
                    throw new OrigemRecusada(OrigemMudou);
                _outraPonta = pontas.Single(c => c.Id != porta).Origin;
            }

            internal FamilyInstance Ligar(Pipe primeiro, XYZ ponto)
            {
                if (Lateral != null) return Lateral.Ligar(primeiro);
                var inicio = Ponta(primeiro, ponto);
                if (_boca == null)
                    return _doc.Create.NewUnionFitting(ConectoresDaPeca(_doc.GetElement(_id)).Lookup(_porta), inicio);
                inicio.ConnectTo(_boca.Obter());
                return null;
            }

            internal void ConferirInicio(Connector inicio, FamilyInstance conexao, XYZ ponto, RotaRamal rota)
            {
                if (Lateral != null) Lateral.Conferir(inicio);
                else if (_boca != null) _boca.ConferirEncaixe(inicio);
                else
                {
                    var tubo = _doc.GetElement(_id) as Pipe ?? throw new OrigemRecusada(OrigemMudou);
                    ConferirExistente(tubo, _porta, _outraPonta, ponto, rota.DiametroMm, "origem");
                    if (!LigadaEntre(conexao, tubo.ConnectorManager.Lookup(_porta), inicio, rota))
                        throw new InvalidOperationException("A luva não ligou a ponta de origem ao ramal.");
                }
            }
        }
    }
}
