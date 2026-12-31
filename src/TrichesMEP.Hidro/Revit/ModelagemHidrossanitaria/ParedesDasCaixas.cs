using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal sealed partial class ColetorLayoutSanitario
    {
        private static bool CaixaNoCorte(GeometriaPecaImplantacao g) =>
            g.Selecionada && g.Tipo == TipoPecaSanitaria.CaixaSifonada && g.AmbienteId?.Contains(":corte:") == true;

        // O fundo da caixa pode alcançar paredes do pavimento inferior, ausentes no corte do banheiro.
        // Mantém a implantação existente como referência e evita repetir o conflito nas novas posições.
        private void LerParedesDasCaixas(List<GeometriaPecaImplantacao> geometrias)
        {
            foreach (var caixa in geometrias.Where(CaixaNoCorte).ToArray())
            {
                try
                {
                    foreach (var (fonte, parede) in Intersecoes(caixa, Transform.Identity))
                    {
                        _motivos.Add($"Caixa {caixa.Id}: o corpo na posição original intercepta a parede {parede.Id} de {fonte.Doc.Title}.");
                        int id = Identidade(fonte.Chave, parede.Id);
                        if (geometrias.Any(g => g.Id == id)) continue;
                        var corpo = CorpoImplantacao.Ler(parede, fonte.ParaHost, id, TipoPecaSanitaria.Desconhecido, true);
                        if (corpo == null) continue;
                        corpo.AmbienteId = caixa.AmbienteId;
                        geometrias.Add(corpo);
                    }
                }
                catch (Exception ex) when (VigasDaPrevia.FalhaGeometrica(ex))
                {
                    _motivos.Add($"Caixa {caixa.Id}: não foi possível conferir o corpo contra as paredes na posição original.");
                }
            }
        }

        private IEnumerable<(Fonte, Element)> Intersecoes(GeometriaPecaImplantacao caixa, Transform movimento)
        {
            var dona = _fontes.First(f => caixa.AmbienteId.StartsWith(f.Chave + ":", StringComparison.Ordinal));
            var peca = _doc.GetElement(new ElementId(caixa.Id));
            using (var opcoes = new Options { DetailLevel = ViewDetailLevel.Fine })
            {
                var corpos = CorpoImplantacao.Solidos(peca.get_Geometry(opcoes), movimento).ToArray();
                if (corpos.Length == 0) throw new InvalidOperationException("Caixa sem sólidos.");
                foreach (var fonte in SemRepetidas(FontesAtivas(), MesmaPosicao, dona))
                {
                    var vistos = new HashSet<ElementId>();
                    var inversa = fonte.ParaHost.Inverse;
                    foreach (var corpo in corpos)
                    using (var solido = SolidUtils.CreateTransformed(corpo.Item1, inversa.Multiply(corpo.Item2)))
                    foreach (var parede in ParedesAtingidas(fonte, solido))
                        if (vistos.Add(parede.Id)) yield return (fonte, parede);
                }
            }
        }

        private IEnumerable<Element> ParedesAtingidas(Fonte fonte, Solid solido)
        {
            using (var bb = solido.GetBoundingBox())
            {
                var cantos = VigasDaPrevia.Cantos(bb.Min,bb.Max).Select(bb.Transform.OfPoint).ToArray();
                using (var caixa = new Outline(VigasDaPrevia.Minimo(cantos), VigasDaPrevia.Maximo(cantos)))
                using (var perto = new BoundingBoxIntersectsFilter(caixa))
                using (var toca = new ElementIntersectsSolidFilter(solido))
                using (var paredes = new FilteredElementCollector(fonte.Doc))
                foreach (var parede in paredes.OfCategory(BuiltInCategory.OST_Walls).WhereElementIsNotElementType()
                    .WherePasses(perto).WherePasses(toca))
                    if (Ativo(parede, fonte)) yield return parede;
            }
        }

        // No retorno à thread do Revit, ensaiar uma vez cada posição, incluindo as reservas.
        internal static IReadOnlyList<ImplantacaoSanitaria> ConferirDeslocamentos(Document doc, ContextoImplantacao contexto,
            IReadOnlyList<ImplantacaoSanitaria> cenarios)
        {
            var caixas = contexto.Geometrias.Where(CaixaNoCorte).ToDictionary(g => g.Id);
            if (caixas.Count == 0) return cenarios;
            var conferidas = new Dictionary<(int, double, double, double, double), bool>();
            ColetorLayoutSanitario leitor = null;
            bool Livre(PosicaoPecaImplantacao p)
            {
                if (!p.Movida || !caixas.TryGetValue(p.Id, out var caixa)) return true;
                var centro = p.CentroPropostoMm;
                var chave = (p.Id, centro.X, centro.Y, centro.Z, p.RotacaoGraus);
                if (conferidas.TryGetValue(chave, out var livre)) return livre;
                if (leitor == null)
                {
                    leitor = new ColetorLayoutSanitario(doc);
                    foreach (var g in contexto.Geometrias.Where(g => g.Selecionada))
                        if (doc.GetElement(new ElementId(g.Id))?.DesignOption is DesignOption opcao)
                            leitor._opcoes.Add(opcao.Id.IntegerValue);
                }
                return conferidas[chave] = leitor.CaixaLivre(caixa, p);
            }
            return FiltrarMontagens(cenarios, c => c.Posicoes.All(Livre));
        }

        private static IReadOnlyList<ImplantacaoSanitaria> FiltrarMontagens(IReadOnlyList<ImplantacaoSanitaria> cenarios,
            Func<ImplantacaoSanitaria, bool> livre)
        {
            var validos = new List<ImplantacaoSanitaria>();
            foreach (var c in cenarios)
            {
                var reserva = c.ReservaDeMontagem;
                if (reserva != null && !livre(reserva)) reserva = null;
                if (livre(c)) validos.Add(c.ReservaDeMontagem == reserva ? c : c.ComReservaDeMontagem(null));
                else if (reserva != null) validos.Add(reserva);
            }
            if (validos.Count == 0)
                throw new ArgumentException("Nenhuma das posições propostas da caixa pôde ser confirmada livre das paredes. Confira também o pavimento inferior.");
            return validos;
        }

        private bool CaixaLivre(GeometriaPecaImplantacao caixa, PosicaoPecaImplantacao p)
        {
            try
            {
                var origem = p.CentroOriginalMm.EmPes();
                var deslocamento = Transform.CreateTranslation(p.CentroPropostoMm.EmPes() - origem);
                var giro = Transform.CreateRotationAtPoint(XYZ.BasisZ, p.RotacaoGraus * Math.PI / 180, origem);
                return !Intersecoes(caixa, deslocamento.Multiply(giro)).Any();
            }
            catch (Exception ex) when (VigasDaPrevia.FalhaGeometrica(ex)) { return false; }
        }
    }
}
