// Impressão do memorial em PDF. Quem imprime é o C# (JanelaWeb): ele chama window.prepararImpressaoRelatorio(pedido),
// que precisa devolver true, imprime a página e sempre chama window.limparImpressaoRelatorio() depois.
import { completarEstudo } from './documento.mjs';
import { calcularEstudo } from './calculos.mjs';
import { escreverMemorial } from './memorial.mjs';
import { $ } from './dom.mjs';

/**
 * O memorial de um pedido do C#: { estudo, memorial: 'integrado' | 'residuos', emitidoUtc }. É calculado do estudo
 * recebido, que o C# conferiu, e nunca do que a página tem calculado na tela.
 * @param {{ estudo?: object, memorial?: 'integrado' | 'residuos', emitidoUtc?: string }} [pedido]
 */
export function gerarMemorial({ estudo, memorial, emitidoUtc } = {}) {
  if (!estudo || typeof estudo !== 'object') throw new Error('Estudo não informado para emissão.');
  const completo = completarEstudo(estudo);
  return escreverMemorial({ estudo: completo, resultado: calcularEstudo(completo), memorial, emitidoUtc });
}

// A impressão demora e a janela continua aberta: os controles ficam bloqueados até limpar, cada um voltando ao que era.
let bloqueados = [];

export function prepararImpressaoRelatorio(pedido) {
  const html = gerarMemorial(pedido);
  limparImpressaoRelatorio();
  $('impressao-relatorio').innerHTML = html;
  const bloquear = no => {
    if (['BUTTON', 'INPUT', 'SELECT', 'TEXTAREA'].includes(no.tagName)) {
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
  globalThis.prepararImpressaoRelatorio = prepararImpressaoRelatorio;
  globalThis.limparImpressaoRelatorio = limparImpressaoRelatorio;
}
