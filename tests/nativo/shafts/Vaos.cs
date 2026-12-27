using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.Shafts;

// Os casos de porta e de parede cortina. O projeto vazio não tem família de porta: ela entra como DirectShape da categoria.
internal static partial class Ensaio
{
    private const double TopoDaPortaMm = NivelMm + 2100;

    private static void ParedeComPorta(Document doc)
    {
        Andar andar = CriarAndar(doc);
        Element parede = null, porta = null, semSolido = null;
        Caixa daParede = null;
        Montar(doc, delegate
        {
            parede = ParedeComRasgo(doc, andar.Nivel);
            daParede = Caixa.De(parede); // a posição da espessura é o Revit que diz
            double y0 = daParede.Y0, y1 = daParede.Y1;
            porta = Forma(doc, "porta", BuiltInCategory.OST_Doors,
                new Caixa(2000, 2050, y0, y1, NivelMm, TopoDaPortaMm).Corpo(),
                new Caixa(2850, 2900, y0, y1, NivelMm, TopoDaPortaMm).Corpo(),
                // A guarnição, mais larga que o vão, e a folha aberta: as duas ficam fora da espessura e não contam.
                new Caixa(1940, 2960, y1, y1 + 15, NivelMm, TopoDaPortaMm).Corpo(),
                new Caixa(2050, 2090, y1 + 15, y1 + 815, NivelMm, TopoDaPortaMm).Corpo());
            semSolido = Forma(doc, "porta sem sólido", BuiltInCategory.OST_Doors,
                Line.CreateBound(Pes(3500, y0, NivelMm), Pes(4300, y1, TopoDaPortaMm)));
        });
        Leitura lida = Ler(andar, PapelDaFonte.ArqEEst);
        IReadOnlyList<Prisma> prismas = lida.Do(parede.Id);
        Peca(prismas, CategoriaDoPrisma.ParedeLeve, 3, new Caixa(0, 5000, daParede.Y0, daParede.Y1, NivelMm, AcimaMm),
            "parede, com os dois lados da porta e a verga");
        Peca(prismas.Where(p => p.FundoMm > NivelMm + ToleranciaMm).ToList(), CategoriaDoPrisma.ParedeLeve, 1,
            new Caixa(2000, 2900, daParede.Y0, daParede.Y1, TopoDaPortaMm, AcimaMm), "verga");
        // Um a um: a caixa em volta dos três não mostra o lado que invade o vão, nem o que acaba antes dele.
        foreach (Caixa lado in new[] { new Caixa(0, 2000, daParede.Y0, daParede.Y1, NivelMm, AcimaMm),
            new Caixa(2900, 5000, daParede.Y0, daParede.Y1, NivelMm, AcimaMm) })
            Igual(prismas.Count(p => Caixa.De(new[] { p }).Coincide(lado)), 1, "prismas no lado da porta, " + lado);
        Peca(lida.Do(porta.Id), CategoriaDoPrisma.PortaOuJanela, 1,
            new Caixa(2000, 2900, daParede.Y0, daParede.Y1, NivelMm, TopoDaPortaMm), "vão da porta");
        if (Caixa.De(semSolido) == null) throw new SemCenario("o Revit não dá a caixa da porta feita só de linha.");
        Peca(lida.Do(semSolido.Id), CategoriaDoPrisma.PortaOuJanela, 1,
            new Caixa(3500, 4300, daParede.Y0, daParede.Y1, NivelMm, TopoDaPortaMm), "vão da porta sem sólido");
        SemTextos(lida.Avisos, "avisos");
        // A parede de verdade diz se é estrutural. O DirectShape não diz, e a leitura avisa.
        if (parede is Wall) SemTextos(lida.Pendencias, "pendências");
        else UmTexto(lida.Pendencias, parede.Id.ToString(), "pendências");
    }

    /// <summary>De 5 m por 3 m, com um rasgo de 900 mm por 2100 mm no lugar da porta.</summary>
    private static Element ParedeComRasgo(Document doc, Level nivel)
    {
        CurveLoop perfil = Laco(Pes(0, 0, NivelMm), Pes(2000, 0, NivelMm), Pes(2000, 0, TopoDaPortaMm),
            Pes(2900, 0, TopoDaPortaMm), Pes(2900, 0, NivelMm), Pes(5000, 0, NivelMm), Pes(5000, 0, AcimaMm), Pes(0, 0, AcimaMm));
        var tipo = Tipo<WallType>(doc, t => t.Kind == WallKind.Basic);
        if (tipo == null)
            return Forma(doc, "parede", BuiltInCategory.OST_Walls, Extrudar(XYZ.BasisY, EspessuraDaFormaMm, perfil));
        Wall parede = Wall.Create(doc, perfil.ToList(), tipo.Id, nivel.Id, false);
        Anotar("parede", parede);
        return parede;
    }

    private static void ParedeCortina(Document doc)
    {
        Andar andar = CriarAndar(doc);
        var doVidro = new Caixa(6000, 7500, -10, 10, NivelMm, AcimaMm);
        var daPorta = new Caixa(1000, 1900, -50, 50, NivelMm, TopoDaPortaMm);
        var cortina = Tipo<WallType>(doc, t => t.Kind == WallKind.Curtain);
        Element vidro = null, porta = null;
        Montar(doc, delegate
        {
            if (cortina != null) Parede(doc, "parede cortina", andar.Nivel, cortina, 0);
            else CortinaDoIfc(doc, "parede cortina", Pes(0, 0, NivelMm), Pes(5000, 0, AcimaMm));
            // Em diagonal: a caixa dela, no lugar do corpo que falta, cobriria a sala.
            DarTipo(CortinaDoIfc(doc, "parede cortina de box", Pes(8000, 1000, NivelMm), Pes(11000, 4000, AcimaMm)), "Box de vidro");
            vidro = Forma(doc, "painel", BuiltInCategory.OST_CurtainWallPanels, doVidro.Corpo());
            porta = Forma(doc, "porta", BuiltInCategory.OST_Doors, daPorta.Corpo());
        });
        IReadOnlyList<Element> paredesNoPainel = ParedesNoLugarDosPaineis(doc, andar.Nivel, cortina);

        Leitura lida = Ler(andar, PapelDaFonte.ArqEEst);
        Peca(lida.Do(vidro.Id), CategoriaDoPrisma.PortaOuJanela, 1, doVidro, "painel");
        Peca(lida.Do(porta.Id), CategoriaDoPrisma.PortaOuJanela, 1, daPorta, "porta");
        foreach (Element painel in paredesNoPainel)
            Peca(lida.Do(painel.Id), CategoriaDoPrisma.PortaOuJanela, 1, Caixa.De(painel), "parede no lugar do painel");
        Igual(lida.Pavimento.Elementos.Count(p => p.Categoria != CategoriaDoPrisma.PortaOuJanela), 0, "prismas que não são vão");
        Igual(lida.Pavimento.Apoios.Count, 0, "apoios");
        Igual(lida.Pecas.Count, 0, "peças, sem a parede cortina de box");
        SemNotas(lida);
    }

    /// <summary>Outra parede cortina, com uma parede comum no lugar de cada painel: só a cortina diz que ela não é apoio.
    /// Nenhuma quando o Revit não faz a troca.</summary>
    private static IReadOnlyList<Element> ParedesNoLugarDosPaineis(Document doc, Level nivel, WallType cortina)
    {
        var trocadas = new List<Element>();
        var comum = Tipo<WallType>(doc, t => t.Kind == WallKind.Basic);
        try
        {
            Montar(doc, delegate
            {
                Exigir(cortina != null && comum != null, "O projeto vazio não tem os dois tipos de parede.");
                CurtainGrid grade = Parede(doc, "outra parede cortina", nivel, cortina, 3000).CurtainGrid;
                foreach (Element painel in grade.GetPanelIds().Select(doc.GetElement).ToList())
                {
                    if (painel.Pinned) painel.Pinned = false; // o painel que o tipo da cortina escolhe nasce preso
                    trocadas.Add(grade.ChangePanelType(painel, comum));
                }
                Exigir(trocadas.Count > 0, "A parede cortina nasceu sem painel.");
                foreach (Element trocada in trocadas)
                    Exigir(Anotar("parede no lugar do painel", trocada) != null,
                        "O Revit não dá a caixa da parede no lugar do painel.");
            });
        }
        catch (SemCenario motivo)
        {
            // A cortina, o painel e a porta do caso já estão montados, e valem sem esta.
            SemPasso("a parede no lugar do painel", motivo);
            trocadas.Clear();
        }
        return trocadas;
    }

    /// <summary>A parede cortina como o IFC a traz: a classe diz o que ela é, e o corpo está nos painéis.</summary>
    private static DirectShape CortinaDoIfc(Document doc, string nome, XYZ de, XYZ ate)
    {
        DirectShape pai = Forma(doc, nome, BuiltInCategory.OST_Walls, Line.CreateBound(de, ate));
        Parameter classe = pai.get_Parameter(BuiltInParameter.IFC_EXPORT_ELEMENT_AS);
        classe.Set("IfcCurtainWall");
        Exigir(classe.AsString() == "IfcCurtainWall", "O Revit não gravou a classe IFC.");
        return pai;
    }
}
