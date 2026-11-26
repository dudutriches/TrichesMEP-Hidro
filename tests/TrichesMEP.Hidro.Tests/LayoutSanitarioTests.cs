using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    public sealed class LayoutSanitarioTests
    {
        private static MethodInfo Metodo(string classe, string nome) => Repositorio.Produto("TrichesMEP.Hidro")
            .GetType("TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria." + classe, true)
            .GetMethod(nome, BindingFlags.Static | BindingFlags.NonPublic);

        [Theory]
        [InlineData(0)]
        [InlineData(33)]
        [InlineData(90)]
        [InlineData(-120)]
        public void MedeRaloPeloSolidoRotacionadoSemUsarCaixaAlinhadaAosEixos(double graus)
        {
            double angulo = graus * Math.PI / 180;
            double x = Math.Cos(angulo), y = Math.Sin(angulo);
            Ponto Modelo(double u, double v) => new Ponto(1300 + u*x - v*y, -2400 + u*y + v*x, 613);
            var corpo = new[] { Modelo(400,40), Modelo(-400,40), Modelo(-400,-40), Modelo(400,-40), Modelo(0,0), Modelo(400,40) };
            var casco = (IReadOnlyList<Ponto>)Metodo("CorpoImplantacao","Envoltoria").Invoke(null, new object[]{ corpo, 613d });
            Assert.Equal(4, casco.Count);
            var args = new object[] { casco, null };
            var centro = (Ponto)Metodo("CorpoImplantacao","RetanguloOrientado").Invoke(null, args);
            Assert.InRange(Math.Abs(centro.X - 1300), 0, 0.002);
            Assert.InRange(Math.Abs(centro.Y + 2400), 0, 0.002);
            Assert.Equal(613, centro.Z);
            var eixo = (Ponto)args[1];
            Assert.True(Math.Abs(x*eixo.X + y*eixo.Y) > 0.99999);
        }

        [Fact]
        public void RecintoIfcComAberturaUsaContornosEmCoordenadasDoProjeto()
        {
            IReadOnlyList<Ponto> Quadrado(int a, int b) => new[] { new Ponto(a,a,500),new Ponto(a,b,500),new Ponto(b,b,500),new Ponto(b,a,500) };
            var loops = new [] { Quadrado(11000,18000), Quadrado(12000,13000) };
            bool Dentro(int x,int y) => (bool)Metodo("ColetorLayoutSanitario","ContemXY").Invoke(null,
                new object[]{loops,new Ponto(x,y,1000)});
            Assert.True(Dentro(14000,15000)); Assert.False(Dentro(12500,12500)); Assert.False(Dentro(9000,9000));
        }

        [Theory]
        [InlineData("Box feminino", true)]
        [InlineData("Cabine de banho", true)]
        [InlineData("Banheiro com box", false)]
        [InlineData("Box de estacionamento", false)]
        [InlineData("Sanitário", false)]
        public void IdentificaBoxSomenteSeOPerimetroForDoProprioBox(string nome, bool esperado)
        {
            Assert.Equal(esperado, (bool)Metodo("ColetorLayoutSanitario","NomeDeBox").Invoke(null,new object[]{nome}));
        }

        private static PecaSanitaria Descobrir(PecaSanitaria[] pecas, GeometriaPecaImplantacao[] geometria, Func<int, PecaSanitaria> ler) =>
            (PecaSanitaria)Metodo("ColetorPecasSanitarias", "DescobrirCaixaLivre").Invoke(null,
                new object[] { pecas, new ContextoImplantacao { Geometrias = geometria }, ler });

        private static PecaSanitaria Aparelho(int id, TipoPecaSanitaria tipo, double x) =>
            new PecaSanitaria(id, tipo, new Ponto(x, 1000, 30), 40) { DirecaoSaida = new Ponto(0,-1,0) };

        private static PecaSanitaria Caixa(int id, params int[] posicoes) =>
            new PecaSanitaria(id, TipoPecaSanitaria.CaixaSifonada, new Ponto(90,-150,-100), 50)
            {
                DirecaoSaida = new Ponto(0,-1,0), DiametroCorpoMm = 150, FechoHidricoMm = 50,
                Entradas = posicoes.Select(x => new EntradaCaixaSanitaria(new Ponto(x,0,0),40) { Direcao = new Ponto(0,1,0) }).ToArray()
            };

        private static GeometriaPecaImplantacao Geometria(PecaSanitaria p, string recinto) =>
            new GeometriaPecaImplantacao(p.Id, p.Tipo, p.SaidaMm) { Fixa = p.Tipo == TipoPecaSanitaria.CaixaSifonada, AmbienteId = recinto };

        [Fact]
        public void DescobreSomenteCaixaLivreDoRecintoQueRecebeRaloELavatorioJuntos()
        {
            var fontes = new[] { Aparelho(1, TipoPecaSanitaria.RaloSeco, 0), Aparelho(2, TipoPecaSanitaria.Lavatorio, 180) };
            var unica = Caixa(3, 0, 180);
            var pequena = Caixa(4, 0);
            var outroRecinto = Caixa(5, 0, 180);
            var ocupada = Caixa(6, 0, 180);
            var caixas = new[] { unica, pequena, ocupada };
            var cena = fontes.Concat(caixas).Select(p => Geometria(p, "banheiro"))
                .Concat(new[] { Geometria(outroRecinto, "vizinho"), Geometria(Caixa(-2,0,180), "banheiro") }).ToArray();
            var lidas = new List<int>();
            var encontrada = Descobrir(fontes, cena, id =>
            {
                lidas.Add(id);
                if (id == ocupada.Id) throw new ArgumentException("A entrada está conectada.");
                return caixas.Single(p => p.Id == id);
            });
            Assert.Same(unica, encontrada);
            Assert.Equal(new[] {3,4,6}, lidas);
        }

        [Theory]
        [InlineData(null, "A")]
        [InlineData("A", "B")]
        [InlineData("A", "A")]
        public void SolicitaCaixaNaFaltaDeRecintoUnicoOuComDuasCaixasViaveis(string recintoRalo, string recintoLavatorio)
        {
            var fontes = new[] { Aparelho(1, TipoPecaSanitaria.RaloSeco, 0), Aparelho(2, TipoPecaSanitaria.Lavatorio, 180) };
            var caixas = new[] { Caixa(3,0,180), Caixa(4,0,180) };
            var cena = new[] { Geometria(fontes[0], recintoRalo), Geometria(fontes[1], recintoLavatorio),
                Geometria(caixas[0], "A"), Geometria(caixas[1], "A") };
            var erro = Assert.Throws<TargetInvocationException>(() => Descobrir(fontes, cena, id => caixas.Single(p => p.Id == id)));
            Assert.Contains("Selecione a caixa sifonada", Assert.IsType<ArgumentException>(erro.InnerException).Message);
            if (recintoRalo == recintoLavatorio) Assert.Contains("3 e 4", erro.InnerException.Message);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void DesempataCaixasDoRaloPelaInterligacaoComABacia(bool inverter)
        {
            var ralo = Aparelho(1, TipoPecaSanitaria.RaloSeco, 0);
            var bacia = new PecaSanitaria(2, TipoPecaSanitaria.Bacia, new Ponto(120,350,230), 100)
                { DirecaoSaida = new Ponto(0,0,-1) };
            PecaSanitaria CaixaFixa(int id, int x) =>
                new PecaSanitaria(id, TipoPecaSanitaria.CaixaSifonada, new Ponto(x,-150,-100), 50)
                {
                    DirecaoSaida = new Ponto(0,-1,0), DiametroCorpoMm = 150, FechoHidricoMm = 50,
                    Entradas = new[] { new EntradaCaixaSanitaria(new Ponto(x,0,0),40) { Direcao = new Ponto(0,1,0) } }
                };
            var alinhada = CaixaFixa(3,0);
            var deslocada = CaixaFixa(4,400);
            var aparelhos = new[] { ralo, bacia };
            var caixas = inverter ? new[] { deslocada, alinhada } : new[] { alinhada, deslocada };
            var cena = aparelhos.Concat(caixas).Select(p => Geometria(p, "banheiro")).ToArray();
            Assert.Same(alinhada, Descobrir(aparelhos, cena, id => caixas.Single(c => c.Id == id)));
            // Com uma única caixa de entrada compatível, o destino ainda será indicado no passo seguinte.
            Assert.Same(deslocada, Descobrir(aparelhos, cena.Where(g => g.Id != alinhada.Id).ToArray(), id => deslocada));
        }

        [Fact]
        public void CaixaSelecionadaOuAparelhosComFechoProprioOuGorduraDispensamBusca()
        {
            var ralo = Aparelho(1, TipoPecaSanitaria.RaloSifonado, 0);
            var lavatorio = Aparelho(2, TipoPecaSanitaria.Lavatorio, 180);
            lavatorio.FechoHidricoMm = 50;
            var pia = Aparelho(3, TipoPecaSanitaria.PiaCozinha, 300);
            var semGeometria = Array.Empty<GeometriaPecaImplantacao>();
            PecaSanitaria NaoLer(int id) => throw new InvalidOperationException("Busca inesperada");
            Assert.Null(Descobrir(new[] { ralo, lavatorio, pia }, semGeometria, NaoLer));
            lavatorio.FechoHidricoMm = null;
            Assert.Null(Descobrir(new[] { lavatorio, Caixa(4,0,180) }, semGeometria, NaoLer));
        }

        [Theory]
        [InlineData("A")]
        [InlineData(null)]
        public void CaixaSelecionadaDeOutraUnidadeNaoDispensaCaixaDoLavatorio(string unidadeDaVizinha)
        {
            var lavatorio = Aparelho(1, TipoPecaSanitaria.Lavatorio, 0);
            lavatorio.UnidadeAutonoma = "A";
            var caixaB = Caixa(2,0);
            caixaB.UnidadeAutonoma = "B";
            var caixaDoRecinto = Caixa(3,0);
            caixaDoRecinto.UnidadeAutonoma = unidadeDaVizinha;
            var pecas = new[] { lavatorio, caixaB };
            var cena = new[] { Geometria(lavatorio,"banheiro"), Geometria(caixaB,"suíte"), Geometria(caixaDoRecinto,"banheiro") };
            PecaSanitaria Ler(int id) => id == caixaDoRecinto.Id ? caixaDoRecinto : throw new Exception("Caixa de outro recinto");
            if (unidadeDaVizinha == "A")
                Assert.Same(caixaDoRecinto, Descobrir(pecas, cena, Ler));
            else
                Assert.IsType<ArgumentException>(Assert.Throws<TargetInvocationException>(() => Descobrir(pecas, cena, Ler)).InnerException);
            var semCaixaDoRecinto = cena.Where(g => g.Id != caixaDoRecinto.Id).ToArray();
            var erro = Assert.Throws<TargetInvocationException>(() => Descobrir(pecas, semCaixaDoRecinto, Ler));
            Assert.Contains("Selecione a caixa sifonada", Assert.IsType<ArgumentException>(erro.InnerException).Message);
        }
    }
}
