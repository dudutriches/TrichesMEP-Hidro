using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    /// <summary>Coloca o acessório Haenke em um plano que contém a direção e o centro da porta de destino.</summary>
    internal sealed class FamiliaEmPlano
    {
        private const string Referencia = "Referência Haenke";
        private readonly FamilyInstance _peca;
        private Document Doc => _peca.Document;

        private FamiliaEmPlano(FamilyInstance peca) { _peca = peca; }

        internal static FamiliaEmPlano Identificar(Element e)
        {
            if (!(e is FamilyInstance fi) || fi.Category?.Id.IntegerValue != (int)BuiltInCategory.OST_PipeAccessory ||
                string.IsNullOrWhiteSpace(fi.Symbol.LookupParameter(Referencia)?.AsString())) return null;
            var nomes = ConectoresRevit.Pontas(fi).Select(c => c.Description).ToArray();
            return nomes.Length == 2 && nomes.Contains("Fêmea giratória") && nomes.Contains("Macho fixo") ? new FamiliaEmPlano(fi) : null;
        }

        internal bool PrecisaDePlano(Connector destino, int idPorta)
        {
            var origem = ConectoresRevit.DoRevit(_peca, idPorta);
            XYZ normal = _peca.GetTransform().BasisZ.Normalize();
            return Math.Abs(normal.DotProduct(destino.CoordinateSystem.BasisZ)) > 1e-6 ||
                Math.Abs(normal.DotProduct(destino.Origin - origem.Origin)) > 0.1 / 304.8 ||
                (_peca.Symbol.Family.FamilyPlacementType != FamilyPlacementType.WorkPlaneBased && !(destino.Owner is MEPCurve) &&
                    Math.Abs(MontadorRamal.DnMm(origem) - MontadorRamal.DnMm(destino)) > TracadoRamal.ToleranciaDeDnMm);
        }

        internal bool TentarPosicionarNoProprioHost(Element fixo, ParDeConectores par, ICollection<ElementId> grupo)
        {
            var origem = ConectoresRevit.DoRevit(_peca, par.Movel.Id);
            var destino = ConectoresRevit.DoRevit(fixo, par.Fixo.Id);
            if (!(fixo is MEPCurve) && Math.Abs(MontadorRamal.DnMm(origem) - MontadorRamal.DnMm(destino)) > TracadoRamal.ToleranciaDeDnMm)
                return false;
            if (_peca.Pinned) throw new InvalidOperationException("A mangueira está fixada. Desafixe-a para mudar sua orientação.");
            using (var tentativa = new TransactionGroup(Doc, "Verificar a orientação da mangueira na hospedagem atual"))
            {
                tentativa.Start();
                try
                {
                    OperacoesMep.EmTransacao(Doc, "Posicionar a mangueira na hospedagem atual", () =>
                    {
                        var giro = MovimentoMep.ParaOpor(par);
                        if (Math.Abs(giro.Radianos) > 1e-9)
                            OperacoesMep.Girar(Doc, grupo, giro.PivoMm, giro.Eixo, giro.Radianos);
                        OperacoesMep.Mover(Doc, grupo, MovimentoMep.Translacao(par));
                    });
                    Connector ponta = ConectoresRevit.DoRevit(_peca, par.Movel.Id);
                    Connector alvo = ConectoresRevit.DoRevit(fixo, par.Fixo.Id);
                    if (ponta.Origin.DistanceTo(alvo.Origin) <= 0.1 / 304.8 &&
                        ponta.CoordinateSystem.BasisZ.AngleTo(alvo.CoordinateSystem.BasisZ.Negate()) <= 1e-5)
                        return tentativa.Assimilate() == TransactionStatus.Committed;
                }
                catch (Exception ex) when (ex is InvalidOperationException || ex is Autodesk.Revit.Exceptions.InvalidOperationException)
                {
                    // A hospedagem atual recusou a orientação. Reverter antes de tentar outro plano.
                }
                if (tentativa.GetStatus() == TransactionStatus.Started && tentativa.RollBack() != TransactionStatus.RolledBack)
                    throw new InvalidOperationException("O Revit não reverteu a tentativa de orientar a mangueira.");
                return false;
            }
        }

        internal Connector Recolocar(Connector destino, int porta, MontadorRamal.ErrosMontagem falhas)
        {
            if (_peca.Pinned || _peca.GroupId != ElementId.InvalidElementId || _peca.AssemblyInstanceId != ElementId.InvalidElementId ||
                _peca.DesignOption != null || _peca.Mirrored || ConectoresRevit.Pontas(_peca).Any(c => c.IsConnected))
                throw new InvalidOperationException("Para mudar de plano, a mangueira deve estar solta, sem espelhamento, grupo, montagem ou opção de projeto.");

            var simbolo = SimboloParaPlano();
            XYZ centro = destino.Origin;
            XYZ direcao = destino.CoordinateSystem.BasisZ.Normalize();
            string boca = ConectoresRevit.DoRevit(_peca, porta).Description;
            // O plano vertical contém a direção horizontal da boca e a vertical do projeto.
            var pontas = ConectoresRevit.Pontas(_peca).OrderBy(c => c.Description == "Fêmea giratória" ? 0 : 1).ToArray();
            Ponto azimute = HorizontalDoPlano(direcao.SemUnidade(), (pontas[1].Origin - pontas[0].Origin).EmMm());
            XYZ horizontal = new XYZ(azimute.X, azimute.Y, 0);
            var vista = new FilteredElementCollector(Doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>().FirstOrDefault(v => !v.IsTemplate)
                ?? throw new InvalidOperationException("O Revit precisa de uma planta para criar o plano de colocação da mangueira.");
            var plano = Doc.Create.NewReferencePlane(centro - horizontal, centro + horizontal, XYZ.BasisZ, vista);
            falhas.PlanoDeColocacao = plano.Id;
            Doc.Regenerate();
            FamilyInstance instalada = TentarConservarInstancia(simbolo, plano);
            bool substituida = instalada == null;
            if (substituida)
            {
                ConferirSubstituicao();
                if (!simbolo.IsActive) { simbolo.Activate(); Doc.Regenerate(); }
                instalada = Doc.Create.NewFamilyInstance(plano.GetReference(), centro, direcao, simbolo);
                DadosDaMangueira.Copiar(_peca, instalada);
                Doc.Regenerate();
            }

            Connector ponta = Porta(instalada, boca);
            double dnNovo = MontadorRamal.DnMm(ponta), dnFixo = MontadorRamal.DnMm(destino);
            if (!(destino.Owner is MEPCurve) && Math.Abs(dnNovo - dnFixo) > TracadoRamal.ToleranciaDeDnMm)
                throw new InvalidOperationException($"A mangueira para plano tem boca de {dnNovo:0.##} mm e o acessório fixo tem {dnFixo:0.##} mm. Confira a bitola de projeto ou use um adaptador compatível.");

            XYZ atual = ponta.CoordinateSystem.BasisZ.Normalize(), alvo = direcao.Negate();
            XYZ normal = plano.GetPlane().Normal.Normalize();
            double angulo = Math.Atan2(normal.DotProduct(atual.CrossProduct(alvo)), atual.DotProduct(alvo));
            if (Math.Abs(angulo) > 1e-9)
            {
                ElementTransformUtils.RotateElement(Doc, instalada.Id, Line.CreateUnbound(ponta.Origin, normal), angulo);
                Doc.Regenerate();
            }
            XYZ deslocamento = centro - Porta(instalada, boca).Origin;
            if (deslocamento.GetLength() > 1e-9) ElementTransformUtils.MoveElement(Doc, instalada.Id, deslocamento);
            Doc.Regenerate();
            ponta = Porta(instalada, boca);
            if (ponta.Origin.DistanceTo(centro) > 0.1 / 304.8 || ponta.CoordinateSystem.BasisZ.AngleTo(alvo) > 1e-5)
                throw new InvalidOperationException("A hospedagem da mangueira impediu alinhar e coincidir as portas.");

            if (substituida)
            {
                DadosDaMangueira.CopiarExibicao(_peca, instalada);
                var apagados = Doc.Delete(_peca.Id);
                if (apagados.Count != 1) throw new InvalidOperationException("A recolocação apagaria elementos dependentes da mangueira.");
            }
            return Porta(instalada, boca);
        }

        internal static Ponto HorizontalDoPlano(Ponto direcaoDaPorta, Ponto cordaMm)
        {
            // Uma saída inclinada determina o plano exatamente. Somente a vertical deixa livre o azimute.
            var horizontal = new Ponto(direcaoDaPorta.X, direcaoDaPorta.Y, 0);
            if (Vetor.Norma(horizontal) > 1e-12) return Vetor.Unitario(horizontal);
            var corda = new Ponto(cordaMm.X, cordaMm.Y, 0);
            if (Vetor.Norma(corda) < 1e-6) return new Ponto(1, 0, 0);
            horizontal = Vetor.Unitario(corda);
            double senoDeUmDecimoDeGrau = Math.Sin(0.1 * Math.PI / 180);
            if (Math.Abs(horizontal.Y) <= senoDeUmDecimoDeGrau) return new Ponto(Math.Sign(horizontal.X), 0, 0);
            if (Math.Abs(horizontal.X) <= senoDeUmDecimoDeGrau) return new Ponto(0, Math.Sign(horizontal.Y), 0);
            return horizontal;
        }

        private FamilySymbol SimboloParaPlano()
        {
            var atual = _peca.Symbol;
            if (atual.Family.FamilyPlacementType == FamilyPlacementType.WorkPlaneBased) return atual;
            string referencia = atual.LookupParameter(Referencia).AsString();
            var tipos = new FilteredElementCollector(Doc).OfClass(typeof(FamilySymbol)).OfCategory(BuiltInCategory.OST_PipeAccessory)
                .Cast<FamilySymbol>().Where(s => s.Family.FamilyPlacementType == FamilyPlacementType.WorkPlaneBased &&
                    string.Equals(s.LookupParameter(Referencia)?.AsString(), referencia, StringComparison.OrdinalIgnoreCase)).Take(2).ToList();
            if (tipos.Count != 1)
                throw new InvalidOperationException($"A mangueira exige um tipo baseado em plano de trabalho para a referência {referencia}. Foram encontrados {tipos.Count} tipos compatíveis.");
            return tipos[0];
        }

        private FamilyInstance TentarConservarInstancia(FamilySymbol simbolo, ReferencePlane plano)
        {
            Parameter host = _peca.get_Parameter(BuiltInParameter.SKETCH_PLANE_PARAM);
            if (_peca.Symbol.Id != simbolo.Id || host == null || host.IsReadOnly || host.StorageType != StorageType.ElementId) return null;
            using (var tentativa = new SubTransaction(Doc))
            {
                tentativa.Start();
                try
                {
                    if (host.Set(plano.Id))
                    {
                        Doc.Regenerate();
                        if (_peca.Host?.Id == plano.Id && tentativa.Commit() == TransactionStatus.Committed) return _peca;
                    }
                }
                catch (Exception ex) when (ex is Autodesk.Revit.Exceptions.ArgumentException || ex is Autodesk.Revit.Exceptions.InvalidOperationException)
                {
                    // A instância não aceita a troca de plano. O chamador ainda pode substituí-la.
                }
                if (tentativa.GetStatus() == TransactionStatus.Started && tentativa.RollBack() != TransactionStatus.RolledBack)
                    throw new InvalidOperationException("O Revit não reverteu a tentativa de trocar o plano da mangueira.");
            }
            return null;
        }

        private void ConferirSubstituicao()
        {
            if (_peca.IsMonitoringLocalElement() || _peca.IsMonitoringLinkElement() || _peca.GetEntitySchemaGuids().Count != 0 ||
                new FilteredElementCollector(Doc).OfClass(typeof(IndependentTag)).Cast<IndependentTag>()
                    .Any(t => t.GetTaggedLocalElementIds().Contains(_peca.Id)) ||
                new FilteredElementCollector(Doc).OfClass(typeof(Dimension)).Cast<Dimension>()
                    .Any(c => c.References?.Cast<Reference>().Any(r => r.ElementId == _peca.Id) == true) ||
                new FilteredElementCollector(Doc).OfClass(typeof(SelectionFilterElement)).Cast<SelectionFilterElement>()
                    .Any(s => s.GetElementIds().Contains(_peca.Id)))
                throw new InvalidOperationException("A mangueira tem referências de monitoramento, anotação, seleção ou dados associados ao seu ID. Rehospede a instância mantendo as referências.");
        }

        private static Connector Porta(FamilyInstance peca, string descricao) =>
            ConectoresRevit.Pontas(peca).SingleOrDefault(c => c.Description == descricao)
            ?? throw new InvalidOperationException("A família para plano não expõe a porta da mangueira selecionada.");
    }
}
