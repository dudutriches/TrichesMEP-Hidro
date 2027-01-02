// @ts-check
// Conversa com o C# (comando EstudosPreliminares e ServicoEstudosPreliminares): os pedidos que a página faz e o que
// ela recebe de volta. A resposta diz o que mudou pelo que traz: `estudo` é um documento aberto de arquivo, que
// substitui o da página; `alteracoesPendentes` sozinho confirma uma gravação.
import * as ponte from '../comum/ponte.mjs';
import * as loja from './loja.mjs';

/** @import { Estudo } from './documento.mjs' */
/** @import { Selecao } from './origens.mjs' */
/** @import { Memorial } from './memorial.mjs' */

/**
 * Cada comando exige seus próprios campos. A ponte comum só transporta a mensagem.
 * @typedef {['pronto' | 'abrir' | 'fechar']
 *   | ['salvar', { estudo: Estudo }]
 *   | ['tema', { escuro: boolean }]
 *   | ['tutorial', { capitulo: number }]
 *   | ['coletar', { estudo: Estudo, selecoes: [Selecao], aba: loja.Aba }]
 *   | ['descrever', { estudo: Estudo, fonteId: string, aba: loja.Aba, alterado: boolean, selecoes: Selecao[] }]
 *   | ['exportarPdf', { estudo: Estudo, memorial: Memorial }]} Pedido
 */

/** @type {(...pedido: Pedido) => ReturnType<typeof ponte.enviar>} */
const enviar = ponte.enviar;

export const salvar = () => enviar('salvar', { estudo: loja.obterEstudo() });
export const abrir = () => enviar('abrir');
export const fechar = () => enviar('fechar');
/** @param {number} capitulo */
export const abrirTutorial = capitulo => enviar('tutorial', { capitulo });
/** @param {boolean} escuro */
export const gravarTema = escuro => enviar('tema', { escuro });
/**
 * A janela fecha, o C# lê o modelo e a reabre com a prévia. A aba volta na carga.
 * @param {Selecao} selecao
 */
export const coletar = selecao => enviar('coletar', { estudo: loja.obterEstudo(), selecoes: [selecao], aba: loja.estado.aba });
/**
 * Pede a lista de parâmetros de unidade da origem: como na leitura, a janela fecha, o C# percorre a origem e a reabre.
 * As seleções da página vão junto e voltam na carga.
 * @param {string} fonteId
 */
export const descrever = fonteId => enviar('descrever', { estudo: loja.obterEstudo(), fonteId, aba: loja.estado.aba,
  alterado: loja.estado.alterado, selecoes: [...loja.estado.selecoes.values()] });
/** @param {Memorial} memorial O C# devolve o estudo conferido a prepararImpressaoRelatorio. */
export const exportarPdf = memorial => enviar('exportarPdf', { estudo: loja.obterEstudo(), memorial });

/**
 * @typedef {object} Resultado
 * @property {'resultado'} tipo
 * @property {string} cmd
 * @property {boolean} ok
 * @property {string} mensagem
 * @property {{ alteracoesPendentes: boolean, estudo?: Estudo } | null} dados
 * @typedef {{ carregar: { tipo: 'carregar', dados: loja.Carga }, resultado: Resultado }} Respostas
 */

/**
 * Os erros de exibição precisam aparecer na janela do Revit e no console da ponte.
 * @template {keyof Respostas} T
 * @param {T} tipo
 * @param {(mensagem: Respostas[T]) => void} tratar
 */
function aoReceber(tipo, tratar) {
  ponte.aoReceber(tipo, mensagem => {
    try {
      // A ponte confere o tipo da mensagem. O formato dos dados vem do contrato com o C#.
      tratar(/** @type {Respostas[T]} */ (mensagem));
    } catch (erro) {
      const detalhe = erro instanceof Error ? erro.message : String(erro);
      loja.avisar(`Não foi possível mostrar o que o Revit enviou: ${detalhe}`);
      throw erro;
    }
  });
}

/** @param {Resultado} resultado */
function receberResultado({ ok, mensagem, dados }) {
  if (dados?.estudo) loja.receberEstudoAberto(dados.estudo, dados.alteracoesPendentes);
  else if (typeof dados?.alteracoesPendentes === 'boolean') loja.estudoGravado(dados.alteracoesPendentes);
  if (ok === false) loja.avisar(mensagem ?? 'Não foi possível concluir a operação.');
  else if (mensagem) loja.avisar(mensagem);
}

/** Por último na inicialização: 'pronto' faz o C# mandar a carga, e quem a recebe já precisa estar registrado. */
export function iniciarSessao() {
  aoReceber('carregar', mensagem => loja.receberCarga(mensagem.dados));
  aoReceber('resultado', receberResultado);
  enviar('pronto');
}
