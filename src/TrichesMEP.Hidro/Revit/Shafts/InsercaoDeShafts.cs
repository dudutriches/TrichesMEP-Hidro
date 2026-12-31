using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using TrichesMEP.Hidro.Revit.FerramentasMep;

namespace TrichesMEP.Hidro.Revit.Shafts
{
    /// <summary>Põe no modelo os locais marcados: entram todos, ou nada fica, nem a família que a inserção carregou.</summary>
    internal static class InsercaoDeShafts
    {
        /// <summary>O nome na lista do Desfazer: um Ctrl+Z tira tudo.</summary>
        internal const string Grupo = "TrichesMEP Hidro: Inserir shafts";

        private const string ConfiraAFamilia = "Confira se a família " + FamiliaShaft.Nome + " foi alterada neste projeto.";

        /// <param name="fase">A da planta analisada: o usuário pode ter outra vista na frente.</param>
        /// <param name="prumadas">As da análise. No tipo, a lista é vazia e valem os tubos de cada lugar.</param>
        /// <param name="daTransicao">Quem os tubos da análise atendem. Nula no tipo e nas prumadas escolhidas à mão.</param>
        /// <returns>Os ids, na ordem de <paramref name="locais"/>.</returns>
        internal static IReadOnlyList<ElementId> Inserir(Document doc, Level nivel, ElementId fase, IReadOnlyList<LocalAnalisado> locais,
            IReadOnlyList<PrumadaDeEntrada> prumadas, ResultadoDaAnalise resultado, IdentidadeDoShaft daTransicao)
        {
            if (locais.Count == 0) return new ElementId[0];
            IEnumerable<string> codigosEmUso = FamiliaShaft.Instancias(doc).Select(FamiliaShaft.CodigoDe);
            // Antes de abrir o grupo, confira também os shafts que entraram depois da análise.
            IReadOnlyList<ShaftAInserir> shafts = ShaftAInserir.Preparar(locais, codigosEmUso, FamiliaShaft.Existentes(doc, nivel),
                resultado.AlturasDoAnalisado, daTransicao, FamiliaShaft.DoModelo(doc));
            return InserirPartes(doc, fase, new[] { (nivel, new ParteDoLote(0, shafts, prumadas, resultado)) });
        }

        /// <summary>Cada parte no nível dela, já conferida com o modelo de agora.</summary>
        /// <returns>Os ids, na ordem das partes.</returns>
        internal static IReadOnlyList<ElementId> InserirPartes(Document doc, ElementId fase,
            IReadOnlyList<(Level Nivel, ParteDoLote Parte)> partes)
        {
            var shafts = partes.SelectMany(p => p.Parte.Shafts, (p, shaft) => (p.Nivel, p.Parte, Shaft: shaft)).ToList();
            double minimoMm = doc.Application.ShortCurveTolerance * Medida.MmPorPe;
            foreach (var (_, _, shaft) in shafts) ConferirDimensoes(shaft.Analisado, shaft.AlturaMm, minimoMm);
            var ids = new List<ElementId>(); // só eles atravessam o commit
            using (var grupo = new TransactionGroup(doc, Grupo))
            {
                if (grupo.Start() != TransactionStatus.Started)
                    throw new InvalidOperationException("O Revit não abriu a inserção dos shafts. Tente de novo.");
                try
                {
                    OperacoesMep.EmTransacao(doc, Grupo, () =>
                    {
                        FamilySymbol tipo = FamiliaShaft.CarregarSeFaltar(doc);
                        foreach (var (nivel, parte, shaft) in shafts)
                        {
                            FamilyInstance novo = doc.Create.NewFamilyInstance(shaft.Base.EmPes(), tipo, nivel, StructuralType.NonStructural)
                                ?? throw new InvalidOperationException("O Revit não criou o shaft. " + ConfiraAFamilia);
                            // Antes da posição: são os parâmetros que reconhecem a família alheia de mesmo nome.
                            Preencher(novo, shaft, parte.Prumadas, parte.Resultado);
                            Posicionar(novo, nivel, fase, shaft);
                            DadosDoShaft.Gravar(novo, shaft.Identidade);
                            ids.Add(novo.Id);
                        }
                    });
                    for (int i = 0; i < shafts.Count; i++) ConferirLugar(doc.GetElement(ids[i]) as FamilyInstance, shafts[i].Shaft);
                    if (grupo.Assimilate() != TransactionStatus.Committed)
                        throw new InvalidOperationException("O Revit não confirmou a inserção dos shafts. Tente de novo.");
                }
                catch
                {
                    if (grupo.GetStatus() == TransactionStatus.Started) grupo.RollBack();
                    throw;
                }
            }
            return ids;
        }

        // Com uma aresta curta demais o Revit pode apagar a extrusão e confirmar a inserção só com avisos.
        private static void ConferirDimensoes(LocalAnalisado local, double alturaMm, double minimoMm)
        {
            DimensoesDoShaft tamanho = local.Local.Dimensoes;
            string medida = tamanho.LarguraMm < minimoMm ? "largura" : tamanho.ProfundidadeMm < minimoMm ? "profundidade"
                : alturaMm < minimoMm ? "altura" : null;
            if (medida != null)
                throw new InvalidOperationException($"A {medida} do shaft é menor que a tolerância do Revit. " +
                    $"Confira as medidas em {TextoDeShafts.DoLocal(local)} e analise de novo.");
        }

        internal static (Guid Parametro, double Mm)[] Medidas(ShaftAInserir shaft) => new[]
        {
            (FamiliaShaft.Largura, shaft.Analisado.Local.Dimensoes.LarguraMm),
            (FamiliaShaft.Profundidade, shaft.Analisado.Local.Dimensoes.ProfundidadeMm),
            (FamiliaShaft.Altura, shaft.AlturaMm),
            (FamiliaShaft.ComprimentoDaRota, shaft.Analisado.ComprimentoMm ?? 0),
            (FamiliaShaft.SobraDeQueda, TextoDeShafts.SobraInteiraMm(shaft.Analisado) ?? 0),
        };

        internal static (Guid Parametro, string Texto)[] Textos(ShaftAInserir shaft, IReadOnlyList<PrumadaDeEntrada> prumadas,
            ResultadoDaAnalise resultado) => new[]
        {
            (FamiliaShaft.Codigo, shaft.Codigo),
            (FamiliaShaft.Prumadas, prumadas.Count == 0 ? TextoDeShafts.DasPrumadas(shaft.Analisado.Descida)
                : TextoDeShafts.DasPrumadas(prumadas)),
            (FamiliaShaft.VigasNoCaminho, TextoDeShafts.DasVigas(shaft.Analisado)),
            (FamiliaShaft.Situacao, nameof(SituacaoDoShaft.Sugerido)),
            (FamiliaShaft.Observacoes, TextoDeShafts.DasObservacoes(shaft.Analisado, resultado)),
        };

        private static void Preencher(FamilyInstance instancia, ShaftAInserir shaft, IReadOnlyList<PrumadaDeEntrada> prumadas,
            ResultadoDaAnalise resultado)
        {
            foreach (var (parametro, mm) in Medidas(shaft))
                Gravar(FamiliaShaft.Parametro(instancia, parametro), p => p.Set(mm / Medida.MmPorPe));
            foreach (var (parametro, texto) in Textos(shaft, prumadas, resultado))
                Gravar(FamiliaShaft.Parametro(instancia, parametro), p => p.Set(texto));
        }

        /// <summary>Na cota, na direção do local e na fase da planta analisada.</summary>
        private static void Posicionar(FamilyInstance instancia, Level nivel, ElementId fase, ShaftAInserir shaft)
        {
            // Na criação, o Z pode valer a partir do nível. Quem decide a cota é a elevação, que é sempre relativa a ele.
            double elevacaoEmPes = shaft.Base.Z / Medida.MmPorPe - nivel.ProjectElevation;
            Gravar(instancia.get_Parameter(BuiltInParameter.INSTANCE_ELEVATION_PARAM), p => p.Set(elevacaoEmPes));
            // Pela base calculada: antes de regenerar, a posição que a instância informa ainda não é a dela.
            if (Math.Abs(shaft.GiroRadianos) > OperacoesMep.GiroMinimoRadianos)
                OperacoesMep.Girar(instancia.Document, instancia.Id, shaft.Base, new Ponto(0, 0, 1), shaft.GiroRadianos);
            if (!OperacoesMep.AplicarFase(instancia, fase))
                throw new InvalidOperationException("O Revit não aceitou o shaft na fase da planta analisada. Confira a fase nas " +
                    $"propriedades da vista e analise de novo. Local: {TextoDeShafts.DoLocal(shaft.Analisado)}, em {nivel.Name}.");
        }

        /// <summary>Numa família alterada no projeto, o parâmetro com fórmula é só de leitura, e a elevação pode nem existir.</summary>
        private static void Gravar(Parameter parametro, Func<Parameter, bool> gravar)
        {
            if (parametro == null || parametro.IsReadOnly || !gravar(parametro))
                throw new InvalidOperationException(
                    $"O Revit não gravou {parametro?.Definition.Name ?? "a elevação"} no shaft. {ConfiraAFamilia}");
        }

        private static void ConferirLugar(FamilyInstance instancia, ShaftAInserir shaft)
        {
            Transform lugar = instancia?.GetTransform();
            if (lugar == null || !shaft.FicouEm(lugar.Origin.EmMm(), lugar.BasisX.SemUnidade()))
                throw new InvalidOperationException($"O Revit não pôs o shaft no lugar analisado: {TextoDeShafts.DoLocal(shaft.Analisado)}. " +
                    ConfiraAFamilia);
        }
    }
}
