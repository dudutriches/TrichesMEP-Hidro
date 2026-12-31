using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    // O aviso de queda recomenda um ajuste de cota. Aqui o ajuste é aplicado ao banheiro inteiro, e o motor roda de novo.
    public class AjustesDeQuedaTests
    {
        private const string Falta5 = "Faltam 5,0 mm de queda até a boca do coletor. ";

        // Banheiro sintético, com o escoamento no X e a boca do coletor na origem em planta. A caixa sai a 45° para a junção, com RamalMm em
        // planta, RetaMm deles em paralelo ao coletor. A bacia fica a BaciaAoLadoMm do eixo dele. O aparelho que chega à caixa, quando há, fica
        // 1 m atrás dela.
        private sealed class Banheiro
        {
            public double FaltaMm = 5, RamalMm = 466, RetaMm, RamalDaBaciaMm = 447, BaciaAoLadoMm, CotaDaBaciaMm = 350;
            // Queda que o aparelho tem além dos 2% até a entrada da caixa; nula sem aparelho.
            public double? FolgaDoRamalMm;
            public TipoPecaSanitaria Aparelho = TipoPecaSanitaria.RaloSeco;
            public Ponto NormalDaBoca = Normal(1);
            public bool BocaDeTubo;
            // A pia e a boca de gordura dela, quando a seleção leva a cozinha junto.
            public (PecaSanitaria Pia, DestinoSanitario Boca)? Cozinha;
            private double _subirCaixaMm, _baixarColetorMm;

            // A boca de um tubo que desce no X com essa declividade, em %.
            public static Ponto Normal(double declividade)
            {
                double q = declividade / 100, n = Math.Sqrt(1 + q * q);
                return new Ponto(-1 / n, 0, q / n);
            }

            public Banheiro ComCaixaMaisAlta(double mm) { var b = (Banheiro)MemberwiseClone(); b._subirCaixaMm = mm; return b; }
            public Banheiro ComColetorMaisBaixo(double mm) { var b = (Banheiro)MemberwiseClone(); b._baixarColetorMm = mm; return b; }

            // Só a opção "Junção na boca do coletor". Nula quando ela não sai.
            public AlternativaSanitaria Desenho()
            {
                try { return Opcoes().SingleOrDefault(o => o.Nome.StartsWith("Junção na boca do coletor")); }
                catch (ArgumentException) { return null; }
            }

            public IReadOnlyList<AlternativaSanitaria> Opcoes()
            {
                double r = Math.Sqrt(.5);
                // 2% até a face da porta lateral, 1% × cos 45° dela ao centro da junção e 1% até a boca.
                double quedaPedida = (RamalMm - 98.3) * .02 + 98.3 * .01 * r + 62.5 * .01;
                Ponto Atras(double mm, double z) => new Ponto(-62.5 - RetaMm - (RamalMm - RetaMm + mm) * r, (RamalMm - RetaMm + mm) * r, z);
                // A família da caixa sobe inteira: a saída e a entrada.
                var caixa = new PecaSanitaria(1, TipoPecaSanitaria.CaixaSifonada, Atras(0, _subirCaixaMm), 50) { DirecaoSaida = new Ponto(r, -r, 0) };
                var pecas = new List<PecaSanitaria>
                {
                    new PecaSanitaria(2, TipoPecaSanitaria.Bacia, new Ponto(-62.5 - RamalDaBaciaMm, BaciaAoLadoMm, CotaDaBaciaMm), 100)
                        { DirecaoSaida = new Ponto(0, 0, -1) }, caixa
                };
                if (FolgaDoRamalMm.HasValue)
                {
                    caixa.Entradas = new[] { new EntradaCaixaSanitaria(Atras(180, 30 + _subirCaixaMm), 40) { Direcao = new Ponto(-r, r, 0) } };
                    pecas.Add(new PecaSanitaria(4, Aparelho, Atras(1180, 30 + 1000 * .02 + FolgaDoRamalMm.Value), 40) { DirecaoSaida = new Ponto(r, -r, 0) });
                }
                var boca = new DestinoSanitario(3, 0, TipoTrechoSanitario.Esgoto, new Ponto(0, 0, FaltaMm - quedaPedida - _baixarColetorMm),
                    NormalDaBoca, 100) { BocaDeTubo = BocaDeTubo };
                if (!Cozinha.HasValue) return PlanejadorSanitario.Gerar(pecas, new[] { boca });
                pecas.Add(Cozinha.Value.Pia);
                return PlanejadorSanitario.Gerar(pecas, new[] { boca, Cozinha.Value.Boca });
            }

            public bool Fecha()
            {
                var opcao = Desenho();
                return opcao != null && opcao.AvisoDeQueda == null;
            }
        }

        // Aplica os dois ajustes no valor do texto e pergunta de novo ao motor: o que é oferecido fecha, e o que não é não fecha.
        private static AlternativaSanitaria DesenhoConferido(Banheiro banheiro)
        {
            var opcao = banheiro.Desenho();
            double medida = double.Parse(Regex.Match(opcao.AvisoDeQueda, @"^Faltam ([\d,]+) mm").Groups[1].Value, CultureInfo.GetCultureInfo("pt-BR"));
            Assert.Equal(opcao.FaltaDeQueda.AjusteMm, medida, 9);
            Assert.Equal(opcao.FaltaDeQueda.BaixarColetorResolve, banheiro.ComColetorMaisBaixo(medida).Fecha());
            Assert.Equal(opcao.FaltaDeQueda.SubirCaixaResolve, banheiro.ComCaixaMaisAlta(medida).Fecha());
            return opcao;
        }

        // O valor é o que falta, arredondado para cima a 0,1 mm, e é com ele que o motor refaz o desenho.
        [Fact]
        public void OfereceOsDoisAjustesQuandoOsDoisFecham()
        {
            var opcao = DesenhoConferido(new Banheiro { FaltaMm = 2.65 });
            Assert.Equal(2.65, opcao.QuedaFaltanteMm, 6);
            Assert.Equal("Faltam 2,7 mm de queda até a boca do coletor. " +
                "O traçado fecha se a linha do coletor baixar ou se a caixa sifonada subir nessa medida.", opcao.AvisoDeQueda);
        }

        // A junção sobe com a caixa, no que falta. Com 200,6 mm de descida na bacia e mínimo de 200, só baixar o coletor resolve.
        [Theory]
        [InlineData(5, "5,0", "195,5")]
        [InlineData(2.65, "2,7", "197,9")]
        public void NaoOfereceSubirACaixaQuandoABaciaPerdeADescida(double falta, string medida, string descida) =>
            Assert.Equal($"Faltam {medida} mm de queda até a boca do coletor. O traçado fecha se a linha do coletor baixar nessa medida. " +
                $"Subir a caixa não resolve: a bacia ficaria com {descida} mm de descida, e o mínimo é 200 mm.",
                DesenhoConferido(new Banheiro { FaltaMm = falta, CotaDaBaciaMm = 197 }).AvisoDeQueda);

        // Com a caixa mais alta, a bacia perde a descida, e o motor passa a outro desenho, que chega à junção pelo outro lado do coletor. O ramal
        // da caixa fica 73 mm mais longo nele, e ainda falta queda.
        [Fact]
        public void NaoOfereceOAjusteQueLevaAOutroDesenhoSemQueda()
        {
            var banheiro = new Banheiro { FaltaMm = 1, RamalMm = 2135, RetaMm = 1400, CotaDaBaciaMm = 163.54 };
            Assert.False(DesenhoConferido(banheiro).FaltaDeQueda.SubirCaixaResolve);
            Assert.Equal(1.46, banheiro.ComCaixaMaisAlta(1).Desenho().QuedaFaltanteMm, 2);
        }

        // O ramal do ralo cruza por cima do da bacia. A bacia sobe com a rede e o ralo não: com 55 mm além dos 2%, os dois se encostam.
        [Fact]
        public void NaoOfereceSubirACaixaQuandoORamalDaBaciaEncostaNoDoRalo()
        {
            Banheiro Cruzado(double folga) => new Banheiro { RamalDaBaciaMm = 900, BaciaAoLadoMm = 1100, FolgaDoRamalMm = folga };
            Assert.True(DesenhoConferido(Cruzado(60)).FaltaDeQueda.SubirCaixaResolve);
            Assert.Equal(Falta5 + "O traçado fecha se a linha do coletor baixar nessa medida. " +
                "Subir a caixa não resolve: o traçado não cabe com ela nessa cota.", DesenhoConferido(Cruzado(55)).AvisoDeQueda);
        }

        // As entradas sobem com a caixa. Com 3 mm além dos 2%, o ralo não chega mais a ela 5 mm acima: o motor recusa. O lavatório sem
        // vínculo físico não é recusado: ele passa a sair direto para o coletor, e o desenho não existe com três saídas. Vale a medida da tela:
        // 4,95 mm bastariam para os 4,92 que faltam, e não para os 5,0 do texto.
        [Theory]
        [InlineData(TipoPecaSanitaria.RaloSeco)]
        [InlineData(TipoPecaSanitaria.Lavatorio)]
        public void NaoOfereceSubirACaixaQuandoORamalQueChegaAElaPerdeAQueda(TipoPecaSanitaria aparelho)
        {
            Assert.True(DesenhoConferido(new Banheiro { Aparelho = aparelho, FolgaDoRamalMm = 20 }).FaltaDeQueda.SubirCaixaResolve);
            foreach (var (falta, folga) in new[] { (5, 3), (4.92, 4.95) })
                Assert.Equal(Falta5 + "O traçado fecha se a linha do coletor baixar nessa medida. " +
                    "Subir a caixa não resolve: um ramal que chega a ela fica sem queda ou sem encaixe.",
                    DesenhoConferido(new Banheiro { Aparelho = aparelho, FaltaMm = falta, FolgaDoRamalMm = folga }).AvisoDeQueda);
        }

        // O ralo fica 40 mm além dos 2% em 1 m: o tubo chega à caixa a 6%, sem altura para a descida a 45°. A pendência sai em toda opção. O
        // desenho fica sozinho com 5 mm de falta, que não fecham nem em linha reta, e com 2,65, porque nenhuma outra rota chega.
        [Theory]
        [InlineData(5, 1)]
        [InlineData(2.65, 1)]
        [InlineData(0, 2)]
        public void TodaOpcaoAvisaDoTuboIngremeNaEntradaDaCaixa(double falta, int quantas)
        {
            var opcoes = new Banheiro { FaltaMm = falta, FolgaDoRamalMm = 40 }.Opcoes();
            Assert.Equal(quantas, opcoes.Count);
            Assert.All(opcoes, o => Assert.Equal("Ralo seco 4: o tubo chega à entrada da caixa com 6%, acima de 5%. " +
                "Suba a saída da peça 17 mm ou baixe 10 mm.", o.Pendencias.Last()));
        }

        // Entre as posições, a escolha olha as bolsas a menos e a redução de cada opção. O acerto do tubo íngreme não pode apagar as duas.
        [Fact]
        public void OAcertoDoTuboIngremeGuardaAPreferenciaDaOpcao()
        {
            object[] Preferencias(double folga) => new Banheiro { RamalMm = 1500, FaltaMm = -10, FolgaDoRamalMm = folga }.Opcoes()
                .Select(o => typeof(AlternativaSanitaria).GetProperty("Preferencia", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(o)).ToArray();
            Assert.Contains((0d, 50d, true), Preferencias(40));
            Assert.Equal(Preferencias(5), Preferencias(40));
        }

        // O tê fica a até 2.399 mm da bacia, pelo tubo, e a 140 mm ou mais da junção. Com a bacia a 1.808,4 mm sobra 0,02 mm. O
        // arredondamento de 4,92 para 5,0 mm alonga a descida dela em 0,08 mm e tira o lugar do tê.
        [Theory]
        [InlineData(null, "O traçado fecha se a caixa sifonada subir nessa medida. Baixar o coletor não resolve: o traçado não cabe com ele nessa cota.")]
        [InlineData(3d, "Baixar o coletor não resolve: o traçado não cabe com ele nessa cota. " +
            "Subir a caixa não resolve: um ramal que chega a ela fica sem queda ou sem encaixe.")]
        public void NaoOfereceBaixarOColetorQuandoOTePerdeOLugar(double? folgaDoRamal, string texto) =>
            Assert.Equal(Falta5 + texto,
                DesenhoConferido(new Banheiro { FaltaMm = 4.92, CotaDaBaciaMm = 1808.4, FolgaDoRamalMm = folgaDoRamal }).AvisoDeQueda);

        // Da menor falta à maior, com a bacia rente ou folgada e o ralo rente ou folgado.
        [Theory]
        [InlineData(0.05)]
        [InlineData(2.65)]
        [InlineData(5)]
        [InlineData(12.34)]
        [InlineData(49.99)]
        public void AOfertaEOMotorDizemOMesmo(double falta)
        {
            foreach (double bacia in new[] { 197d, 215, 350 })
            foreach (double? ralo in new double?[] { null, 3, 60 })
                DesenhoConferido(new Banheiro { FaltaMm = falta, CotaDaBaciaMm = bacia, FolgaDoRamalMm = ralo });
        }

        [Fact]
        public void AsPendenciasPedemAConferenciaSoDoAjusteOferecido()
        {
            const string calculo = "O ajuste de cota foi conferido só no cálculo do traçado. ",
                coletor = "Coletor: baixe a linha inteira, com as ligações dela, e confira forro e vigas. Baixar só a boca tira declividade do tubo.",
                caixa = "Caixa: a rede sobe junto. Confira a grelha no piso acabado, a laje e as vigas.";
            var semTe = new Banheiro { FaltaMm = 4.92, CotaDaBaciaMm = 1808.4 };
            foreach (var (banheiro, texto) in new[]
            {
                (new Banheiro(), calculo + coletor + " " + caixa), (new Banheiro { CotaDaBaciaMm = 197 }, calculo + coletor), (semTe, calculo + caixa)
            })
            {
                var opcao = DesenhoConferido(banheiro);
                Assert.Equal(new[] { opcao.AvisoDeQueda, texto }, opcao.Pendencias.Take(2));
            }
            semTe.FolgaDoRamalMm = 3;
            var nenhum = DesenhoConferido(semTe);
            Assert.Null(nenhum.FaltaDeQueda.AConfirmar);
            Assert.Equal(nenhum.AvisoDeQueda, nenhum.Pendencias[0]);
            Assert.DoesNotContain(nenhum.Pendencias, p => p == null || p.StartsWith(calculo));
        }

        // A rede sobe com a caixa. A folga até a viga vem da montagem no Revit, e é nula quando a conferência das vigas ficou parcial.
        [Theory]
        [InlineData(300d, "O traçado fecha se a linha do coletor baixar ou se a caixa sifonada subir nessa medida.")]
        [InlineData(5d, "O traçado fecha se a linha do coletor baixar ou se a caixa sifonada subir nessa medida.")]
        [InlineData(4.96, "O traçado fecha se a linha do coletor baixar nessa medida. Subir a caixa não está confirmado: a viga mais próxima está a 4,9 mm do traçado.")]
        [InlineData(null, "O traçado fecha se a linha do coletor baixar nessa medida. Subir a caixa não está confirmado: a folga até as vigas não foi conferida.")]
        public void SemFolgaAteAVigaNaoOfereceSubirACaixa(double? folga, string texto) =>
            Assert.Equal(Falta5 + texto, DesenhoConferido(new Banheiro()).FaltaDeQueda.AvisoComFolgaDeViga(folga));

        // A viga só pesa na caixa que o cálculo ofereceu, e a ressalva dela convive com a do coletor.
        [Fact]
        public void AVigaNaoTrocaOMotivoDoCalculo()
        {
            var rente = DesenhoConferido(new Banheiro { CotaDaBaciaMm = 197 }).FaltaDeQueda;
            Assert.Equal(rente.Aviso, rente.AvisoComFolgaDeViga(null));
            Assert.Equal(Falta5 + "Baixar o coletor não resolve: o traçado não cabe com ele nessa cota. " +
                "Subir a caixa não está confirmado: a viga mais próxima está a 0,0 mm do traçado.",
                DesenhoConferido(new Banheiro { FaltaMm = 4.92, CotaDaBaciaMm = 1808.4 }).FaltaDeQueda.AvisoComFolgaDeViga(0));
        }

        // A viga que tira a caixa do aviso tira também a conferência dela: fica a do coletor, ou nenhuma. As outras pendências não mudam.
        [Fact]
        public void SemFolgaAteAVigaAConferenciaNaoPedeACaixa()
        {
            string soColetor = DesenhoConferido(new Banheiro { CotaDaBaciaMm = 197 }).FaltaDeQueda.AConfirmar;
            AlternativaSanitaria dois = DesenhoConferido(new Banheiro()), chega = new Banheiro { FaltaMm = 0 }.Desenho(),
                soCaixa = DesenhoConferido(new Banheiro { FaltaMm = 4.92, CotaDaBaciaMm = 1808.4 });
            foreach (var (opcao, folga, aConfirmar) in new (AlternativaSanitaria, double?, string)[]
                { (dois, 5, dois.FaltaDeQueda.AConfirmar), (dois, 4.96, soColetor), (dois, null, soColetor), (soCaixa, 0, null) })
            {
                var demais = opcao.Pendencias.Skip(2).ToArray();
                Assert.NotEmpty(demais);
                Assert.Equal(new[] { opcao.FaltaDeQueda.AvisoComFolgaDeViga(folga), aConfirmar }.Where(p => p != null).Concat(demais),
                    opcao.PendenciasComFolgaDeViga(folga));
            }
            Assert.Equal(chega.Pendencias, chega.PendenciasComFolgaDeViga(null));
        }

        private static string[] AvisosDoTubo(AlternativaSanitaria opcao) => opcao.Pendencias.Where(p => p.Contains(": o tubo DN ")).ToArray();

        // Baixar só a ponta livre fecha a queda e tira declividade do tubo: num de 1 m a 1%, cada milímetro leva 0,1%. O traçado encaixa na
        // boca dentro da folga da luva, e só a pendência diz que o tubo existente ficou abaixo do mínimo. Meio décimo é ruído do modelo.
        [Theory]
        [InlineData(.4, null)]
        [InlineData(.6, "a 0,94%, abaixo do mínimo usual de 1%")]
        [InlineData(5, "a 0,5%, abaixo do mínimo usual de 1%")]
        [InlineData(10, "a 0%, abaixo do mínimo usual de 1%")]
        [InlineData(10.1, "a 0%, abaixo do mínimo usual de 1%")]
        [InlineData(14, "em contraqueda de 0,4%, e o mínimo usual é 1%")]
        public void AvisaQuandoOTuboDaBocaFicaAbaixoDoMinimo(double falta, string situacao)
        {
            var banheiro = new Banheiro { FaltaMm = falta, BocaDeTubo = true };
            var hoje = DesenhoConferido(banheiro);
            Assert.Empty(AvisosDoTubo(hoje));
            var baixo = banheiro.ComColetorMaisBaixo(hoje.FaltaDeQueda.AjusteMm);
            Assert.True(baixo.Fecha());
            Assert.All(baixo.Opcoes(), o => Assert.Empty(AvisosDoTubo(o)));
            baixo.NormalDaBoca = Banheiro.Normal(1 - falta / 10);
            Assert.True(baixo.Fecha());
            Assert.All(baixo.Opcoes(), o => Assert.Equal(situacao == null ? new string[0]
                : new[] { $"Destino 3: o tubo DN 100 está {situacao}. Confira a declividade dele antes de ligar." }, AvisosDoTubo(o)));
            baixo.BocaDeTubo = false; // A normal da boca de uma conexão não diz a declividade do tubo ligado a ela.
            Assert.All(baixo.Opcoes(), o => Assert.Empty(AvisosDoTubo(o)));
        }

        // Com uma rede em cada destino, o aviso diz qual é o tubo. O mínimo acompanha o diâmetro: 1% é pouco no DN 75 e basta no DN 100.
        [Fact]
        public void OAvisoDizQualTuboEstaAbaixoDoMinimoDele()
        {
            var pecas = new[] { (1, TipoPecaSanitaria.PiaCozinha, 0), (2, TipoPecaSanitaria.Tanque, 8000) }.Select(p =>
                new PecaSanitaria(p.Item1, p.Item2, new Ponto(0, p.Item3, 600), 50) { DirecaoSaida = new Ponto(1, 0, 0) }).ToArray();
            DestinoSanitario Tubo(int id, TipoTrechoSanitario rede, double y, double dn) =>
                new DestinoSanitario(id, 0, rede, new Ponto(4000, y, 516), Banheiro.Normal(1), dn) { BocaDeTubo = true };
            var opcoes = PlanejadorSanitario.Gerar(pecas, new[] { Tubo(10, TipoTrechoSanitario.Gordura, 0, 75), Tubo(11, TipoTrechoSanitario.Servico, 8000, 100) });
            Assert.NotEmpty(opcoes);
            Assert.All(opcoes, o => Assert.Equal("Destino 10: o tubo DN 75 está a 1%, abaixo do mínimo usual de 2%. Confira a declividade dele antes de ligar.",
                Assert.Single(AvisosDoTubo(o))));
        }

        // A espera vertical recebe a rede por cima. Ela não tem declividade que conferir.
        [Fact]
        public void ABocaVerticalDeUmTuboNaoAvisa()
        {
            var opcoes = new Banheiro { FaltaMm = -300, BocaDeTubo = true, NormalDaBoca = new Ponto(0, 0, 1) }.Opcoes();
            Assert.NotEmpty(opcoes);
            Assert.All(opcoes, o => Assert.Empty(AvisosDoTubo(o)));
        }

        // A ventilação entra depois, com as colunas do modelo. O tê fica no meio do espaço entre os 2.399 mm da bacia e os 140 mm da junção:
        // a caixa mais alta encurta a descida da bacia e o leva 2,46 mm para a caixa; o coletor mais baixo, 0,04 mm para a junção.
        private static readonly Banheiro ComTeLimitadoPelaBacia = new Banheiro { FaltaMm = 4.92, CotaDaBaciaMm = 1700 };

        private static IReadOnlyList<AlternativaSanitaria> Ventilar(AlternativaSanitaria opcao, params ColunaVentilacao[] colunas) =>
            EncaminhamentoVentilacao.ProporComSaidas(opcao, 2100, colunas);

        private static bool LigaAColuna(AlternativaSanitaria opcao) => opcao.Pendencias.Any(p => p.StartsWith("Ligação proposta à coluna"));

        // Uma coluna no limite dos 6 m da espera de um desenho, que a espera do outro não alcança.
        private static ColunaVentilacao ColunaSoAoAlcanceDe(AlternativaSanitaria este, AlternativaSanitaria outro)
        {
            Ponto a = este.Trechos.Last(t => t.Tipo == TipoTrechoSanitario.Ventilacao).FimMm, b = outro.Trechos.Last(t => t.Tipo == TipoTrechoSanitario.Ventilacao).FimMm;
            double dx = a.X - b.X, dy = a.Y - b.Y, escala = EncaminhamentoVentilacao.AlcanceMm / Math.Sqrt(dx * dx + dy * dy);
            return new ColunaVentilacao(9, new Ponto(a.X + dx * escala, a.Y + dy * escala, -1000), 6000, 75);
        }

        [Theory]
        [InlineData(true, "O traçado fecha se a linha do coletor baixar nessa medida. Subir a caixa não está confirmado: a ventilação perde a ligação com a coluna.")]
        [InlineData(false, "O traçado fecha se a caixa sifonada subir nessa medida. Baixar o coletor não está confirmado: a ventilação perde a ligação com a coluna.")]
        public void NaoOfereceOAjusteQueTiraAVentilacaoDaColuna(bool caixaPerde, string texto)
        {
            var hoje = DesenhoConferido(ComTeLimitadoPelaBacia);
            AlternativaSanitaria alta = ComTeLimitadoPelaBacia.ComCaixaMaisAlta(5).Desenho(), baixo = ComTeLimitadoPelaBacia.ComColetorMaisBaixo(5).Desenho();
            var coluna = ColunaSoAoAlcanceDe(hoje, caixaPerde ? alta : baixo);
            Assert.All(Ventilar(alta, coluna), o => Assert.Equal(!caixaPerde, LigaAColuna(o)));
            Assert.All(Ventilar(baixo, coluna), o => Assert.Equal(caixaPerde, LigaAColuna(o)));
            var opcoes = Ventilar(hoje, coluna).Concat(new[] { EncaminhamentoVentilacao.Propor(hoje, 2100, new[] { coluna }) }).ToList();
            Assert.True(opcoes.Count > 2);
            Assert.All(opcoes, o =>
            {
                Assert.True(LigaAColuna(o));
                Assert.Equal(Falta5 + texto, o.AvisoDeQueda);
                Assert.Equal(new[] { o.AvisoDeQueda, o.FaltaDeQueda.AConfirmar }.Concat(hoje.Pendencias.Skip(2)), o.Pendencias.Take(hoje.Pendencias.Count));
                Assert.Equal(caixaPerde, !o.FaltaDeQueda.AConfirmar.Contains("Caixa:"));
            });
        }

        // Pia com o tubo reto até a boca, no caimento mínimo: qualquer outro caminho é mais longo e não tem queda.
        private static (PecaSanitaria, DestinoSanitario) CozinhaReta(Ponto meio, double ux, double uy)
        {
            Ponto Em(double mm) => new Ponto(meio.X + ux * mm, meio.Y + uy * mm, meio.Z - mm * .02);
            return (new PecaSanitaria(21, TipoPecaSanitaria.PiaCozinha, Em(-800), 50) { DirecaoSaida = new Ponto(ux, uy, 0) },
                new DestinoSanitario(22, 0, TipoTrechoSanitario.Gordura, Em(800), new Ponto(-ux, -uy, 0), 50));
        }

        // O tubo da pia cruza por cima do da caixa, a 40 mm da saída dela, com 2 mm de folga: a caixa 5 mm mais alta encosta nele.
        [Theory]
        [InlineData(2, false)]
        [InlineData(8, true)]
        public void NaoOfereceOAjusteQueEncostaNaRedeDaCozinha(double folga, bool sobe)
        {
            double r = Math.Sqrt(.5);
            var cozinha = CozinhaReta(new Ponto(-62.5 - 426 * r, 426 * r, -.8 + 50 + folga), r, r);
            var opcao = DesenhoConferido(new Banheiro { Cozinha = cozinha });
            Assert.Equal(Falta5 + (sobe ? "O traçado fecha se a linha do coletor baixar ou se a caixa sifonada subir nessa medida."
                : "O traçado fecha se a linha do coletor baixar nessa medida. " +
                    "Subir a caixa não resolve: as outras redes da seleção interferem no traçado."), opcao.AvisoDeQueda);
            Assert.Equal(new[] { opcao.AvisoDeQueda, opcao.FaltaDeQueda.AConfirmar }, opcao.Pendencias.Take(2));
        }

        // A ventilação da pia também procura coluna, e não pode contar como ligação que o ajuste do banheiro perdeu.
        [Fact]
        public void ACozinhaNaoTiraOAjusteQueGuardaAVentilacao()
        {
            var so = ComTeLimitadoPelaBacia.Desenho();
            var junto = new Banheiro { FaltaMm = 4.92, CotaDaBaciaMm = 1700, Cozinha = CozinhaReta(new Ponto(3000, 3000, 0), 1, 0) }.Desenho();
            var colunas = new[] { new ColunaVentilacao(9, new Ponto(-1500, 1500, -1000), 6000, 75), new ColunaVentilacao(10, new Ponto(3000, 4500, -1000), 6000, 75) };
            var ligada = Ventilar(junto, colunas);
            Assert.All(ligada, o => Assert.Contains(o.Pendencias, p => p.StartsWith("Ligação proposta") && p.Contains("10")));
            Assert.All(ligada.Concat(Ventilar(so, colunas)), o => Assert.Equal(so.AvisoDeQueda, o.AvisoDeQueda));
        }

        // O desenho de hoje não alcança a coluna, e o ajuste a alcança. Sem coluna, não há ligação que perder.
        [Fact]
        public void AVentilacaoSoTiraOAjusteQuandoODesenhoDeHojeLiga()
        {
            var hoje = ComTeLimitadoPelaBacia.Desenho();
            var alta = ComTeLimitadoPelaBacia.ComCaixaMaisAlta(5).Desenho();
            var coluna = ColunaSoAoAlcanceDe(alta, hoje);
            Assert.All(Ventilar(alta, coluna), o => Assert.True(LigaAColuna(o)));
            foreach (var opcao in Ventilar(hoje, coluna).Concat(Ventilar(hoje)))
            {
                Assert.False(LigaAColuna(opcao));
                Assert.Equal(hoje.AvisoDeQueda, opcao.AvisoDeQueda);
                Assert.Equal(hoje.Pendencias, opcao.Pendencias.Take(hoje.Pendencias.Count));
            }
        }
    }
}
