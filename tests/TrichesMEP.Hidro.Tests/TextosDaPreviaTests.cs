using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    /// <summary>O que a prévia do One Click diz a partir da opção e da montagem, sem o Revit aberto.</summary>
    public sealed class TextosDaPreviaTests
    {
        private const string Espaco = "TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.";
        private const BindingFlags Membros = BindingFlags.Instance | BindingFlags.NonPublic, Estatico = BindingFlags.Static | BindingFlags.NonPublic;

        private static Type Tipo(string nome) => Repositorio.Produto("TrichesMEP.Hidro").GetType(nome, true);

        private static string Fonte(string arquivo) =>
            File.ReadAllText(Path.Combine(Repositorio.Raiz, "src", "TrichesMEP.Hidro", "Revit", "ModelagemHidrossanitaria", arquivo));

        private const string Coletor = "O ajuste de cota foi conferido só no cálculo do traçado. Coletor: baixe a linha inteira, com as ligações dela, e confira " +
            "forro e vigas. Baixar só a boca tira declividade do tubo.", Caixa = " Caixa: a rede sobe junto. Confira a grelha no piso acabado, a laje e as vigas.";

        // A aba Pendências mostra a mesma montagem da barra. Com a viga a menos que o ajuste, nenhuma das duas oferece subir a caixa, e a linha da
        // conferência não fala dela. Com a bacia a 1808,4 mm o coletor também não resolve, e essa linha some.
        [Theory]
        [InlineData(350, -3.674, 300d, Coletor + Caixa)]
        [InlineData(350, -3.674, 4.96, Coletor)]
        [InlineData(350, -3.674, null, Coletor)]
        [InlineData(1808.4, -3.754, 4.96, null)]
        public void OsDetalhesDaoOConselhoDeCotaComAFolgaDaMontagem(double bacia, double boca, double? folga, string aConfirmar)
        {
            var (pecas, opcao) = BanheiroSemQueda(bacia, boca);
            var esperadas = new[] { opcao.FaltaDeQueda.AvisoComFolgaDeViga(folga), aConfirmar }.Where(p => p != null).Concat(opcao.Pendencias.Skip(2));
            Assert.Equal(esperadas.Select(p => "•  " + p), PendenciasNosDetalhes(pecas, opcao, Montagem(folga)));
            Assert.Equal(opcao.Pendencias.Select(p => "•  " + p), PendenciasNosDetalhes(pecas, opcao, null));
        }

        // O Core só avisa que o tubo está abaixo do mínimo se o destino disser que a boca é de tubo. Quem diz é a camada Revit, que só a bancada
        // exercita. Na derivação ensaiada na prumada a boca é de uma junção, e ela fica sem a marca.
        [Theory]
        [InlineData("DestinosDeDescarga.cs", "BocaDeTubo=e is Pipe")]
        [InlineData("PrumadaDeDescarga.cs", "BocaDeTubo=c.Owner is Pipe")]
        public void ODestinoDizQueABocaEDeTubo(string arquivo, string marca) => Assert.Contains(marca, Fonte(arquivo));

        // A regra e o limite de 0,5 mm são do Core (PlanoInspecaoTests). Aqui se confere que a busca de colunas de ventilação usa essa regra, e
        // não outra tolerância em planta: um tubo de 3 m com 0,02 mm de desvio é uma coluna.
        [Fact]
        public void AColunaDeVentilacaoEReconhecidaPelaRegraDaInspecao()
        {
            string fonte = Fonte("DestinosVentilacao.cs");
            Assert.Contains("if (!PlanoInspecao.EhColuna(a, b)) continue;", fonte);
            Assert.DoesNotContain("Medida.Epsilon", fonte);
        }

        // A recusa nomeia as chegadas que o ensaio não alcançou, como a prévia nomeia as conferidas.
        [Fact]
        public void ARecusaDizQuaisChegadasFaltouConferir()
        {
            var destinos = new[] { TipoTrechoSanitario.Esgoto, TipoTrechoSanitario.Gordura, TipoTrechoSanitario.Servico }
                .Select((rede, i) => new DestinoSanitario(11 + i, 1, rede, new Ponto(0, 0, 0), new Ponto(-1, 0, 0), 100)).ToArray();
            string Recusa(params string[] conferidos) => (string)Tipo(Espaco + "MontagemVisualDaPrevia").GetMethod("EncaixesSemConferencia", Membros)
                .Invoke(Montagem(null, conferidos), new object[] { destinos });
            Assert.Equal("Faltou conferir o encaixe das chegadas Esgoto · destino 11, boca 1 e Servico · destino 13, boca 1.",
                Recusa("Gordura · destino 12, boca 1"));
            Assert.Equal("Faltou conferir o encaixe da chegada Gordura · destino 12, boca 1.",
                Recusa("Esgoto · destino 11, boca 1 · joelho ligado à boca do tubo", "Servico · destino 13, boca 1 · aparo no tubo receptor para a luva: 3 mm"));
        }

        // A barra e a lista de recusas só existem com o Revit aberto. As duas dão o conselho com a folga da montagem, e a lista diz o que faltou conferir.
        // O botão Detalhes conta as pendências que a aba mostra.
        // A prévia e a recusa tiram o nome da chegada do mesmo lugar: com nomes diferentes, toda chegada conferida sairia como a conferir.
        [Fact]
        public void ASessaoUsaOsTextosDaMontagem()
        {
            string sessao = Fonte("SessaoImplantacao.cs");
            int Usos(string chamada) => Regex.Matches(sessao, Regex.Escape(chamada)).Count;
            Assert.Equal(2, Usos("FaltaDeQueda.AvisoComFolgaDeViga(montagem.FolgaMinimaComprovadaMm)"));
            Assert.Equal(1, Usos("Concat(Selecionada.Rede.PendenciasComFolgaDeViga(montagem.FolgaMinimaComprovadaMm))"));
            Assert.Equal(1, Usos("estado.AddRange(Selecionada.Rede.AvisosDeTuboIngreme)")); // O tubo íngreme aparece na barra, sem abrir Detalhes.
            Assert.Equal(1, Usos("motivos.Add(montagem.EncaixesSemConferencia(opcao.Rede.DestinosAtendidos))"));
            Assert.Contains("string local = DestinosDeDescarga.Nome(d);", Fonte("ConexoesDaPrevia.cs"));
        }

        // O tubo com mais de 5% deixa a barra vermelha, como a falta de queda, a viga e a chegada impedida.
        [Fact]
        public void ABarraFicaVermelhaComOTuboIngreme()
        {
            bool Vermelha(AlternativaSanitaria rede, string[] vigas = null, string[] chegadas = null) => (bool)Tipo(Espaco + "MontagemVisualDaPrevia")
                .GetMethod("PedeAtencao", Membros).Invoke(Montagem(null, new string[0], vigas ?? new string[0], chegadas ?? new string[0]), new object[] { rede });
            AlternativaSanitaria semAviso = ComLavatorio(80), ingreme = ComLavatorio(50);
            Assert.Empty(semAviso.AvisosDeTuboIngreme);
            Assert.Single(ingreme.AvisosDeTuboIngreme);
            Assert.False(Vermelha(semAviso));
            Assert.True(Vermelha(ingreme));
            Assert.True(Vermelha(BanheiroSemQueda(350, -3.674).Opcao));
            Assert.True(Vermelha(semAviso, vigas: new[] { "O tubo atravessa a viga." }));
            Assert.True(Vermelha(semAviso, chegadas: new[] { "A boca está ocupada." }));
            Assert.Contains("_situacao.Foreground = montagem.PedeAtencao(Selecionada.Rede)", Fonte("SessaoImplantacao.cs"));
        }

        // Um lavatório a 400 mm da entrada da caixa. A 80 mm de altura cabe a descida a 45°. A 50 mm, o tubo chega com 12,5%.
        private static AlternativaSanitaria ComLavatorio(double cotaMm) => PlanejadorSanitario.Gerar(new[]
        {
            new PecaSanitaria(1, TipoPecaSanitaria.Bacia, new Ponto(-1000, -450, 300), 100) { DirecaoSaida = new Ponto(0, 0, -1) },
            new PecaSanitaria(2, TipoPecaSanitaria.CaixaSifonada, new Ponto(90, -150, -100), 50)
            {
                DirecaoSaida = new Ponto(0, -1, 0), DiametroCorpoMm = 200, FechoHidricoMm = 50,
                Entradas = new[] { new EntradaCaixaSanitaria(new Ponto(0, 0, 0), 40) { Direcao = new Ponto(0, 1, 0) } }
            },
            new PecaSanitaria(3, TipoPecaSanitaria.Lavatorio, new Ponto(0, 400, cotaMm), 40) { DirecaoSaida = new Ponto(0, -1, 0) }
        })[0];

        // Uma bacia e uma caixa sifonada a 466 mm da junção. Os 2% do DN 50 chegam a -8,674 mm: a boca a -3,674 fica 5 mm acima.
        private static (PecaSanitaria[] Pecas, AlternativaSanitaria Opcao) BanheiroSemQueda(double cotaDaBacia, double cotaDaBoca)
        {
            double r = Math.Sqrt(.5), n = Math.Sqrt(1.0001);
            var pecas = new[]
            {
                new PecaSanitaria(1, TipoPecaSanitaria.CaixaSifonada, new Ponto(-62.5 - 466 * r, 466 * r, 0), 50) { DirecaoSaida = new Ponto(r, -r, 0) },
                new PecaSanitaria(2, TipoPecaSanitaria.Bacia, new Ponto(-509.5, 0, cotaDaBacia), 100) { DirecaoSaida = new Ponto(0, 0, -1) }
            };
            var boca = new DestinoSanitario(3, 0, TipoTrechoSanitario.Esgoto, new Ponto(0, 0, cotaDaBoca), new Ponto(-1 / n, 0, .01 / n), 100);
            var opcao = PlanejadorSanitario.Gerar(pecas, new[] { boca }).Single(o => o.AvisoDeQueda != null);
            Assert.True(opcao.FaltaDeQueda.SubirCaixaResolve);
            return (pecas, opcao);
        }

        private static object Montagem(double? folgaDeVigaMm, params string[] conferidos) =>
            Montagem(folgaDeVigaMm, conferidos, new string[0], new string[0]);

        private static object Montagem(double? folgaDeVigaMm, string[] conferidos, string[] interferencias, string[] impedimentos)
        {
            Type tipoVigas = Tipo(Espaco + "VigasDaPrevia"), tipoMontagem = Tipo(Espaco + "MontagemVisualDaPrevia");
            object vigas = Activator.CreateInstance(tipoVigas, nonPublic: true);
            tipoVigas.GetProperty("FolgaMm", Membros).SetValue(vigas, folgaDeVigaMm);
            ((HashSet<string>)tipoVigas.GetField("Interferencias", Membros).GetValue(vigas)).UnionWith(interferencias);
            Array Nenhum(string tipo) => Array.CreateInstance(Tipo(Espaco + tipo), 0);
            var textos = new string[0];
            return Activator.CreateInstance(tipoMontagem, Membros, null, new object[]
                { Nenhum("EixoTuboDaPrevia"), Nenhum("ConexaoVisualDaPrevia"), textos, textos, conferidos, impedimentos, vigas, 0 }, null);
        }

        private static string[] PendenciasNosDetalhes(PecaSanitaria[] pecas, AlternativaSanitaria opcao, object montagem)
        {
            string[] textos = null;
            Exception erro = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var janela = (Window)Tipo("TrichesMEP.Hidro.Janelas.JanelaOneClickModelling").GetMethod("Montar", Estatico)
                        .Invoke(null, new[] { pecas, new[] { opcao }, new string[0], montagem });
                    textos = Descendentes(janela).OfType<TextBlock>().Select(t => t.Text).Where(t => t.StartsWith("•")).ToArray();
                }
                catch (Exception ex) { erro = ex; }
                finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            Assert.Null(erro);
            return textos;
        }

        private static IEnumerable<DependencyObject> Descendentes(DependencyObject raiz) =>
            LogicalTreeHelper.GetChildren(raiz).OfType<DependencyObject>().SelectMany(f => new[] { f }.Concat(Descendentes(f)));
    }
}
