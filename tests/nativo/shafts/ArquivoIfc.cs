using System.Collections.Generic;
using System.Globalization;
using System.Linq;

// O IFC que a sonda escreve. Nada aqui chama o Revit: SondaDeShaftsTests confere o texto sem ele.
internal static partial class Ensaio
{
    /// <summary>Um IFC 2x3 em milímetros, com um pavimento no nível de ensaio. Cada peça é uma caixa.</summary>
    private sealed class ArquivoIfc
    {
        private const string Cabecalho = "ISO-10303-21;\r\nHEADER;\r\n" +
            "FILE_DESCRIPTION(('ViewDefinition [CoordinationView]'),'2;1');\r\n" +
            "FILE_NAME('ensaio.ifc','2026-01-01T00:00:00',(''),(''),'','','');\r\n" +
            "FILE_SCHEMA(('IFC2X3'));\r\nENDSEC;\r\nDATA;\r\n";

        private readonly List<string> _linhas = new List<string>(), _pecas = new List<string>();
        private readonly string _dono, _origem, _centro, _paraCima, _contexto, _lugarDoPavimento, _pavimento;

        internal ArquivoIfc()
        {
            string empresa = Linha("IFCORGANIZATION($,'Ensaio',$,$,$)"), pessoa = Linha("IFCPERSON($,'Ensaio',$,$,$,$,$,$)");
            string autor = Linha("IFCPERSONANDORGANIZATION(" + pessoa + "," + empresa + ",$)");
            string programa = Linha("IFCAPPLICATION(" + empresa + ",'1','Sonda do Analisar Shafts','Sonda')");
            _dono = Linha("IFCOWNERHISTORY(" + autor + "," + programa + ",$,.ADDED.,$,$,$,0)");
            _origem = Eixos(0, 0, 0);
            _centro = Linha("IFCAXIS2PLACEMENT2D(" + Linha("IFCCARTESIANPOINT((0.,0.))") + ",$)");
            _paraCima = Linha("IFCDIRECTION((0.,0.,1.))");
            _contexto = Linha("IFCGEOMETRICREPRESENTATIONCONTEXT($,'Model',3,1.E-05," + _origem + ",$)");
            string unidades = Linha("IFCUNITASSIGNMENT((" + string.Join(",", new[] { ".LENGTHUNIT.,.MILLI.,.METRE.",
                ".AREAUNIT.,$,.SQUARE_METRE.", ".VOLUMEUNIT.,$,.CUBIC_METRE.", ".PLANEANGLEUNIT.,$,.RADIAN." }
                .Select(unidade => Linha("IFCSIUNIT(*," + unidade + ")"))) + "))");
            string projeto = Raiz("IFCPROJECT", "'Ensaio',$,$,$,$,(" + _contexto + ")," + unidades);
            string lugarDoTerreno = Lugar("$", 0, 0, 0), lugarDoPredio = Lugar(lugarDoTerreno, 0, 0, 0);
            _lugarDoPavimento = Lugar(lugarDoPredio, 0, 0, NivelMm);
            string terreno = Raiz("IFCSITE", "'Terreno',$,$," + lugarDoTerreno + ",$,$,.ELEMENT.,$,$,$,$,$");
            string predio = Raiz("IFCBUILDING", "'Predio',$,$," + lugarDoPredio + ",$,$,.ELEMENT.,$,$,$");
            _pavimento = Raiz("IFCBUILDINGSTOREY", "'Pavimento',$,$," + _lugarDoPavimento + ",$,$,.ELEMENT.," + Real(NivelMm));
            Raiz("IFCRELAGGREGATES", "$,$," + projeto + ",(" + terreno + ")");
            Raiz("IFCRELAGGREGATES", "$,$," + terreno + ",(" + predio + ")");
            Raiz("IFCRELAGGREGATES", "$,$," + predio + ",(" + _pavimento + ")");
        }

        /// <param name="predefinido">O <c>PredefinedType</c>; nulo na classe que não o tem no IFC 2x3.</param>
        /// <returns>A referência da peça no arquivo, como todos os métodos que criam uma linha.</returns>
        internal string Peca(string classe, string nome, Caixa onde, string predefinido = null)
        {
            _pecas.Add(Produto(classe, nome, onde, predefinido));
            return _pecas.Last();
        }

        /// <summary>Uma parte de outra peça. Também não fica no pavimento: quem a traz é a peça.</summary>
        internal string Parte(string nome, params Caixa[] partes)
        {
            return Produto("IFCBUILDINGELEMENTPART", nome, partes, null);
        }

        /// <summary>Uma peça sem corpo próprio, só com o das partes.</summary>
        internal void EmPartes(string classe, string nome, IEnumerable<string> partes)
        {
            _pecas.Add(Raiz(classe, "'" + nome + "',$,$," + Lugar(_lugarDoPavimento, 0, 0, 0) + ",$,$"));
            Raiz("IFCRELAGGREGATES", "$,$," + _pecas.Last() + ",(" + string.Join(",", partes) + ")");
        }

        /// <summary>Um furo na peça. O vazio não fica no pavimento: quem o traz é ela.</summary>
        internal void Furar(string peca, string nome, Caixa onde)
        {
            Raiz("IFCRELVOIDSELEMENT", "$,$," + peca + "," + Produto("IFCOPENINGELEMENT", nome, onde, null));
        }

        internal string LoadBearing(string conjunto, bool valor)
        {
            string propriedade = Linha("IFCPROPERTYSINGLEVALUE('LoadBearing',$,IFCBOOLEAN(" + (valor ? ".T." : ".F.") + "),$)");
            return Raiz("IFCPROPERTYSET", "'" + conjunto + "',$,(" + propriedade + ")");
        }

        internal void DeclararNaInstancia(string peca, string conjunto)
        {
            Raiz("IFCRELDEFINESBYPROPERTIES", "$,$,(" + peca + ")," + conjunto);
        }

        internal void DeclararNoTipo(string peca, string classeDoTipo, string nome, string predefinido, string conjunto)
        {
            string tipo = Raiz(classeDoTipo, "'" + nome + "',$,$,(" + conjunto + "),$,$,$,." + predefinido + ".");
            Raiz("IFCRELDEFINESBYTYPE", "$,$,(" + peca + ")," + tipo);
        }

        internal string Texto()
        {
            Raiz("IFCRELCONTAINEDINSPATIALSTRUCTURE", "$,$,(" + string.Join(",", _pecas) + ")," + _pavimento);
            return Cabecalho + string.Concat(_linhas) + "ENDSEC;\r\nEND-ISO-10303-21;\r\n";
        }

        private string Produto(string classe, string nome, Caixa onde, string predefinido)
        {
            return Produto(classe, nome, new[] { onde }, predefinido);
        }

        private string Produto(string classe, string nome, Caixa[] partes, string predefinido)
        {
            string lugar = Lugar(_lugarDoPavimento, 0, 0, 0);
            string solidos = string.Join(",", partes.Select(Solido));
            string corpo = Linha("IFCSHAPEREPRESENTATION(" + _contexto + ",'Body','SweptSolid',(" + solidos + "))");
            return Raiz(classe, "'" + nome + "',$,$," + lugar + "," + Linha("IFCPRODUCTDEFINITIONSHAPE($,$,(" + corpo + "))") +
                ",$" + (predefinido == null ? "" : ",." + predefinido + "."));
        }

        private string Solido(Caixa onde)
        {
            string posicao = Eixos((onde.X0 + onde.X1) / 2, (onde.Y0 + onde.Y1) / 2, onde.Z0 - NivelMm);
            string perfil = Linha("IFCRECTANGLEPROFILEDEF(.AREA.,$," + _centro + "," + Real(onde.X1 - onde.X0) + "," +
                Real(onde.Y1 - onde.Y0) + ")");
            return Linha("IFCEXTRUDEDAREASOLID(" + perfil + "," + posicao + "," + _paraCima + "," +
                Real(onde.Z1 - onde.Z0) + ")");
        }

        private string Lugar(string relativoA, double xMm, double yMm, double zMm)
        {
            return Linha("IFCLOCALPLACEMENT(" + relativoA + "," + Eixos(xMm, yMm, zMm) + ")");
        }

        private string Eixos(double xMm, double yMm, double zMm)
        {
            return Linha("IFCAXIS2PLACEMENT3D(" +
                Linha("IFCCARTESIANPOINT((" + Real(xMm) + "," + Real(yMm) + "," + Real(zMm) + "))") + ",$,$)");
        }

        /// <summary>O que tem identificador e dono. O número da linha serve de identificador: não se repete no arquivo.</summary>
        private string Raiz(string classe, string campos)
        {
            return Linha(classe + "('" + (_linhas.Count + 1).ToString("D22") + "'," + _dono + "," + campos + ")");
        }

        private string Linha(string entidade)
        {
            string referencia = "#" + (_linhas.Count + 1);
            _linhas.Add(referencia + "=" + entidade + ";\r\n");
            return referencia;
        }

        // O IFC pede o ponto também no número inteiro.
        private static string Real(double valor) { return valor.ToString("0.0###", CultureInfo.InvariantCulture); }
    }
}
