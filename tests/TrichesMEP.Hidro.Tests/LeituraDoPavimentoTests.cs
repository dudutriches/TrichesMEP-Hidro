using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    /// <summary>O que a leitura do pavimento decide sem perguntar nada ao Revit.</summary>
    public sealed class LeituraDoPavimentoTests
    {
        private const BindingFlags Interno = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic;

        [Fact]
        public void MesaDeBaixoDoPerfilIEncobreADeCima()
        {
            Ponto[] mesa = Retangulo(0, 0, 5000, 100);

            Assert.True(Cobre(Bloco(14500, mesa), Bloco(14790, mesa)));
            Assert.False(Cobre(Bloco(14790, mesa), Bloco(14500, mesa)));
        }

        [Fact]
        public void ParedeSobAJanelaEncobreAVerga()
        {
            Assert.True(Cobre(Bloco(12000, Retangulo(0, 0, 5000, 150)), Bloco(14100, Retangulo(1000, 20, 2000, 130))));
        }

        [Fact]
        public void RebaixoDaLajeFicaPorqueALajeTemAliUmFuro()
        {
            Ponto[] rebaixo = Retangulo(1000, 1000, 2000, 2000);

            Assert.False(Cobre(Bloco(14600, Retangulo(0, 0, 3000, 3000), rebaixo), Bloco(14900, rebaixo)));
        }

        [Fact]
        public void VergaEntreAsPernasDoNucleoFicaEmboraOsCantosEncostemNele()
        {
            Ponto[] nucleo =
            {
                P(0, 0), P(2000, 0), P(2000, 2000), P(1800, 2000), P(1800, 200), P(200, 200), P(200, 2000), P(0, 2000),
            };

            Assert.False(Cobre(Bloco(12000, nucleo), Bloco(14100, Retangulo(200, 1800, 1800, 2000))));
        }

        [Fact]
        public void SoEncobreOBlocoQueDesceMaisDeUmMilimetro()
        {
            Ponto[] mesa = Retangulo(0, 0, 5000, 100);

            Assert.False(Cobre(Bloco(14500, mesa), Bloco(14500.5, mesa)));
            Assert.True(Cobre(Bloco(14500, mesa), Bloco(14501.5, mesa)));
        }

        [Fact]
        public void BlocoQueSaiMaisDeUmMilimetroDoOutroFica()
        {
            Ponto[] mesa = Retangulo(0, 0, 5000, 100);
            Ponto[] emL = { P(0, 0), P(5000, 0), P(5000, 1000), P(4000, 1000), P(4000, 100), P(0, 100) };

            Assert.False(Cobre(Bloco(14500, mesa), Bloco(14790, Retangulo(0, 0, 5001.5, 100))));
            Assert.False(Cobre(Bloco(14500, emL), Bloco(14790, Retangulo(0, 0, 3000, 101.5)))); // dentro da caixa do L
            Assert.True(Cobre(Bloco(14500, mesa), Bloco(14790, Retangulo(-0.5, -0.5, 5000.5, 100.5))));
        }

        [Fact]
        public void EntalheLongeDosCantosEDoMeioDoLadoNaoEscapa()
        {
            Ponto[] comEntalhe =
            {
                P(0, 0), P(600, 0), P(600, 300), P(700, 300), P(700, 0), P(5000, 0), P(5000, 1000), P(0, 1000),
            };

            Assert.False(Cobre(Bloco(14500, comEntalhe), Bloco(14790, Retangulo(0, 0, 5000, 100))));
        }

        /// <summary>O aviso de leitura por aproximação é da parede: uma camada inclinada ou curva basta para ele.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void CamadasDaParedeViramUmBlocoSo(bool rebocoAproximado)
        {
            object miolo = Bloco(12000, Retangulo(0, 0, 900, 120));
            object reboco =
                Criar(Tipo("Bloco"), new RegiaoEmPlanta(Retangulo(0, 120, 900, 135)), 12000d, 15000d, rebocoAproximado);

            object parede = Assert.Single(JuntarCamadas(miolo, reboco));
            Assert.Equal(135, ((RegiaoEmPlanta)Da(parede, "Regiao")).Contorno.Max(p => p.Y));
            Assert.Equal((12000d, 15000d, rebocoAproximado), (Da(parede, "FundoMm"), Da(parede, "TopoMm"), Da(parede, "Aproximado")));
            Assert.Same(miolo, Assert.Single(JuntarCamadas(miolo))); // um volume só: nada é refeito

            object Da(object bloco, string propriedade) => Tipo("Bloco").GetProperty(propriedade, Interno).GetValue(bloco);
        }

        [Fact]
        public void NotasIguaisViramUmTextoComAQuantidadeEAteCincoIds()
        {
            Type idDoRevit = Repositorio.Produto("RevitAPI").GetType("Autodesk.Revit.DB.ElementId", true);
            Type classe = Tipo("NotasDaLeitura");
            object notas = Activator.CreateInstance(classe, true);
            MethodInfo comId = classe.GetMethod("Somar", Interno, null, new[] { typeof(string), idDoRevit }, null);
            MethodInfo semId = classe.GetMethod("Somar", Interno, null, new[] { typeof(string) }, null);
            for (int id = 1; id <= 6; id++)
            {
                comId.Invoke(notas, new[] { "Vigas inclinadas", Activator.CreateInstance(idDoRevit, id) });
                if (id <= 5) comId.Invoke(notas, new[] { "Lajes inclinadas", Activator.CreateInstance(idDoRevit, 10 * id) });
                semId.Invoke(notas, new object[] { "Fase incerta." });
            }

            string[] esperados =
                { "Vigas inclinadas: 6 (id 1, 2, 3, 4, 5…).", "Lajes inclinadas: 5 (id 10, 20, 30, 40, 50).", "Fase incerta." };
            Assert.Equal(esperados, (IReadOnlyList<string>)classe.GetMethod("Textos", Interno).Invoke(notas, null));
        }

        /// <summary>A leitura guardada pode ter mais pavimentos que a análise: a tela e o pedido levam só as notas dos pedidos.
        /// </summary>
        [Fact]
        public void NotasSaoDosPavimentosPedidos()
        {
            Type classe = Tipo("NotasDaLeitura");
            object notas = Activator.CreateInstance(classe, true);
            object Id(int id) =>
                Activator.CreateInstance(Repositorio.Produto("RevitAPI").GetType("Autodesk.Revit.DB.ElementId", true), id);
            void Somar(params object[] nota) => classe.GetMethods(Interno)
                .Single(metodo => metodo.Name == "Somar" && metodo.GetParameters().Length == nota.Length).Invoke(notas, nota);
            IReadOnlyList<string> Dos(params int[] pavimentos) =>
                (IReadOnlyList<string>)classe.GetMethod("TextosDos", Interno).Invoke(notas, new object[] { pavimentos });

            Somar("Fase incerta.");
            Somar("Vínculos não lidos", Id(5));
            Somar("Paredes caladas", Id(10), new[] { 0, 1 });
            Somar("Paredes caladas", Id(20), new[] { 2 });
            Somar("Elemento 30 não lido.", null, new[] { 2 });

            string[] dosDoisPrimeiros = { "Fase incerta.", "Vínculos não lidos: 1 (id 5).", "Paredes caladas: 1 (id 10)." };
            Assert.Equal(dosDoisPrimeiros, Dos(0, 1));
            Assert.Equal(dosDoisPrimeiros, Dos(1));
            string[] todas =
                { "Fase incerta.", "Vínculos não lidos: 1 (id 5).", "Paredes caladas: 2 (id 10, 20).", "Elemento 30 não lido." };
            Assert.Equal(todas, Dos(0, 1, 2));
            Assert.Equal(todas, (IReadOnlyList<string>)classe.GetMethod("Textos", Interno).Invoke(notas, null));
        }

        [Theory]
        [InlineData("Estrutura.rvt", "Estrutura")]
        [InlineData("Estrutura.ifc.RVT", "Estrutura")]
        [InlineData("Torre 1.2.ifc", "Torre 1.2")]
        [InlineData("Torre 1.2", "Torre 1.2")]
        public void NomeDoVinculoPerdeSoAExtensaoDoArquivo(string arquivo, string esperado)
        {
            var extensoes = (Regex)Tipo("FontesDoModelo").GetField("Extensoes", Interno).GetValue(null);

            Assert.Equal(esperado, extensoes.Replace(arquivo, ""));
        }

        /// <summary>Tudo o que a caixa do elemento toca, de 600 mm abaixo do nível a 600 mm acima do de cima. Os pavimentos vão de 9 a
        /// 12 m, de 12 a 15 m e de 15 a 18 m.</summary>
        [Theory]
        [InlineData(11000, 11400, "9000 12000")] // o topo a 600 mm do nível
        [InlineData(11000, 11399, "9000")]
        [InlineData(15600, 16000, "12000 15000")] // o fundo a 600 mm do nível de cima
        [InlineData(15601, 16000, "15000")]
        [InlineData(15600.0000001, 16000, "12000 15000")] // o ruído da conversão de pés não decide
        [InlineData(8000, 20000, "9000 12000 15000")] // um pilar inteiro
        [InlineData(0, 8399, "")]
        [InlineData(18601, 19000, "")]
        public void CadaElementoVaiParaOPavimentoDaFaixaDele(double fundoMm, double topoMm, string niveis)
        {
            Type classe = Tipo("PavimentoEmLeitura");
            MethodInfo toca = classe.GetMethod("Toca", Interno);
            IEnumerable<double> tocados = new[] { 9000d, 12000, 15000 }.Where(nivelMm =>
                (bool)toca.Invoke(Criar(classe, nivelMm, nivelMm + 3000), new object[] { fundoMm, topoMm }));

            Assert.Equal(niveis, string.Join(" ", tocados));
        }

        /// <summary>Quinze pavimentos lidos servem à análise de dois deles, sem ler de novo.</summary>
        [Fact]
        public void LeituraServeQuandoOsNiveisEstaoEntreOsLidos()
        {
            MethodInfo serve = Tipo("LeituraDaSessao").GetMethod("Serve", BindingFlags.Static | BindingFlags.NonPublic);
            List<(int, double, int, double)> lidos = Enumerable.Range(1, 15).Select(Par).ToList();
            var papeis = new[] { ("modelo", PapelDaFonte.Arq), ("vínculo", PapelDaFonte.Est) };
            bool Serve((string, PapelDaFonte)[] fontes, params (int, double, int, double)[] pedidos) =>
                (bool)serve.Invoke(null, new object[] { lidos, papeis, pedidos, fontes });

            Assert.True(Serve(papeis, Par(8), Par(7)));
            Assert.False(Serve(papeis, Par(8), Par(16))); // um só não basta
            Assert.False(Serve(papeis, (8, 80, 10, 100))); // outro nível de cima
            Assert.False(Serve(papeis, (8, 80.5, 9, 90))); // outra cota, do nível e do de cima
            Assert.False(Serve(papeis, (8, 80, 9, 90.5)));
            Assert.False(Serve(new[] { papeis[0], ("vínculo", PapelDaFonte.ArqEEst) }, Par(8)));
            Assert.False(Serve(new[] { papeis[0], ("outro vínculo", PapelDaFonte.Est) }, Par(8)));
            Assert.False(Serve(papeis.Take(1).ToArray(), Par(8))); // uma fonte a menos
        }

        /// <summary>O pavimento, as alturas e as notas da análise saem por estas posições.</summary>
        [Fact]
        public void CadaPavimentoPedidoEAchadoEntreOsLidos()
        {
            MethodInfo posicoes = Tipo("LeituraDaSessao").GetMethod("Posicoes", BindingFlags.Static | BindingFlags.NonPublic);
            List<(int, double, int, double)> lidos = Enumerable.Range(1, 15).Select(Par).ToList();
            List<int> Posicoes(params (int, double, int, double)[] pedidos) =>
                (List<int>)posicoes.Invoke(null, new object[] { lidos, pedidos.ToList() });

            Assert.Equal(new[] { 7, 6 }, Posicoes(Par(8), Par(7)));
            Assert.Equal(new[] { 0 }, Posicoes(Par(1)));
        }

        /// <summary>As peças são de toda a leitura, e cada pavimento fica só com as dele.</summary>
        [Fact]
        public void PavimentoFicaSoComAsPecasDele()
        {
            Type classe = Tipo("PavimentoEmLeitura");
            List<PecaLida> pecas = new[] { 9800d, 12800, 15800 }.Select(fundoMm =>
                Medir(Bloco(fundoMm, fundoMm + 150, Retangulo(0, 0, 500, 400)))).ToList();

            object lido = classe.GetMethod("Concluir", Interno).Invoke(Criar(classe, 12000d, 15000d), new object[] { pecas });

            var doPavimento = (IReadOnlyList<PecaLida>)Tipo("LeituraDoPavimento").GetProperty("Pecas", Interno).GetValue(lido);
            Assert.Equal(12800, Assert.Single(doPavimento).FundoMm);
        }

        /// <summary>Do fundo da parte mais baixa ao topo da mais alta, na ordem em que o Revit der as partes. Na planta girada a 45°, a
        /// caixa da cuba teria 742 mm de lado.</summary>
        [Fact]
        public void CorpoDaPecaEOMenorRetanguloDasPartes()
        {
            object cuba = Bloco(12800, 12900, Girado(Retangulo(0, 0, 600, 450)));
            object coluna = Bloco(12000, 12800, Girado(Retangulo(200, 150, 400, 350)));

            Assert.All(new[] { Medir(coluna, cuba), Medir(cuba, coluna) }, peca =>
            {
                IReadOnlyList<Ponto> cantos = peca.Corpo.Contorno;
                double[] ladosMm = { Distancia(cantos[0], cantos[1]), Distancia(cantos[1], cantos[2]) };
                Assert.Equal(450, ladosMm.Min(), 3);
                Assert.Equal(600, ladosMm.Max(), 3);
                Assert.Equal((12000d, 12900d), (peca.FundoMm, peca.TopoMm));
            });
        }

        [Fact]
        public void SemParteNaoHaPeca() => Assert.Null(Medir());

        /// <summary>A resposta é guardada pelos argumentos. A de uma peça não pode servir à que só difere em um deles.</summary>
        [Fact]
        public void RespostaGuardadaSoValeParaOsMesmosArgumentos()
        {
            var perguntas = new (PapelDaFonte Papel, TipoLido? DaCategoria, string Classe, string Nome, string Tipo)[]
            {
                (PapelDaFonte.Arq, null, null, "Modelo 1", "Chuveiro"),
                (PapelDaFonte.Est, null, null, "Modelo 1", "Chuveiro"),
                (PapelDaFonte.Arq, TipoLido.Piso, null, "Modelo 1", "Chuveiro"),
                (PapelDaFonte.Arq, null, "IfcSlab", "Modelo 1", "Chuveiro"),
                (PapelDaFonte.Arq, null, null, "Box", "Chuveiro"),
                (PapelDaFonte.Arq, null, null, "Modelo 1", "Tanque"),
            };
            MethodInfo peca = Tipo("LeitorDePecas").GetMethod("Peca", Interno);
            object leitor = Activator.CreateInstance(Tipo("LeitorDePecas"));
            List<TipoDePeca> Responder() => perguntas.Select(p =>
                (TipoDePeca)peca.Invoke(leitor, new object[] { p.Papel, p.DaCategoria, p.Classe, p.Nome, p.Tipo })).ToList();

            TipoDePeca[] certas =
            {
                TipoDePeca.Chuveiro, TipoDePeca.Nenhuma, TipoDePeca.Nenhuma, TipoDePeca.Nenhuma, TipoDePeca.Box, TipoDePeca.Tanque,
            };
            Assert.Equal(certas, Responder());
            Assert.Equal(certas, Responder()); // agora, as guardadas
        }

        /// <summary>Analisar relê o modelo e pode parar no que falta na janela: a lista ainda é a de antes, e a leitura já é outra. As
        /// fontes, só o Revit compara.</summary>
        [Fact]
        public void LeituraQueNaoEADoUltimoPedidoNaoValeParaInserir()
        {
            Type classe = Tipo("PedidoDaSessao"), leitura = Tipo("LeituraDaSessao");
            object pedidos = FormatterServices.GetUninitializedObject(classe);
            void Guardar(string campo) =>
                classe.GetField(campo, Interno).SetValue(pedidos, FormatterServices.GetUninitializedObject(leitura));
            bool AindaVale() => (bool)classe.GetMethod("AindaVale", Interno).Invoke(pedidos, null);

            Guardar("_doPedido");
            Assert.False(AindaVale()); // esquecida
            Guardar("_leitura");
            Assert.False(AindaVale()); // relida
        }

        /// <summary>Um pavimento como a sessão o compara: o nível, a cota dele, o de cima e a cota do de cima.</summary>
        private static (int, double, int, double) Par(int nivel) => (nivel, 10d * nivel, nivel + 1, 10d * (nivel + 1));

        private static bool Cobre(object outro, object bloco) =>
            (bool)Tipo("PrismaDoElemento").GetMethod("Cobre", Interno).Invoke(null, new[] { outro, bloco });

        private static IEnumerable<object> JuntarCamadas(params object[] blocos) =>
            (IEnumerable<object>)Tipo("PrismaDoElemento").GetMethod("JuntarCamadas", Interno).Invoke(null, new object[] { Lista(blocos) });

        private static PecaLida Medir(params object[] blocos) => (PecaLida)Tipo("LeitorDePecas").GetMethod("Medir", Interno)
            .Invoke(null, new object[] { TipoDePeca.Lavatorio, Lista(blocos), "Lavatório 7" });

        private static Array Lista(object[] blocos)
        {
            Array lista = Array.CreateInstance(Tipo("Bloco"), blocos.Length);
            blocos.CopyTo(lista, 0);
            return lista;
        }

        private static object Bloco(double fundoMm, Ponto[] contorno, params Ponto[][] furos) =>
            Bloco(fundoMm, 15000, contorno, furos);

        private static object Bloco(double fundoMm, double topoMm, Ponto[] contorno, params Ponto[][] furos) =>
            Criar(Tipo("Bloco"), new RegiaoEmPlanta(contorno, furos), fundoMm, topoMm, false);

        private static object Criar(Type classe, params object[] argumentos) =>
            Activator.CreateInstance(classe, Interno, null, argumentos, null);

        private static Ponto[] Retangulo(double x0, double y0, double x1, double y1) =>
            new[] { P(x0, y0), P(x1, y0), P(x1, y1), P(x0, y1) };

        private static Ponto[] Girado(Ponto[] contorno) =>
            contorno.Select(p => P((p.X - p.Y) * Math.Sqrt(0.5), (p.X + p.Y) * Math.Sqrt(0.5))).ToArray();

        private static double Distancia(Ponto a, Ponto b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

        private static Ponto P(double x, double y) => new Ponto(x, y, 0);

        private static Type Tipo(string nome) =>
            Repositorio.Produto("TrichesMEP.Hidro").GetType("TrichesMEP.Hidro.Revit.Shafts." + nome, true);
    }
}
