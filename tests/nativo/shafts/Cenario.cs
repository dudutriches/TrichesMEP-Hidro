using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;

// As peças que os casos montam. Sem o tipo no projeto vazio, entra um DirectShape da mesma categoria. A leitura trata os dois do
// mesmo jeito, menos num ponto, que está no LEIA-ME.md. O recibo diz qual dos dois entrou.
internal static partial class Ensaio
{
    private const double AlturaDoForroMm = 2550, EspessuraDaFormaMm = 150;

    /// <summary>De onde até onde uma peça vai, nos eixos do projeto e em milímetros. O cenário é montado com ela, e a leitura tem
    /// de devolver a mesma.</summary>
    private sealed class Caixa
    {
        internal readonly double X0, X1, Y0, Y1, Z0, Z1;

        internal Caixa(double x0, double x1, double y0, double y1, double z0, double z1)
        {
            X0 = x0; X1 = x1; Y0 = y0; Y1 = y1; Z0 = z0; Z1 = z1;
        }

        internal static Caixa De(IEnumerable<Ponto> contorno, double fundoMm, double topoMm)
        {
            List<Ponto> pontos = contorno.ToList();
            return new Caixa(pontos.Min(p => p.X), pontos.Max(p => p.X), pontos.Min(p => p.Y), pontos.Max(p => p.Y),
                fundoMm, topoMm);
        }

        /// <summary>Em volta de todos, que são um ou mais.</summary>
        internal static Caixa De(IReadOnlyList<Prisma> prismas)
        {
            return De(prismas.SelectMany(p => p.Regiao.Contorno), prismas.Min(p => p.FundoMm), prismas.Max(p => p.TopoMm));
        }

        /// <summary>A que o próprio Revit dá ao elemento. Nula quando ele não a conhece.</summary>
        internal static Caixa De(Element elemento)
        {
            using (BoundingBoxXYZ caixa = elemento.get_BoundingBox(null))
            {
                if (caixa == null) return null;
                XYZ de = caixa.Min * Medida.MmPorPe, ate = caixa.Max * Medida.MmPorPe;
                return new Caixa(de.X, ate.X, de.Y, ate.Y, de.Z, ate.Z);
            }
        }

        internal bool Coincide(Caixa outra)
        {
            return Lados().Zip(outra.Lados(), (a, b) => Math.Abs(a - b)).All(foraMm => foraMm <= ToleranciaMm);
        }

        internal Solid Corpo() { return Extrudar(XYZ.BasisZ, Z1 - Z0, Retangulo(X0, Y0, X1, Y1, Z0)); }

        public override string ToString()
        {
            return "x " + Numero(X0) + " a " + Numero(X1) + ", y " + Numero(Y0) + " a " + Numero(Y1) + ", z " + Numero(Z0) +
                " a " + Numero(Z1);
        }

        private double[] Lados() { return new[] { X0, X1, Y0, Y1, Z0, Z1 }; }
    }

    /// <summary>Põe a peça no recibo com a categoria e a caixa que o Revit dá a ela, para separar o cenário errado da leitura
    /// errada.</summary>
    private static Caixa Anotar(string nome, Element elemento)
    {
        // Sem transação aberta, como no vínculo, não há o que refazer.
        if (elemento.Document.IsModifiable) elemento.Document.Regenerate();
        Caixa caixa = Caixa.De(elemento);
        _cenario.Add(nome + ": " + elemento.GetType().Name + " " + elemento.Id + ", " +
            (BuiltInCategory)elemento.Category.Id.IntegerValue + ", " + (caixa == null ? "sem caixa" : caixa.ToString()));
        return caixa;
    }

    private static DirectShape Forma(Document doc, string nome, BuiltInCategory categoria, params GeometryObject[] corpo)
    {
        DirectShape forma = DirectShape.CreateElement(doc, new ElementId(categoria));
        forma.SetShape(corpo);
        Anotar(nome, forma);
        return forma;
    }

    /// <summary>Uma laje estrutural, com o contorno na cota do nível e o topo a <paramref name="desnivelMm"/> dele.</summary>
    /// <returns>A espessura, em milímetros.</returns>
    private static double Laje(Document doc, Level nivel, double desnivelMm, params CurveLoop[] contornos)
    {
        var tipo = Tipo<FloorType>(doc, t => !t.IsFoundationSlab);
        if (tipo == null)
        {
            Placa(doc, "laje", BuiltInCategory.OST_Floors, desnivelMm - EspessuraDaFormaMm, contornos);
            return EspessuraDaFormaMm;
        }
        Floor laje = Floor.Create(doc, contornos, tipo.Id, nivel.Id, true, null, 0);
        Gravar(laje, BuiltInParameter.FLOOR_HEIGHTABOVELEVEL_PARAM, desnivelMm);
        Anotar("laje", laje);
        return laje.get_Parameter(BuiltInParameter.FLOOR_ATTR_THICKNESS_PARAM).AsDouble() * Medida.MmPorPe;
    }

    /// <summary>Um forro de 4 m por 6 m, na altura de ensaio.</summary>
    private static Caixa Forro(Document doc, Level nivel, CeilingType tipo)
    {
        CurveLoop contorno = Retangulo(0, 0, 4000, 6000, NivelMm);
        if (tipo == null) return Caixa.De(Placa(doc, "forro", BuiltInCategory.OST_Ceilings, AlturaDoForroMm, contorno));
        Ceiling forro = Ceiling.Create(doc, new[] { contorno }, tipo.Id, nivel.Id);
        Gravar(forro, BuiltInParameter.CEILING_HEIGHTABOVELEVEL_PARAM, AlturaDoForroMm);
        Caixa caixa = Anotar("forro", forro);
        Exigir(caixa != null, "O Revit não dá a caixa do forro.");
        return caixa;
    }

    private static DirectShape Placa(Document doc, string nome, BuiltInCategory categoria, double fundoAcimaDoContornoMm,
        params CurveLoop[] contornos)
    {
        Transform subir = Transform.CreateTranslation(Pes(0, 0, fundoAcimaDoContornoMm));
        return Forma(doc, nome, categoria, Extrudar(XYZ.BasisZ, EspessuraDaFormaMm,
            contornos.Select(contorno => CurveLoop.CreateViaTransform(contorno, subir)).ToArray()));
    }

    /// <summary>Uma parede reta de 5 m por 3 m, ao longo de X.</summary>
    private static Wall Parede(Document doc, string nome, Level nivel, WallType tipo, double yMm)
    {
        Line eixo = Line.CreateBound(Pes(0, yMm, NivelMm), Pes(5000, yMm, NivelMm));
        Wall parede = Wall.Create(doc, eixo, tipo.Id, nivel.Id, (AcimaMm - NivelMm) / Medida.MmPorPe, 0, false, false);
        Anotar(nome, parede);
        return parede;
    }

    /// <summary>Uma viga de 6 m em X e 200 mm em Y, com 200 mm de altura. O fundo vai de uma cota à outra.</summary>
    private static DirectShape Viga(Document doc, double fundoNoInicioMm, double fundoNoFimMm)
    {
        return Forma(doc, "viga", BuiltInCategory.OST_StructuralFraming, Extrudar(XYZ.BasisY, 200, Laco(
            Pes(0, 0, fundoNoInicioMm), Pes(6000, 0, fundoNoFimMm),
            Pes(6000, 0, fundoNoFimMm + 200), Pes(0, 0, fundoNoInicioMm + 200))));
    }

    private static void Gravar(Element elemento, BuiltInParameter parametro, double valorMm)
    {
        Parameter alvo = elemento.get_Parameter(parametro);
        alvo.Set(valorMm / Medida.MmPorPe);
        Exigir(Math.Abs(alvo.AsDouble() * Medida.MmPorPe - valorMm) <= ToleranciaMm, "O Revit não gravou " + parametro + ".");
    }

    private static CurveLoop Retangulo(double x0, double y0, double x1, double y1, double z)
    {
        return Laco(Pes(x0, y0, z), Pes(x1, y0, z), Pes(x1, y1, z), Pes(x0, y1, z));
    }

    private static CurveLoop Laco(params XYZ[] pontos)
    {
        return CurveLoop.Create(pontos.Select((ponto, i) =>
            (Curve)Line.CreateBound(ponto, pontos[(i + 1) % pontos.Length])).ToList());
    }

    private static Solid Extrudar(XYZ direcao, double alturaMm, params CurveLoop[] contornos)
    {
        return GeometryCreationUtilities.CreateExtrusionGeometry(contornos, direcao, alturaMm / Medida.MmPorPe);
    }
}
