using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class EstadoTracadoRamalTests
    {
        private static AlternativaRamal[] Rotas(double x = 2000, double y = 600) =>
            TracadoRamal.CalcularAlternativas(new SaidaRamal(new Ponto(0,0,3000),1,0,0,100,1,200),x,y,out _).ToArray();

        [Fact] public void DesfazerExigePassoReversivelESessaoLivre()
        {
            var estado = new EstadoTracadoRamal();
            Assert.False(estado.Pedir(AcaoTracadoRamal.DesfazerTrecho, false));
            Assert.False(estado.PedirDesfazer(temPasso: false, ocupada: false));
            Assert.False(estado.PedirDesfazer(temPasso: true, ocupada: true));
            Assert.Equal(AcaoTracadoRamal.Nenhuma, estado.Pendente);
            Assert.True(estado.PedirDesfazer(true, false));
            estado.Encerrar();
            Assert.Equal(AcaoTracadoRamal.Nenhuma, estado.RetirarPendente());
            Assert.False(estado.PedirDesfazer(true, false));
        }

        [Fact] public void DesfazerCompartilhaAFilaComCliqueConfirmacaoEAjuste()
        {
            var estado = new EstadoTracadoRamal();
            var novas = new OpcoesTracadoRamal(1, 100, false);
            Assert.True(estado.Pedir(AcaoTracadoRamal.FixarDestino, false));
            Assert.False(estado.PedirDesfazer(true, false));
            Assert.Equal(AcaoTracadoRamal.FixarDestino, estado.RetirarPendente());
            Assert.True(estado.PedirOpcoes(novas, false));
            Assert.False(estado.PedirDesfazer(true, false));
            Assert.Same(novas, estado.RetirarOpcoes());

            Assert.True(estado.PedirDesfazer(true, false));
            Assert.False(estado.PedirDesfazer(true, false));
            Assert.False(estado.Pedir(AcaoTracadoRamal.FixarDestino, false));
            Assert.False(estado.Pedir(AcaoTracadoRamal.Confirmar, false));
            Assert.False(estado.PedirOpcoes(novas, false));
            Assert.Equal(AcaoTracadoRamal.DesfazerTrecho, estado.Pendente);
            Assert.Equal(AcaoTracadoRamal.DesfazerTrecho, estado.RetirarPendente());
            Assert.Equal(AcaoTracadoRamal.Nenhuma, estado.RetirarPendente());
        }

        [Fact] public void EscDescartaDesfazerAindaNaoProcessado()
        {
            var estado = new EstadoTracadoRamal();
            Assert.True(estado.PedirDesfazer(true, false));
            Assert.True(estado.Pedir(AcaoTracadoRamal.Cancelar, false));
            Assert.True(estado.CancelamentoPedido);
            Assert.Equal(AcaoTracadoRamal.Nenhuma, estado.RetirarPendente());
            Assert.False(estado.PedirDesfazer(true, false));
        }

        [Fact] public void DesfazerConservaPreviaAteSucessoEDepoisRetomaOCursor()
        {
            var estado = new EstadoTracadoRamal();
            estado.AtualizarDestino(new Ponto(2000,600,0), Rotas());
            estado.Alternar();
            Assert.True(estado.Fixar());
            var rota = estado.Atual;
            Assert.True(estado.PedirDesfazer(true, false));
            Assert.Equal(AcaoTracadoRamal.DesfazerTrecho, estado.RetirarPendente());
            Assert.Same(rota, estado.Atual);
            Assert.True(estado.PodeConfirmar);

            estado.ReiniciarDestino();
            Assert.False(estado.Encerrado);
            Assert.False(estado.Fixado);
            Assert.Null(estado.Destino);
            Assert.Null(estado.Atual);
            Assert.Equal(0, estado.Indice);
            estado.AtualizarDestino(new Ponto(3000,600,0), Rotas(3000,600));
            Assert.Equal(3000, estado.Destino.Value.X);
            Assert.False(estado.PodeConfirmar);
            Assert.True(estado.Fixar());
        }

        [Fact] public void AjusteDeParametrosNaoSeMisturaComConfirmacaoDaRotaAnterior()
        {
            var estado = new EstadoTracadoRamal();
            estado.AtualizarDestino(new Ponto(2000,600,0), Rotas());
            Assert.True(estado.Fixar());
            var novas = new OpcoesTracadoRamal(1.5, 75, true);
            Assert.False(estado.PedirOpcoes(novas, ocupada: true));
            Assert.True(estado.PedirOpcoes(novas, ocupada: false));
            Assert.False(estado.Pedir(AcaoTracadoRamal.Confirmar, false));
            Assert.False(estado.Pedir(AcaoTracadoRamal.FixarDestino, false));
            Assert.False(estado.PedirOpcoes(new OpcoesTracadoRamal(2, 50, false), false));
            Assert.Same(novas, estado.RetirarOpcoes());
            Assert.Null(estado.RetirarOpcoes());
            Assert.True(estado.PodeConfirmar); // uma recusa da montagem do novo DN deve preservar a rota
            Assert.True(estado.Pedir(AcaoTracadoRamal.Confirmar, false));
            Assert.False(estado.PedirOpcoes(novas, false));
        }

        [Fact] public void CancelarDescartaEdicaoAntesDeConsultarOModelo()
        {
            var estado = new EstadoTracadoRamal();
            var novas = new OpcoesTracadoRamal(1, 100, true);
            Assert.True(estado.PedirOpcoes(novas, false));
            Assert.True(estado.Pedir(AcaoTracadoRamal.Cancelar, false));
            Assert.Null(estado.RetirarOpcoes());
            Assert.False(estado.PedirOpcoes(novas, false));
            estado.Encerrar();
            Assert.False(estado.PedirOpcoes(novas, false));
        }

        [Fact] public void FixarSemRotaValidaNaoLiberaConfirmacao()
        {
            var estado = new EstadoTracadoRamal();
            estado.AtualizarDestino(new Ponto(0,0,0),new AlternativaRamal[0]);
            Assert.False(estado.Fixar()); Assert.False(estado.PodeConfirmar);
        }
        [Fact] public void CursorNaoAlteraDestinoFixadoEAlternarPreservaDestino()
        {
            var estado = new EstadoTracadoRamal();
            estado.AtualizarDestino(new Ponto(2000,600,0),Rotas());
            Assert.True(estado.Fixar());
            var primeira = estado.Atual;
            estado.AtualizarDestino(new Ponto(4000,1000,0),Rotas(4000,1000));
            Assert.Same(primeira,estado.Atual);
            Assert.Equal(2000,estado.Destino.Value.X);
            estado.Alternar();
            Assert.NotSame(primeira,estado.Atual);
            Assert.True(estado.PodeConfirmar);
            Assert.Equal(2000,estado.Atual.Rota.PontosMm.Last().X);
        }
        [Fact] public void AjustarRetomaCursorSemConfirmacaoAteFixarNovamente()
        {
            var estado = new EstadoTracadoRamal();
            estado.AtualizarDestino(new Ponto(2000,600,0),Rotas()); estado.Fixar();
            estado.Ajustar(); Assert.False(estado.PodeConfirmar);
            estado.AtualizarDestino(new Ponto(3000,600,0),Rotas(3000,600));
            Assert.Equal(3000,estado.Destino.Value.X); Assert.True(estado.Fixar());
        }
        [Fact] public void RotaInvalidaApagaPreviaAnteriorEImpossibilitaFixar()
        {
            var estado = new EstadoTracadoRamal();
            estado.AtualizarDestino(new Ponto(2000,600,0),Rotas());
            estado.AtualizarDestino(new Ponto(-100,0,0),new AlternativaRamal[0]);
            Assert.Null(estado.Atual); Assert.False(estado.Fixar());
        }
        [Fact] public void ContinuacaoExigeNovoDestinoENovaConfirmacao()
        {
            var estado = new EstadoTracadoRamal();
            estado.AtualizarDestino(new Ponto(2000,600,0),Rotas()); estado.Fixar();
            estado.ReiniciarDestino();
            Assert.Null(estado.Destino); Assert.Null(estado.Atual); Assert.False(estado.PodeConfirmar);
        }
        [Fact] public void EncerrarImpedeNovasAcoesMesmoComCursorValido()
        {
            var estado = new EstadoTracadoRamal(); estado.Encerrar();
            estado.AtualizarDestino(new Ponto(2000,600,0),Rotas());
            Assert.False(estado.Fixar()); Assert.False(estado.PodeConfirmar); Assert.Null(estado.Atual);
        }
        [Fact] public void SoPodeAlternarComMaisDeUmaRotaEAntesDeEncerrar()
        {
            var estado = new EstadoTracadoRamal();
            Assert.False(estado.PodeAlternar);
            estado.AtualizarDestino(new Ponto(2000,600,0),Rotas().Take(1).ToArray());
            Assert.Equal(1,estado.Quantidade); Assert.False(estado.PodeAlternar);
            estado.AtualizarDestino(new Ponto(2000,600,0),Rotas().Take(2).ToArray());
            Assert.Equal(2,estado.Quantidade); Assert.True(estado.PodeAlternar);
            estado.Encerrar();
            Assert.False(estado.PodeAlternar);
        }
        [Fact] public void CliqueEsquerdoComDestinoFixadoConfirmaEDireitoNao()
        {
            var estado = new EstadoTracadoRamal();
            estado.AtualizarDestino(new Ponto(2000,600,0),Rotas());
            Assert.Equal(AcaoTracadoRamal.FixarDestino, estado.Interpretar(AcaoTracadoRamal.FixarDestino));
            estado.Fixar();
            Assert.Equal(AcaoTracadoRamal.Confirmar, estado.Interpretar(AcaoTracadoRamal.FixarDestino));
            Assert.Equal(AcaoTracadoRamal.FixarPontoLivre, estado.Interpretar(AcaoTracadoRamal.FixarPontoLivre));
            Assert.Equal(AcaoTracadoRamal.Nenhuma, estado.Interpretar(AcaoTracadoRamal.Nenhuma)); // segundo toque do clique duplo
            Assert.Equal(AcaoTracadoRamal.Alternar, estado.Interpretar(AcaoTracadoRamal.Alternar));
            estado.Ajustar();
            Assert.Equal(AcaoTracadoRamal.FixarDestino, estado.Interpretar(AcaoTracadoRamal.FixarDestino));
            estado.Fixar(); estado.Encerrar();
            Assert.Equal(AcaoTracadoRamal.FixarDestino, estado.Interpretar(AcaoTracadoRamal.FixarDestino));
        }
        [Fact] public void EscDepoisDaConfirmacaoPedidaEncerraSoDepoisDela()
        {
            var estado = new EstadoTracadoRamal();
            estado.AtualizarDestino(new Ponto(2000,600,0),Rotas()); estado.Fixar();
            Assert.True(estado.Pedir(AcaoTracadoRamal.FixarDestino, false)); // clique com o destino fixado
            Assert.True(estado.Pedir(AcaoTracadoRamal.Cancelar, false));
            Assert.True(estado.CancelamentoPedido);
            Assert.Equal(AcaoTracadoRamal.Confirmar, estado.RetirarPendente());
            Assert.Equal(AcaoTracadoRamal.Nenhuma, estado.Pendente);
            Assert.Equal(AcaoTracadoRamal.Nenhuma, estado.RetirarPendente());
        }
        [Fact] public void DepoisDoEscNadaMaisEntra()
        {
            var estado = new EstadoTracadoRamal();
            estado.AtualizarDestino(new Ponto(2000,600,0),Rotas()); estado.Fixar();
            Assert.True(estado.Pedir(AcaoTracadoRamal.Cancelar, false));
            // Enter ou clique colado no Esc, antes de a sessão fechar, não cria ramal.
            foreach (var acao in new[] { AcaoTracadoRamal.Confirmar, AcaoTracadoRamal.FixarDestino, AcaoTracadoRamal.FixarPontoLivre,
                AcaoTracadoRamal.Alternar, AcaoTracadoRamal.AjustarDestino })
                Assert.False(estado.Pedir(acao, false));
            Assert.Equal(AcaoTracadoRamal.Nenhuma, estado.RetirarPendente());
            Assert.True(estado.Pedir(AcaoTracadoRamal.Cancelar, false)); // o segundo Esc não muda nada
        }
        [Fact] public void OcupadaOuComAcaoPendenteSoOEscEntra()
        {
            var estado = new EstadoTracadoRamal();
            estado.AtualizarDestino(new Ponto(2000,600,0),Rotas()); estado.Fixar();
            Assert.False(estado.Pedir(AcaoTracadoRamal.Confirmar, true)); // durante a montagem
            Assert.Equal(AcaoTracadoRamal.Nenhuma, estado.Pendente);
            Assert.False(estado.Pedir(AcaoTracadoRamal.Nenhuma, false));
            Assert.True(estado.Pedir(AcaoTracadoRamal.Alternar, false));
            Assert.False(estado.Pedir(AcaoTracadoRamal.Confirmar, false)); // a primeira pendente fica
            Assert.Equal(AcaoTracadoRamal.Alternar, estado.Pendente);
            Assert.False(estado.CancelamentoPedido);
            Assert.True(estado.Pedir(AcaoTracadoRamal.Cancelar, true)); // Esc durante a montagem vale
            Assert.True(estado.CancelamentoPedido);
            Assert.Equal(AcaoTracadoRamal.Alternar, estado.RetirarPendente());
        }
        [Fact] public void EncerradoNaoAceitaPedidoNemGuardaOPendente()
        {
            var estado = new EstadoTracadoRamal();
            Assert.True(estado.Pedir(AcaoTracadoRamal.Alternar, false));
            estado.Encerrar();
            Assert.Equal(AcaoTracadoRamal.Nenhuma, estado.Pendente);
            Assert.False(estado.Pedir(AcaoTracadoRamal.Cancelar, false));
            Assert.False(estado.Pedir(AcaoTracadoRamal.FixarDestino, false));
            Assert.False(estado.CancelamentoPedido);
        }
    }
}
