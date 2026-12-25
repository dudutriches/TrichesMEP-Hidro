using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.Shafts;

// Entrada da PonteRevit, como em ../integracao. Os tipos do Core ficam em Ensaio: o JIT desta classe vem antes do resolvedor.
// ChavePastaVersao pode ficar aqui: é constante, e o compilador copia o texto.
public static class TaskCommand
{
    public static string Run(UIApplication app, string root)
    {
        Assembly core = Carregar("Core.dll"), hidro = Carregar("Hidro.dll"), usado = null;
        // Pelo nome, sem olhar quem pede: carregada com LoadFrom, a sonda pede sem dizer quem é.
        // E sempre o Core que o Hidro recebeu, que no segundo envio pode ser o do primeiro.
        ResolveEventHandler resolver = (s, e) => e.Name != core.FullName ? null : usado ?? core;
        // Carregada por bytes, a DLL do Hidro não tem pasta: é por esta chave que ela acha familias\.
        object pastaDaVersao = AppDomain.CurrentDomain.GetData(Caminhos.ChavePastaVersao);
        AppDomain.CurrentDomain.SetData(Caminhos.ChavePastaVersao, root);
        AppDomain.CurrentDomain.AssemblyResolve += resolver;
        try
        {
            usado = hidro.GetType(Ensaio.Shafts + "LeituraDoPavimento", true).GetProperty("Pavimento", Ensaio.Instancia)
                .PropertyType.Assembly;
            return Ensaio.Rodar(app, root, hidro, core);
        }
        finally
        {
            AppDomain.CurrentDomain.AssemblyResolve -= resolver;
            AppDomain.CurrentDomain.SetData(Caminhos.ChavePastaVersao, pastaDaVersao);
        }
    }

    private static Assembly Carregar(string recurso)
    {
        using (var origem = Assembly.GetExecutingAssembly().GetManifestResourceStream(recurso))
        using (var copia = new MemoryStream()) { origem.CopyTo(copia); return Assembly.Load(copia.ToArray()); }
    }
}

/// <summary>O que todos os casos usam: o projeto de ensaio, as conferências e o recibo.</summary>
internal static partial class Ensaio
{
    private const BindingFlags Estatico = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    internal const BindingFlags Instancia = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    internal const string Shafts = "TrichesMEP.Hidro.Revit.Shafts.";
    // Em zero, a cota relativa ao nível e a absoluta dariam o mesmo número, e o erro passaria.
    private const double NivelMm = 12000, AcimaMm = 15000;
    private const double ToleranciaMm = 1;

    private static UIApplication _app;
    private static string _root;
    private static Assembly _hidro;
    private static readonly List<string> Falhas = new List<string>(), NaoTestados = new List<string>();
    // O caso extra e o passo que faltou num caso que valeu. Só entram em naoTestados no fim: não impedem a aprovação, porque o
    // projeto vazio pode não ter o tipo de que eles precisam.
    private static readonly List<string> PassosSemTeste = new List<string>();
    // Do caso em curso: o que ele montou, o que o Revit avisou na inserção, o que o plugin devolveu e o que foi conferido.
    private static string _caso;
    private static List<string> _cenario, _avisosDoRevit;
    private static List<object> _leituras, _conferencias;

    /// <summary>O caso não pôde ser montado. Não diz nada sobre a leitura nem sobre a inserção.</summary>
    private sealed class SemCenario : Exception
    {
        internal SemCenario(string motivo, Exception causa = null) : base(motivo, causa) { }
    }

    internal static string Rodar(UIApplication app, string root, Assembly hidro, Assembly core)
    {
        _app = app; _root = root; _hidro = hidro;
        Exigir(app.Application.VersionNumber == "2023", "Use o Revit 2023.");
        // Pelo MVID: do segundo envio em diante, o CLR devolve o Core do primeiro, outra cópia do mesmo build.
        Exigir(typeof(PavimentoLido).Module.ModuleVersionId == core.ManifestModule.ModuleVersionId &&
            hidro.GetType(Shafts + "LeituraDoPavimento", true).GetProperty("Pavimento", Instancia).PropertyType ==
            typeof(PavimentoLido), "Outro Core respondeu. Reinicie o Revit ou compile com outra versão, como diz o LEIA-ME.md.");
        string fase = File.ReadAllText(Path.Combine(root, "fase.txt"));
        int abertos = Abertos();
        IReadOnlyList<object> casos;
        if (fase == "ctrl-z") casos = new[] { Ensaiar("um-ctrl-z (pedido)", PedirDesfazer) };
        else if (fase == "conferir-ctrl-z") casos = new[] { Ensaiar("um-ctrl-z", ConferirDesfazer) };
        else casos = RodarCasos();
        if (Abertos() != abertos) Falhas.Add("A sessão ficou com documentos diferentes.");
        return new JavaScriptSerializer().Serialize(new
        {
            aprovado = Falhas.Count == 0 && NaoTestados.Count == 0, fase, falhas = Falhas,
            naoTestados = NaoTestados.Concat(PassosSemTeste), casos,
            revit = app.Application.VersionBuild, sonda = Assembly.GetExecutingAssembly().GetName().Name,
            mvid = hidro.ManifestModule.ModuleVersionId, mvidCore = core.ManifestModule.ModuleVersionId
        });
    }

    private static IReadOnlyList<object> RodarCasos()
    {
        Exigir(_app.ActiveUIDocument == null, "Feche os documentos antes do ensaio.");
        var principais = new Dictionary<string, Action<Document>>
        {
            { "lajes-em-dois-niveis", LajesEmDoisNiveis }, { "viga-inclinada", VigaInclinada },
            { "furo-na-laje", FuroNaLaje }, { "laje-com-arco", LajeComArco }, { "forro-parcial", ForroParcial },
            { "parede-com-porta", ParedeComPorta }, { "vinculo-girado", VinculoGirado },
            { "vinculo-descarregado", VinculoDescarregado }, { "vaga", Vaga }, { "parede-cortina", ParedeCortina },
            { "inserir-dois", InserirDois }, { "falha-desfaz-tudo", FalhaDesfazTudo }
        };
        var extras = new Dictionary<string, Action<Document>>
        {
            { "vinculo-com-fase", VinculoComFase }, { "forro-sem-espessura", ForroSemEspessura },
            { "parede-empilhada", ParedeEmpilhada }
        };
        var casos = new List<object>();
        foreach (var caso in principais) casos.Add(Ensaiar(caso.Key, () => NumProjetoNovo(caso.Value)));
        foreach (var caso in extras) casos.Add(Ensaiar(caso.Key, () => NumProjetoNovo(caso.Value), impede: false));
        return casos;
    }

    /// <summary>Em memória, e fechado sem salvar.</summary>
    private static void NumProjetoNovo(Action<Document> caso)
    {
        Document doc = _app.Application.NewProjectDocument(UnitSystem.Metric);
        try { caso(doc); }
        finally { if (!doc.Close(false)) Falhas.Add(_caso + ": o projeto de ensaio não fechou."); }
    }

    // O vínculo de um projeto que acabou de fechar pode demorar a sair da lista.
    private static int Abertos() { return _app.Application.Documents.Cast<Document>().Count(doc => !doc.IsLinked); }

    /// <summary>Uma falha não esconde os outros casos: cada envio precisa de autorização.</summary>
    /// <param name="impede">O caso que não pôde ser montado impede a aprovação.</param>
    private static object Ensaiar(string nome, Action caso, bool impede = true)
    {
        _caso = nome; _cenario = new List<string>(); _avisosDoRevit = new List<string>();
        _leituras = new List<object>(); _conferencias = new List<object>();
        int falhas = Falhas.Count;
        bool testado = true;
        string excecao = null;
        try { caso(); }
        catch (SemCenario motivo)
        {
            testado = false;
            (impede ? NaoTestados : PassosSemTeste).Add(nome + ": " + motivo.Message);
            excecao = motivo.ToString();
        }
        catch (Exception erro)
        {
            while (erro is TargetInvocationException) erro = erro.InnerException;
            Falhas.Add(nome + ": " + erro.Message);
            excecao = erro.ToString();
        }
        return new
        {
            caso = nome,
            situacao = Falhas.Count > falhas ? "reprovado" : testado ? "aprovado" : "não testado",
            cenario = _cenario, avisosDoRevit = _avisosDoRevit, leituras = _leituras, conferencias = _conferencias, excecao
        };
    }

    /// <summary>Um passo do cenário. O que o Revit recusa aqui não é erro da leitura.</summary>
    private static void Preparar(Action passo)
    {
        try { passo(); }
        catch (SemCenario) { throw; }
        catch (Exception erro) { throw new SemCenario("o Revit não montou o cenário. " + erro.Message, erro); }
    }

    private static void Montar(Document doc, Action corpo)
    {
        Preparar(delegate
        {
            var semDialogo = new SemDialogo();
            using (var tx = new Transaction(doc, "QA Shafts"))
            {
                tx.Start();
                using (FailureHandlingOptions opcoes = tx.GetFailureHandlingOptions())
                    tx.SetFailureHandlingOptions(opcoes.SetFailuresPreprocessor(semDialogo).SetClearAfterRollback(true));
                corpo();
                Exigir(tx.Commit() == TransactionStatus.Committed, semDialogo.Erro ?? "A transação não foi confirmada.");
            }
        });
    }

    /// <summary>O Revit do usuário não pode parar num diálogo: o aviso sai, e o erro desfaz a transação.</summary>
    private sealed class SemDialogo : IFailuresPreprocessor
    {
        internal string Erro;

        public FailureProcessingResult PreprocessFailures(FailuresAccessor falhas)
        {
            falhas.DeleteAllWarnings();
            FailureMessageAccessor erro = falhas.GetFailureMessages().FirstOrDefault();
            if (erro == null) return FailureProcessingResult.Continue;
            Erro = erro.GetDescriptionText();
            return FailureProcessingResult.ProceedWithRollBack;
        }
    }

    private static Level CriarNivel(Document doc, double cotaMm)
    {
        Level nivel = null;
        Montar(doc, delegate { nivel = Level.Create(doc, cotaMm / Medida.MmPorPe); });
        return nivel;
    }

    private static int[] Inventario(Document doc)
    {
        using (var busca = new FilteredElementCollector(doc))
            return busca.WhereElementIsNotElementType().ToElementIds().Select(id => id.IntegerValue).OrderBy(id => id).ToArray();
    }

    /// <summary>O primeiro tipo do projeto que serve, ou nulo: o que há num projeto vazio não está documentado.</summary>
    private static T Tipo<T>(Document doc, Func<T, bool> serve) where T : ElementType
    {
        using (var busca = new FilteredElementCollector(doc))
            return busca.OfClass(typeof(T)).Cast<T>().Where(serve).OrderBy(tipo => tipo.Id.IntegerValue).FirstOrDefault();
    }

    private static XYZ Pes(double x, double y, double z) { return new XYZ(x, y, z) / Medida.MmPorPe; }

    private static void Perto(double lidoMm, double esperadoMm, string medida)
    {
        Conferir(Math.Abs(lidoMm - esperadoMm) <= ToleranciaMm, Numero(lidoMm), Numero(esperadoMm), medida);
    }

    private static void Entre(double lido, double minimo, double maximo, string medida)
    {
        Conferir(lido >= minimo && lido <= maximo, Numero(lido), "de " + Numero(minimo) + " a " + Numero(maximo), medida);
    }

    private static void Igual(object lido, object esperado, string medida)
    {
        Conferir(Equals(lido, esperado), lido.ToString(), esperado.ToString(), medida);
    }

    /// <summary>O que a peça é, em quantos prismas saiu e de onde até onde eles vão, juntos.</summary>
    private static void Peca(IReadOnlyList<Prisma> lidos, CategoriaDoPrisma categoria, int quantos, Caixa esperada,
        string medida)
    {
        Caixa lida = lidos.Count == 0 ? null : Caixa.De(lidos);
        Conferir(lidos.Count == quantos && lidos.All(p => p.Categoria == categoria) && lida.Coincide(esperada),
            lida == null ? "nada"
                : lidos.Count + " " + string.Join(" e ", lidos.Select(p => p.Categoria).Distinct()) + ", " + lida,
            quantos + " " + categoria + ", " + esperada, medida);
    }

    private static void MesmaCaixa(Caixa lida, Caixa esperada, string medida)
    {
        Conferir(lida.Coincide(esperada), lida.ToString(), esperada.ToString(), medida);
    }

    private static void SemNotas(Leitura lida)
    {
        SemTextos(lida.Pendencias, "pendências");
        SemTextos(lida.Avisos, "avisos");
    }

    private static void SemTextos(IReadOnlyList<string> textos, string medida)
    {
        Conferir(textos.Count == 0, string.Join(" | ", textos), "nada", medida);
    }

    private static void UmTexto(IReadOnlyList<string> textos, string trecho, string medida)
    {
        Conferir(textos.Count == 1 && textos[0].Contains(trecho), string.Join(" | ", textos), "um texto com " + trecho,
            medida);
    }

    /// <summary>Uma linha do recibo. A medida errada reprova o caso, que continua: as outras também contam o que houve.</summary>
    private static void Conferir(bool certa, string lido, string esperado, string medida)
    {
        _conferencias.Add(new { medida, esperado, lido, certa });
        if (!certa) Falhas.Add(_caso + ": " + medida + ": lido " + lido + "; esperado " + esperado + ".");
    }

    private static string Numero(double valor) { return valor.ToString("0.##", CultureInfo.InvariantCulture); }

    private static void Exigir(bool condicao, string mensagem) { if (!condicao) throw new InvalidOperationException(mensagem); }
}
