using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;

// Os casos de vínculo. Cada um salva um projeto sintético com o nome do caso, na pasta da rodada. O conjunto-fechado salva na do
// recibo: o Revit cria outra pasta ao lado do projeto com trabalho compartilhado, e o script não a apaga.
internal static partial class Ensaio
{
    private static void VinculoGirado(Document doc)
    {
        const string nome = "vinculo-girado";
        const double giro = Math.PI / 6;
        Andar andar = CriarAndar(doc);
        RevitLinkInstance vinculo = Vincular(doc, nome, fonte => Montar(fonte, delegate { Viga(fonte, 14500, 14500); }));
        Montar(doc, delegate
        {
            ElementTransformUtils.RotateElement(doc, vinculo.Id, Line.CreateBound(XYZ.Zero, XYZ.BasisZ), giro);
            ElementTransformUtils.MoveElement(doc, vinculo.Id, Pes(2000, 1000, 100));
        });
        var progresso = new List<string>();
        Leitura lida = Ler(andar, PapelDaFonte.Est, progresso.Add);
        Igual(lida.Pavimento.VigasDoTeto.Count, 1, "vigas");
        Prisma viga = lida.Pavimento.VigasDoTeto[0];
        Perto(viga.FundoMm, 14500 + 100, "fundo da viga");
        Perto(viga.TopoMm, 14500 + 200 + 100, "topo da viga");
        Igual(viga.Regiao.Contorno.Count, 4, "cantos da viga");
        var cantos = new[] { new Ponto(0, 0, 0), new Ponto(6000, 0, 0), new Ponto(6000, 200, 0), new Ponto(0, 200, 0) };
        foreach (Ponto canto in cantos)
        {
            double x = 2000 + canto.X * Math.Cos(giro) - canto.Y * Math.Sin(giro);
            double y = 1000 + canto.X * Math.Sin(giro) + canto.Y * Math.Cos(giro);
            Perto(viga.Regiao.Contorno.Min(p => Math.Sqrt((p.X - x) * (p.X - x) + (p.Y - y) * (p.Y - y))), 0,
                "distância da viga ao canto x " + Numero(x) + ", y " + Numero(y));
        }
        Conferir(viga.Referencia.Contains(nome), viga.Referencia, "com o nome do vínculo", "referência da viga");
        Conferir(progresso.Count(texto => texto.Contains(nome)) == 1, string.Join(" | ", progresso),
            "um texto com o nome do vínculo", "progresso");
        SemNotas(lida);
        ConferirCancelamento(doc, andar);
    }

    private static void ConferirCancelamento(Document doc, Andar andar)
    {
        int[] antes = Inventario(doc);
        string lancada = "nenhuma";
        try { Ler(andar, PapelDaFonte.Est, null, new CancellationToken(true)); }
        catch (TargetInvocationException erro) { lancada = erro.InnerException.GetType().FullName; }
        Igual(lancada, typeof(OperationCanceledException).FullName, "exceção do cancelamento já pedido");
        Igual(Inventario(doc).SequenceEqual(antes), true, "projeto igual depois do cancelamento");
    }

    private static void VinculoDescarregado(Document doc)
    {
        const string nome = "vinculo-descarregado";
        Andar andar = CriarAndar(doc);
        RevitLinkInstance vinculo = Vincular(doc, nome, fonte => Montar(fonte, delegate { Viga(fonte, 14500, 14500); }));
        Montar(doc, delegate { Viga(doc, 14300, 14300); });
        var tipo = (RevitLinkType)doc.GetElement(vinculo.GetTypeId());
        Preparar(delegate { tipo.Unload(null); }); // não aceita transação nem grupo aberto
        if (RevitLinkType.IsLoaded(doc, tipo.Id)) throw new SemCenario("o Revit não descarregou o vínculo.");
        Leitura lida = Ler(andar, PapelDaFonte.Est);
        UmTexto(lida.Pendencias, nome, "pendências");
        SemTextos(lida.Avisos, "avisos");
        Peca(lida.Pavimento.Elementos, CategoriaDoPrisma.Viga, 1, new Caixa(0, 6000, 0, 200, 14300, 14300 + 200),
            "viga do projeto aberto");
    }

    /// <summary>A última fase corresponde pelo mapa, mesmo sem fase de nome igual no vínculo.</summary>
    private static void VinculoComFase(Document doc)
    {
        Andar andar = CriarAndar(doc);
        Phase daVista = UltimaFase(doc);
        // Phase.Name e PHASE_NAME são de leitura no Revit 2023. Um template de outro idioma dá nomes diferentes.
        string modelo = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            @"Autodesk\RVT 2023\Templates", _app.Application.Language == Autodesk.Revit.ApplicationServices.LanguageType.English_USA
                ? "Default_M_PTB.rte" : "Default_M_ENU.rte");
        if (!File.Exists(modelo)) throw new SemCenario("falta o template de outro idioma para testar o mapa de fases.");
        ElementId ultima = null, demolida = null, dePe = null;
        RevitLinkInstance vinculo = Vincular(doc, "vinculo-com-fase", fonte =>
        {
            Level nivel = CriarNivel(fonte, NivelMm);
            Montar(fonte, delegate
            {
                List<Phase> fases = fonte.Phases.Cast<Phase>().ToList();
                var comum = Tipo<WallType>(fonte, t => t.Kind == WallKind.Basic);
                Exigir(fases.Count > 1, "O projeto vazio tem uma fase só.");
                Exigir(comum != null, "O projeto vazio não tem tipo de parede básica.");
                ultima = fases.Last().Id;
                Exigir(fases.All(f => f.Name != daVista.Name), "A fase da planta também existe pelo nome no vínculo.");
                _cenario.Add("Fase da planta: " + daVista.Name + ". Última do vínculo: " + fases.Last().Name);
                Wall antiga = Parede(fonte, "parede demolida", nivel, comum, 0);
                Wall nova = Parede(fonte, "parede de pé", nivel, comum, 3000);
                antiga.CreatedPhaseId = fases.First().Id;
                antiga.DemolishedPhaseId = ultima;
                nova.CreatedPhaseId = ultima;
                demolida = antiga.Id; dePe = nova.Id;
            });
        }, modelo);
        IDictionary<ElementId, ElementId> mapa = null;
        Preparar(delegate { mapa = ((RevitLinkType)doc.GetElement(vinculo.GetTypeId())).GetPhaseMap(); });
        if (!mapa.ContainsKey(daVista.Id) || mapa[daVista.Id] != ultima)
            throw new SemCenario("o mapa do Revit não leva a fase da vista à última do vínculo, e o caso não separa o mapa do nome.");
        Leitura lida = Ler(andar, PapelDaFonte.ArqEEst);
        Igual(lida.Do(demolida).Count, 0, "prismas da parede demolida");
        Igual(lida.Do(dePe).Count, 1, "prismas da parede de pé");
        SemNotas(lida);
    }

    /// <summary>O arquivo tem quatro conjuntos de trabalho, e o vínculo abre um só.</summary>
    private static void ConjuntoFechado(Document doc)
    {
        const string aberto = "Aberto";
        ModelPath modelo = ModelPathUtils.ConvertUserVisiblePathToModelPath(Path.Combine(_pasta, _caso + ".rvt"));
        Andar andar = CriarAndar(doc);
        ElementId noAberto = null, noFechado = null;
        Preparar(() => NumProjetoNovo(fonte =>
        {
            fonte.EnableWorksharing("Níveis e eixos", "Outros");
            Montar(fonte, delegate
            {
                noAberto = VigaNoConjunto(fonte, aberto, 14500);
                noFechado = VigaNoConjunto(fonte, "Fechado", 14300);
            });
            using (var central = new WorksharingSaveAsOptions { SaveAsCentral = true })
            using (var opcoes = new SaveAsOptions())
            {
                opcoes.SetWorksharingOptions(central);
                fonte.SaveAs(modelo, opcoes);
            }
        }));
        RevitLinkInstance vinculo = PorVinculo(doc, opcoes =>
        {
            using (var conjuntos = new WorksetConfiguration(WorksetConfigurationOption.CloseAllWorksets))
            {
                conjuntos.Open(WorksharingUtils.GetUserWorksetInfo(modelo).Where(c => c.Name == aberto).Select(c => c.Id)
                    .ToList());
                opcoes.SetWorksetConfiguration(conjuntos);
                return RevitLinkType.Create(doc, modelo, opcoes);
            }
        });
        using (var busca = new FilteredWorksetCollector(vinculo.GetLinkDocument()))
        {
            List<Workset> conjuntos = busca.OfKind(WorksetKind.UserWorkset).ToList();
            string abertos = string.Join(", ", conjuntos.Where(c => c.IsOpen).Select(c => c.Name));
            _cenario.Add("conjuntos de trabalho do vínculo: " + conjuntos.Count + "; abertos: " + abertos);
            if (conjuntos.Count != 4 || abertos != aberto)
                throw new SemCenario("o vínculo não ficou com quatro conjuntos de trabalho e só um aberto.");
        }
        Leitura lida = Ler(andar, PapelDaFonte.Est);
        UmTexto(lida.Pendencias, "conjuntos de trabalho fechados, 3.", "pendências");
        SemTextos(lida.Avisos, "avisos");
        Entrou(lida, noAberto, new Caixa(0, 6000, 0, 200, 14500, 14500 + 200), "viga do conjunto aberto",
            CategoriaDoPrisma.Viga);
        // Sem esperado: o Revit não documenta se a busca devolve o que está num conjunto fechado.
        _cenario.Add("viga do conjunto fechado: " + lida.Do(noFechado).Count + " prismas lidos");
    }

    private static ElementId VigaNoConjunto(Document doc, string nome, double fundoMm)
    {
        WorksetId conjunto = Workset.Create(doc, nome).Id;
        Element viga = Viga(doc, fundoMm, fundoMm);
        viga.get_Parameter(BuiltInParameter.ELEM_PARTITION_PARAM).Set(conjunto.IntegerValue);
        doc.Regenerate();
        Exigir(viga.WorksetId == conjunto, "O Revit não pôs a viga no conjunto de trabalho " + nome + ".");
        return viga.Id;
    }

    /// <summary>Salva o projeto sintético e o vincula.</summary>
    private static RevitLinkInstance Vincular(Document doc, string nome, Action<Document> montar, string modelo = null)
    {
        string caminho = Path.Combine(_root, nome + ".rvt");
        Preparar(delegate
        {
            Document fonte = modelo == null ? _app.Application.NewProjectDocument(UnitSystem.Metric) : _app.Application.NewProjectDocument(modelo);
            try { montar(fonte); fonte.SaveAs(caminho); }
            finally { fonte.Close(false); }
        });
        return PorVinculo(doc,
            opcoes => RevitLinkType.Create(doc, ModelPathUtils.ConvertUserVisiblePathToModelPath(caminho), opcoes));
    }

    /// <summary>Com a origem do vínculo na origem do projeto de ensaio.</summary>
    private static RevitLinkInstance PorVinculo(Document doc, Func<RevitLinkOptions, LinkLoadResult> carregar)
    {
        RevitLinkInstance vinculo = null;
        Montar(doc, delegate
        {
            using (var opcoes = new RevitLinkOptions(false)) // caminho absoluto: o projeto de ensaio nunca é salvo
            using (LinkLoadResult carga = carregar(opcoes))
            {
                Exigir(LinkLoadResult.IsCodeSuccess(carga.LoadResult), "O vínculo não carregou: " + carga.LoadResult + ".");
                vinculo = RevitLinkInstance.Create(doc, carga.ElementId);
            }
        });
        return vinculo;
    }
}
