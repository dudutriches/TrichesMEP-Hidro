using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;

// A chamada da leitura e os casos de laje, viga, forro, vaga, parede empilhada, dois pavimentos e peças.
internal static partial class Ensaio
{
    /// <summary>O pavimento de ensaio: o nível, o de cima e a planta que diz a fase.</summary>
    private sealed class Andar
    {
        internal Level Nivel, Acima;
        internal ViewPlan Planta;
    }

    private static Andar CriarAndar(Document doc)
    {
        var andar = new Andar { Nivel = CriarNivel(doc, NivelMm), Acima = CriarNivel(doc, AcimaMm) };
        Montar(doc, delegate
        {
            var tipo = Tipo<ViewFamilyType>(doc, t => t.ViewFamily == ViewFamily.FloorPlan);
            Exigir(tipo != null, "O projeto vazio não tem tipo de planta de piso.");
            andar.Planta = ViewPlan.Create(doc, tipo.Id, andar.Nivel.Id);
            // Na última fase, o que o cenário cria está de pé, seja qual for a fase em que o Revit o pôs.
            Parameter fase = andar.Planta.get_Parameter(BuiltInParameter.VIEW_PHASE);
            fase.Set(UltimaFase(doc).Id);
            Exigir(fase.AsElementId() == UltimaFase(doc).Id, "A planta não ficou na última fase.");
        });
        return andar;
    }

    private static Phase UltimaFase(Document doc) { return doc.Phases.Cast<Phase>().Last(); }

    /// <summary>O que a leitura devolveu de um pavimento, com as notas de todos os que ela leu. Os tipos dela são internos do add-in:
    /// os nomes das propriedades só aparecem aqui, em <see cref="LerJuntos"/> e em <see cref="ConferirSessao"/>.</summary>
    private sealed class Leitura
    {
        internal readonly PavimentoLido Pavimento;
        internal readonly IReadOnlyList<RegiaoEmPlanta> Vagas;
        internal readonly IReadOnlyList<PecaLida> Pecas;
        internal readonly IReadOnlyList<string> Paineis, Pendencias, Avisos;
        /// <summary>A leitura de que ele saiu, como o coletor a devolveu.</summary>
        internal readonly object Todos;

        internal Leitura(object lido, object todos)
        {
            Todos = todos;
            Pavimento = (PavimentoLido)Valor(lido, "Pavimento");
            Vagas = (IReadOnlyList<RegiaoEmPlanta>)Valor(lido, "Vagas");
            Pecas = (IReadOnlyList<PecaLida>)Valor(lido, "Pecas");
            Paineis = (IReadOnlyList<string>)Valor(lido, "Paineis");
            Pendencias = (IReadOnlyList<string>)Valor(todos, "Pendencias");
            Avisos = (IReadOnlyList<string>)Valor(todos, "Avisos");
        }

        /// <summary>Cada prisma numa linha, na ordem das referências.</summary>
        internal IReadOnlyList<string> Prismas()
        {
            return Pavimento.Elementos.Select(p => p.Referencia + " (" + p.Categoria + "): " + Caixa.De(new[] { p })).ToList();
        }

        /// <summary>Os prismas do elemento. O id dele está na referência, como em "Parede 10, parte 2".</summary>
        internal IReadOnlyList<Prisma> Do(ElementId id)
        {
            return Pavimento.Elementos.Where(prisma => prisma.Referencia.Split(' ', ',').Contains(id.ToString())).ToList();
        }
    }

    private static object Valor(object lida, string propriedade)
    {
        return lida.GetType().GetProperty(propriedade, Instancia).GetValue(lida, null);
    }

    private static Leitura Ler(Andar andar, PapelDaFonte papel, Action<string> informar = null,
        CancellationToken cancelar = default(CancellationToken))
    {
        return LerJuntos(new[] { andar }, papel, informar, cancelar)[0];
    }

    /// <summary>Lê os pavimentos numa passada, na fase da planta do primeiro e com o mesmo papel em todas as fontes, e põe no recibo
    /// tudo o que veio.</summary>
    private static IReadOnlyList<Leitura> LerJuntos(IReadOnlyList<Andar> andares, PapelDaFonte papel,
        Action<string> informar = null, CancellationToken cancelar = default(CancellationToken))
    {
        object todos = Coletor().Invoke(null,
            new object[] { Fontes(andares[0].Planta, papel), Niveis(andares), informar, cancelar });
        List<Leitura> lidas =
            ((IEnumerable)Valor(todos, "Pavimentos")).Cast<object>().Select(lido => new Leitura(lido, todos)).ToList();
        foreach (Leitura lida in lidas)
            _leituras.Add(new
            {
                nivelMm = Numero(lida.Pavimento.NivelMm), nivelAcimaMm = Numero(lida.Pavimento.NivelAcimaMm),
                prismas = lida.Prismas(), vagas = lida.Vagas.Count,
                pecas = lida.Pecas.Select(peca => peca.Referencia + ": " + Onde(peca)).ToList(), paineis = lida.Paineis,
                pendencias = lida.Pendencias, avisos = lida.Avisos
            });
        return lidas;
    }

    private static MethodInfo Coletor()
    {
        return _hidro.GetType(Shafts + "ColetorDoPavimento", true).GetMethod("Ler", Estatico);
    }

    /// <summary>As fontes na fase da planta, todas com o mesmo papel, na lista que a leitura e a sessão recebem.</summary>
    private static IList Fontes(ViewPlan planta, PapelDaFonte papel)
    {
        MethodInfo listar = _hidro.GetType(Shafts + "FontesDoModelo", true).GetMethod("Ler", Estatico);
        Type fonteEPapel = Coletor().GetParameters()[0].ParameterType.GetGenericArguments()[0]; // (FonteDoModelo, PapelDaFonte)
        var fontes = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(fonteEPapel));
        foreach (object fonte in (IEnumerable)listar.Invoke(null, new object[] { planta.Document, planta }))
            fontes.Add(Activator.CreateInstance(fonteEPapel, fonte, papel));
        return fontes;
    }

    private static List<ValueTuple<Level, Level>> Niveis(IReadOnlyList<Andar> andares)
    {
        return andares.Select(andar => ValueTuple.Create(andar.Nivel, andar.Acima)).ToList();
    }

    private static Caixa Onde(PecaLida peca) { return Caixa.De(peca.Corpo.Contorno, peca.FundoMm, peca.TopoMm); }

    private static void LajesEmDoisNiveis(Document doc)
    {
        Andar andar = CriarAndar(doc);
        double espessuraMm = 0;
        Montar(doc, delegate
        {
            Laje(doc, andar.Acima, 0, Retangulo(0, 0, 4000, 6000, AcimaMm));
            espessuraMm = Laje(doc, andar.Acima, -150, Retangulo(4000, 0, 8000, 6000, AcimaMm));
        });
        PavimentoLido lido = ConferirLajes(andar, espessuraMm, "");
        Perto(lido.NivelMm, NivelMm, "nível");

        BasePoint pontoBase = BasePoint.GetProjectBasePoint(doc);
        double posicaoMm = pontoBase.Position.Z * Medida.MmPorPe, mostradaMm = andar.Nivel.Elevation * Medida.MmPorPe;
        Montar(doc, delegate
        {
            if (pontoBase.Pinned) pontoBase.Pinned = false;
            ElementTransformUtils.MoveElement(doc, pontoBase.Id, Pes(0, 0, 1000));
        });
        double subiuMm = pontoBase.Position.Z * Medida.MmPorPe - posicaoMm;
        double baixouMm = mostradaMm - andar.Nivel.Elevation * Medida.MmPorPe;
        _cenario.Add("ponto base: subiu " + Numero(subiuMm) + ", e a cota que o nível mostra baixou " + Numero(baixouMm));
        // Uma das duas basta: o Revit não documenta o sistema da posição, e a base da cota depende do tipo do nível.
        if (Math.Abs(subiuMm - 1000) > ToleranciaMm && Math.Abs(baixouMm - 1000) > ToleranciaMm)
            throw new SemCenario("o ponto base do projeto não subiu 1 m.");
        ConferirLajes(andar, espessuraMm, ", com o ponto base 1 m acima");
    }

    /// <summary>As alturas contam do nível lido: é a diferença que mostra o nível e a laje em referências diferentes.</summary>
    private static PavimentoLido ConferirLajes(Andar andar, double espessuraMm, string quando)
    {
        const double alturaMm = AcimaMm - NivelMm;
        Leitura lida = Ler(andar, PapelDaFonte.Est);
        PavimentoLido pavimento = lida.Pavimento;
        var alturas = new AlturasDoPavimento(pavimento, AlturasInformadas.Nenhuma);
        Perto(pavimento.NivelAcimaMm - pavimento.NivelMm, alturaMm, "de um nível ao outro" + quando);
        Perto(alturas.FundoDaLaje(new Ponto(2000, 3000, 0)).ValorMm - pavimento.NivelMm, alturaMm - espessuraMm,
            "do nível ao fundo da laje" + quando);
        Perto(alturas.FundoDaLaje(new Ponto(6000, 3000, 0)).ValorMm - pavimento.NivelMm, alturaMm - 150 - espessuraMm,
            "do nível ao fundo da laje rebaixada" + quando);
        SemNotas(lida);
        return pavimento;
    }

    private static void VigaInclinada(Document doc)
    {
        Andar andar = CriarAndar(doc);
        Element viga = null;
        Montar(doc, delegate { viga = Viga(doc, 14350, 14650); });
        Leitura lida = Ler(andar, PapelDaFonte.Est);
        // Do fundo da ponta baixa ao topo da alta, que é o fundo dela mais os 200 mm de altura.
        Peca(lida.Pavimento.VigasDoTeto, CategoriaDoPrisma.Viga, 1, new Caixa(0, 6000, 0, 200, 14350, 14650 + 200), "viga");
        UmTexto(lida.Avisos, viga.Id.ToString(), "avisos");
        SemTextos(lida.Pendencias, "pendências");
    }

    private static void FuroNaLaje(Document doc)
    {
        Andar andar = CriarAndar(doc);
        double espessuraMm = 0;
        Montar(doc, delegate
        {
            espessuraMm = Laje(doc, andar.Acima, 0, Retangulo(0, 0, 8000, 6000, AcimaMm),
                Retangulo(3000, 2000, 4000, 3000, AcimaMm));
        });
        Leitura lida = Ler(andar, PapelDaFonte.Est);
        double fundoMm = AcimaMm - espessuraMm;
        Peca(lida.Pavimento.LajesDoTeto, CategoriaDoPrisma.Laje, 1, new Caixa(0, 8000, 0, 6000, fundoMm, AcimaMm), "laje");
        RegiaoEmPlanta laje = lida.Pavimento.LajesDoTeto[0].Regiao;
        Igual(laje.Furos.Count, 1, "furos");
        foreach (IReadOnlyList<Ponto> furo in laje.Furos)
            MesmaCaixa(Caixa.De(furo, fundoMm, AcimaMm), new Caixa(3000, 4000, 2000, 3000, fundoMm, AcimaMm), "furo");
        Igual(laje.Contem(new Ponto(3500, 2500, 0)), false, "a laje cobre o meio do furo");
        Igual(laje.Contem(new Ponto(2990, 2500, 0)), true, "a laje cobre 10 mm ao lado do furo");
        SemNotas(lida);
    }

    private static void LajeComArco(Document doc)
    {
        const double raioMm = 3000, flechaDaRegraMm = 5;
        Andar andar = CriarAndar(doc);
        double meioMm = raioMm * Math.Sqrt(0.5);
        XYZ centro = Pes(0, 0, AcimaMm), inicio = Pes(raioMm, 0, AcimaMm), fim = Pes(0, raioMm, AcimaMm);
        CurveLoop quartoDeCirculo = CurveLoop.Create(new Curve[]
        {
            Line.CreateBound(centro, inicio), Arc.Create(inicio, fim, Pes(meioMm, meioMm, AcimaMm)), Line.CreateBound(fim, centro)
        });
        Montar(doc, delegate { Laje(doc, andar.Acima, 0, quartoDeCirculo); });
        Leitura lida = Ler(andar, PapelDaFonte.Est);
        Igual(lida.Pavimento.LajesDoTeto.Count, 1, "lajes");
        RegiaoEmPlanta laje = lida.Pavimento.LajesDoTeto[0].Regiao;

        Func<Ponto, double> doCentroMm = p => Math.Sqrt(p.X * p.X + p.Y * p.Y);
        List<Ponto> noArco = laje.Contorno.Where(p => doCentroMm(p) > ToleranciaMm).ToList();
        Perto(noArco.Min(doCentroMm), raioMm, "raio do vértice mais perto do centro");
        Perto(noArco.Max(doCentroMm), raioMm, "raio do vértice mais longe do centro");
        // Corda por corda, menos os dois lados retos, que saem do centro.
        double flechaMm = laje.Contorno.Select((de, i) => new { de, ate = laje.Contorno[(i + 1) % laje.Contorno.Count] })
            .Where(lado => noArco.Contains(lado.de) && noArco.Contains(lado.ate))
            .Max(lado => raioMm - doCentroMm(new Ponto((lado.de.X + lado.ate.X) / 2, (lado.de.Y + lado.ate.Y) / 2, 0)));
        Entre(flechaMm, 0, flechaDaRegraMm + ToleranciaMm, "flecha da corda mais funda");
        // O que falta entre a corda e o arco é até dois terços da flecha, no comprimento todo.
        double arcoMm = Math.PI * raioMm / 2, inteiraMm2 = arcoMm * raioMm / 2;
        Entre(AreaMm2(laje.Contorno), inteiraMm2 - arcoMm * (flechaDaRegraMm + ToleranciaMm) * 2 / 3,
            inteiraMm2 + arcoMm * ToleranciaMm, "área, em mm²");
        double porDentro = (raioMm - 10) / raioMm, porFora = (raioMm + 10) / raioMm;
        Igual(laje.Contem(new Ponto(meioMm * porDentro, meioMm * porDentro, 0)), true, "a laje cobre 10 mm para dentro do arco");
        Igual(laje.Contem(new Ponto(meioMm * porFora, meioMm * porFora, 0)), false, "a laje cobre 10 mm para fora do arco");
        SemNotas(lida);
    }

    private static double AreaMm2(IReadOnlyList<Ponto> contorno)
    {
        return Math.Abs(contorno.Select((de, i) => new { de, ate = contorno[(i + 1) % contorno.Count] })
            .Sum(lado => lado.de.X * lado.ate.Y - lado.ate.X * lado.de.Y)) / 2;
    }

    private static void ForroParcial(Document doc)
    {
        Andar andar = CriarAndar(doc);
        Caixa forro = null;
        Montar(doc, delegate
        {
            Laje(doc, andar.Acima, 0, Retangulo(0, 0, 8000, 6000, AcimaMm));
            forro = Forro(doc, andar.Nivel, Tipo<CeilingType>(doc, t => t.GetCompoundStructure() != null) ??
                Tipo<CeilingType>(doc, t => true));
        });
        // O forro é da ARQ, e a laje, da EST. O sem espessura entra com 50 mm.
        var alturas = new AlturasDoPavimento(Ler(andar, PapelDaFonte.ArqEEst).Pavimento, AlturasInformadas.Nenhuma);
        Perto(alturas.TopoDoForro(new Ponto(2000, 3000, 0)).ValorMm, Math.Max(forro.Z1, forro.Z0 + 50), "topo do forro");
        Igual(alturas.TopoDoForro(new Ponto(6000, 3000, 0)).Origem, OrigemDaMedida.Ausente, "forro na outra metade");
        Igual(alturas.FaltaPeDireito, true, "pede o pé-direito");
    }

    private static void ForroSemEspessura(Document doc)
    {
        Andar andar = CriarAndar(doc);
        var basico = Tipo<CeilingType>(doc, t => t.GetCompoundStructure() == null);
        if (basico == null) throw new SemCenario("o projeto vazio não tem tipo de forro básico.");
        Caixa caixa = null;
        Montar(doc, delegate { caixa = Forro(doc, andar.Nivel, basico); });
        if (caixa.Z1 - caixa.Z0 > ToleranciaMm) throw new SemCenario("o forro básico do projeto vazio tem espessura.");
        Leitura lida = Ler(andar, PapelDaFonte.ArqEEst);
        double fundoMm = NivelMm + AlturaDoForroMm;
        Peca(lida.Pavimento.Elementos, CategoriaDoPrisma.Forro, 1, new Caixa(0, 4000, 0, 6000, fundoMm, fundoMm + 50), "forro");
        SemNotas(lida);
    }

    private static void Vaga(Document doc)
    {
        Andar andar = CriarAndar(doc);
        // As três faixas pintadas de uma vaga de 2,50 m por 5,00 m.
        Montar(doc, delegate
        {
            Forma(doc, "vaga", BuiltInCategory.OST_Parking, new Caixa(0, 100, 0, 5000, NivelMm, NivelMm + 10).Corpo(),
                new Caixa(2400, 2500, 0, 5000, NivelMm, NivelMm + 10).Corpo(),
                new Caixa(100, 2400, 4900, 5000, NivelMm, NivelMm + 10).Corpo());
        });
        UmaVaga(Ler(andar, PapelDaFonte.ArqEEst));
    }

    /// <summary>Uma vaga só, de 2,50 m por 5,00 m a partir da origem, sem obstáculo e sem nota.</summary>
    private static void UmaVaga(Leitura lida)
    {
        Igual(lida.Vagas.Count, 1, "áreas de vaga");
        foreach (RegiaoEmPlanta area in lida.Vagas)
            MesmaCaixa(Caixa.De(area.Contorno, NivelMm, NivelMm),
                new Caixa(0 + 20, 2500 - 20, 0 + 20, 5000 - 20, NivelMm, NivelMm), "área da vaga, 20 mm para dentro");
        Igual(lida.Pavimento.Elementos.Count, 0, "obstáculos");
        SemNotas(lida);
    }

    private static void ParedeEmpilhada(Document doc)
    {
        if (ConferirEmpilhada(doc)) return;
        // No projeto métrico vazio, o único tipo pode ter só uma parte.
        string modelo = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            @"Autodesk\RVT 2023\Templates\Default_M_ENU.rte");
        if (!File.Exists(modelo)) throw new SemCenario("faltam uma parede com duas partes e o template Default_M_ENU.rte.");
        Document temporario = null;
        Preparar(delegate { temporario = _app.Application.NewProjectDocument(modelo); });
        NumProjeto(temporario, fonte =>
        {
            _cenario.Add("projeto de ensaio criado com Default_M_ENU.rte");
            if (!ConferirEmpilhada(fonte)) throw new SemCenario("nenhum tipo produziu uma parede com duas ou mais partes.");
        });
    }

    private static bool ConferirEmpilhada(Document doc)
    {
        Andar andar = CriarAndar(doc);
        List<WallType> tipos;
        using (var busca = new FilteredElementCollector(doc))
            tipos = busca.OfClass(typeof(WallType)).Cast<WallType>().Where(t => t.Kind == WallKind.Stacked).ToList();
        List<Wall> partes = null;
        foreach (WallType tipo in tipos)
        {
            try
            {
                Montar(doc, delegate
                {
                    Wall pai = Parede(doc, "parede empilhada " + tipo.Name, andar.Nivel, tipo, 0);
                    var ids = pai.GetStackedWallMemberIds();
                    if (ids.Count < 2) throw new SemCenario("menos de duas partes");
                    partes = ids.Select(id => (Wall)doc.GetElement(id)).ToList();
                });
                break;
            }
            catch (SemCenario motivo)
            {
                partes = null;
                _cenario.Add(tipo.Name + ", tentativa desfeita: " + motivo.Message);
            }
        }
        if (partes == null) return false;
        foreach (Wall parte in partes) Anotar("parte da empilhada", parte);
        Leitura lida = Ler(andar, PapelDaFonte.ArqEEst);
        foreach (Wall parte in partes)
        {
            IReadOnlyList<Prisma> prismas = lida.Do(parte.Id);
            Igual(prismas.Count, 1, "prismas da parte " + parte.Id);
            foreach (Prisma prisma in prismas)
                Perto(prisma.Regiao.Contorno.Max(p => p.Y) - prisma.Regiao.Contorno.Min(p => p.Y),
                    parte.Width * Medida.MmPorPe, "espessura da parte " + parte.Id);
        }
        Igual(lida.Pavimento.Elementos.Count, partes.Count, "prismas ao todo, sem nenhum do pai");
        Perto(lida.Pavimento.Elementos.Min(p => p.FundoMm), NivelMm, "pé da parede");
        Perto(lida.Pavimento.Elementos.Max(p => p.TopoMm), AcimaMm, "topo da parede");
        SemNotas(lida);
        return true;
    }

    private static void DoisPavimentos(Document doc)
    {
        Andar deBaixo = CriarAndar(doc);
        var deCima = new Andar { Nivel = deBaixo.Acima, Acima = CriarNivel(doc, AcimaMm + 3000), Planta = deBaixo.Planta };
        Andar[] andares = { deCima, deBaixo };
        double[] niveisMm = { AcimaMm, NivelMm }, espessurasMm = { 200, 150 };
        Caixa[] lavatorios = niveisMm.Select(mm => new Caixa(3000, 3500, 1000, 1400, mm + 800, mm + 950)).ToArray();
        var paredes = new List<ElementId>();
        ElementId janela = null;
        Montar(doc, delegate
        {
            // Os dois leem de 600 mm abaixo a 600 mm acima do nível entre eles. Cada viga para a 10 mm de um desses limites.
            Action<string, double, double> viga = (nome, fundoMm, topoMm) => Forma(doc, nome,
                BuiltInCategory.OST_StructuralFraming, new Caixa(0, 6000, 0, 200, fundoMm, topoMm).Corpo());
            viga("viga só do de baixo", 14000, AcimaMm - 610);
            viga("viga dos dois, pelo topo", 14000, AcimaMm - 590);
            viga("viga dos dois, pelo fundo", AcimaMm + 590, 16000);
            viga("viga só do de cima", AcimaMm + 610, 16000);
            for (int i = 0; i < andares.Length; i++)
            {
                double nivelMm = niveisMm[i];
                Forma(doc, "vaga", BuiltInCategory.OST_Parking,
                    new Caixa(0, 2500, 1000, 6000, nivelMm, nivelMm + 10).Corpo());
                paredes.Add(Forma(doc, "parede", BuiltInCategory.OST_Walls,
                    new Caixa(0, 5000, 7000, 7000 + espessurasMm[i], nivelMm + 700, nivelMm + 2000).Corpo()).Id);
                ComTipo(doc, "Lavatório " + (i + 1), BuiltInCategory.OST_PlumbingFixtures, lavatorios[i]);
            }
            // Do alto de uma parede ao pé da outra: em cada pavimento, o vão tem a espessura da parede dele.
            janela = Forma(doc, "janela dos dois", BuiltInCategory.OST_Windows,
                new Caixa(1000, 2000, 7000, 7150, 13500, 16000).Corpo()).Id;
        });
        IReadOnlyList<Leitura> lidas = LerJuntos(andares, PapelDaFonte.ArqEEst);
        Igual(lidas.Count, andares.Length, "pavimentos");
        for (int i = 0; i < andares.Length; i++)
        {
            string onde = ", do pavimento " + (i + 1);
            Igual(lidas[i].Pavimento.Elementos.Count(p => p.Categoria == CategoriaDoPrisma.Viga), 3, "vigas" + onde);
            Igual(lidas[i].Vagas.Count, 1, "áreas de vaga" + onde);
            Igual(lidas[i].Pecas.Count, 1, "peças" + onde);
            foreach (PecaLida peca in lidas[i].Pecas) MesmaCaixa(Onde(peca), lavatorios[i], peca.Referencia + onde);
            Peca(lidas[i].Do(janela), CategoriaDoPrisma.PortaOuJanela, 1,
                new Caixa(1000, 2000, 7000, 7000 + espessurasMm[i], 13500, 16000), "vão da janela, na parede" + onde);
            Igual(string.Join("; ", lidas[i].Prismas()), string.Join("; ", Ler(andares[i], PapelDaFonte.ArqEEst).Prismas()),
                "prismas, comparados com os de cada um lido sozinho" + onde);
        }
        UmaNota(lidas[0].Pendencias, ParedesCaladas, paredes, "pendências");
        SemTextos(lidas[0].Avisos, "avisos");
        ConferirSessao(andares, lidas, paredes[1]);
    }

    /// <summary>A sessão com esta leitura guardada: primeiro, com o de cima analisado e o outro em "De baixo"; depois, só com o outro.
    /// </summary>
    private static void ConferirSessao(IReadOnlyList<Andar> andares, IReadOnlyList<Leitura> lidas, ElementId paredeDeBaixo)
    {
        Andar deCima = andares[0], deBaixo = andares[1];
        Type classe = _hidro.GetType(Shafts + "LeituraDaSessao", true);
        MethodInfo para = classe.GetMethod("Para", Instancia);
        object comOsDois = ValueTuple.Create(deCima.Nivel, deCima.Acima, deBaixo.Nivel);
        object soComODeBaixo = ValueTuple.Create(deBaixo.Nivel, deBaixo.Acima, (Level)null);
        Func<object, string, object> pavimento = (de, qual) => Valor(Valor(de, qual), "Pavimento");

        object sessao = Activator.CreateInstance(classe, Instancia, null, new[]
            { comOsDois, Niveis(andares), Fontes(deCima.Planta, PapelDaFonte.ArqEEst), lidas[0].Todos }, null);
        Igual(ReferenceEquals(pavimento(sessao, "DoAnalisado"), lidas[0].Pavimento), true, "o analisado da sessão é o de cima");
        Igual(ReferenceEquals(pavimento(sessao, "DoAbaixo"), lidas[1].Pavimento), true, "o de baixo da sessão é o outro");
        Igual(ReferenceEquals(para.Invoke(sessao, new[] { comOsDois }), sessao), true, "a mesma sessão, com os mesmos níveis");

        object outra = para.Invoke(sessao, new[] { soComODeBaixo });
        Igual(ReferenceEquals(pavimento(outra, "DoAnalisado"), lidas[1].Pavimento), true, "só com o de baixo, ele é o analisado");
        Igual(Valor(outra, "DoAbaixo") == null, true, "só com o de baixo, não há outro embaixo dele");
        UmaNota((IReadOnlyList<string>)Valor(outra, "Pendencias"), ParedesCaladas, new[] { paredeDeBaixo },
            "pendências, só com o de baixo");
    }

    private static void PecasPeloNome(Document doc)
    {
        Andar andar = CriarAndar(doc);
        var pecas = new Dictionary<TipoDePeca, Caixa>
        {
            { TipoDePeca.Lavatorio, new Caixa(0, 500, 0, 400, NivelMm + 800, NivelMm + 950) },
            { TipoDePeca.Tanque, new Caixa(1000, 1600, 0, 500, NivelMm + 200, NivelMm + 900) },
            { TipoDePeca.Box, new Caixa(2000, 2800, 0, 10, NivelMm, NivelMm + 1900) }
        };
        ElementId painel = null, suporte = null;
        Montar(doc, delegate
        {
            ComTipo(doc, "Lavatório", BuiltInCategory.OST_PlumbingFixtures, pecas[TipoDePeca.Lavatorio]);
            ComTipo(doc, "Tanque", BuiltInCategory.OST_GenericModel, pecas[TipoDePeca.Tanque]);
            ComTipo(doc, "Porta de box", BuiltInCategory.OST_Doors, pecas[TipoDePeca.Box]);
            var outra = new Caixa(4000, 5000, 0, 10, NivelMm, NivelMm + 1900);
            painel = ComTipo(doc, "Painel de vidro", BuiltInCategory.OST_CurtainWallPanels, outra);
            suporte = ComTipo(doc, "Suporte", BuiltInCategory.OST_GenericModel, outra);
            ComTipo(doc, "Cadeira", BuiltInCategory.OST_Furniture, outra);
            ComTipo(doc, "Porta", BuiltInCategory.OST_Doors, outra);
        });
        Leitura lida = Ler(andar, PapelDaFonte.ArqEEst);
        Igual(lida.Pecas.Count, pecas.Count, "peças ao todo, sem o suporte nem a cadeira");
        foreach (PecaLida peca in lida.Pecas) MesmaCaixa(Onde(peca), pecas[peca.Tipo], peca.Referencia);
        Igual(lida.Pavimento.Elementos.Count, 2, "prismas ao todo, do painel e da porta comum, sem nenhum de peça");
        Igual(string.Join("; ", lida.Paineis), string.Join("; ", lida.Do(painel).Select(p => p.Referencia)), "painéis");
        UmaNota(lida.Avisos, "não lê modelo genérico", new[] { suporte }, "avisos");
        SemTextos(lida.Pendencias, "pendências");
        Igual(Ler(andar, PapelDaFonte.Est).Pecas.Count, 0, "peças do mesmo andar, em EST");
    }

    private static ElementId ComTipo(Document doc, string tipo, BuiltInCategory categoria, Caixa onde)
    {
        DirectShape forma = Forma(doc, tipo, categoria, onde.Corpo());
        DarTipo(forma, tipo);
        return forma.Id;
    }

    /// <summary>Sem família nem IFC, é o nome do tipo que diz que peça a forma é.</summary>
    private static void DarTipo(DirectShape forma, string nome)
    {
        forma.SetTypeId(DirectShapeType.Create(forma.Document, nome, forma.Category.Id).Id);
    }
}
