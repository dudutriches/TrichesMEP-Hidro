// Conversa com o C# (comando EstudosPreliminares e ServicoEstudosPreliminares): os pedidos que a página faz e o que
// ela recebe de volta. A resposta diz o que mudou pelo que traz: `estudo` é um documento aberto de arquivo, que
// substitui o da página; `alteracoesPendentes` sozinho confirma uma gravação.
import { enviar, aoReceber } from '../comum/ponte.mjs';
import * as loja from './loja.mjs';

export const salvar = () => enviar('salvar', { estudo: loja.obterEstudo() });
export const abrir = () => enviar('abrir');
export const fechar = () => enviar('fechar');
export const gravarTema = escuro => enviar('tema', { escuro });
/** Pede a leitura da origem. A janela fecha, o C# lê o modelo e a reabre com a prévia; a aba volta na carga. */
export const coletar = selecao => enviar('coletar', { estudo: loja.obterEstudo(), selecoes: [selecao], aba: loja.estado.aba });
/** Pede a lista de parâmetros de unidade da origem: como na leitura, a janela fecha, o C# percorre a origem e a reabre. */
export const descrever = fonteId => enviar('descrever', { estudo: loja.obterEstudo(), fonteId, aba: loja.estado.aba, alterado: loja.estado.alterado });
/** `memorial` é MEMORIAL_INTEGRADO ou MEMORIAL_DE_RESIDUOS (memorial.mjs). O C# devolve o estudo conferido a prepararImpressaoRelatorio. */
export const exportarPdf = memorial => enviar('exportarPdf', { estudo: loja.obterEstudo(), memorial });

// A ponte só registra no console o erro de quem trata a mensagem. Na janela do Revit ninguém vê o console: o erro
// vai também para a faixa de mensagens.
const visivel = tratar => mensagem => {
  try {
    tratar(mensagem);
  } catch (erro) {
    loja.avisar(`Não foi possível mostrar o que o Revit enviou: ${erro.message}`);
    throw erro;
  }
};

function receberResultado({ ok, mensagem, dados }) {
  if (dados?.estudo) loja.receberEstudoAberto(dados.estudo, dados.alteracoesPendentes);
  else if (typeof dados?.alteracoesPendentes === 'boolean') loja.estudoGravado(dados.alteracoesPendentes);
  if (ok === false) loja.avisar(mensagem ?? 'Não foi possível concluir a operação.');
  else if (mensagem) loja.avisar(mensagem);
}

/** Por último na inicialização: 'pronto' faz o C# mandar a carga, e quem a recebe já precisa estar registrado. */
export function iniciarSessao() {
  aoReceber('carregar', visivel(mensagem => loja.receberCarga(mensagem.dados)));
  aoReceber('resultado', visivel(receberResultado));
  enviar('pronto');
}
