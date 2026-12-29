using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    /// <summary>A prévia do Analisar Shafts, sem o Revit: em que plantas ela aparece, o que cada uma mostra e as faces que ela desenha. O
    /// nível N se chama "Tipo N".</summary>
    public sealed class PreviaShaftsTests
    {
        private const BindingFlags Interno = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic;

        private static Type Tipo(string nome) =>
            Repositorio.Produto("TrichesMEP.Hidro").GetType("TrichesMEP.Hidro.Revit.Shafts." + nome, true);
        private static Type IdDoRevit => Repositorio.Produto("RevitAPI").GetType("Autodesk.Revit.DB.ElementId", true);
        private static object Id(int? id) => id == null ? null : Activator.CreateInstance(IdDoRevit, id.Value);

        private static readonly LocalDeShaft Shaft = new LocalDeShaft(new Ponto(0, 0, 0), new Ponto(1, 0, 0),
            new DimensoesDoShaft(750, 120), "Parede 1", 0, doUsuario: false);

        /// <summary>O analisado é o Tipo 8.</summary>
        private static object Analise(int? abaixo, params int[] plantas) => ComPlano(null, abaixo, plantas);

        private static object ComPlano(PlanoDeTransicoes plano, int? abaixo, params int[] plantas)
        {
            var nenhum = new LocalAnalisado[0];
            var resultado = new ResultadoDaAnalise(nenhum, nenhum, new string[0], new string[0], null, null);
            typeof(ResultadoDaAnalise).GetProperty(nameof(ResultadoDaAnalise.Plano)).SetValue(resultado, plano);
            Array ids = Array.CreateInstance(IdDoRevit, plantas.Length);
            for (int i = 0; i < plantas.Length; i++) ids.SetValue(Id(plantas[i]), i);
            return Activator.CreateInstance(Tipo("Analise"), Interno, null, new[] { null, resultado, Id(8), Id(abaixo), ids }, null);
        }

        /// <summary>Com esgoto e pluvial até a saída e a ventilação só no primeiro pavimento do caminho.</summary>
        private static LocalAnalisado Local(bool comDescida)
        {
            PavimentoDaDescida Pavimento(string nome) => new PavimentoDaDescida(nome, new PavimentoLido(0, 3000, new Prisma[0]),
                new RegiaoEmPlanta[0], new RegiaoEmPlanta[0], new PecaLida[0]);
            TuboDaDescida Tubo(RedeDaPrumada rede, double x) => new TuboDaDescida(rede, 100, 101.6, new Ponto(x, 0, 0));
            var caminho = new CaminhoDaDescida(Pavimento("Tipo 8"), new[] { Pavimento("Tipo 7"), Pavimento("Tipo 6") },
                new SaidaDoEsgoto("Tipo 5", 0, noSolo: false), new RegiaoEmPlanta[0]);
            var descida = new DescidaReta(caminho, SituacaoDaDescida.ChegaAoFim, 3, null, null, new ObstaculoDaDescida[0],
                new[] { Tubo(RedeDaPrumada.Esgoto, 0), Tubo(RedeDaPrumada.Ventilacao, 112), Tubo(RedeDaPrumada.Pluvial, 224) }, 1,
                new TuboPedido[0], 344.8);
            return new LocalAnalisado(Shaft, new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, null, new string[0]),
                new[] { new Rota(new Ponto[0], 1000, 50, new string[0], new string[0]) }, null, new string[0], redes: 1,
                comDescida ? descida : null);
        }

        /// <summary>"rota Esgoto (Ventilacao)", com o que sai só no contorno entre parênteses. Nulo quando a planta não mostra o local.
        /// </summary>
        private static string Mostra(int? nivel, bool comDescida, object analise)
        {
            PrumadaNaPlanta naPlanta = NaPlanta(nivel, Local(comDescida), analise);
            return naPlanta == null ? null : string.Join(" ", naPlanta.Tubos.Select(t => naPlanta.Preenchidos.Contains(t) ? $"{t.Rede}"
                : $"({t.Rede})").Prepend(naPlanta.Trecho1.Count > 0 ? "rota" : "sem rota"));
        }

        private static PrumadaNaPlanta NaPlanta(int? nivel, LocalAnalisado local, object analise) =>
            (PrumadaNaPlanta)Tipo("LocalNaPlanta").GetMethod("De", Interno).Invoke(null, new[] { Id(nivel), local, analise });

        [Theory]
        [InlineData(8, "rota Esgoto (Ventilacao) Pluvial")]
        [InlineData(7, "rota Esgoto (Ventilacao) Pluvial")]
        [InlineData(6, "sem rota Esgoto Pluvial")] // a ventilação acabou no de cima
        [InlineData(5, null)] // só tem o esgoto no teto
        [InlineData(9, null)]
        [InlineData(null, null)] // a vista não é planta de piso
        public void CadaPavimentoDoCaminhoMostraOsTubosQuePassamNele(int? nivel, string esperado) =>
            Assert.Equal(esperado, Mostra(nivel, comDescida: true, Analise(7, 8, 7, 6)));

        /// <summary>Só na planta em que o desvio corre: o pluvial no caminho troca o verde pela cor de aviso, na partida e na chegada.</summary>
        [Theory]
        [InlineData(8, "Pluvial 1000, Pluvial 2224", "Esgoto")]
        [InlineData(7, "", "Esgoto Pluvial")]
        public void PluvialNoCaminhoDoDesvioSaiNaCorDeAviso(int nivel, string atingidos, string preenchidos)
        {
            var modelo = Local(comDescida: true);
            TuboDaDescida Tubo(RedeDaPrumada rede, double x) => new TuboDaDescida(rede, 100, 101.6, new Ponto(x, 0, 0));
            var descida = new DescidaReta(modelo.Descida.Caminho, SituacaoDaDescida.ChegaAoFim, 3, null, null, new ObstaculoDaDescida[0],
                new[] { Tubo(RedeDaPrumada.Esgoto, 2336), Tubo(RedeDaPrumada.Pluvial, 2224) }, 0, new TuboPedido[0], 344.8);
            var prumadas = new[] { new PrumadaDeEntrada("Esgoto", RedeDaPrumada.Esgoto, new Ponto(0, 0, 0), 100, 101.6, 1),
                new PrumadaDeEntrada("Pluvial", RedeDaPrumada.Pluvial, new Ponto(1000, 0, 0), 100, 101.6, null) };
            var rota = new Rota(new[] { new Ponto(0, 0, 2800), new Ponto(2336, 0, 2770) }, 2336, 50, new string[0], new string[0]);
            var local = new LocalAnalisado(new LocalDeShaft(new Ponto(2280, 0, 0), new Ponto(1, 0, 0), new DimensoesDoShaft(450, 120),
                "Parede 1", 0, false), modelo.Verificacao, new[] { rota }, null, new string[0], 1, descida);
            typeof(LocalAnalisado).GetProperty(nameof(LocalAnalisado.Simulacao)).SetValue(local, SimulacaoDoDesvio.De(local, prumadas));

            PrumadaNaPlanta naPlanta = NaPlanta(nivel, local, Analise(7, 8, 7, 6));
            Assert.Equal(atingidos, string.Join(", ", naPlanta.Atingidos.Select(t => $"{t.Rede} {t.Centro.X}")));
            Assert.Equal(preenchidos, string.Join(" ", naPlanta.Preenchidos.Select(t => t.Rede)));
        }

        [Fact]
        public void ComASaidaNoTetoDoDeBaixoELeSoMostraARota()
        {
            Assert.Equal("rota Esgoto (Ventilacao) Pluvial", Mostra(8, comDescida: true, Analise(7, 8)));
            Assert.Equal("rota", Mostra(7, comDescida: true, Analise(7, 8)));
        }

        /// <summary>Sem a saída, no reprovado e com Destino.</summary>
        [Theory]
        [InlineData(8, "rota")]
        [InlineData(7, "rota")]
        [InlineData(6, null)]
        public void SemDescidaSoOAnalisadoEODeBaixoMostramOLocal(int? nivel, string esperado) =>
            Assert.Equal(esperado, Mostra(nivel, comDescida: false, Analise(7, 8, 7, 6)));

        [Theory]
        [InlineData(true, null, "Abra a planta de Tipo 8 ou de um pavimento abaixo dele, até Tipo 6, para ver o local.", 8, 7, 6)]
        [InlineData(true, 6, "Abra a planta de Tipo 8 ou de um pavimento abaixo dele, até Tipo 7, para ver o local.", 8, 7, 6)] // apagado
        [InlineData(true, null, "Abra a planta de Tipo 8 ou de Tipo 7 para ver o local.", 8)] // a saída é no teto do de baixo
        [InlineData(false, null, "Abra a planta de Tipo 8 ou de Tipo 7 para ver o local.", 8, 7, 6)]
        [InlineData(false, 7, "Abra a planta de Tipo 8 para ver o local.", 8, 7, 6)]
        public void EmOutraPlantaAFraseDizQualAbrir(bool comDescida, int? apagado, string esperado, params int[] plantas) =>
            Assert.Equal(esperado, OndeVer(comDescida, Analise(7, plantas), id => id == apagado ? null : $"Tipo {id}"));

        [Fact]
        public void SemPavimentoNoCaminhoAFraseSoTemOAnalisado()
        {
            Assert.Equal("Abra a planta de Tipo 8 para ver o local.", OndeVer(true, Analise(null, 8), id => $"Tipo {id}"));
            Assert.Equal("Abra a planta de Tipo 8 para ver o local.", OndeVer(false, Analise(null, 8), id => $"Tipo {id}"));
            Assert.Null(OndeVer(true, Analise(7, 8, 7), _ => null)); // todos apagados
            Assert.Null(OndeVer(false, Analise(7, 8, 7), _ => null));
        }

        /// <summary>A linha para no Tipo 6, e o plano desvia antes, no Tipo 7.</summary>
        [Fact]
        public void ComOPlanoCadaNivelMostraAPrumadaOndeElaEstaEAFraseDizADoDesvio()
        {
            LocalAnalisado modelo = Local(comDescida: true);
            CaminhoDaDescida caminho = modelo.Descida.Caminho;
            LocalAnalisado Em(double x, CaminhoDaDescida desde, SituacaoDaDescida situacao, LugarNoTipo lugar, params Rota[] rotas)
            {
                var lugarDoShaft = new LocalDeShaft(new Ponto(x, 0, 0), new Ponto(1, 0, 0), new DimensoesDoShaft(200, 120), "Parede 1", 0, false);
                return new LocalAnalisado(lugarDoShaft, modelo.Verificacao, rotas, null, new string[0], 1, new DescidaReta(desde, situacao, 2,
                    null, null, new ObstaculoDaDescida[0], new[] { new TuboDaDescida(RedeDaPrumada.Esgoto, 100, 101.6, lugarDoShaft.Centro) },
                    0, new TuboPedido[0], 121.6), lugar);
            }
            var chuveiro = new Aparelho(TipoDeAparelho.Chuveiro, 1, new[] { new Ponto(0, 0, 0) }, 1, false);
            LocalAnalisado linha = Em(0, caminho, SituacaoDaDescida.Para, new LugarNoTipo("Chuveiro 1", new[] { chuveiro }, 0, false, false, null)),
                reserva = Em(3000, new CaminhoDaDescida(caminho.Pavimentos[0], new[] { caminho.Pavimentos[1] }, caminho.Saida, caminho.AreasSemTubo),
                    SituacaoDaDescida.ChegaAoFim, null, new Rota(new[] { new Ponto(0, 0, 2800), new Ponto(3000, 0, 2770) }, 3000, 50,
                        new string[0], new string[0]));
            var entrada = new PrumadaDeEntrada("Esgoto", RedeDaPrumada.Esgoto, new Ponto(0, 0, 0), 100, 101.6, 1);
            var plano = PlanejamentoDeShafts.Escolher(new[] { linha }, new[] { new OpcaoDeTransicao(new[] { linha }, 0, reserva, new[] { entrada }, 80) },
                default);
            object analise = ComPlano(plano, 7, 8, 7, 6);

            Assert.Null(NaPlanta(8, linha, analise).Proposta);
            Assert.Same(reserva.Local, NaPlanta(7, linha, analise).Proposta);
            Assert.Equal(reserva.Trecho1, NaPlanta(7, linha, analise).Trecho1);
            Assert.Empty(NaPlanta(6, linha, analise).Shafts);
            Assert.Null(NaPlanta(5, linha, analise));
            Assert.Equal("Abra a planta de Tipo 8 ou de um pavimento abaixo dele, até Tipo 6, para ver o local. " +
                "O desvio aparece na planta de Tipo 7.", OndeVer(linha, analise, id => $"Tipo {id}"));
        }

        private static string OndeVer(bool comDescida, object analise, Func<int, string> nome) => OndeVer(Local(comDescida), analise, nome);
        private static string OndeVer(LocalAnalisado local, object analise, Func<int, string> nome) =>
            (string)typeof(PreviaShaftsTests).GetMethod(nameof(OndeVerPorId), Interno).MakeGenericMethod(IdDoRevit)
                .Invoke(null, new[] { local, analise, nome });

        /// <summary>O teste não compila contra a API do Revit: o tipo do id só se sabe ao rodar.</summary>
        private static string OndeVerPorId<TId>(LocalAnalisado local, object analise, Func<int, string> nome)
        {
            Func<TId, string> porId = id => nome((int)IdDoRevit.GetProperty("IntegerValue").GetValue(id));
            return (string)Tipo("LocalNaPlanta").GetMethod("OndeVer", Interno).Invoke(null, new[] { local, analise, porId });
        }

        /// <summary>A sessão e o desenho só rodam no Revit: aqui dá para prender o texto do fonte. Com uma destas ligações trocada, as
        /// contas de LocalNaPlanta continuariam certas, e a prévia sairia errada.</summary>
        [Theory]
        [InlineData("PedidoDaSessao", "return (conta, prumadas, _leitura.Analisado.Id, _leitura.Abaixo?.Id, " +
            "_leitura.Atravessados.Select(pavimento => new ElementId(pavimento.Id)).ToList());")]
        [InlineData("SessaoShafts", "var (conta, prumadas, analisado, abaixo, plantas) = _pedidos.Montar();")]
        [InlineData("SessaoShafts", "new Analise(prumadas, resultado, analisado, abaixo, plantas)")]
        [InlineData("SessaoShafts", "_janela.AtualizarResultado(janela.Escolhido, _janela.Marcados);")] // as marcas ficam
        [InlineData("SessaoShafts", "if (_escolha.Transicao == null) GuardarTipo(null);")] // a análise da transição não perde o tipo
        [InlineData("SessaoShafts", "_escolha.Transicao != null ? _insercao.Tipo : new EstudoDoTipo(")] // nem a transição seguinte
        [InlineData("SessaoShafts", "_estado.Mudou(); if (_insercao.Tipo != null) _insercao.Tipo.Desatualizado = true;")]
        [InlineData("InsercaoPelaJanela", "Tipo?.Receber(locais, codigos, Analise.Prumadas);")]
        [InlineData("SessaoShafts", "ElementId nivel = PreviaRamal.PlantaDePiso(_app.ActiveUIDocument.ActiveGraphicalView)?.GenLevel?.Id;" +
            " PrumadaNaPlanta naPlanta = _local == null ? null : LocalNaPlanta.De(nivel, _local, _insercao.Analise);")]
        [InlineData("PreviaShafts", "naPlanta.Trecho1.SelectMany(rota => Trechos(rota.Pontos.Select(NaPlanta).ToList())).ToList();")]
        [InlineData("PreviaShafts", "if (naPlanta.Trecho2 != null) rotas.AddRange(Tracejado(naPlanta.Trecho2.Pontos.Select(NaPlanta)")]
        [InlineData("PreviaShafts", "shafts.Select(Faixa).ToArray(), naPlanta.Preenchidos.Select(tubo => Faixa(Borda(tubo))).ToArray(),")]
        [InlineData("PreviaShafts", "local.Viavel, naPlanta.Atingidos.Select(tubo => Borda(tubo)")] // na cor de aviso
        [InlineData("PreviaShafts", "shafts.Concat(naPlanta.Tubos.Select(Borda)).SelectMany(")] // o contorno, também da ventilação
        [InlineData("PreviaShafts", "if (naPlanta.Proposta != null) contornos.AddRange(Tracejado(Fechado(")] // e não entra nas faces
        [InlineData("PreviaShafts", "rotas.AddRange(Cruzes(local.Lugar).Select(c => (NaPlanta(c.De), NaPlanta(c.Ate))));")]
        public void ASessaoEODesenhoSeguemOLocalNaPlanta(string arquivo, string trecho)
        {
            string fonte = File.ReadAllText(Path.Combine(Repositorio.Raiz, "src", "TrichesMEP.Hidro", "Revit", "Shafts", arquivo + ".cs"));
            Assert.Contains(trecho, Regex.Replace(fonte, @"\s+", " "));
        }

        [Fact]
        public void CruzesDosAparelhosEmCadaPontoDoLugar()
        {
            var metodo = Tipo("PreviaShafts").GetMethod("Cruzes", Interno);
            IEnumerable<(Ponto De, Ponto Ate)> Linhas(LugarNoTipo lugar) =>
                (IEnumerable<(Ponto, Ponto)>)metodo.Invoke(null, new object[] { lugar });
            var a = new Ponto(400, 100, 0);
            var b = new Ponto(1500, 300, 0);
            var c = new Ponto(1900, 500, 0);
            var pia = new Aparelho(TipoDeAparelho.Pia, 1, new[] { a }, 2, false);
            var servico = new Aparelho(TipoDeAparelho.Servico, 1, new[] { b, c }, 2, false);
            var junto = new LugarNoTipo("Pia 1 e Serviço 1", new[] { pia, servico }, 300, false, false, null);
            var linhas = Linhas(junto).ToList();
            foreach (Ponto ponto in new[] { a, b, c })
            {
                var cruz = linhas.Where(l => l.De.X + l.Ate.X == 2 * ponto.X && l.De.Y + l.Ate.Y == 2 * ponto.Y).ToList();
                Assert.Single(cruz, l => l.De.X == l.Ate.X && l.De.Y != l.Ate.Y);
                Assert.Single(cruz, l => l.De.Y == l.Ate.Y && l.De.X != l.Ate.X);
            }
            Assert.Empty(Linhas(null));
            Assert.Empty(Linhas(new LugarNoTipo("Meu ponto 1", Array.Empty<Aparelho>(), null, false, false, null)));
        }

        /// <summary>A face em sentido horário fica de costas para quem olha a planta. Os triângulos são os de LoteDaPrevia.EnviarFaixas.
        /// </summary>
        [Fact]
        public void AsFacesCobremOShaftEOTuboEFicamVoltadasParaAPlanta()
        {
            MethodInfo emCirculo = Tipo("PreviaShafts").GetMethod("Circulo", Interno),
                emFaixa = Tipo("PreviaShafts").GetMethod("Faixa", Interno).MakeGenericMethod(typeof(Ponto));
            double AreaMm2(Ponto[] contorno)
            {
                var faixa = (Ponto[])emFaixa.Invoke(null, new object[] { contorno });
                double soma = 0;
                for (int i = 0; i + 3 < faixa.Length; i += 2)
                    foreach (var (a, b, c) in new[] { (faixa[i], faixa[i + 1], faixa[i + 2]), (faixa[i + 1], faixa[i + 3], faixa[i + 2]) })
                    {
                        double area = ((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X)) / 2;
                        Assert.True(area > 0, $"Triângulo {i} de costas.");
                        soma += area;
                    }
                return soma;
            }
            Assert.Equal(750 * 120, AreaMm2(Shaft.Retangulo.ToArray()), 6);

            var tubo = new TuboDaDescida(RedeDaPrumada.Esgoto, 100, 101.6, new Ponto(3000, -2000, 0));
            var circulo = (Ponto[])emCirculo.Invoke(null, new object[] { tubo });
            Assert.All(circulo, p => Assert.Equal(50.8 * 50.8, Math.Pow(p.X - 3000, 2) + Math.Pow(p.Y + 2000, 2), 6));
            // o polígono de 24 lados tem 98,9% da área do círculo
            Assert.InRange(AreaMm2(circulo) / (Math.PI * 50.8 * 50.8), 0.988, 1);
        }
    }
}
