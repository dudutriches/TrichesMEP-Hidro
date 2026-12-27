using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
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

        /// <summary>Com os pisos já lidos, a janela pergunta quem é pavimento a cada troca de papel, sem voltar ao Revit.</summary>
        [Fact]
        public void PavimentosSeguemOsPapeis()
        {
            MethodInfo contados = Tipo("ColetorDoPavimento").GetMethod("Contados", Interno);
            var niveis = new[] { (20, 0d), (10, 0d), (30, 3000d), (40, -3000d) }; // o da vista vem primeiro
            ILookup<string, (double TopoMm, double AreaM2)> pisos =
                new[] { (Fonte: "a", TopoMm: 3000d), (Fonte: "e", TopoMm: -3000d) }.ToLookup(p => p.Fonte, p => (p.TopoMm, 50d));
            IReadOnlyList<int> Contados(PapelDaFonte daArquitetura, PapelDaFonte daEstrutura) => (IReadOnlyList<int>)contados.Invoke(null,
                new object[] { niveis, 0d, pisos, new Dictionary<string, PapelDaFonte> { ["a"] = daArquitetura, ["e"] = daEstrutura } });

            Assert.Equal(new[] { 40, 20, 30 }, Contados(PapelDaFonte.Arq, PapelDaFonte.Est)); // na cota do 10, fica o da vista
            Assert.Equal(new[] { 20, 30 }, Contados(PapelDaFonte.Arq, PapelDaFonte.Ignorar));
            Assert.Equal(new[] { 20 }, Contados(PapelDaFonte.Ignorar, PapelDaFonte.Ignorar));
        }

        /// <summary>O nível de cima de cada pavimento é o anterior da descida. O que só tem o esgoto no teto também é lido: a transição do
        /// último pavimento o tem em "De baixo" e, sem ele, a volta ao tipo leria tudo de novo.</summary>
        [Fact]
        public void LeituraDoTipoServeATransicaoDeCadaPavimento()
        {
            MethodInfo daAnalise = Tipo("LeituraDaSessao").GetMethod("DaAnalise", Interno).MakeGenericMethod(typeof(string));
            MethodInfo maisAbaixo = Tipo("CaminhoDaSessao").GetMethod("MaisAbaixo", Interno);
            string[] Pedidos(int analisado, int? deBaixo, int[] conferidos, int? daSaida)
            {
                var ids = (IEnumerable<int>)maisAbaixo.Invoke(null, new object[] { conferidos, daSaida });
                var pares = (IEnumerable<(string Nivel, string Acima)>)daAnalise.Invoke(null, new object[]
                    { ($"{analisado}", $"{analisado + 1}", deBaixo?.ToString()), ids.Select(id => $"{id}").ToList() });
                return pares.Select(par => $"{par.Nivel} sob {par.Acima}").ToArray();
            }

            string[] doTipo = Pedidos(8, 7, new[] { 7, 6 }, 5);
            Assert.Equal(new[] { "8 sob 9", "7 sob 8", "6 sob 7", "5 sob 6" }, doTipo);
            Assert.Subset(new HashSet<string>(doTipo), new HashSet<string>(Pedidos(7, 6, new[] { 6 }, 5)));
            Assert.Subset(new HashSet<string>(doTipo), new HashSet<string>(Pedidos(6, 5, new int[0], 5)));
            Assert.Equal(doTipo, Pedidos(8, 7, new[] { 7, 6, 5 }, null)); // no solo, sob o 5
            Assert.Equal(new[] { "8 sob 9", "7 sob 8" }, Pedidos(8, 7, new int[0], 7));
            Assert.Equal(new[] { "8 sob 9", "7 sob 8" }, Pedidos(8, 7, new int[0], null)); // sem a saída
            Assert.Equal(new[] { "8 sob 9" }, Pedidos(8, null, new int[0], null));
        }

        [Fact]
        public void PrumadaNaoAtravessaOPavimentoQueSoTemOEsgotoNoTeto()
        {
            MethodInfo atravessados = Tipo("CaminhoDaSessao").GetMethod("Atravessados", Interno).MakeGenericMethod(typeof(int));
            IReadOnlyList<int> Atravessados(SaidaDoEsgoto saida, params int[] daAnalise) =>
                (IReadOnlyList<int>)atravessados.Invoke(null, new object[] { daAnalise, saida });

            Assert.Equal(new[] { 8, 7, 6 }, Atravessados(new SaidaDoEsgoto("5", 0, noSolo: false), 8, 7, 6, 5));
            Assert.Equal(new[] { 8 }, Atravessados(new SaidaDoEsgoto("7", 0, noSolo: false), 8, 7));
            Assert.Equal(new[] { 8, 7, 6, 5 }, Atravessados(new SaidaDoEsgoto("5", 0, noSolo: true), 8, 7, 6, 5));
            Assert.Equal(new[] { 8, 7 }, Atravessados(null, 8, 7));
        }

        /// <summary>No que só tem o esgoto no teto nada é conferido: uma pendência dele deixaria "não conferido" um resultado que não
        /// depende dele. O de baixo conta sempre, como sem a saída.</summary>
        [Fact]
        public void NotasNaoSaoDoPavimentoQueSoTemOEsgotoNoTeto()
        {
            MethodInfo dasNotas = Tipo("CaminhoDaSessao").GetMethod("DasNotas", Interno).MakeGenericMethod(typeof(int));
            IReadOnlyList<int> DasNotas(SaidaDoEsgoto saida, params int[] daAnalise) =>
                (IReadOnlyList<int>)dasNotas.Invoke(null, new object[] { daAnalise, saida });

            Assert.Equal(new[] { 8, 7, 6 }, DasNotas(new SaidaDoEsgoto("5", 0, noSolo: false), 8, 7, 6, 5));
            Assert.Equal(new[] { 8, 7 }, DasNotas(new SaidaDoEsgoto("7", 0, noSolo: false), 8, 7)); // o de baixo
            Assert.Equal(new[] { 8, 7, 6, 5 }, DasNotas(new SaidaDoEsgoto("5", 0, noSolo: true), 8, 7, 6, 5));
            Assert.Equal(new[] { 8 }, DasNotas(new SaidaDoEsgoto("8", 0, noSolo: true), 8)); // De baixo em Nenhum
            Assert.Equal(new[] { 8, 7 }, DasNotas(null, 8, 7));
        }

        /// <summary>Um prédio de 3 em 3 m, com o pavimento 8, a 24 m, analisado. O esgoto corre no teto do 5.</summary>
        [Theory]
        [InlineData(24000d, "7 6", 8)]
        [InlineData(21000d, "7 6", 7)]
        [InlineData(20950d, "7 6", 7)] // o osso dele, 50 mm abaixo do acabado
        [InlineData(27000d, "7 6", null)] // acima do analisado
        [InlineData(15000d, "7 6", null)] // o que só tem o esgoto no teto
        [InlineData(21000d, "", null)] // o mesmo, quando ele é o de baixo
        [InlineData(25500d, "7 6", 8)] // a 1,5 m dos vizinhos, o nível não é de pavimento nenhum
        [InlineData(null, "7 6", 8)] // a vista não tem nível
        [InlineData(18000d, null, 8)] // sem a saída, nenhum pavimento é perguntado
        public void SemShaftValeNoPavimentoDaPlanta(double? plantaMm, string conferidos, int? esperado) => Assert.Equal(esperado,
            PavimentoDaRegiao(plantaMm, 8, (conferidos ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(int.Parse),
                conferidos == null ? new (int, double)[0] : Enumerable.Range(5, 5).Select(id => (id, 3000d * id))));

        /// <summary>A meio caminho de dois pavimentos, a planta é a do que está na descida.</summary>
        [Fact]
        public void NoEmpateSemShaftFicaNaDescida()
        {
            var predio = new[] { (5, 14000d), (6, 16800d), (7, 19600d), (8, 22400d), (9, 25200d) };
            Assert.All(new[] { predio, predio.Reverse() }, pavimentos =>
            {
                Assert.Equal(8, PavimentoDaRegiao(23800, 8, new[] { 7, 6 }, pavimentos)); // entre o 8 e o 9
                Assert.Equal(6, PavimentoDaRegiao(15400, 8, new[] { 7, 6 }, pavimentos)); // entre o 6 e o 5
            });
        }

        /// <summary>O usuário pode analisar o nível do osso quando a conta dos pavimentos ficou com o do acabado, 50 mm acima, ou com outro
        /// na mesma cota. É o mesmo pavimento, e a região da planta do vizinho conta.</summary>
        [Fact]
        public void PavimentoContadoJuntoDoEscolhidoEOMesmo()
        {
            var predio = new[] { (6, 18000d), (60, 18000d), (70, 20950d), (7, 21000d), (80, 23950d), (8, 24000d), (9, 27000d) };
            int? DaPlanta(double plantaMm) => PavimentoDaRegiao(plantaMm, 80, new[] { 70, 60 }, predio);

            Assert.Equal(new int?[] { 80, 80, 70, 60, null },
                new[] { DaPlanta(24000), DaPlanta(23950), DaPlanta(21000), DaPlanta(18000), DaPlanta(27000) });
        }

        private static int? PavimentoDaRegiao(double? plantaMm, int analisado, IEnumerable<int> conferidos,
            IEnumerable<(int Id, double NivelMm)> pavimentos) => (int?)Tipo("CaminhoDaSessao").GetMethod("PavimentoDaRegiao", Interno)
                .Invoke(null, new object[] { plantaMm, analisado, conferidos.ToList(), pavimentos.ToList() });

        /// <summary>A vaga e a peça são do pavimento em que foram lidas; "Sem shaft", do da planta dela; "Sem shaft e sem tubo", de
        /// todos.</summary>
        [Fact]
        public void CadaPavimentoDoCaminhoLevaOQueEDele()
        {
            RegiaoEmPlanta[] vagas = { Regiao(1), Regiao(2) }, semTubo = { Regiao(3) };
            PecaLida[] pecas = { new PecaLida(TipoDePeca.Chuveiro, Regiao(8), 24000, 24100, "Chuveiro 1 (ARQ)"),
                new PecaLida(TipoDePeca.Chuveiro, Regiao(9), 21000, 21100, "Chuveiro 2 (ARQ)") };
            var semShaft = new[] { SemShaft(21000, 4), SemShaft(24000, 5, 10), SemShaft(27000, 6), SemShaft(null, 7) };
            var saida = new SaidaDoEsgoto("Tipo 6", 18000, noSolo: false);

            var (caminho, avisos) = Montar(saida, semShaft, semTubo, (8, new[] { vagas[0] }, new[] { pecas[0] }),
                (7, new[] { vagas[1] }, new[] { pecas[1] }));

            Assert.Equal(("Tipo 8", 24000d), (caminho.Analisado.Nome, caminho.Analisado.Pavimento.NivelMm));
            Assert.Equal(semShaft[1].Areas.Concat(semShaft[3].Areas), caminho.Analisado.AreasSemShaft);
            Assert.Equal(new[] { vagas[0] }, caminho.Analisado.Vagas);
            Assert.Equal(new[] { pecas[0] }, caminho.Analisado.Pecas);
            PavimentoDaDescida deBaixo = Assert.Single(caminho.Pavimentos);
            Assert.Equal(("Tipo 7", 21000d), (deBaixo.Nome, deBaixo.Pavimento.NivelMm));
            Assert.Equal(semShaft[0].Areas, deBaixo.AreasSemShaft);
            Assert.Equal(new[] { vagas[1] }, deBaixo.Vagas);
            Assert.Equal(new[] { pecas[1] }, deBaixo.Pecas);
            Assert.Equal(semTubo, caminho.AreasSemTubo);
            Assert.Same(saida, caminho.Saida);
            Assert.Equal(new[] { "1 região Sem shaft da planta de Tipo 9 não contou: a descida não passa por esse pavimento." }, avisos);
        }

        /// <summary>A conta é de regiões, como na janela, e uma pode ter mais de uma área. A planta do osso é do pavimento dele.</summary>
        [Fact]
        public void SemShaftDeForaDaDescidaSaiEmUmAvisoPorPavimento()
        {
            var (caminho, avisos) = Montar(NoTetoDo5, new[] { SemShaft(14950, 1), SemShaft(27000, 2, 3), SemShaft(15000, 4) }, NadaMarcado,
                SoOPavimento(8), SoOPavimento(7), SoOPavimento(6));

            Assert.Empty(AreasSemShaft(caminho));
            Assert.Equal(new[]
            {
                "2 regiões Sem shaft da planta de Tipo 5 não contaram: a descida não passa por esse pavimento.",
                "1 região Sem shaft da planta de Tipo 9 não contou: a descida não passa por esse pavimento.",
            }, avisos);
        }

        /// <summary>Levados os tubos para a transição, a região do tipo tiraria lugares do pavimento de baixo sem dizer por quê. Na volta
        /// ao tipo, ela conta de novo.</summary>
        [Fact]
        public void SemShaftDoTipoNaoContaNaTransicaoEContaNaVolta()
        {
            var doTipo = new[] { SemShaft(24000, 1) };

            var (transicao, avisos) = Montar(NoTetoDo5, doTipo, NadaMarcado, SoOPavimento(7), SoOPavimento(6));
            var (volta, avisosDaVolta) = Montar(NoTetoDo5, doTipo, NadaMarcado, SoOPavimento(8), SoOPavimento(7), SoOPavimento(6));

            Assert.Empty(AreasSemShaft(transicao));
            Assert.Equal(new[] { "1 região Sem shaft da planta de Tipo 8 não contou: a descida não passa por esse pavimento." }, avisos);
            Assert.Equal(doTipo[0].Areas, volta.Analisado.AreasSemShaft);
            Assert.Empty(avisosDaVolta);
        }

        private static readonly SaidaDoEsgoto NoTetoDo5 = new SaidaDoEsgoto("Tipo 5", 15000, noSolo: false);
        private static readonly RegiaoEmPlanta[] NadaMarcado = new RegiaoEmPlanta[0];

        private static (int, RegiaoEmPlanta[], PecaLida[]) SoOPavimento(int tipo) => (tipo, new RegiaoEmPlanta[0], new PecaLida[0]);

        private static IEnumerable<RegiaoEmPlanta> AreasSemShaft(CaminhoDaDescida caminho) =>
            caminho.Pavimentos.Prepend(caminho.Analisado).SelectMany(pavimento => pavimento.AreasSemShaft);

        private static RegiaoEmPlanta Regiao(int numero) =>
            new RegiaoEmPlanta(Retangulo(200 * numero, 0, 200 * numero + 100, 100));

        /// <summary>Uma região do Revit, com uma ou mais áreas.</summary>
        private static (double? PlantaMm, IReadOnlyList<RegiaoEmPlanta> Areas) SemShaft(double? plantaMm, params int[] areas) =>
            (plantaMm, areas.Select(Regiao).ToList());

        /// <summary>O que a sessão monta num prédio do Tipo 5 ao Tipo 9, de 3 em 3 m, com o Tipo 8 a 24 m.</summary>
        /// <param name="atravessados">Do analisado para baixo.</param>
        private static (CaminhoDaDescida Caminho, IReadOnlyList<string> Avisos) Montar(SaidaDoEsgoto saida,
            (double?, IReadOnlyList<RegiaoEmPlanta>)[] semShaft, RegiaoEmPlanta[] semTubo,
            params (int Tipo, RegiaoEmPlanta[] Vagas, PecaLida[] Pecas)[] atravessados)
        {
            Type leitura = Tipo("LeituraDoPavimento");
            Array lidos = Array.CreateInstance(typeof(ValueTuple<,,>).MakeGenericType(typeof(int), typeof(string), leitura),
                atravessados.Length);
            for (int i = 0; i < lidos.Length; i++)
            {
                var (tipo, vagas, pecas) = atravessados[i];
                var pavimento = new PavimentoLido(3000 * tipo, 3000 * tipo + 3000, new Prisma[0]);
                lidos.SetValue(Activator.CreateInstance(lidos.GetType().GetElementType(), tipo, $"Tipo {tipo}",
                    Criar(leitura, pavimento, vagas, pecas, new string[0])), i);
            }
            var doPredio = Enumerable.Range(5, 5).Select(tipo => (tipo, $"Tipo {tipo}", 3000d * tipo)).ToList();
            return ((CaminhoDaDescida, IReadOnlyList<string>))Tipo("CaminhoDaSessao").GetMethod("Montar", Interno)
                .Invoke(null, new object[] { saida, lidos, semShaft, semTubo, doPredio });
        }

        /// <summary>O painel solto ao lado do chuveiro não separa nada, e é o vidro dele. A vaga e o resto da leitura ficam.</summary>
        [Fact]
        public void VidroDoChuveiroPassaDasPortasEJanelasAsPecas()
        {
            var painel = new Prisma("Porta ou janela 41 (ARQ)", CategoriaDoPrisma.PortaOuJanela,
                new RegiaoEmPlanta(Retangulo(0, 0, 1000, 10)), 12000, 14000);
            var chuveiro = new PecaLida(TipoDePeca.Chuveiro, new RegiaoEmPlanta(Retangulo(400, 500, 600, 700)), 14000, 14100,
                "Chuveiro 7 (ARQ)");
            RegiaoEmPlanta[] vagas = { new RegiaoEmPlanta(Retangulo(5000, 0, 7500, 5000)) };
            Type classe = Tipo("LeituraDoPavimento");
            object lido = Criar(classe, new PavimentoLido(12000, 15000, new[] { painel }), vagas, new[] { chuveiro },
                new[] { painel.Referencia });

            object separado = Tipo("ColetorDoPavimento").GetMethod("SemVidroDeBox", Interno)
                .Invoke(null, new[] { lido, CancellationToken.None });

            object Valor(string propriedade) => classe.GetProperty(propriedade, Interno).GetValue(separado);
            Assert.Empty(((PavimentoLido)Valor("Pavimento")).Elementos);
            Assert.Equal(new[] { TipoDePeca.Chuveiro, TipoDePeca.Box },
                ((IReadOnlyList<PecaLida>)Valor("Pecas")).Select(peca => peca.Tipo));
            Assert.Same(vagas, Valor("Vagas"));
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

        [Theory]
        [InlineData(TipoDePeca.Bancada)]
        [InlineData(TipoDePeca.Box)]
        public void GuardaAsEnvoltoriasSeparadasParaConferirAReserva(TipoDePeca tipo)
        {
            var blocos = Lista(new[] { Bloco(12000, 12800, Retangulo(0, 0, 50, 450)),
                Bloco(12800, 12900, Retangulo(0, 0, 600, 50)) });
            var peca = (PecaLida)Tipo("LeitorDePecas").GetMethod("Medir", Interno)
                .Invoke(null, new object[] { tipo, blocos, "Peça 7", null });
            var partes = (IReadOnlyList<(RegiaoEmPlanta Corpo, double FundoMm, double TopoMm)>)
                typeof(PecaLida).GetProperty("Partes", Interno).GetValue(peca);
            Assert.Equal(2, partes.Count);
            Assert.Equal((12000d, 12800d), (partes[0].FundoMm, partes[0].TopoMm));
            Assert.True(peca.Corpo.Contem(P(200, 200)));
            Assert.All(partes, p => Assert.False(p.Corpo.Contem(P(200, 200))));
        }

        [Fact]
        public void NaoOfereceAQuinaVaziaDoArmarioEmLComoFundo()
        {
            PecaLida Armario(params object[] blocos) => (PecaLida)Tipo("LeitorDePecas").GetMethod("Medir", Interno)
                .Invoke(null, new object[] { TipoDePeca.Armario, Lista(blocos), "Armário 7", new Ponto(0, 1, 0) });
            object fundo = Bloco(12000, Retangulo(0, 0, 1200, 500));
            object lateral = Bloco(12000, Retangulo(0, 500, 400, 1200));
            Assert.True(Armario(fundo).Frente.HasValue);
            var emL = Armario(fundo, lateral);
            Assert.Equal(TipoDePeca.Armario, emL.Tipo);
            Assert.Null(emL.Frente);
        }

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
            .Invoke(null, new object[] { TipoDePeca.Lavatorio, Lista(blocos), "Lavatório 7", null });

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
