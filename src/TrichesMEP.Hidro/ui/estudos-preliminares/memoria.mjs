// Uma memória de cálculo é uma frase com os valores ainda como valores. O motor a monta com a etiqueta memoria`…`
// e quem a mostra escolhe a notação: a tela escreve os números como o cálculo os tem; o memorial, em português.

/** Marca, dentro da frase, o arredondamento para cima; cada meio o nomeia do seu jeito. */
export const TETO = Object.freeze({ operacao: 'arredondar para cima' });

export function memoria(textos, ...valores) {
  return { textos: [...textos], valores };
}

/**
 * @param {ReturnType<typeof memoria> | null} frase
 * @param {{ numero?: (valor: number) => string, teto?: string }} [notacao]
 */
export function escreverMemoria(frase, { numero = String, teto = 'ceil' } = {}) {
  if (!frase) return '';
  return frase.valores.reduce((texto, valor, i) =>
    texto + (valor === TETO ? teto : typeof valor === 'number' ? numero(valor) : String(valor)) + frase.textos[i + 1],
  frase.textos[0]);
}
