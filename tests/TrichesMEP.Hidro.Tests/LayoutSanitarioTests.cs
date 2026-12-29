using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;
using TrichesMEP.Hidro.Core.Geometria;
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

        // A mesma arquitetura, vinculada direto e dentro de outro vínculo, valeria por dois recintos no mesmo lugar, e a sessão ficaria sem posições.
        [Fact]
        public void AArquiteturaRepetidaNosVinculosELidaUmaVez()
        {
            string coletor = File.ReadAllText(Path.Combine(Repositorio.Raiz, "src", "TrichesMEP.Hidro", "Revit", "ModelagemHidrossanitaria",
                "ColetorLayoutSanitario.cs"));
            int Usos(string texto) => Regex.Matches(coletor, Regex.Escape(texto)).Count;
            Assert.Equal(1, Usos("SemRepetidas(_fontes.Where(FonteAtiva), (a, b) => a.AlmostEqual(b))"));
            Assert.Equal(1, Usos("_fontes.Where(FonteAtiva)"));
            Assert.Equal(3, Usos("in FontesAtivas())"));

            var tipo = Metodo("ColetorLayoutSanitario", "SemRepetidas").DeclaringType.GetNestedType("Fonte", BindingFlags.NonPublic);
            FieldInfo Campo(string nome) => tipo.GetField(nome, BindingFlags.Instance | BindingFlags.NonPublic);
            object Fonte(object pai, object doc, object posicao)
            {
                var fonte = Activator.CreateInstance(tipo, true);
                Campo("Pai").SetValue(fonte, pai); Campo("Doc").SetValue(fonte, doc); Campo("ParaHost").SetValue(fonte, posicao);
                return fonte;
            }
            // Sem o Revit aberto, só a identidade do documento e da posição importa. O documento nulo faz as vezes de outro arquivo.
            object arquitetura = SemConstruir(Campo("Doc").FieldType), aqui = SemConstruir(Campo("ParaHost").FieldType), ali = SemConstruir(Campo("ParaHost").FieldType);
            var host = Fonte(null, null, ali);
            var estrutura = Fonte(host, null, aqui);
            var aninhada = Fonte(estrutura, arquitetura, aqui);
            var direta = Fonte(host, arquitetura, aqui);
            var outraPosicao = Fonte(estrutura, arquitetura, ali);
            var fontes = Array.CreateInstance(tipo, 5);
            new[] { host, estrutura, aninhada, direta, outraPosicao }.CopyTo(fontes, 0);
            var mesma = Delegate.CreateDelegate(typeof(Func<,,>).MakeGenericType(Campo("ParaHost").FieldType, Campo("ParaHost").FieldType, typeof(bool)),
                typeof(object).GetMethod("ReferenceEquals"));
            // A direta vale pela aninhada, mesmo lida depois. A cópia em outra posição e o outro arquivo no mesmo lugar continuam.
            Assert.Equal(new[] { host, estrutura, direta, outraPosicao },
                ((System.Collections.IEnumerable)Metodo("ColetorLayoutSanitario", "SemRepetidas").Invoke(null, new object[] { fontes, mesma })).Cast<object>());
        }

        // Não chamar a API nativa nos objetos sem documento aberto.
        private static object SemConstruir(Type tipo)
        {
            var objeto = FormatterServices.GetUninitializedObject(tipo);
            GC.SuppressFinalize(objeto);
            return objeto;
        }

        [Fact]
        public void ColetorLayoutSanitarioPercorreVinculosAninhadosSemQuebrarChaveDeParede()
        {
            const string nome = "ColetorLayoutSanitario";
            const BindingFlags interno = BindingFlags.Instance | BindingFlags.NonPublic;
            var tipo = Metodo(nome, "ContemXY").DeclaringType;
            var fonte = tipo.GetNestedType("Fonte", BindingFlags.NonPublic);
            Assert.NotNull(tipo.GetMethod("ColetarVinculos", interno));
            Assert.NotNull(Metodo(nome, "FaseNoVinculo"));
            Assert.NotNull(tipo.GetMethod("AtivoNoPai", interno));

            var host = Activator.CreateInstance(fonte, true);
            var pai = Activator.CreateInstance(fonte, true);
            var filho = Activator.CreateInstance(fonte, true);
            FieldInfo Campo(string campo) => fonte.GetField(campo, interno);
            object Identidade(string campo) => SemConstruir(Campo(campo).FieldType);
            var doc = Identidade("Doc");
            Campo("Doc").SetValue(host, doc);
            bool Ciclo() => (bool)Metodo(nome, "JaNoCaminho").Invoke(null, new[] { pai, doc });
            Assert.False(Ciclo());
            Campo("Pai").SetValue(pai, host);
            Campo("Pai").SetValue(filho, pai);
            Assert.True(Ciclo());

            string Chave(object origem, string id) =>
                (string)Metodo(nome, "ChaveVinculo").Invoke(null, new[] { origem, id });
            Campo("Chave").SetValue(host, "host");
            Campo("Chave").SetValue(pai, Chave(host, "federado"));
            Assert.Equal("federado/arquitetura", Chave(pai, "arquitetura"));

            var coletor = FormatterServices.GetUninitializedObject(tipo);
            bool Ativa(object f) => (bool)tipo.GetMethod("FonteAtiva", interno).Invoke(coletor, new[] { f });
            Assert.False(Ativa(host));
            var fase = Identidade("Fase");
            Campo("Fase").SetValue(pai, fase);
            Campo("Fase").SetValue(filho, fase);
            Assert.False(Ativa(filho));
            Campo("Fase").SetValue(host, fase);
            Assert.True(Ativa(host));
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
    }
}
