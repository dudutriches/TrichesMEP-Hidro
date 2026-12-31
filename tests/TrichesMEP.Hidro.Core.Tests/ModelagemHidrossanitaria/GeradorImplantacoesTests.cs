using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class GeradorImplantacoesTests
    {
        private static Ponto P(double x, double y, double z = 0) => new Ponto(x, y, z);
        private static Ponto[] Retangulo(double x, double y, double dx, double dy) =>
            new[] { P(x - dx, y - dy), P(x + dx, y - dy), P(x + dx, y + dy), P(x - dx, y + dy) };

        private static AmbienteImplantacao Ambiente(IReadOnlyList<Ponto> contorno, params IReadOnlyList<Ponto>[] furos)
        {
            var paredes = contorno.Select((v, i) => new ParedeImplantacao(i + 1, v, contorno[(i + 1) % contorno.Count])).ToArray();
            return new AmbienteImplantacao("banheiro", new[] {contorno}.Concat(furos).ToArray(), paredes);
        }
        private static GeometriaPecaImplantacao Corpo(int id, TipoPecaSanitaria tipo, Ponto centro, double dx, double dy) =>
            new GeometriaPecaImplantacao(id, tipo, centro) { AmbienteId = "banheiro", ContornoMm = Retangulo(centro.X, centro.Y, dx, dy) };

        private static PecaSanitaria[] Pecas(GeometriaPecaImplantacao a, GeometriaPecaImplantacao b) =>
            new[] {a,b}.Select(g => new PecaSanitaria(g.Id, g.Tipo, g.CentroMm, g.Tipo == TipoPecaSanitaria.Bacia ? 100 : 50)).ToArray();

        [Theory]
        [InlineData(0, 1)]
        [InlineData(1, 0)]
        [InlineData(-1, 0)]
        [InlineData(0, -1)]
        public void CaixaMudaDeLadoNoReferencialDaBaciaEDeslocaTodasAsBocas(double fx, double fy)
        {
            var vaso = Corpo(1, TipoPecaSanitaria.Bacia, P(0, 0), 225, 325);
            vaso.Frente = P(fx, fy);
            var caixa = new GeometriaPecaImplantacao(2, TipoPecaSanitaria.CaixaSifonada, P(800, 800, -100))
                { AmbienteId = "banheiro", RaioMm = 75 };
            var pecas = Pecas(vaso, caixa);
            pecas[0].DirecaoSaida=P(0,0,-1);
            pecas[1].DirecaoSaida=P(0,-1,0);
            var entrada = new EntradaCaixaSanitaria(P(750, 800, -90), 40) { Direcao = P(-1, 0) };
            pecas[1].Entradas = new[] {entrada};
            var contexto = new ContextoImplantacao { Ambientes = new[] {Ambiente(Retangulo(0, 0, 2000, 1800))}, Geometrias = new[] {vaso, caixa} };
            var opcoes = GeradorImplantacoes.Gerar(pecas, contexto);
            Assert.Contains(opcoes, o => o.Existente);
            Assert.Equal(3,opcoes.Take(3).Select(o=>o.Posicoes.Single(p=>p.Id==2).CentroPropostoMm).Distinct().Count());
            foreach (var lado in new[] {1, -1})
            {
                var o = opcoes.First(c => c.Nome.Contains(lado == 1 ? "direita" : "esquerda"));
                var pos = o.Posicoes.Single(p => p.Id == 2);
                double lateral = pos.CentroPropostoMm.X * fy - pos.CentroPropostoMm.Y * fx;
                Assert.InRange(lado * lateral, (fx == 0 ? 225 : 325) + 175, (fx == 0 ? 225 : 325) + 176);
                Assert.Equal(0, pos.CentroPropostoMm.X * fx + pos.CentroPropostoMm.Y * fy, 6);
                Assert.False(o.Posicoes.Single(p => p.Id == 1).Movida);
                var proposta = o.Pecas.Single(p => p.Id == 2);
                Assert.Equal(pos.CentroPropostoMm, proposta.SaidaMm);
                double rad=pos.RotacaoGraus*Math.PI/180;
                Assert.Equal(pos.CentroPropostoMm.X - 50*Math.Cos(rad), proposta.Entradas[0].PontoMm.X, 6);
                Assert.Equal(pos.CentroPropostoMm.Y - 50*Math.Sin(rad), proposta.Entradas[0].PontoMm.Y, 6);
                Assert.Equal(-90, proposta.Entradas[0].PontoMm.Z, 6);
                Assert.Equal(-Math.Cos(rad), proposta.Entradas[0].Direcao.Value.X, 6);
                Assert.Equal(-Math.Sin(rad), proposta.Entradas[0].Direcao.Value.Y, 6);
                Assert.Equal(Math.Sin(rad), proposta.DirecaoSaida.Value.X, 6);
                Assert.Equal(-Math.Cos(rad), proposta.DirecaoSaida.Value.Y, 6);
                Assert.Contains(o.Rede.Trechos, t => t.PecaId == 2 && t.InicioMm.Equals(proposta.SaidaMm));
            }
            Assert.Equal(P(800, 800, -100), pecas[1].SaidaMm);
            Assert.Equal(P(750, 800, -90), entrada.PontoMm);
        }

        [Fact]
        public void GuardaSegundoGiroDaCaixaNaMesmaOpcaoDeMontagem()
        {
            var vaso = Corpo(1, TipoPecaSanitaria.Bacia, P(0, 0), 225, 325);
            vaso.Frente = P(0, 1);
            var caixa = new GeometriaPecaImplantacao(2, TipoPecaSanitaria.CaixaSifonada, P(800, 800, -100))
                { AmbienteId = "banheiro", RaioMm = 75 };
            var pecas = Pecas(vaso, caixa);
            pecas[0].DirecaoSaida = P(0, 0, -1);
            pecas[1].DirecaoSaida = P(0, -1);
            pecas[1].Entradas = new[] { new EntradaCaixaSanitaria(P(750, 800, -90), 40) { Direcao = P(-1, 0) } };
            var contexto = new ContextoImplantacao
                { Ambientes = new[] { Ambiente(Retangulo(0, 0, 2000, 1800)) }, Geometrias = new[] { vaso, caixa } };

            var opcoes = GeradorImplantacoes.Gerar(pecas, contexto);
            Assert.Equal(8, opcoes.Count);
            var giros = opcoes.Where(o => o.Nome.StartsWith("Caixa girada no local", StringComparison.Ordinal)).ToArray();
            Assert.Equal(2, giros.Length);
            Assert.All(giros, o =>
            {
                Assert.False(o.Existente);
                Assert.DoesNotContain(o.Pendencias, aviso => aviso.Contains("100 mm entre as bordas"));
            });
            var principal = Assert.Single(opcoes, o => o.Nome == "Caixa à direita da bacia · Ramal comum pelo lado A");
            var reserva = principal.ReservaDeMontagem;
            Assert.NotNull(reserva);
            Assert.Equal(principal.Nome, reserva.Nome);
            Assert.Equal(135, principal.Posicoes.Single(p => p.Id == 2).RotacaoGraus, 6);
            Assert.Equal(90, reserva.Posicoes.Single(p => p.Id == 2).RotacaoGraus, 6);
            var saidaDaCaixa = reserva.Pecas.Single(p => p.Id == 2);
            Assert.Equal(1, saidaDaCaixa.DirecaoSaida.Value.X, 6);
            Assert.Equal(0, saidaDaCaixa.DirecaoSaida.Value.Y, 6);
            Assert.Contains(reserva.Rede.Trechos, t => t.PecaId == 2 && t.InicioMm.Equals(saidaDaCaixa.SaidaMm));
            Assert.All(opcoes.Where(o => o.Existente), o =>
            {
                Assert.Null(o.ReservaDeMontagem);
                Assert.All(o.Posicoes, p => Assert.Equal(0, p.RotacaoGraus));
            });
        }

        [Fact]
        public void RaloLinearOcupaParedeOpostaDoHostComRotacaoDoCorpoDaSaidaEDaNormal()
        {
            var ambiente = Ambiente(Retangulo(1300, 1250, 1300, 1250));
            ambiente.BoxConfirmado = true;
            var ducha = Corpo(11, TipoPecaSanitaria.Chuveiro, P(1300, 90, 2000), 30, 30);
            ducha.ParedeHospedeiraId = 1;
            var ralo = Corpo(12, TipoPecaSanitaria.RaloSifonado, P(600, 500), 40, 300);
            ralo.RaloLinear = true; ralo.EixoLongitudinal = P(0, 1);
            var vaso = Corpo(13, TipoPecaSanitaria.Bacia, P(2000, 1300), 225, 325);
            var pecas = new[] {new PecaSanitaria(12, ralo.Tipo, P(600, 600, -100), 50) { DirecaoSaida = P(0, 1) }, Pecas(vaso, ralo)[0]};
            var contexto = new ContextoImplantacao { Ambientes = new[] {ambiente}, Geometrias = new[] {ducha, ralo, vaso} };
            var opcoes = GeradorImplantacoes.Gerar(pecas, contexto);
            var o = opcoes.First(c => c.Nome.Contains("parede oposta do box"));
            var pos = o.Posicoes.Single(p => p.Id == 12);
            Assert.Equal(1300, pos.CentroPropostoMm.X, 6);
            Assert.Equal(2430, pos.CentroPropostoMm.Y, 6);
            Assert.Equal(90, Math.Abs(pos.RotacaoGraus), 6);
            Assert.InRange(pos.ContornoPropostoMm.Max(p => p.Y), 2469.99, 2470.01);
            var proposto = o.Pecas.Single(p => p.Id == 12);
            Assert.Equal(100, Math.Abs(proposto.SaidaMm.X - pos.CentroPropostoMm.X), 6);
            Assert.Equal(1, Math.Abs(proposto.DirecaoSaida.Value.X), 6);
            Assert.Equal(-100, proposto.SaidaMm.Z);
            Assert.Equal(P(600, 600, -100), pecas[0].SaidaMm);
            // Sem parede real na fronteira oposta não se deve oferecer uma lateral como substituta.
            contexto.Ambientes = new[] {new AmbienteImplantacao(ambiente.Id, ambiente.ContornosMm, ambiente.Paredes.Where(w => w.Id != 3).ToArray())};
            var semParede = GeradorImplantacoes.Gerar(pecas, contexto);
            Assert.All(semParede, c => Assert.True(c.Existente));
            Assert.Contains(semParede[0].Pendencias, s => s.Contains("parede física"));
            contexto.ParedeDoBoxObrigatoria = true;
            Assert.Contains(GeradorImplantacoes.Gerar(pecas, contexto)[0].Pendencias, s => s.Contains("perímetro do box"));
        }

        [Fact]
        public void ExcluiDeslocamentoQueCobrePilarNoInteriorDoCorpoOuColideComPecaFixa()
        {
            var vaso = Corpo(1, TipoPecaSanitaria.Bacia, P(0, 0), 225, 325); vaso.Frente = P(0, 1);
            var caixa = Corpo(2, TipoPecaSanitaria.CaixaSifonada, P(850, 750), 75, 75);
            var contexto = new ContextoImplantacao { Geometrias = new[] {vaso, caixa}, Ambientes = new[] {
                Ambiente(Retangulo(0, 0, 2000, 1800), Retangulo(410, 10, 3, 330))} };
            var pecas = Pecas(vaso, caixa);
            var cenarios = GeradorImplantacoes.Gerar(pecas, contexto);
            Assert.DoesNotContain(cenarios, c => c.Nome.Contains("direita"));
            Assert.Contains(cenarios, c => c.Nome.Contains("esquerda"));
            contexto.Geometrias = new[] {vaso, caixa, Corpo(5, TipoPecaSanitaria.Lavatorio, P(-400, 0), 45, 330)};
            cenarios = GeradorImplantacoes.Gerar(pecas, contexto);
            Assert.All(cenarios, c => Assert.True(c.Existente));
            Assert.Contains(cenarios.First().Pendencias, s => s.Contains("sobrepõem"));
            caixa.Fixa = true;
            contexto.Ambientes = new[] {Ambiente(Retangulo(0, 0, 2000, 1800))};
            Assert.All(GeradorImplantacoes.Gerar(pecas, contexto), c => Assert.True(c.Existente));
        }

        [Fact]
        public void FaltaDeAmbienteOfereceAmbosOsRamaisNaImplantacaoAtual()
        {
            var p = new[] {new PecaSanitaria(1, TipoPecaSanitaria.Bacia, P(0, 0), 100),
                new PecaSanitaria(2, TipoPecaSanitaria.CaixaSifonada, P(1200, 0), 50)};
            var cenarios = GeradorImplantacoes.Gerar(p, new ContextoImplantacao {Motivo = "O vínculo arquitetônico está descarregado."});
            Assert.Equal(2, cenarios.Count);
            Assert.All(cenarios, c => { Assert.True(c.Existente); Assert.Contains(c.Pendencias, s => s.Contains("vínculo")); });
            Assert.NotEqual(cenarios[0].Rede.Trechos.Last().FimMm, cenarios[1].Rede.Trechos.Last().FimMm);
        }

        [Fact]
        public void ConfiguracaoCombinadaReposicionaCaixaERaloEPreservaOsDemaisAparelhos()
        {
            var ambiente = Ambiente(Retangulo(2000, 2000, 2000, 2000));
            var vaso = Corpo(1, TipoPecaSanitaria.Bacia, P(900, 1400), 200, 320); vaso.Frente = P(0, 1);
            var caixa = Corpo(2, TipoPecaSanitaria.CaixaSifonada, P(1400, 700, -100), 75, 75);
            var ralo = Corpo(3, TipoPecaSanitaria.RaloSifonado, P(2500, 900), 45, 260);
            ralo.RaloLinear = true; ralo.EixoLongitudinal = P(0, 1);
            var chuveiro = Corpo(4, TipoPecaSanitaria.Chuveiro, P(2800, 100, 1950), 40, 40);
            chuveiro.Frente = P(0, 1); // Parede confirmada pela proximidade mais orientação da ducha.
            var contexto = new ContextoImplantacao { Ambientes = new[] {ambiente}, Geometrias = new[] {vaso, caixa, ralo, chuveiro} };
            var pecas = Pecas(vaso, caixa).Concat(new[]{ new PecaSanitaria(3, ralo.Tipo, ralo.CentroMm, 50) }).ToArray();
            var opcoes = GeradorImplantacoes.Gerar(pecas, contexto);
            var combinadas = opcoes.Where(o => o.Posicoes.Count(p => p.Movida) == 2).ToArray();
            Assert.Contains(combinadas, o => o.Nome.Contains("direita") && o.Nome.Contains("parede oposta"));
            Assert.Contains(combinadas, o => o.Nome.Contains("esquerda") && o.Nome.Contains("parede oposta"));
            Assert.All(combinadas, o =>
            {
                Assert.False(o.Posicoes.Single(p => p.Id == vaso.Id).Movida);
                Assert.False(o.Posicoes.Single(p => p.Id == chuveiro.Id).Movida);
                Assert.Contains(o.Pendencias, s => s.Contains("fechamento do box"));
                Assert.All(o.Pecas, p => Assert.Contains(o.Rede.Trechos, t => t.InicioMm.Equals(p.SaidaMm)));
                Assert.Equal(10, o.Rede.Trechos.Last().Uhc);
            });
        }

        [Fact]
        public void PosicaoQueLevaRaloSecoAContracaimentoEhEliminada()
        {
            var ambiente = Ambiente(Retangulo(1800, 2000, 1800, 2000));
            var ralo = Corpo(1, TipoPecaSanitaria.RaloSeco, P(1100, 500, 30), 40, 200);
            ralo.RaloLinear = true; ralo.EixoLongitudinal = P(0, 1);
            var caixa = Corpo(2, TipoPecaSanitaria.CaixaSifonada, P(1500, 500, 10), 75, 75); caixa.Fixa = true;
            var chuveiro = Corpo(3, TipoPecaSanitaria.Chuveiro, P(1100, 80, 1900), 30, 30); chuveiro.ParedeHospedeiraId = 1;
            var pecas = new[] { new PecaSanitaria(1, ralo.Tipo, ralo.CentroMm, 40), new PecaSanitaria(2, caixa.Tipo, caixa.CentroMm, 50) };
            pecas[1].Entradas = new[] { new EntradaCaixaSanitaria(P(1420, 500, 15), 40) };
            var c = new ContextoImplantacao { Ambientes = new[] {ambiente}, Geometrias = new[] {ralo, caixa, chuveiro} };
            var planos = GeradorImplantacoes.Gerar(pecas, c);
            Assert.All(planos, plano => Assert.True(plano.Existente));
            // O aviso mandava procurar "entrada livre de diâmetro, orientação e cota compatíveis", e a entrada está livre e serve: só falta queda.
            // Do ralo na parede oposta, em (1100, 3930), até ela, em (1420, 500), são 3.444,9 mm. A 2% o ramal desce 68,9 mm, e só há 15.
            Assert.Contains(planos[0].Pendencias, s => s.Contains("parede oposta") && s.Contains("faltam 53,9 mm"));
        }

        [Fact]
        public void DuasCaixasPodemOcuparLadosDiferentesDaBaciaSelecionada()
        {
            var vaso = Corpo(1, TipoPecaSanitaria.Bacia, P(0, 0), 200, 300); vaso.Frente = P(0, 1);
            var outroVaso = Corpo(10, TipoPecaSanitaria.Bacia, P(1100, 1000), 200, 300);
            outroVaso.Frente = P(0, -1);
            var caixa1 = Corpo(2, TipoPecaSanitaria.CaixaSifonada, P(1200, 1650), 75, 75);
            var caixa2 = Corpo(3, TipoPecaSanitaria.CaixaSifonada, P(-1200, 1150), 75, 75);
            var pecas = Pecas(vaso, caixa1).Concat(new[] { new PecaSanitaria(3, caixa2.Tipo, caixa2.CentroMm, 50) }).ToArray();
            var c = new ContextoImplantacao { Ambientes = new[] {Ambiente(Retangulo(0, 0, 2300, 2200))}, Geometrias = new[] {vaso, outroVaso, caixa1, caixa2} };
            var opcoes = GeradorImplantacoes.Gerar(pecas, c);
            var dupla = opcoes.First(o => o.Posicoes.Count(p => p.Movida) == 2);
            Assert.Equal(375, dupla.Posicoes.Single(p => p.Id == 2).CentroPropostoMm.X);
            Assert.Equal(-375, dupla.Posicoes.Single(p => p.Id == 3).CentroPropostoMm.X);
            Assert.All(dupla.Posicoes.Where(p => p.Movida), p => Assert.Equal(0, p.CentroPropostoMm.Y));
        }

        [Fact]
        public void ParedeOpostaEContornoDoRaloAcompanham24RotacoesDoAmbienteVinculado()
        {
            for (int i = 0; i < 24; i++)
            {
                double angulo = i * Math.PI / 12, cos = Math.Cos(angulo), sen = Math.Sin(angulo);
                Ponto Girar(Ponto p) => P(p.X * cos - p.Y * sen, p.X * sen + p.Y * cos, p.Z);
                Ponto Modelo(Ponto p) { var v = Girar(p); return P(v.X + 108000, v.Y - 50300, v.Z); }
                GeometriaPecaImplantacao Geo(int id, TipoPecaSanitaria tipo, Ponto centro, double dx, double dy)
                    => new GeometriaPecaImplantacao(id, tipo, Modelo(centro)) { AmbienteId = "banheiro",
                        ContornoMm = Retangulo(centro.X, centro.Y, dx, dy).Select(Modelo).ToArray() };
                var a = Ambiente(Retangulo(1300, 1250, 1300, 1250).Select(Modelo).ToArray());
                var ducha = Geo(1, TipoPecaSanitaria.Chuveiro, P(1300, 100, 1900), 40, 30); ducha.ParedeHospedeiraId = 1;
                var linear = Geo(2, TipoPecaSanitaria.RaloSifonado, P(600, 500), 40, 300);
                linear.RaloLinear = true; linear.EixoLongitudinal = Girar(P(0, 1));
                var vaso = Geo(3, TipoPecaSanitaria.Bacia, P(1900, 1250), 225, 350);
                var contexto = new ContextoImplantacao { Ambientes = new[] {a}, Geometrias = new[] {ducha, linear, vaso} };
                var opcao = GeradorImplantacoes.Gerar(Pecas(vaso, linear), contexto).First(o => !o.Existente);
                var pos = opcao.Posicoes.Single(p => p.Id == 2);
                var esperado = Modelo(P(1300, 2430));
                Assert.Equal(esperado.X, pos.CentroPropostoMm.X, 5);
                Assert.Equal(esperado.Y, pos.CentroPropostoMm.Y, 5);
                Assert.Equal(90, Math.Abs(pos.RotacaoGraus), 5);
            }
        }

        [Fact]
        public void AvancaCaixaAoLongoDaFrenteDaBaciaQuandoCentroLateralEstaObstruido()
        {
            var vaso = Corpo(1, TipoPecaSanitaria.Bacia, P(0, 0), 225, 325);
            vaso.Frente = P(0, 1);
            var caixa = Corpo(2, TipoPecaSanitaria.CaixaSifonada, P(850, 750), 75, 75);
            var pilar = Retangulo(400, -40, 60, 60);
            var contexto = new ContextoImplantacao
            {
                Geometrias = new[] { vaso, caixa },
                Ambientes = new[] { Ambiente(Retangulo(0, 0, 2000, 1800), pilar) }
            };
            var opcoes = GeradorImplantacoes.Gerar(Pecas(vaso, caixa), contexto);
            var direita = opcoes.First(c => c.Nome.StartsWith("Caixa à direita da bacia", StringComparison.Ordinal));
            var pos = direita.Posicoes.Single(p => p.Id == 2);
            Assert.Equal(400, pos.CentroPropostoMm.X, 3);
            Assert.InRange(pos.CentroPropostoMm.Y, 120, 250);

            // Uma pequena abertura interna em cada posição inviabiliza esse lado por inteiro.
            contexto.Ambientes = new[] { Ambiente(Retangulo(0, 0, 2000, 1800),
                Retangulo(410, 10, 3, 4), Retangulo(410, 125, 3, 4), Retangulo(410, 250, 3, 4), Retangulo(410, -250, 3, 4)) };
            Assert.DoesNotContain(GeradorImplantacoes.Gerar(Pecas(vaso, caixa), contexto), o => o.Nome.Contains("direita"));
        }

        [Fact]
        public void DeslizaAoLadoDaBaciaSemCobrirAOutraCaixaQueFicouParada()
        {
            var vaso = Corpo(1, TipoPecaSanitaria.Bacia, P(0, 0), 225, 325);
            vaso.Frente = P(0, 1);
            var caixa = Corpo(2, TipoPecaSanitaria.CaixaSifonada, P(850, 750), 75, 75);
            var vizinha = Corpo(3, TipoPecaSanitaria.CaixaSifonada, P(400, 0), 75, 75);
            var pecas = Pecas(vaso, caixa).Append(new PecaSanitaria(3, vizinha.Tipo, vizinha.CentroMm, 50)).ToArray();
            var opcoes = GeradorImplantacoes.Gerar(pecas, new ContextoImplantacao
            {
                Geometrias = new[] { vaso, caixa, vizinha },
                Ambientes = new[] { Ambiente(Retangulo(0, 0, 2000, 1800)) }
            });
            var opcao = opcoes.First(o => o.Nome.StartsWith("Caixa 2 à direita da bacia · ", StringComparison.Ordinal));
            var pos = opcao.Posicoes.Single(p => p.Id == 2);
            Assert.Equal(400, pos.CentroPropostoMm.X, 3);
            Assert.Equal(250, pos.CentroPropostoMm.Y, 3);
            Assert.False(opcao.Posicoes.Single(p => p.Id == 3).Movida);
        }

        [Fact]
        public void SemRecintoTentaSoGirarNoCentroQuandoColetorObliquoNaoFechaNaPosicaoAtual()
        {
            // Bocas relativas de um banheiro executivo com a direção do coletor ajustada para 30°.
            var vaso = Corpo(1, TipoPecaSanitaria.Bacia, P(0, 0), 180, 300);
            var caixa = Corpo(2, TipoPecaSanitaria.CaixaSifonada, P(-100, 616.623, -376.567), 75, 100);
            vaso.AmbienteId = caixa.AmbienteId = null;
            var pecas = Pecas(vaso, caixa);
            pecas[0].DirecaoSaida = P(0, 0, -1);
            pecas[1] = new PecaSanitaria(2, caixa.Tipo, P(-100, 516.623, -376.567), 50) { DirecaoSaida = P(0, -1) };
            var destino = new DestinoSanitario(99, 0, TipoTrechoSanitario.Esgoto, P(-798.474, 296.04, -392.745),
                P(-Math.Cos(Math.PI / 6), -0.5, 0.01), 100) { RecuoCurva45Mm = 28.538, BocaDeTubo = true };
            var contexto = new ContextoImplantacao { Geometrias = new[] { vaso, caixa }, Destinos = new[] { destino } };

            var opcoes = GeradorImplantacoes.Gerar(pecas, contexto);
            Assert.Contains(opcoes, o => o.Rede.DestinosAtendidos.Contains(destino));
            Assert.All(opcoes, o =>
            {
                var pos = o.Posicoes.Single(p => p.Id == 2);
                Assert.Equal(caixa.CentroMm, pos.CentroPropostoMm);
                Assert.Equal(-15, pos.RotacaoGraus, 4);
                Assert.Contains(o.Pendencias, m => m.Contains("paredes"));
            });

            var alinhadas = opcoes.First(o => o.Rede.DestinosAtendidos.Contains(destino)).Pecas;
            var repetidas = GeradorImplantacoes.Gerar(alinhadas, contexto);
            Assert.Contains(repetidas, o => o.Rede.DestinosAtendidos.Contains(destino));
            Assert.All(repetidas, o => Assert.True(o.Existente));

            pecas[1].GiroDeCaixaBloqueado = true;
            Assert.Throws<ArgumentException>(() => GeradorImplantacoes.Gerar(pecas, contexto));
            pecas[1].GiroDeCaixaBloqueado = false;
            caixa.Fixa = true;
            Assert.Throws<ArgumentException>(() => GeradorImplantacoes.Gerar(pecas, contexto));
            caixa.Fixa = false;
            contexto.Geometrias = new[] { vaso };
            Assert.Throws<ArgumentException>(() => GeradorImplantacoes.Gerar(pecas, contexto));
            contexto.Geometrias = new[] { vaso, caixa, Corpo(3, TipoPecaSanitaria.Lavatorio, P(-10, 680), 5, 5) };
            Assert.Throws<ArgumentException>(() => GeradorImplantacoes.Gerar(pecas, contexto));
        }

        [Theory]
        [InlineData("banheiro")]
        [InlineData("arq:corte:1")]
        public void AproximaCaixaDoColetorObliquoQuandoGiroELateraisNaoFecham(string recinto)
        {
            // O nicho da bacia não comporta a caixa. Na área maior há espaço para aproximá-la da boca.
            var contorno = new[] { P(-1200, -1500), P(300, -1500), P(300, 400), P(-300, 400),
                P(-300, -600), P(-1200, -600) };
            var vaso = Corpo(1, TipoPecaSanitaria.Bacia, P(0, 0), 180, 300);
            vaso.Frente = P(0, 1);
            var caixa = Corpo(2, TipoPecaSanitaria.CaixaSifonada, P(-1020, -1300, -320), 85, 85);
            vaso.AmbienteId = caixa.AmbienteId = recinto;
            var pecas = Pecas(vaso, caixa);
            pecas[0].DirecaoSaida = P(0, 0, -1);
            pecas[1] = new PecaSanitaria(2, caixa.Tipo, P(-935, -1300, -320), 50) { DirecaoSaida = P(1, 0) };
            var destino = new DestinoSanitario(99, 0, TipoTrechoSanitario.Esgoto, P(-430, 430, -338.5),
                P(-Math.Cos(Math.PI / 6), -.5, .01), 100) { RecuoCurva45Mm = 28.5, BocaDeTubo = true };
            var contexto = new ContextoImplantacao
            {
                Geometrias = new[] { vaso, caixa }, Destinos = new[] { destino },
                Ambientes = new[] { new AmbienteImplantacao(recinto, new[] { contorno }, Array.Empty<ParedeImplantacao>()) }
            };

            var opcoes = GeradorImplantacoes.Gerar(pecas, contexto);
            Assert.Contains(opcoes, o => o.Rede.DestinosAtendidos.Contains(destino));
            foreach (var opcao in opcoes)
            {
                Assert.False(opcao.Posicoes.Single(p => p.Id == vaso.Id).Movida);
                var pos = opcao.Posicoes.Single(p => p.Id == caixa.Id);
                var centro = pos.CentroPropostoMm;
                Assert.InRange(Math.Sqrt(Math.Pow(centro.X + 1020, 2) + Math.Pow(centro.Y + 1300, 2)), 1, 250.001);
                Assert.True(centro.Y > caixa.CentroMm.Y);
                Assert.Equal(caixa.CentroMm.Z, centro.Z);
                Assert.Equal(0, Math.IEEERemainder(pos.RotacaoGraus - 30, 45), 5);
                Assert.Null(PlanejadorSanitario.ConferirTomadas(opcao.Rede.Trechos));
            }

            caixa.Fixa = true;
            Assert.Throws<ArgumentException>(() => GeradorImplantacoes.Gerar(pecas, contexto));
            caixa.Fixa = false;
            pecas[1].GiroDeCaixaBloqueado = true;
            Assert.Throws<ArgumentException>(() => GeradorImplantacoes.Gerar(pecas, contexto));
            pecas[1].GiroDeCaixaBloqueado = false;
            vaso.AmbienteId = null;
            Assert.Throws<ArgumentException>(() => GeradorImplantacoes.Gerar(pecas, contexto));
            vaso.AmbienteId = recinto;
            var vizinha = Corpo(3, TipoPecaSanitaria.Lavatorio, P(-950, -1080), 80, 70);
            vizinha.AmbienteId = recinto;
            contexto.Geometrias = new[] { vaso, caixa, vizinha };
            Assert.Throws<ArgumentException>(() => GeradorImplantacoes.Gerar(pecas, contexto));
        }

        [Fact]
        public void RecintoDeCortePreservaAsRedesEAsReservasDaPosicaoAtual()
        {
            var vaso = Corpo(1, TipoPecaSanitaria.Bacia, P(635.3, -37, 331.6), 180, 300);
            vaso.Frente = P(0, 1);
            var caixa = Corpo(2, TipoPecaSanitaria.CaixaSifonada, P(0, 0), 85, 85);
            var pecas = Pecas(vaso, caixa);
            pecas[0].DirecaoSaida = P(0, 0, -1);
            pecas[1].DirecaoSaida = P(0, 1);
            double n = Math.Sqrt(1.0001);
            var destino = new DestinoSanitario(3, 0, TipoTrechoSanitario.Esgoto, P(-121.8, 1256.7, -285.9), P(-1 / n, 0, .01 / n), 100);
            var contexto = new ContextoImplantacao { Destinos = new[] { destino } };
            var originais = GeradorImplantacoes.Gerar(pecas, contexto);
            Assert.Contains(originais, o => o.ReservaDeMontagem != null);

            vaso.AmbienteId = caixa.AmbienteId = "arq:corte:1";
            contexto.Ambientes = new[] { new AmbienteImplantacao(caixa.AmbienteId,
                new[] { Retangulo(0, 0, 1600, 1800) }, Array.Empty<ParedeImplantacao>()) };
            contexto.Geometrias = new[] { vaso, caixa };
            var atuais = GeradorImplantacoes.Gerar(pecas, contexto);
            Assert.Equal(originais.Select(o => (o.Nome, o.ComprimentoEsgotoMm, o.ReservaDeMontagem?.ComprimentoEsgotoMm)),
                atuais.Select(o => (o.Nome, o.ComprimentoEsgotoMm, o.ReservaDeMontagem?.ComprimentoEsgotoMm)));
        }

        [Fact]
        public void GiroNoLocalAlinhaCaixaAGradeDoColetorForaDeMultiploDe45Graus()
        {
            double ang = Math.PI / 6;
            var dirExt = new Ponto(-Math.Cos(ang), -Math.Sin(ang), 0);
            var vaso = Corpo(1, TipoPecaSanitaria.Bacia, P(0, 0), 225, 325);
            vaso.Frente = P(0, 1);
            var caixa = new GeometriaPecaImplantacao(2, TipoPecaSanitaria.CaixaSifonada, P(600, 350, -120))
            {
                AmbienteId = "banheiro",
                RaioMm = 75
            };
            var pecas = Pecas(vaso, caixa);
            pecas[0].DirecaoSaida = P(0, 0, -1);
            pecas[1].DirecaoSaida = P(0, -1);
            var destino = new DestinoSanitario(99, 0, TipoTrechoSanitario.Esgoto,
                new Ponto(600 + 1200 * Math.Cos(ang), 350 + 1200 * Math.Sin(ang), -260), dirExt, 100);
            var contexto = new ContextoImplantacao
            {
                Ambientes = new[] { Ambiente(Retangulo(500, 400, 2200, 2000)) },
                Geometrias = new[] { vaso, caixa },
                Destinos = new[] { destino }
            };

            var opcoes = GeradorImplantacoes.Gerar(pecas, contexto);
            var noLocal = opcoes.Where(o => o.Nome.StartsWith("Caixa girada no local", StringComparison.Ordinal)).ToArray();
            Assert.NotEmpty(noLocal);
            Assert.All(noLocal, o =>
            {
                var pos = o.Posicoes.Single(p => p.Id == 2);
                Assert.Equal(pos.CentroOriginalMm.X, pos.CentroPropostoMm.X, 3);
                Assert.Equal(pos.CentroOriginalMm.Y, pos.CentroPropostoMm.Y, 3);
                double resto = Math.Abs(Math.IEEERemainder(pos.RotacaoGraus - 120, 45));
                Assert.True(resto < 1.0);
            });
        }
    }
}
