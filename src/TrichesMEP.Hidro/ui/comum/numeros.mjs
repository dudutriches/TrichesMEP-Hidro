// @ts-check
// Conversão de números digitados em português do Brasil (vírgula decimal).
// Nunca devolve null: o que não é número vira NaN, e a página não envia NaN ao C#.

const PADRAO_NUMERO = /^[+-]?\d+(?:[.,]\d+)?$/;
// "15.000" é quinze mil para quem digita em português e 15 para o Number: ponto com exatamente três dígitos depois
// (e até três antes, sem zero à esquerda) tem cara de milhar e é recusado, nunca adivinhado. "1.5" e "0.125" passam.
const PONTO_DE_MILHAR = /^[+-]?[1-9]\d{0,2}\.\d{3}$/;

/** @param {unknown} texto */
export function lerNumero(texto) {
  if (typeof texto === 'number') return Number.isFinite(texto) ? texto : NaN;
  if (typeof texto !== 'string') return NaN;
  const limpo = texto.trim();
  if (!PADRAO_NUMERO.test(limpo) || PONTO_DE_MILHAR.test(limpo)) return NaN;
  const valor = Number(limpo.replace(',', '.'));
  return Number.isFinite(valor) ? valor : NaN;
}

/** @param {unknown} valor */
export function formatarNumero(valor) {
  if (typeof valor !== 'number' || !Number.isFinite(valor)) return '';
  const arredondado = Math.round(valor * 1e6) / 1e6;
  return String(arredondado).replace('.', ',');
}

export const MENSAGENS_NUMERO = {
  vazio: 'Informe um valor.',
  invalido: 'Use só números, com vírgula para decimais (ex.: 7,5).',
  positivo: 'Use um valor maior que zero.',
};

/**
 * @param {unknown} texto
 * @param {{ minimo?: number, positivo?: boolean }} [opcoes]
 */
export function validarNumero(texto, { minimo, positivo = false } = {}) {
  if (texto === null || texto === undefined || String(texto).trim() === '') {
    return { valor: NaN, erro: MENSAGENS_NUMERO.vazio };
  }
  const valor = lerNumero(texto);
  if (Number.isNaN(valor)) return { valor, erro: MENSAGENS_NUMERO.invalido };
  if (positivo && valor <= 0) return { valor, erro: MENSAGENS_NUMERO.positivo };
  if (typeof minimo === 'number' && valor < minimo) {
    return { valor, erro: `Use um valor maior ou igual a ${formatarNumero(minimo)}.` };
  }
  return { valor, erro: null };
}
