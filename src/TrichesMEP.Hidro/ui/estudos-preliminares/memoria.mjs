// @ts-check
// Uma memória de cálculo é uma frase com os valores ainda como valores. O motor a monta com a etiqueta memoria`…`, e a
// tela e o memorial a escrevem com a mesma notação: em português, com vírgula decimal e ponto de milhar.

/**
 * @typedef {ReturnType<typeof memoria>} Memoria
 * @param {TemplateStringsArray} textos
 * @param {...(string | number | null)} valores
 */
export function memoria(textos, ...valores) {
  return { textos: [...textos], valores };
}

/**
 * O número com as casas que ele tem, como 0,1333. Só muda de notação o que o cálculo escreve como decimal simples; os
 * demais (1e-7, Infinity) ficam como estão. Seis casas guardam os coeficientes e tiram o resto da conta em ponto flutuante.
 * @param {number} valor
 */
export const escreverNumero = valor =>
  /^-?\d+(?:\.\d+)?$/.test(String(valor)) ? valor.toLocaleString('pt-BR', { maximumFractionDigits: 6 }) : String(valor);

/** @param {Memoria | null} frase */
export function escreverMemoria(frase) {
  if (!frase) return '';
  let texto = frase.textos[0];
  for (const [i, valor] of frase.valores.entries()) {
    texto += typeof valor === 'number' ? escreverNumero(valor) : String(valor);
    texto += frase.textos[i + 1];
  }
  return texto;
}
