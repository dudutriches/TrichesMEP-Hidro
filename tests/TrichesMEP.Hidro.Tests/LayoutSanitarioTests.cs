using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;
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

        [Fact]
        public void FrenteDaBaciaUsaOCorpoQuandoAInsercaoNaParedeInverteOEixo()
        {
            var frente = new Ponto(0, -1, 0);
            var insercao = new Ponto(12000, 7000, 40);
            Ponto Ler(double x, double y) => (Ponto)Metodo("CorpoImplantacao", "FrenteDaBacia")
                .Invoke(null, new object[] { frente, insercao, new Ponto(12000+x,7000+y,40) });
            Assert.Equal(1, Ler(0,300).Y);
            Assert.Equal(frente, Ler(0,-300));
            Assert.Equal(frente, Ler(120,300));
            Assert.Equal(frente, Ler(0,0));
        }

        private static ParedeImplantacao Face(int id, double x, double y, double u, double v) =>
            new ParedeImplantacao(id, new Ponto(x,y,900), new Ponto(u,v,900));

        private static List<ParedeImplantacao> ComRebaixo() => new List<ParedeImplantacao> {
            Face(1,0,0,1800,0), Face(2,1800,0,1800,2400), Face(3,1800,2400,1400,2400),
            Face(3,600,2400,0,2400), Face(4,0,2400,0,400), Face(5,0,400,250,400),
            Face(6,250,400,250,0) };

        private static AmbienteImplantacao Corte(List<ParedeImplantacao> lados, Ponto sonda, bool confirmado)
        {
            Func<ParedeImplantacao, bool> verga = vao => confirmado && vao.Id == 3 &&
                vao.InicioMm.X == 600 && vao.FimMm.X == 1400 && vao.InicioMm.Y == 2400;
            return (AmbienteImplantacao)Metodo("RecintoOrtogonal", "Reconhecer")
                .Invoke(null, new object[] { "arq", sonda, 12d, lados, verga });
        }

        [Fact]
        public void CorteNoVaoConfirmadoEComRebaixoMantemAMesmaSalaSemInventarParedeNaPorta()
        {
            var lados = ComRebaixo();
            lados.AddRange(ComRebaixo()); // As mesmas faces nos dois planos de corte.
            var a = Corte(lados, new Ponto(1200,300,900), true);
            lados.Reverse();
            var b = Corte(lados, new Ponto(120,1500,900), true);
            Assert.NotNull(a);
            Assert.Equal(a.Id, b.Id);
            Assert.False(a.BoxConfirmado);
            Assert.Contains(new Ponto(250,400,12), a.ContornosMm.Single());
            Assert.Equal(2, a.Paredes.Count(w => w.Id == 3));
            Assert.DoesNotContain(a.Paredes, w => w.Id == 0);
        }

        [Theory]
        [InlineData(1200,300,12,true)]
        [InlineData(1200,300,3012,false)]
        [InlineData(120,200,12,false)]
        [InlineData(900,2400,12,false)]
        public void ReusaOCorteSomenteNoInteriorDoMesmoPavimento(double x, double y, double piso, bool esperado)
        {
            var sala = Corte(ComRebaixo(), new Ponto(1100, 200, 912), true);
            var reutiliza = Metodo("RecintoEntreParedes","MesmaSala")
                .Invoke(null, new object[] { sala, new Ponto(x,y,piso + 900), piso });
            Assert.Equal(esperado, (bool)reutiliza);
        }

        [Theory]
        [InlineData("sem verga")]
        [InlineData("aberto")]
        [InlineData("divisoria")]
        [InlineData("duplicada")]
        [InlineData("outro elemento")]
        public void CorteNaoFechaRecintoSemComprovacaoOuAmbiguo(string caso)
        {
            var lados = ComRebaixo();
            if (caso == "aberto") lados.RemoveAt(0);
            if (caso == "divisoria") lados.Add(Face(7,700,500,700,1900));
            if (caso == "duplicada") lados.Add(Face(8,0,0,1800,0));
            if (caso == "outro elemento") lados[2] = Face(9,1800,2400,1400,2400);
            Assert.Null(Corte(lados, new Ponto(1000,800,900), caso != "sem verga"));
        }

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
            Assert.Equal(1, Usos("_fontes.Where(FonteAtiva)"));
            Assert.Equal(1, Usos("RecintosPorFase(FontesAtivas(), MesmaPosicao, (a, b) => a.Id == b.Id,"));
            Assert.Equal(1, Usos("in SemRepetidas(FontesAtivas(), MesmaPosicao, dona))"));

            var c = new Caminhos();
            var fontes = c.Lista(c.Host, c.Estrutura, c.Aninhada, c.Direta, c.OutraPosicao);
            IEnumerable<object> Lidas(object preferida) => ((System.Collections.IEnumerable)Metodo("ColetorLayoutSanitario", "SemRepetidas")
                .Invoke(null, new[] { fontes, Caminhos.Mesma(c.Aqui.GetType()), preferida })).Cast<object>();
            // A direta vale pela aninhada, mesmo lida depois. A cópia em outra posição e o outro arquivo no mesmo lugar continuam.
            foreach (var preferida in new[] { null, c.Host, c.Direta })
                Assert.Equal(new[] { c.Host, c.Estrutura, c.Direta, c.OutraPosicao }, Lidas(preferida));
            // As peças vizinhas vêm da cópia em que o recinto foi lido.
            Assert.Equal(new[] { c.Host, c.Estrutura, c.Aninhada, c.OutraPosicao }, Lidas(c.Aninhada));
        }

        // Os vínculos podem levar a mesma arquitetura a fases diferentes. Cada linha diz quantos recintos cada leitura acha, na ordem em que é
        // feita ("modelados" e "entre paredes" de cada fase), e quantas leituras são feitas. A outra fase é o último recurso: um recinto só
        // entre paredes ou uma dúvida entre dois já são resposta, e a outra fase mudaria a parede de referência do chuveiro.
        [Theory]
        [InlineData(true, new[] { 1 }, 1)]
        [InlineData(true, new[] { 2 }, 1)]
        [InlineData(true, new[] { 0, 1 }, 2)]
        [InlineData(true, new[] { 0, 2 }, 2)]
        [InlineData(true, new[] { 0, 0, 1 }, 3)]
        [InlineData(true, new[] { 0, 0, 0, 1 }, 4)]
        [InlineData(true, new[] { 0, 0, 0, 0 }, 4)]
        [InlineData(false, new[] { 0, 0 }, 2)]
        public void AOutraFaseDaMesmaArquiteturaSoELidaQuandoAPrimeiraNaoDaRecinto(bool outraFase, int[] recintos, int leituras)
        {
            var c = new Caminhos();
            var repetida = c.Fonte(c.Estrutura, c.Arquitetura, c.Aqui, outraFase ? c.OutraFase : c.Fase);
            c.Definir(c.Aninhada, "Fase", outraFase ? c.OutraFase : c.Fase);
            var lidas = new List<(int Leitura, object[] Fontes)>();
            List<AmbienteImplantacao> Ler(int leitura, object fontes)
            {
                lidas.Add((leitura, ((System.Collections.IEnumerable)fontes).Cast<object>().ToArray()));
                return Enumerable.Range(0, recintos[lidas.Count - 1]).Select(n => new AmbienteImplantacao(lidas.Count + ":" + n, null, null)).ToList();
            }
            Func<object, List<AmbienteImplantacao>> modelados = f => Ler(0, f), entreParedes = f => Ler(1, f);
            var tipoDaLeitura = typeof(Func<,>).MakeGenericType(typeof(List<>).MakeGenericType(c.Host.GetType()), typeof(List<AmbienteImplantacao>));
            var leiturasDaFase = Array.CreateInstance(tipoDaLeitura, 2);
            leiturasDaFase.SetValue(Delegate.CreateDelegate(tipoDaLeitura, modelados.Target, modelados.Method), 0);
            leiturasDaFase.SetValue(Delegate.CreateDelegate(tipoDaLeitura, entreParedes.Target, entreParedes.Method), 1);

            var achados = (List<AmbienteImplantacao>)Metodo("ColetorLayoutSanitario", "RecintosPorFase").Invoke(null, new object[] {
                c.Lista(c.Host, c.Estrutura, c.Aninhada, repetida, c.Direta, c.OutraPosicao), Caminhos.Mesma(c.Aqui.GetType()), Caminhos.Mesma(c.Fase.GetType()), leiturasDaFase });

            Assert.Equal(new[] { 0, 1, 0, 1 }.Take(leituras), lidas.Select(l => l.Leitura));
            // Na segunda vez só entra o que tem outra fase, uma cópia de cada.
            foreach (var l in lidas.Take(2)) Assert.Equal(new[] { c.Host, c.Estrutura, c.Direta, c.OutraPosicao }, l.Fontes);
            foreach (var l in lidas.Skip(2)) Assert.Equal(new[] { c.Aninhada }, l.Fontes);
            Assert.Equal(Enumerable.Range(0, recintos[leituras - 1]).Select(n => leituras + ":" + n), achados.Select(a => a.Id));
        }

        // Sem o Revit aberto, só a identidade do documento, da posição e da fase importa. O documento nulo faz as vezes de outro arquivo.
        private sealed class Caminhos
        {
            private static readonly Type Tipo = Metodo("ColetorLayoutSanitario", "SemRepetidas").DeclaringType.GetNestedType("Fonte", BindingFlags.NonPublic);
            internal readonly object Arquitetura = Novo("Doc"), Aqui = Novo("ParaHost"), Fase = Novo("Fase"), OutraFase = Novo("Fase");
            internal readonly object Host, Estrutura, Aninhada, Direta, OutraPosicao;

            internal Caminhos()
            {
                object ali = Novo("ParaHost");
                Host = Fonte(null, null, ali, Fase);
                Estrutura = Fonte(Host, null, Aqui, Fase);
                Aninhada = Fonte(Estrutura, Arquitetura, Aqui, Fase);
                Direta = Fonte(Host, Arquitetura, Aqui, Fase);
                OutraPosicao = Fonte(Estrutura, Arquitetura, ali, Fase);
            }

            private static FieldInfo Campo(string nome) => Tipo.GetField(nome, BindingFlags.Instance | BindingFlags.NonPublic);
            private static object Novo(string campo) => SemConstruir(Campo(campo).FieldType);
            internal void Definir(object fonte, string campo, object valor) => Campo(campo).SetValue(fonte, valor);

            internal object Fonte(object pai, object doc, object posicao, object fase)
            {
                var fonte = Activator.CreateInstance(Tipo, true);
                Definir(fonte, "Pai", pai); Definir(fonte, "Doc", doc); Definir(fonte, "ParaHost", posicao); Definir(fonte, "Fase", fase);
                return fonte;
            }

            internal Array Lista(params object[] fontes)
            {
                var lista = Array.CreateInstance(Tipo, fontes.Length);
                fontes.CopyTo(lista, 0);
                return lista;
            }

            internal static Delegate Mesma(Type tipo) =>
                Delegate.CreateDelegate(typeof(Func<,,>).MakeGenericType(tipo, tipo, typeof(bool)), typeof(object).GetMethod("ReferenceEquals"));
        }

        // Não chamar a API nativa nos objetos sem documento aberto.
        private static object SemConstruir(Type tipo)
        {
            var objeto = FormatterServices.GetUninitializedObject(tipo);
            GC.SuppressFinalize(objeto);
            return objeto;
        }

        [Fact]
        public void VinculoAninhadoSemMapaDeFasesUsaMesmoNomeOuUltimaFase()
        {
            var metodo = Metodo("ColetorLayoutSanitario", "FaseSemMapa");
            Assert.NotNull(metodo);
            var escolher = metodo.MakeGenericMethod(typeof(string));
            string Fase(bool aninhado, string pai, params string[] fases) =>
                (string)escolher.Invoke(null, new object[] { fases, pai, new Func<string, string>(f => f), aninhado, null });

            Assert.Equal("Existente", Fase(true, "Existente", "Existente", "Nova"));
            Assert.Equal("Nova", Fase(true, "Reforma", "Existente", "Nova"));
            Assert.Null(Fase(true, "Reforma"));
            Assert.Null(Fase(false, "Existente", "Existente", "Nova"));
            Assert.Equal("Nova", Fase(false, "Reforma", "Nova"));
        }

        [Theory]
        [InlineData("Construção nova", "New Construction")]
        [InlineData("Existing", "Existing")]
        [InlineData(null, null)]
        public void AninhadoExpostoNoHostSemMapaUsaAFaseDoFederado(string faseFederado, string esperada)
        {
            var escolher = Metodo("ColetorLayoutSanitario", "FaseSemMapa").MakeGenericMethod(typeof(string));
            var fases = new[] { "Existing", "New Construction" };
            // O Revit entrega a instância no host. O nome da fase do host pode coincidir com a fase errada.
            string host = faseFederado == "Existing" ? "New Construction" : "Existing";
            var resultado = escolher.Invoke(null, new object[] { fases, host, new Func<string, string>(f => f), false, faseFederado });
            Assert.Equal(esperada, resultado);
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
