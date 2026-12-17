// @ts-check
// Uma memória de cálculo é uma frase com os valores ainda como valores. O motor a monta com a etiqueta memoria`…`
// e quem a mostra escolhe a notação: a tela escreve os números como o cálculo os tem; o memorial, em português.

/** Marca, dentro da frase, o arredondamento para cima; cada meio o nomeia do seu jeito. */
export const TETO = Object.freeze({ operacao: 'arredondar para cima' });

/**
 * @typedef {ReturnType<typeof memoria>} Memoria
 * @param {TemplateStringsArray} textos
 * @param {...(string | number | null | typeof TETO)} valores
 */
export function memoria(textos, ...valores) {
  return { textos: [...textos], valores };
}

/**
 * @param {Memoria | null} frase
 * @param {{ numero?: (valor: number) => string, teto?: string }} [formato]
 * @returns {string}
 */
export function escreverMemoria(frase, { numero = String, teto = 'ceil' } = {}) {
  if (!frase) return '';
  let texto = frase.textos[0];
  for (const [i, valor] of frase.valores.entries()) {
    texto += valor === TETO ? teto : typeof valor === 'number' ? numero(valor) : String(valor);
    texto += frase.textos[i + 1];
  }
  return texto;
}
