// @ts-check
// Validação e dimensionamento comuns aos cálculos de água e resíduos.
import { numeroNaoNegativo } from './documento.mjs';

/** @import { Pendencia } from './documento.mjs' */
/** @typedef {{ positivo?: boolean, inteiro?: boolean, nome?: string }} RegrasNumero */

/** @param {unknown} v @returns {v is number} */
const seguro = v => numeroNaoNegativo(v) && v <= Number.MAX_SAFE_INTEGER;
/** @param {Pendencia[]} pendencias @param {string} campo @param {string} mensagem */
export const erro = (pendencias, campo, mensagem) => pendencias.push({ campo, mensagem });
/**
 * `nome` é como o campo aparece na mensagem, que na população manual e nos ambientes difere do campo.
 * @param {unknown} valor
 * @param {string} campo
 * @param {Pendencia[]} pendencias
 * @param {RegrasNumero} [regras]
 */
export function numero(valor, campo, pendencias, { positivo = false, inteiro = false, nome = campo } = {}) {
  if (!seguro(valor) || (positivo && valor <= 0) || (inteiro && !Number.isSafeInteger(valor))) {
    erro(pendencias, campo, `Informe ${nome}: número finito ${positivo ? 'positivo' : 'não negativo'}${inteiro ? ', inteiro' : ''} dentro da faixa segura.`);
    return null;
  }
  return valor;
}
/** @param {number | null} v @param {string} campo @param {Pendencia[]} pendencias */
export const validarResultado = (v, campo, pendencias) => {
  if (!seguro(v)) { erro(pendencias, campo, 'O resultado excede a faixa numérica segura.'); return null; }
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
 * @param {number | null} totalL
 * @param {number} necessarioL
 * @param {string} campo
 * @param {Pendencia[]} pendencias
 */
export function conferirCapacidade(totalL, necessarioL, campo, pendencias) {
  const sobraL = (totalL ?? 0) - necessarioL;
  if (sobraL < 0) erro(pendencias, campo, `Capacidade insuficiente: déficit de ${-sobraL} L.`);
  return sobraL;
}
