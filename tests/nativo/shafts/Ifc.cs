using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.IFC;
using TrichesMEP.Hidro.Core.Shafts;

// Os casos de IFC: o arquivo que a sonda escreve entra como vínculo IFC, que é como o escritório o usa.
internal static partial class Ensaio
{
    /// <summary>Uma laje ou parede do IFC, com o LoadBearing da instância e o do tipo. Nulo é o que o arquivo não diz.</summary>
    private sealed class Declarada
    {
        internal string Nome;
        internal bool EhLaje;
        internal Caixa Onde;
        internal bool? NaInstancia, NoTipo;
    }

    /// <summary>Todas as combinações, menos o mesmo valor nos dois lugares, que não diz qual dos dois valeu.</summary>
    private static IEnumerable<Declarada> Declaradas()
    {
        bool?[] valores = { true, false, null };
        double x = 0;
        foreach (bool? naInstancia in valores)
            foreach (bool? noTipo in valores.Where(valor => valor == null || valor != naInstancia))
            {
                string nome = Letra(naInstancia) + "/" + Letra(noTipo);
                yield return new Declarada { Nome = "laje " + nome, EhLaje = true, NaInstancia = naInstancia, NoTipo = noTipo,
                    Onde = new Caixa(x, x + 2000, 0, 2000, AcimaMm - 150, AcimaMm) };
                yield return new Declarada { Nome = "parede " + nome, NaInstancia = naInstancia, NoTipo = noTipo,
                    Onde = new Caixa(x, x + 2000, 5000, 5150, NivelMm, AcimaMm) };
                x += 3000;
            }
    }

    private static string Letra(bool? valor) { return valor == null ? "-" : valor.Value ? "T" : "F"; }

    private static string IfcDoLoadBearing()
    {
        var ifc = new ArquivoIfc();
        foreach (Declarada peca in Declaradas())
        {
            string classe = peca.EhLaje ? "IFCSLAB" : "IFCWALL", conjunto = peca.EhLaje ? "Pset_SlabCommon" : "Pset_WallCommon";
            string referencia = ifc.Peca(classe, peca.Nome, peca.Onde, peca.EhLaje ? "FLOOR" : null);
            if (peca.NaInstancia != null)
                ifc.DeclararNaInstancia(referencia, ifc.LoadBearing(conjunto, peca.NaInstancia.Value));
            if (peca.NoTipo != null)
                ifc.DeclararNoTipo(referencia, classe + "TYPE", "tipo de " + peca.Nome, peca.EhLaje ? "FLOOR" : "STANDARD",
                    ifc.LoadBearing(conjunto, peca.NoTipo.Value));
        }
        return ifc.Texto();
    }

    private static void IfcLoadBearing(Document doc)
    {
        NumIfc(doc, IfcDoLoadBearing(), (fonte, ler) =>
        {
            Leitura lida = ler(PapelDaFonte.ArqEEst);
            ILookup<string, Element> criados = CriadosDoIfc(fonte);
            var caladas = new List<ElementId>();
            foreach (Declarada peca in Declaradas())
            {
                Element elemento = Unico(criados, peca.Nome);
                TipoLido tipo = peca.EhLaje ? TipoLido.Piso : TipoLido.Parede;
                ConferirLoadBearing(elemento, tipo, false, peca.NaInstancia, peca.Nome + ", na instância");
                ConferirLoadBearing(fonte.GetElement(elemento.GetTypeId()), tipo, true, peca.NoTipo, peca.Nome + ", no tipo");
                bool? vale = peca.NaInstancia ?? peca.NoTipo;
                if (peca.EhLaje)
                    Entrou(lida, elemento.Id, peca.Onde, peca.Nome,
                        vale == true ? CategoriaDoPrisma.Laje : CategoriaDoPrisma.LajeSuposta, CategoriaDoPrisma.Piso);
                else
                    Entrou(lida, elemento.Id, peca.Onde, peca.Nome,
                        vale == true ? CategoriaDoPrisma.ParedeEstrutural : CategoriaDoPrisma.ParedeLeve);
                if (!peca.EhLaje && vale == null) caladas.Add(elemento.Id);
            }
            UmaNota(lida.Pendencias, ParedesCaladas, caladas, "pendências");
            SemTextos(lida.Avisos, "avisos");
        });
    }

    private static readonly Caixa LajeFurada = new Caixa(0, 4000, 0, 4000, AcimaMm - 150, AcimaMm),
        Radier = new Caixa(5000, 9000, 0, 4000, NivelMm - 200, NivelMm), Barra = new Caixa(0, 6000, 5000, 5200, 14300, 14500);

    private static string IfcDasClasses()
    {
        var ifc = new ArquivoIfc();
        string laje = ifc.Peca("IFCSLAB", "laje", LajeFurada, "FLOOR");
        ifc.Furar(laje, "vazio", new Caixa(1000, 2000, 1000, 2000, AcimaMm - 200, AcimaMm + 50));
        ifc.Peca("IFCSLAB", "laje de fundacao", Radier, "BASESLAB");
        ifc.Peca("IFCMEMBER", "barra", Barra);
        return ifc.Texto();
    }

    private static void IfcClasses(Document doc)
    {
        NumIfc(doc, IfcDasClasses(), (fonte, ler) =>
        {
            Leitura lida = ler(PapelDaFonte.Est);
            ILookup<string, Element> criados = CriadosDoIfc(fonte);
            if (!criados["vazio"].Any())
                SemPasso("o vazio do IFC", new SemCenario("sem peça dele, os três prismas não provam que ele fica de fora."));
            Element laje = Unico(criados, "laje");
            Entrou(lida, laje.Id, LajeFurada, "IfcSlab de piso", CategoriaDoPrisma.Laje);
            // O vazio só pode ficar de fora porque a laje já vem furada.
            foreach (Prisma prisma in lida.Do(laje.Id)) Igual(prisma.Regiao.Furos.Count, 1, "furos do IfcSlab de piso");
            Element fundacao = Unico(criados, "laje de fundacao");
            Entrou(lida, fundacao.Id, Radier, "IfcSlab de fundação", CategoriaDoPrisma.Laje);
            Entrou(lida, Unico(criados, "barra").Id, Barra, "IfcMember", CategoriaDoPrisma.Viga);
            Igual(lida.Pavimento.Elementos.Count, 3, "prismas ao todo, sem nenhum do IfcOpeningElement");
            SemNotas(lida);
            // Em EST ninguém pergunta se a laje é estrutural. Em "ARQ e EST", a do IFC não tem o parâmetro do Revit nem
            // LoadBearing: só a categoria a faz laje certa.
            if ((BuiltInCategory)fundacao.Category.Id.IntegerValue == BuiltInCategory.OST_StructuralFoundation)
                Entrou(ler(PapelDaFonte.ArqEEst), fundacao.Id, Radier, "IfcSlab de fundação, em ARQ e EST",
                    CategoriaDoPrisma.Laje, CategoriaDoPrisma.Piso);
            else
                SemPasso("a laje de fundação do IFC em ARQ e EST", new SemCenario("o Revit não a pôs na categoria de fundação."));
        });
    }

    private static readonly Caixa LavatorioDoIfc = new Caixa(4000, 4500, 0, 400, NivelMm + 800, NivelMm + 950);

    private static string IfcDasPecas()
    {
        var ifc = new ArquivoIfc();
        ifc.Peca("IFCBUILDINGELEMENTPROXY", "Vaga box 12", new Caixa(0, 2500, 0, 5000, NivelMm, NivelMm + 10), "ELEMENT");
        ifc.Peca("IFCBUILDINGELEMENTPROXY", "Lavatorio", LavatorioDoIfc, "ELEMENT");
        return ifc.Texto();
    }

    private static void IfcPecas(Document doc)
    {
        NumIfc(doc, IfcDasPecas(), (fonte, ler) =>
        {
            Leitura lida = ler(PapelDaFonte.ArqEEst);
            ILookup<string, Element> criados = CriadosDoIfc(fonte);
            Unico(criados, "Vaga box 12");
            Unico(criados, "Lavatorio");
            UmaVaga(lida);
            Igual(string.Join(", ", lida.Pecas.Select(peca => peca.Tipo)), TipoDePeca.Lavatorio.ToString(),
                "peças, sem a vaga virar vidro de box");
            foreach (PecaLida peca in lida.Pecas) MesmaCaixa(Onde(peca), LavatorioDoIfc, peca.Referencia);
        });
    }

    /// <summary>De 5 m, como a de parede-com-porta, com a porta em cada uma das três camadas.</summary>
    private static string IfcDasCamadas()
    {
        var ifc = new ArquivoIfc();
        double[] facesMm = { 0, 15, 135, 150 };
        var camadas = new List<string>();
        for (int i = 1; i < facesMm.Length; i++)
        {
            // No importador 23.0.10.18, IfcRelVoidsElement nas partes corta cada camada, mas o pai
            // continua maciço. Modele o vão nos sólidos para que a parede agregada também o contenha.
            double y0 = facesMm[i - 1], y1 = facesMm[i];
            camadas.Add(ifc.Parte("camada " + i, new Caixa(0, 2000, y0, y1, NivelMm, AcimaMm),
                new Caixa(2900, 5000, y0, y1, NivelMm, AcimaMm), new Caixa(2000, 2900, y0, y1, TopoDaPortaMm, AcimaMm)));
        }
        ifc.EmPartes("IFCWALL", "parede em camadas", camadas);
        return ifc.Texto();
    }

    private static void IfcCamadas(Document doc)
    {
        NumIfc(doc, IfcDasCamadas(), (fonte, ler) =>
        {
            Leitura lida = ler(PapelDaFonte.Arq);
            IReadOnlyList<Prisma> prismas = lida.Do(Unico(CriadosDoIfc(fonte), "parede em camadas").Id);
            Peca(prismas, CategoriaDoPrisma.ParedeLeve, 3, new Caixa(0, 5000, 0, 150, NivelMm, AcimaMm),
                "parede, com os dois lados da porta e a verga");
            foreach (Caixa pedaco in new[] { new Caixa(0, 2000, 0, 150, NivelMm, AcimaMm),
                new Caixa(2900, 5000, 0, 150, NivelMm, AcimaMm), new Caixa(2000, 2900, 0, 150, TopoDaPortaMm, AcimaMm) })
                Igual(prismas.Count(p => Caixa.De(new[] { p }).Coincide(pedaco)), 1, "prismas com a espessura inteira, " + pedaco);
            Igual(prismas.Select(p => RegrasDaLeitura.SemParte(p.Referencia)).Distinct().Count(), 1, "referências, sem a parte");
            Igual(lida.Pavimento.Elementos.Count, 3, "prismas ao todo, sem nenhum de camada solta");
            UmTexto(lida.Pendencias, "Nenhuma fonte tem o papel EST", "pendência da leitura só de arquitetura");
            SemTextos(lida.Avisos, "avisos");
        });
    }

    /// <summary>Lê o IFC como vínculo, com o papel que o caso pedir, uma vez ou mais. Se o Revit não o vincular num projeto em
    /// memória, lê o IFC aberto. O recibo diz qual dos dois rodou.</summary>
    private static void NumIfc(Document doc, string texto, Action<Document, Func<PapelDaFonte, Leitura>> conferir)
    {
        string ifc = Path.Combine(_pasta, _caso + ".ifc");
        File.WriteAllText(ifc, texto, Encoding.ASCII);
        Andar andar = CriarAndar(doc);
        // CriarAndar já usa a última fase. Preserve o mapa real de fases que o Revit criar para cada IFC.
        RevitLinkInstance vinculo = null;
        try { vinculo = VincularIfc(doc, ifc); }
        catch (SemCenario motivo) { SemPasso("o vínculo IFC", motivo); }
        _cenario.Add("caminho: " + (vinculo == null ? "IFC aberto, sem vínculo" : "vínculo IFC"));
        if (vinculo == null)
        {
            NumProjeto(AbrirIfc(ifc), aberto =>
            {
                Andar noAberto = CriarAndar(aberto);
                conferir(aberto, papel => Ler(noAberto, papel));
            });
            return;
        }
        string nome = " (" + _caso + ")";
        conferir(vinculo.GetLinkDocument(), papel =>
        {
            Leitura lida = Ler(andar, papel);
            List<string> referencias = lida.Pavimento.Elementos.Select(p => p.Referencia)
                .Concat(lida.Pecas.Select(peca => peca.Referencia)).ToList();
            Conferir(referencias.All(referencia => referencia.EndsWith(nome)), string.Join(", ", referencias), "todas com" + nome,
                "referências");
            return lida;
        });
    }

    /// <summary>Como o Vincular IFC do Revit: importa num projeto à parte, salva-o ao lado do IFC e vincula esse projeto.
    /// </summary>
    private static RevitLinkInstance VincularIfc(Document doc, string ifc)
    {
        string rvt = ifc + ".RVT";
        Preparar(delegate { NumProjeto(AbrirIfc(ifc), importado => importado.SaveAs(rvt)); });
        return PorVinculo(doc, opcoes => RevitLinkType.CreateFromIFC(doc, ifc, rvt, false, opcoes));
    }

    private static Document AbrirIfc(string ifc)
    {
        Application revit = _app.Application;
        Document aberto = null;
        string doUsuario = revit.SharedParametersFilename ?? "";
        Preparar(delegate
        {
            revit.FailuresProcessing += GuardarAvisos;
            try
            {
                using (var opcoes = new IFCImportOptions { Action = IFCImportAction.Open, Intent = IFCImportIntent.Reference })
                    aberto = revit.OpenIFCDocument(ifc, opcoes);
            }
            finally
            {
                revit.FailuresProcessing -= GuardarAvisos;
                DevolverParametros(doUsuario);
            }
        });
        return aberto;
    }

    /// <summary>O importador troca o arquivo de parâmetros compartilhados do Revit pelo dele, e pode não devolver o do usuário.
    /// Se a volta falhar, o caso reprova e segue: o projeto que já abriu ainda tem de fechar.</summary>
    private static void DevolverParametros(string doUsuario)
    {
        Application revit = _app.Application;
        string recusa = "";
        try { revit.SharedParametersFilename = doUsuario; }
        catch (Exception erro) { recusa = " " + erro.Message; }
        if ((revit.SharedParametersFilename ?? "") != doUsuario)
            Falhas.Add(_caso + ": o arquivo de parâmetros compartilhados do usuário não voltou ao Revit." + recusa);
    }

    /// <summary>O que o importador criou, pelo nome que a peça tem no arquivo. Tudo vai para o recibo.</summary>
    private static ILookup<string, Element> CriadosDoIfc(Document fonte)
    {
        List<Element> criados;
        using (var busca = new FilteredElementCollector(fonte))
            criados = busca.WhereElementIsNotElementType().Where(e => e.Category != null && NomeIfc(e) != null).ToList();
        foreach (Element criado in criados)
        {
            Parameter classe = criado.get_Parameter(BuiltInParameter.IFC_EXPORT_ELEMENT_AS);
            Anotar(NomeIfc(criado) + " (" + (classe == null ? "sem classe" : classe.AsString()) + TextoDoLoadBearing(criado) +
                TextoDoLoadBearing(fonte.GetElement(criado.GetTypeId())) + ")", criado);
        }
        return criados.ToLookup(NomeIfc);
    }

    private static string NomeIfc(Element elemento)
    {
        Parameter nome = elemento.LookupParameter("IfcName");
        return nome == null ? null : nome.AsString();
    }

    private static Element Unico(ILookup<string, Element> criados, string nome)
    {
        if (criados[nome].Count() != 1) throw new SemCenario("o Revit criou " + criados[nome].Count() + " peças " + nome + ".");
        return criados[nome].Single();
    }

    /// <summary>Com o nome que o Revit deu a cada um, procure-o a leitura ou não.</summary>
    private static string TextoDoLoadBearing(Element dono)
    {
        return dono == null ? "" : string.Concat(dono.Parameters.Cast<Parameter>()
            .Where(p => p.Definition.Name.Contains("LoadBearing"))
            .Select(p => ", " + p.Definition.Name + " = " + (!p.HasValue ? "vazio"
                : p.StorageType == StorageType.Integer ? p.AsInteger().ToString() : p.StorageType + " " + p.AsValueString())));
    }

    /// <summary>O valor do arquivo tem de estar num dos nomes em que a leitura o procura.</summary>
    private static void ConferirLoadBearing(Element dono, TipoLido tipo, bool doTipo, bool? noArquivo, string medida)
    {
        List<string> nomes = RegrasDaLeitura.ParametrosEstruturais(tipo).Where(p => p.Item2 == doTipo).Select(p => p.Item1)
            .ToList();
        List<Parameter> cheios = nomes.Select(nome => dono == null ? null : dono.LookupParameter(nome))
            .Where(p => p != null && p.HasValue && p.StorageType == StorageType.Integer).ToList();
        string valor = noArquivo == true ? " = 1" : " = 0";
        List<string> lidos = cheios.Select(p => p.Definition.Name + " = " + p.AsInteger()).ToList();
        Conferir(noArquivo == null ? lidos.Count == 0 : lidos.Count == 1 && lidos[0].EndsWith(valor), string.Join(" e ", lidos),
            noArquivo == null ? "nada" : string.Join(" ou ", nomes.Select(nome => nome + valor)), "LoadBearing da " + medida);
    }
}
