using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;

// A chamada da leitura e os casos de laje, viga, forro, vaga e parede empilhada.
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

    /// <summary>O que a leitura devolveu. Os tipos dela são internos do add-in: os nomes das propriedades só aparecem aqui.
    /// </summary>
    private sealed class Leitura
    {
        internal readonly PavimentoLido Pavimento;
        internal readonly IReadOnlyList<RegiaoEmPlanta> Vagas;
        internal readonly IReadOnlyList<string> Pendencias, Avisos;

        internal Leitura(object lida)
        {
            Func<string, object> valor = nome => lida.GetType().GetProperty(nome, Instancia).GetValue(lida, null);
            Pavimento = (PavimentoLido)valor("Pavimento");
            Vagas = (IReadOnlyList<RegiaoEmPlanta>)valor("Vagas");
            Pendencias = (IReadOnlyList<string>)valor("Pendencias");
            Avisos = (IReadOnlyList<string>)valor("Avisos");
        }

        /// <summary>Os prismas do elemento. O id dele está na referência, como em "Parede 10, parte 2".</summary>
        internal IReadOnlyList<Prisma> Do(ElementId id)
        {
            return Pavimento.Elementos.Where(prisma => prisma.Referencia.Split(' ', ',').Contains(id.ToString())).ToList();
        }
    }

    /// <summary>Lê o pavimento, com o mesmo papel em todas as fontes, e põe no recibo tudo o que veio.</summary>
    private static Leitura Ler(Andar andar, PapelDaFonte papel, Action<string> informar = null,
        CancellationToken cancelar = default(CancellationToken))
    {
        MethodInfo listar = _hidro.GetType(Shafts + "FontesDoModelo", true).GetMethod("Ler", Estatico);
        MethodInfo ler = _hidro.GetType(Shafts + "ColetorDoPavimento", true).GetMethod("Ler", Estatico);
        Type fonteEPapel = ler.GetParameters()[0].ParameterType.GetGenericArguments()[0]; // (FonteDoModelo, PapelDaFonte)
        var fontes = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(fonteEPapel));
        foreach (object fonte in (IEnumerable)listar.Invoke(null, new object[] { andar.Planta.Document, andar.Planta }))
            fontes.Add(Activator.CreateInstance(fonteEPapel, fonte, papel));
        var lida = new Leitura(ler.Invoke(null, new object[] { fontes, andar.Nivel, andar.Acima, informar, cancelar }));
        _leituras.Add(new
        {
            nivelMm = Numero(lida.Pavimento.NivelMm), nivelAcimaMm = Numero(lida.Pavimento.NivelAcimaMm),
            prismas = lida.Pavimento.Elementos
                .Select(p => p.Referencia + " (" + p.Categoria + "): " + Caixa.De(new[] { p })).ToList(),
            vagas = lida.Vagas.Count, pendencias = lida.Pendencias, avisos = lida.Avisos
        });
        return lida;
    }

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
        Leitura lida = Ler(andar, PapelDaFonte.ArqEEst);
        Igual(lida.Vagas.Count, 1, "áreas de vaga");
        foreach (RegiaoEmPlanta area in lida.Vagas)
            MesmaCaixa(Caixa.De(area.Contorno, NivelMm, NivelMm),
                new Caixa(0 + 20, 2500 - 20, 0 + 20, 5000 - 20, NivelMm, NivelMm), "área da vaga, 20 mm para dentro");
        Igual(lida.Pavimento.Elementos.Count, 0, "obstáculos");
        SemNotas(lida);
    }

    private static void ParedeEmpilhada(Document doc)
    {
        Andar andar = CriarAndar(doc);
        var empilhada = Tipo<WallType>(doc, t => t.Kind == WallKind.Stacked);
        if (empilhada == null) throw new SemCenario("o projeto vazio não tem tipo de parede empilhada.");
        var partes = new List<Wall>();
        Montar(doc, delegate
        {
            Wall pai = Parede(doc, "parede empilhada", andar.Nivel, empilhada, 0);
            partes.AddRange(pai.GetStackedWallMemberIds().Select(id => (Wall)doc.GetElement(id)));
            foreach (Wall parte in partes) Anotar("parte da empilhada", parte);
        });
        if (partes.Count < 2) throw new SemCenario("a parede empilhada do projeto vazio tem uma parte só.");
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
    }
}
