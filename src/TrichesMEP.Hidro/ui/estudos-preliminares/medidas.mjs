// @ts-check
// Validação e dimensionamento comuns aos cálculos de água e resíduos.
import { numeroNaoNegativo } from './documento.mjs';
import { escreverNumero } from './memoria.mjs';

/** @import { Pendencia } from './documento.mjs' */
/** @typedef {{ nome: string, positivo?: boolean, inteiro?: boolean }} RegrasNumero `nome` é como a mensagem chama o campo. */

/** @param {unknown} v @returns {v is number} */
const seguro = v => numeroNaoNegativo(v) && v <= Number.MAX_SAFE_INTEGER;
/** @param {Pendencia[]} pendencias @param {string} campo @param {string} mensagem */
export const erro = (pendencias, campo, mensagem) => pendencias.push({ campo, mensagem });
/**
 * @param {unknown} valor
 * @param {string} campo Endereço no estudo.
 * @param {Pendencia[]} pendencias
 * @param {RegrasNumero} regras
 */
export function numero(valor, campo, pendencias, { nome, positivo = false, inteiro = false }) {
  if (typeof valor === 'string') {
    erro(pendencias, campo, `Informe ${nome}: “${valor}” não é aceito. Use só números, com vírgula para decimais, sem ponto de milhar nem sinal de menos.`);
    return null;
  }
  if (!seguro(valor) || (positivo && valor <= 0) || (inteiro && !Number.isSafeInteger(valor))) {
    erro(pendencias, campo, `Informe ${nome}: número finito ${positivo ? 'positivo' : 'não negativo'}${inteiro ? ', inteiro' : ''} dentro da faixa segura.`);
    return null;
  }
  return valor;
}
/**
 * @param {number | null} v Nulo quando falta um dado da conta: o resultado não existe, e a pendência é a do dado.
 * @param {string} campo
 * @param {Pendencia[]} pendencias
 */
export const validarResultado = (v, campo, pendencias) => {
  if (v !== null && !seguro(v)) { erro(pendencias, campo, 'O resultado excede a faixa numérica segura.'); return null; }
  return v;
};
/**
 * @template {object} T
 * @param {Pendencia[]} pendencias
 * @param {T} dados
 */
export const retorno = (pendencias, dados) => ({ ok: !pendencias.length, pendencias, ...dados });
/** @param {number[]} valores */
export const somar = valores => valores.reduce((s, v) => s + v, 0);

/** @param {number} volumeL @param {number} tamanhoL */
export function capacidadeNecessaria(volumeL, tamanhoL) {
  const quantidade = Math.ceil(volumeL / tamanhoL);
  const totalL = tamanhoL * quantidade;
  return { tamanhoL, quantidade, totalL, sobraL: totalL - volumeL };
}

/** @typedef {ReturnType<typeof capacidadeNecessaria>} Capacidade */
/** @param {Capacidade} a @param {Capacidade} b */
export const menorSobra = (a, b) => a.sobraL - b.sobraL || a.quantidade - b.quantidade;

/**
 * @param {number} sobraL
 * @param {string} nome De quem é a capacidade.
 * @param {string} campo
 * @param {Pendencia[]} pendencias
 */
export function conferirCapacidade(sobraL, nome, campo, pendencias) {
  if (sobraL < 0) erro(pendencias, campo, `${nome}: capacidade insuficiente, faltam ${escreverNumero(-sobraL)} L.`);
}
