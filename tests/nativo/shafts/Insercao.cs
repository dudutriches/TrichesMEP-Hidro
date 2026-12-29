using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Events;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
// O projeto, o inventário de antes da inserção, o que mudou depois dela e quem anota. Só tipos do .NET e do Revit: os dois
// envios do Ctrl+Z são duas DLLs, e uma não conhece os tipos da outra.
using Recado = System.Tuple<Autodesk.Revit.DB.Document, int[], System.Collections.Generic.List<string>,
    System.EventHandler<Autodesk.Revit.DB.Events.DocumentChangedEventArgs>>;

// Os casos da inserção. O esperado sai do cenário, com a conta ao lado, e nunca do que a inserção devolveu.
internal static partial class Ensaio
{
    // Escrito aqui, e não lido do plugin: é o que o usuário vê na lista do Desfazer.
    private const string NoDesfazer = "TrichesMEP Hidro: Inserir shafts";
    private const string ChaveDoRecado = "HidroShafts.CtrlZ";
    private const string Aceitou = "nada, a inserção foi aceita";
    private const string NadaInserido = "0 família, 0 shafts";
    private const string UmaFaseSo = ": o projeto tem uma fase só, e a passada não se distingue da que o Revit dá.";
    private const double PisoMm = 12030, LajeMm = 14850;
    private static readonly string[] SemTexto = new string[0];

    /// <summary>Um local marcado na janela: o que a análise diz dele e, a partir do código, o que a família tem de dizer.
    /// </summary>
    private sealed class Marcado
    {
        internal readonly double X, Y, Graus;
        internal double LarguraMm = 530, ProfundidadeMm = 210, RotaMm = 12400, SobraMm = 90;
        internal string[] Vigas = SemTexto, Avisos = SemTexto;
        internal string Codigo, Prumadas = "Esgoto 1001, DN 100", TextoDasVigas = "0", Observacoes = "";
        internal double SobraInteiraMm = 90;

        internal Marcado(double x, double y, double graus) { X = x; Y = y; Graus = graus; }

        internal XYZ Direcao
        {
            get { return new XYZ(Math.Cos(Graus * Math.PI / 180), Math.Sin(Graus * Math.PI / 180), 0); }
        }
    }

    private static void InserirDois(Document doc)
    {
        ExigirFamilia();
        Level nivel = CriarNivel(doc, NivelMm);
        // Uma inserção em cada fase: a que o Revit daria sozinho é, no máximo, uma das duas.
        ElementId primeira = doc.Phases.Cast<Phase>().First().Id, ultima = UltimaFase(doc).Id;
        if (primeira == ultima) PassosSemTeste.Add(_caso + UmaFaseSo);

        var reto = new Marcado(42000, 23000, 0)
        {
            SobraMm = 150.4, Vigas = new[] { "Viga 11", "Viga 12" },
            Codigo = "SH-01", SobraInteiraMm = 150, TextoDasVigas = "2: Viga 11; Viga 12",
            Observacoes = "Não conferido: Viga 9 sem corpo.\nForro informado."
        };
        var girado = new Marcado(45000, 24000, 30)
        {
            LarguraMm = 600, ProfundidadeMm = 250, RotaMm = 8700, SobraMm = -135.8,
            Avisos = new[] { "Atravessa a Parede 21." },
            Codigo = "SH-02", SobraInteiraMm = -136, // o inteiro de baixo, e não o mais próximo de zero
            Observacoes = "Não conferido: Viga 9 sem corpo.\nAtravessa a Parede 21.\nForro informado."
        };
        IReadOnlyList<ElementId> ids = Inserir(doc, nivel, primeira, new[] { "Viga 9 sem corpo." },
            new[] { "Forro informado." }, reto, girado);
        ConferirShafts(doc, nivel, primeira, ids, reto, girado);
        Igual(Contagem(doc), "1 família, 2 shafts", "no projeto");
        // Só no esquadro a caixa que o Revit dá é justa.
        MesmaCaixa(Caixa.De(doc.GetElement(ids[0])), new Caixa(42000 - 530 / 2, 42000 + 530 / 2, 23000 - 210 / 2,
            23000 + 210 / 2, PisoMm, LajeMm), "SH-01, com a largura em X");

        Montar(doc, delegate
        {
            Exigir(Parametro(doc.GetElement(ids[0]), "Situacao").Set("Descartado"), "O Revit recusou a situação.");
            Exigir(Parametro(doc.GetElement(ids[1]), "Codigo").Set("sh-02"), "O Revit recusou o código.");
        });
        // Releia depois da confirmação da transação. Os dois códigos continuam ocupados.
        Igual(Parametro(doc.GetElement(ids[0]), "Situacao").AsString() ?? "", "Descartado", "situação do SH-01");
        Igual(Parametro(doc.GetElement(ids[1]), "Codigo").AsString() ?? "", "sh-02", "código em minúsculas");
        var noventa = new Marcado(47000, 26000, 90)
        {
            LarguraMm = 500, ProfundidadeMm = 300, RotaMm = 5300, SobraMm = 19.97, Vigas = new[] { "Viga 13" },
            Codigo = "SH-03", SobraInteiraMm = 19, TextoDasVigas = "1: Viga 13"
        };
        var diagonal = new Marcado(43000, 26500, -135)
        {
            LarguraMm = 700, ProfundidadeMm = 200, RotaMm = 15250.5, SobraMm = 0,
            Codigo = "SH-04", SobraInteiraMm = 0
        };
        ids = Inserir(doc, nivel, ultima, SemTexto, SemTexto, noventa, diagonal);
        ConferirShafts(doc, nivel, ultima, ids, noventa, diagonal);
        Igual(Contagem(doc), "1 família, 4 shafts", "no projeto, depois da segunda inserção");
        MesmaCaixa(Caixa.De(doc.GetElement(ids[0])), new Caixa(47000 - 300 / 2, 47000 + 300 / 2, 26000 - 500 / 2,
            26000 + 500 / 2, PisoMm, LajeMm), "SH-03, com a largura em Y");
        SemTextos(_avisosDoRevit, "avisos do Revit, que o usuário veria a cada inserção");
    }

    private static void InserirPorAparelho(Document doc)
    {
        ExigirFamilia();
        Andar andar = CriarAndar(doc);
        ElementId fase = UltimaFase(doc).Id;
        Montar(doc, delegate
        {
            Forma(doc, "piso", BuiltInCategory.OST_Floors, new Caixa(0, 8000, 0, 6000, NivelMm, PisoMm).Corpo());
            Forma(doc, "laje", BuiltInCategory.OST_Floors, new Caixa(0, 8000, 0, 6000, LajeMm, AcimaMm).Corpo());
            Forma(doc, "fundo", BuiltInCategory.OST_Walls, new Caixa(1000, 6000, 2500, 2650, NivelMm, LajeMm).Corpo());
            Forma(doc, "esquerda", BuiltInCategory.OST_Walls, new Caixa(850, 1000, 500, 2650, NivelMm, LajeMm).Corpo());
            Forma(doc, "direita", BuiltInCategory.OST_Walls, new Caixa(6000, 6150, 500, 2650, NivelMm, LajeMm).Corpo());
            ComTipo(doc, "Chuveiro", BuiltInCategory.OST_PlumbingFixtures, new Caixa(1300, 1500, 2100, 2300, 14000, 14200));
            ComTipo(doc, "Pia", BuiltInCategory.OST_PlumbingFixtures, new Caixa(5200, 5600, 1900, 2300, 12750, 12900));
        });
        ResultadoDaAnalise resultado = AnalisarPorAparelho(andar);
        Igual(resultado.Resumo, "Lidos: 1 chuveiro, 1 pia. Clicados: nenhum. Sem lugar: 0.", "aparelhos");
        Exigir(resultado.Locais.Count == 3, "Esperados os dois cantos e o ponto do usuário.");
        var semPrumadas = new PrumadaDeEntrada[0];
        string recusa = Aceitou;
        try { Inserir(doc, andar.Nivel, fase, resultado.Locais, semPrumadas, resultado); }
        catch (TargetInvocationException erro) { recusa = erro.InnerException.Message; }
        UmTexto(new[] { recusa }, "Chuveiro 1 e Meu ponto 1 ficam no mesmo lugar", "recusa do lote sobreposto");
        Igual(Contagem(doc), NadaInserido, "depois da recusa");

        // Os dois cantos, sem o ponto. As notas da leitura incluem os ids que o Revit deu às peças desta rodada.
        var ids = Inserir(doc, andar.Nivel, fase, resultado.Locais.Take(2).ToArray(), semPrumadas, resultado);
        string notas = string.Concat(resultado.Pendencias.Select(p => "\nNão conferido: " + p)
            .Concat(resultado.Avisos.Select(a => "\n" + a)));
        ConferirShafts(doc, andar.Nivel, fase, ids,
            new Marcado(1000 + 750 / 2, 2500 - 120 / 2, 0)
            {
                Codigo = "SH-01", LarguraMm = 750, ProfundidadeMm = 120, RotaMm = 0, SobraInteiraMm = 0,
                Prumadas = "Esgoto, DN 100; Pluvial, DN 100",
                Observacoes = "Sem rota: lugar de Chuveiro 1. Reto até a saída: teto Térreo." + notas
            },
            new Marcado(6000 - 450 / 2, 2500 - 120 / 2, 0)
            {
                Codigo = "SH-02", LarguraMm = 450, ProfundidadeMm = 120, RotaMm = 0, SobraInteiraMm = 0,
                Prumadas = "Gordura, DN 100; Pluvial, DN 100",
                Observacoes = "Sem rota: lugar de Pia 1. Reto até a saída: teto Térreo." + notas
            });
        Igual(Contagem(doc), "1 família, 2 shafts", "no projeto");
        SemTextos(_avisosDoRevit, "avisos da inserção");
        Igual(string.Join(", ", AnalisarPorAparelho(andar).Locais.Select(l => l.Verificacao.JaInserido)),
            "SH-01, SH-02, SH-01", "códigos do chuveiro, da pia e do ponto sobreposto na nova análise");

        // Movido, ele continua na linha do chuveiro e no lugar novo: quem liga os dois é o dado gravado na inserção.
        Montar(doc, delegate { ElementTransformUtils.MoveElement(doc, ids[0], new XYZ(500 / Medida.MmPorPe, 0, 0)); });
        LocalAnalisado movido = AnalisarPorAparelho(andar).Locais[0];
        Igual(movido.Verificacao.JaInserido, "SH-01", "código do chuveiro depois de mover o shaft");
        Perto(movido.Local.Centro.X, 1000 + 750 / 2 + 500, "X do shaft movido");
    }

    private static ResultadoDaAnalise AnalisarPorAparelho(Andar andar)
    {
        Leitura lida = Ler(andar, PapelDaFonte.ArqEEst);
        var tipo = new PavimentoDaDescida("Tipo", lida.Pavimento, new RegiaoEmPlanta[0], lida.Vagas, lida.Pecas);
        var caminho = new CaminhoDaDescida(tipo, new PavimentoDaDescida[0], new SaidaDoEsgoto("Térreo", 9000, false),
            new RegiaoEmPlanta[0]);
        var existentes = (IReadOnlyList<ShaftExistente>)_hidro.GetType(Shafts + "FamiliaShaft", true)
            .GetMethod("Existentes", Estatico).Invoke(null, new object[] { andar.Nivel.Document, andar.Nivel });
        var pedido = new PedidoPorAparelho(caminho, new ValueTuple<TipoDeAparelho, Ponto>[0], null, null, 1, 1,
            existentes, new[] { new Ponto(1650, 2440, 0) }, AlturasInformadas.Nenhuma, lida.Pendencias, lida.Avisos);
        return AnalisePorAparelho.Executar(pedido, null, CancellationToken.None);
    }

    private static void FalhaDesfazTudo(Document doc)
    {
        ExigirFamilia();
        Level nivel = CriarNivel(doc, NivelMm);
        // A laje de ensaio acaba em x 50000. A recusa cita o local; qual dos dois, quem prova é ShaftAInserirTests.
        string recusa = Falhar(doc, nivel, "um local longe da laje", new Marcado(60000, 23000, 0));
        UmTexto(new[] { recusa }, "Pilar 1", "recusa do local longe da laje");
        // O Revit não grava número infinito: o segundo falha com a família já carregada e o primeiro já criado.
        var infinita = new Marcado(43000, 26500, 0) { RotaMm = double.PositiveInfinity };
        recusa = Falhar(doc, nivel, "uma rota infinita", infinita);
        UmTexto(new[] { recusa }, "Autodesk.Revit.Exceptions.", "recusa da rota infinita");
        // Sem o local que falha, a mesma inserção entra. Daqui em diante, a família e estes dois têm de ficar.
        IReadOnlyList<ElementId> ids = Inserir(doc, nivel, null, SemTexto, SemTexto, new Marcado(42000, 23000, 0),
            new Marcado(45000, 24000, 0));
        Igual(ids.Count, 2, "shafts da inserção sem falha");
        Igual(Contagem(doc), "1 família, 2 shafts", "antes de repetir a rota infinita");
        recusa = Falhar(doc, nivel, "uma rota infinita, com shafts já no projeto", infinita);
        UmTexto(new[] { recusa }, "Autodesk.Revit.Exceptions.", "recusa da rota infinita, com shafts já no projeto");

        // O plugin deve recusar antes de o Revit tentar corrigir a família apagando a extrusão.
        recusa = Falhar(doc, nivel, "uma largura de 0,1 mm", new Marcado(43000, 26500, 0) { LarguraMm = 0.1 });
        UmTexto(new[] { recusa }, "A largura do shaft é menor que a tolerância do Revit.", "recusa da largura de 0,1 mm");
        SemTextos(_avisosDoRevit, "avisos do Revit nas tentativas de inserção");
    }

    /// <summary>O primeiro envio, no projeto novo que o usuário deixou na frente. O Revit só desfaz depois que a sonda
    /// termina.</summary>
    private static void PedirDesfazer()
    {
        RetirarRecado(); // o de um pedido que ninguém conferiu
        ExigirFamilia();
        Document doc = _app.ActiveUIDocument == null ? null : _app.ActiveUIDocument.Document;
        if (doc == null || Abertos() > 1 || doc.IsFamilyDocument || doc.IsWorkshared || doc.PathName.Length > 0 ||
            !(doc.ActiveView is ViewPlan) || Contagem(doc) != NadaInserido)
            throw new SemCenario("deixe aberto só um projeto novo, nunca salvo, com uma planta na frente.");
        RevitCommandId desfazer = RevitCommandId.LookupPostableCommandId(PostableCommand.Undo);
        if (desfazer == null || !_app.CanPostCommand(desfazer))
            throw new SemCenario("o Revit não aceita o pedido de Desfazer.");

        Level nivel = CriarNivel(doc, NivelMm);
        int[] antes = Inventario(doc);
        ElementId daVista = doc.ActiveView.get_Parameter(BuiltInParameter.VIEW_PHASE).AsElementId();
        ElementId outra = doc.Phases.Cast<Phase>().Select(fase => fase.Id).FirstOrDefault(id => id != daVista);
        if (outra == null) PassosSemTeste.Add(_caso + UmaFaseSo);
        IReadOnlyList<ElementId> ids = Inserir(doc, nivel, outra, SemTexto, SemTexto, new Marcado(42000, 23000, 0),
            new Marcado(45000, 24000, 0));
        Igual(Contagem(doc), "1 família, 2 shafts", "no projeto");
        foreach (ElementId id in ids)
            Igual(doc.GetElement(id).CreatedPhaseId, outra ?? daVista, "fase do shaft " + id);

        Preparar(() => _app.PostCommand(desfazer)); // antes do recado: recusado, nada fica na sessão
        var mudancas = new List<string>();
        EventHandler<DocumentChangedEventArgs> anotar = (s, e) =>
        {
            // Se o segundo envio não vier, isto continua a rodar depois que o usuário fecha o projeto.
            if (!doc.IsValidObject || !doc.Equals(e.GetDocument())) return;
            mudancas.Add(e.Operation + ": " + string.Join("; ", e.GetTransactionNames().Distinct()));
        };
        _app.Application.DocumentChanged += anotar;
        AppDomain.CurrentDomain.SetData(ChaveDoRecado, new Recado(doc, antes, mudancas, anotar));
    }

    /// <summary>O segundo envio, com o mesmo projeto na frente. Quem o fecha, sem salvar, é o usuário: a API não fecha o
    /// documento ativo.</summary>
    private static void ConferirDesfazer()
    {
        var recado = AppDomain.CurrentDomain.GetData(ChaveDoRecado) as Recado;
        if (recado == null) throw new SemCenario("envie antes a fase ctrl-z, na mesma sessão do Revit.");
        Document doc = recado.Item1;
        if (_app.ActiveUIDocument == null || !doc.IsValidObject || !doc.Equals(_app.ActiveUIDocument.Document))
            throw new SemCenario("o projeto da fase ctrl-z não é o que está na frente. Traga-o para a frente e envie de novo.");
        RetirarRecado(); // só agora: com outro projeto na frente, o envio pode ser repetido
        if (recado.Item3.Count == 0) throw new SemCenario("o Revit não rodou o Desfazer pedido.");
        Igual(string.Join(" | ", recado.Item3), "TransactionUndone: " + NoDesfazer, "o que aconteceu desde a inserção");
        Igual(Contagem(doc), NadaInserido, "no projeto, depois de um Desfazer");
        MesmoInventario(doc, recado.Item2, "depois de um Desfazer");
    }

    /// <summary>Tira da sessão o que o primeiro envio deixou.</summary>
    private static void RetirarRecado()
    {
        var recado = AppDomain.CurrentDomain.GetData(ChaveDoRecado) as Recado;
        AppDomain.CurrentDomain.SetData(ChaveDoRecado, null);
        if (recado != null) _app.Application.DocumentChanged -= recado.Item4;
    }

    /// <summary>A inserção procura o arquivo na pasta da rodada, que TaskCommand pôs no lugar da pasta da versão.</summary>
    private static void ExigirFamilia()
    {
        var arquivo = (string)DaFamilia("Arquivo");
        if (!File.Exists(Path.Combine(_root, arquivo))) throw new SemCenario("falta " + arquivo + " na pasta do build.");
    }

    /// <summary>Insere um local que entraria e um que falha. O projeto tem de ficar como estava.</summary>
    /// <returns>O que a inserção lançou.</returns>
    private static string Falhar(Document doc, Level nivel, string causa, Marcado segundo)
    {
        int[] antes = Inventario(doc);
        string contagem = Contagem(doc), recusa = Aceitou;
        try { Inserir(doc, nivel, null, SemTexto, SemTexto, new Marcado(47000, 26000, 0), segundo); }
        catch (TargetInvocationException erro)
        {
            recusa = erro.InnerException.GetType().FullName + ": " + erro.InnerException.Message;
            Igual(Contagem(doc), contagem, "no projeto, depois de " + causa);
            MesmoInventario(doc, antes, "depois de " + causa);
        }
        _leituras.Add(new { causa, recusa });
        return recusa;
    }

    /// <summary>Chama a inserção como a janela, num pavimento de 10 m por 8 m, longe da origem do projeto.</summary>
    private static IReadOnlyList<ElementId> Inserir(Document doc, Level nivel, ElementId fase, string[] pendencias,
        string[] avisos, params Marcado[] marcados)
    {
        var area = new RegiaoEmPlanta(new[]
        {
            new Ponto(40000, 20000, 0), new Ponto(50000, 20000, 0), new Ponto(50000, 28000, 0), new Ponto(40000, 28000, 0)
        });
        var pavimento = new PavimentoLido(NivelMm, AcimaMm, new[]
        {
            new Prisma("Piso 1", CategoriaDoPrisma.Piso, area, NivelMm, PisoMm),
            new Prisma("Laje 1", CategoriaDoPrisma.Laje, area, LajeMm, AcimaMm)
        });
        var prumadas = new[]
        {
            new PrumadaDeEntrada("Esgoto 1001", RedeDaPrumada.Esgoto, new Ponto(41000, 21000, 0), 100, null, null)
        };
        LocalAnalisado[] locais = marcados.Select(Analisado).ToArray();
        var resultado = new ResultadoDaAnalise(locais, new LocalAnalisado[0], pendencias, avisos,
            new AlturasDoPavimento(pavimento, AlturasInformadas.Nenhuma), null);
        return Inserir(doc, nivel, fase, locais, prumadas, resultado);
    }

    private static IReadOnlyList<ElementId> Inserir(Document doc, Level nivel, ElementId fase,
        IReadOnlyList<LocalAnalisado> locais, IReadOnlyList<PrumadaDeEntrada> prumadas, ResultadoDaAnalise resultado)
    {
        MethodInfo inserir = _hidro.GetType(Shafts + "InsercaoDeShafts", true).GetMethod("Inserir", Estatico);
        _app.Application.FailuresProcessing += GuardarAvisos;
        try
        {
            return (IReadOnlyList<ElementId>)inserir.Invoke(null, new object[] { doc, nivel, fase, locais, prumadas, resultado, null });
        }
        finally { _app.Application.FailuresProcessing -= GuardarAvisos; }
    }

    private static LocalAnalisado Analisado(Marcado marcado)
    {
        var local = new LocalDeShaft(new Ponto(marcado.X, marcado.Y, 0),
            new Ponto(marcado.Direcao.X, marcado.Direcao.Y, 0),
            new DimensoesDoShaft(marcado.LarguraMm, marcado.ProfundidadeMm), "Pilar 1", 0, false);
        return new LocalAnalisado(local, new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, null, SemTexto),
            new[] { new Rota(new Ponto[0], marcado.RotaMm, marcado.SobraMm, marcado.Vigas, SemTexto) }, null,
            marcado.Avisos, 1);
    }

    /// <summary>A transação é do plugin, que deixa o aviso para o Revit mostrar. Aqui ele vai para o recibo: o Revit do
    /// usuário não pode parar numa janela.</summary>
    private static void GuardarAvisos(object remetente, FailuresProcessingEventArgs e)
    {
        FailuresAccessor falhas = e.GetFailuresAccessor();
        foreach (FailureMessageAccessor aviso in falhas.GetFailureMessages(FailureSeverity.Warning))
            _avisosDoRevit.Add(aviso.GetDescriptionText());
        falhas.DeleteAllWarnings();
    }

    private static void ConferirShafts(Document doc, Level nivel, ElementId fase, IReadOnlyList<ElementId> ids,
        params Marcado[] esperados)
    {
        Exigir(ids.Count == esperados.Length, "A inserção devolveu " + ids.Count + " ids, e não " + esperados.Length + ".");
        for (int i = 0; i < esperados.Length; i++)
            ConferirShaft((FamilyInstance)doc.GetElement(ids[i]), nivel, fase, esperados[i]);
    }

    private static void ConferirShaft(FamilyInstance shaft, Level nivel, ElementId fase, Marcado esperado)
    {
        string nome = esperado.Codigo + ", ";
        Transform lugar = shaft.GetTransform();
        XYZ origem = lugar.Origin * Medida.MmPorPe;
        Perto(origem.X, esperado.X, nome + "X");
        Perto(origem.Y, esperado.Y, nome + "Y");
        Perto(origem.Z, PisoMm, nome + "cota");
        double foraEmGraus = lugar.BasisX.AngleTo(esperado.Direcao) * 180 / Math.PI;
        Entre(foraEmGraus, 0, 0.01, nome + "graus entre o eixo X e a direção do local");
        Igual(shaft.LevelId, nivel.Id, nome + "nível");
        Perto(shaft.get_Parameter(BuiltInParameter.INSTANCE_ELEVATION_PARAM).AsDouble() * Medida.MmPorPe,
            PisoMm - NivelMm, nome + "elevação a partir do nível");
        Igual(shaft.CreatedPhaseId, fase, nome + "fase");
        Caixa caixa = Caixa.De(shaft);
        Exigir(caixa != null, nome + "o Revit não dá a caixa.");
        Perto(caixa.Z0, PisoMm, nome + "base da caixa");
        Perto(caixa.Z1, LajeMm, nome + "topo da caixa");

        var medidas = new Dictionary<string, double>
        {
            { "Largura", esperado.LarguraMm }, { "Profundidade", esperado.ProfundidadeMm },
            { "Altura", LajeMm - PisoMm }, { "ComprimentoDaRota", esperado.RotaMm },
            { "SobraDeQueda", esperado.SobraInteiraMm }
        };
        // Sem a tolerância de 1 mm, que esconderia a sobra gravada sem arredondar.
        foreach (var medida in medidas)
            Igual(Numero(Parametro(shaft, medida.Key).AsDouble() * Medida.MmPorPe), Numero(medida.Value),
                nome + medida.Key);
        var textos = new Dictionary<string, string>
        {
            { "Codigo", esperado.Codigo }, { "Prumadas", esperado.Prumadas },
            { "VigasNoCaminho", esperado.TextoDasVigas }, { "Situacao", "Sugerido" },
            { "Observacoes", esperado.Observacoes }
        };
        // O Revit pode trocar a quebra de linha e devolver nulo no lugar do texto vazio.
        foreach (var texto in textos)
            Igual((Parametro(shaft, texto.Key).AsString() ?? "").Replace("\r\n", "\n").Replace('\r', '\n'), texto.Value,
                nome + texto.Key);
    }

    private static Parameter Parametro(Element shaft, string campo)
    {
        return shaft.get_Parameter((Guid)DaFamilia(campo));
    }

    private static object DaFamilia(string campo)
    {
        return _hidro.GetType(Shafts + "FamiliaShaft", true).GetField(campo, Estatico).GetValue(null);
    }

    private static string Contagem(Document doc)
    {
        var nome = (string)DaFamilia("Nome");
        using (var familias = new FilteredElementCollector(doc))
        using (var shafts = new FilteredElementCollector(doc))
            return familias.OfClass(typeof(Family)).Count(f => f.Name == nome) + " família, " +
                shafts.OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>().Count(s => s.Symbol.FamilyName == nome) +
                " shafts";
    }

    /// <summary>Elemento por elemento. A família carregada também é um.</summary>
    private static void MesmoInventario(Document doc, int[] antes, string quando)
    {
        int[] agora = Inventario(doc);
        IEnumerable<string> entraram = agora.Except(antes)
            .Select(id => "entrou " + doc.GetElement(new ElementId(id)).GetType().Name + " " + id);
        SemTextos(entraram.Concat(antes.Except(agora).Select(id => "saiu " + id)).ToList(),
            "elementos que entraram ou saíram " + quando);
    }
}
