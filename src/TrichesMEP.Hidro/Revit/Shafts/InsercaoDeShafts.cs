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
        private const double GiroMinimoRadianos = 1e-9;

        /// <param name="fase">A da planta analisada: o usuário pode ter outra vista na frente.</param>
        /// <param name="pedido">O da análise que deu o <paramref name="resultado"/>.</param>
        /// <returns>Os ids, na ordem de <paramref name="locais"/>.</returns>
        internal static IReadOnlyList<ElementId> Inserir(Document doc, Level nivel, ElementId fase, IReadOnlyList<LocalAnalisado> locais,
            PedidoDeAnalise pedido, ResultadoDaAnalise resultado)
        {
            if (locais.Count == 0) return new ElementId[0];
            IEnumerable<string> codigosEmUso = FamiliaShaft.Instancias(doc)
                .Select(i => FamiliaShaft.Parametro(i, FamiliaShaft.Codigo).AsString());
            // Antes de abrir o grupo: o local sem laje por perto recusa todos.
            IReadOnlyList<ShaftAInserir> shafts = ShaftAInserir.Preparar(locais, codigosEmUso, resultado.AlturasDoAnalisado);
            var ids = new List<ElementId>(); // só eles atravessam o commit
            using (var grupo = new TransactionGroup(doc, Grupo))
            {
                if (grupo.Start() != TransactionStatus.Started)
                    throw new InvalidOperationException("O Revit não abriu a inserção dos shafts.");
                try
                {
                    OperacoesMep.EmTransacao(doc, Grupo, () =>
                    {
                        FamilySymbol tipo = FamiliaShaft.CarregarSeFaltar(doc);
                        foreach (ShaftAInserir shaft in shafts)
                        {
                            FamilyInstance novo = doc.Create.NewFamilyInstance(shaft.Base.EmPes(), tipo, nivel, StructuralType.NonStructural)
                                ?? throw new InvalidOperationException("O Revit não criou o shaft. " + ConfiraAFamilia);
                            // Antes da posição: são os parâmetros que reconhecem a família alheia de mesmo nome.
                            Preencher(novo, shaft, pedido, resultado);
                            Posicionar(novo, nivel, fase, shaft);
                            ids.Add(novo.Id);
                        }
                    });
                    for (int i = 0; i < shafts.Count; i++) ConferirLugar(doc.GetElement(ids[i]) as FamilyInstance, shafts[i]);
                    if (grupo.Assimilate() != TransactionStatus.Committed)
                        throw new InvalidOperationException("O Revit não confirmou a inserção dos shafts.");
                }
                catch
                {
                    if (grupo.GetStatus() == TransactionStatus.Started) grupo.RollBack();
                    throw;
                }
            }
            return ids;
        }

        internal static (Guid Parametro, double Mm)[] Medidas(ShaftAInserir shaft) => new[]
        {
            (FamiliaShaft.Largura, shaft.Analisado.Local.Dimensoes.LarguraMm),
            (FamiliaShaft.Profundidade, shaft.Analisado.Local.Dimensoes.ProfundidadeMm),
            (FamiliaShaft.Altura, shaft.AlturaMm),
            (FamiliaShaft.ComprimentoDaRota, shaft.Analisado.ComprimentoMm.Value), // só entra o local que tem rota
            (FamiliaShaft.SobraDeQueda, TextoDeShafts.SobraInteiraMm(shaft.Analisado).Value),
        };

        internal static (Guid Parametro, string Texto)[] Textos(ShaftAInserir shaft, PedidoDeAnalise pedido,
            ResultadoDaAnalise resultado) => new[]
        {
            (FamiliaShaft.Codigo, shaft.Codigo),
            (FamiliaShaft.Prumadas, TextoDeShafts.DasPrumadas(pedido.Prumadas)),
            (FamiliaShaft.VigasNoCaminho, TextoDeShafts.DasVigas(shaft.Analisado)),
            (FamiliaShaft.Situacao, nameof(SituacaoDoShaft.Sugerido)),
            (FamiliaShaft.Observacoes, TextoDeShafts.DasObservacoes(shaft.Analisado, resultado)),
        };

        private static void Preencher(FamilyInstance instancia, ShaftAInserir shaft, PedidoDeAnalise pedido, ResultadoDaAnalise resultado)
        {
            foreach (var (parametro, mm) in Medidas(shaft))
                Gravar(FamiliaShaft.Parametro(instancia, parametro), p => p.Set(mm / Medida.MmPorPe));
            foreach (var (parametro, texto) in Textos(shaft, pedido, resultado))
                Gravar(FamiliaShaft.Parametro(instancia, parametro), p => p.Set(texto));
        }

        /// <summary>Na cota, na direção do local e na fase da planta analisada.</summary>
        private static void Posicionar(FamilyInstance instancia, Level nivel, ElementId fase, ShaftAInserir shaft)
        {
            // Na criação, o Z pode valer a partir do nível. Quem decide a cota é a elevação, que é sempre relativa a ele.
            double elevacaoEmPes = shaft.Base.Z / Medida.MmPorPe - nivel.ProjectElevation;
            Gravar(instancia.get_Parameter(BuiltInParameter.INSTANCE_ELEVATION_PARAM), p => p.Set(elevacaoEmPes));
            // Pela base calculada: antes de regenerar, a posição que a instância informa ainda não é a dela.
            if (Math.Abs(shaft.GiroRadianos) > GiroMinimoRadianos)
                OperacoesMep.Girar(instancia.Document, instancia.Id, shaft.Base, new Ponto(0, 0, 1), shaft.GiroRadianos);
            if (!OperacoesMep.AplicarFase(instancia, fase))
                throw new InvalidOperationException("O Revit não aceitou o shaft na fase da planta analisada. Confira a fase nas " +
                    "propriedades da vista e analise de novo.");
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
                throw new InvalidOperationException("O Revit não pôs o shaft no lugar analisado. " + ConfiraAFamilia);
        }
    }
}
