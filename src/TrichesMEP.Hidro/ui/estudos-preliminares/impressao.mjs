// @ts-check
// Impressão do memorial em PDF. Quem imprime é o C# (JanelaWeb): ele chama window.prepararImpressaoRelatorio(pedido),
// que precisa devolver true, imprime a página e sempre chama window.limparImpressaoRelatorio() depois.
import { completarEstudo } from './documento.mjs';
import { calcularEstudo } from './calculos.mjs';
import { escreverMemorial } from './memorial.mjs';
import { $ } from './dom.mjs';

/** @import { Estudo } from './documento.mjs' */
/** @import { Memorial } from './memorial.mjs' */
/** @typedef {{ estudo: Estudo, memorial?: Memorial, emitidoUtc?: string }} PedidoMemorial */
/** @typedef {HTMLButtonElement | HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement} Controle */

/**
 * Calcula o memorial a partir do estudo conferido pelo C#.
 * @param {PedidoMemorial} pedido
 */
export function gerarMemorial(pedido) {
  if (!pedido?.estudo || typeof pedido.estudo !== 'object') throw new Error('Estudo não informado para emissão.');
  const { estudo, memorial, emitidoUtc } = pedido;
  const completo = completarEstudo(estudo);
  return escreverMemorial({ estudo: completo, resultado: calcularEstudo(completo), memorial, emitidoUtc });
}

// A impressão demora e a janela continua aberta: os controles ficam bloqueados até limpar, cada um voltando ao que era.
/** @type {[Controle, boolean][]} */
let bloqueados = [];

/**
 * @param {Element} no
 * @returns {no is Controle}
 */
const ehControle = no => ['BUTTON', 'INPUT', 'SELECT', 'TEXTAREA'].includes(no.tagName);

/** @param {PedidoMemorial} pedido */
export function prepararImpressaoRelatorio(pedido) {
  const html = gerarMemorial(pedido);
  limparImpressaoRelatorio();
  $('impressao-relatorio').innerHTML = html;
  /** @param {Element} no */
  const bloquear = no => {
    if (ehControle(no)) {
      bloqueados.push([no, no.disabled]);
      no.disabled = true;
    }
    for (const filho of no.children) bloquear(filho);
  };
  bloquear(document.body);
  return true;
}

export function limparImpressaoRelatorio() {
  $('impressao-relatorio').replaceChildren();
  for (const [no, desabilitado] of bloqueados) no.disabled = desabilitado;
  bloqueados = [];
  return true;
}

export function iniciarImpressao() {
  Object.assign(globalThis, { prepararImpressaoRelatorio, limparImpressaoRelatorio });
  // A tela não usa a Hanken: pedida só na impressão, com disco lento ela passava da espera do PrintToPdf e o PDF saía sem o texto.
  globalThis.document?.fonts?.load('1em "Hanken Grotesk"').catch(() => {});
}
