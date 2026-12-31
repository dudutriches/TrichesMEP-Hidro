// @ts-check
// Campos de formulário ligados ao estudo: leem o valor pelo caminho na hora de desenhar e gravam pela loja, em nome
// do painel que os contém. Assim nenhum campo guarda referência a um estudo que já foi trocado.
import * as loja from './loja.mjs';
import { campo, confirmacao, entradaDeNumero, entradaDeTexto, seletor, caixa } from './dom.mjs';
import { CAMPOS } from './rotulos.mjs';

/** @typedef {(valor: number | null) => void} GravarNumero */
/** @typedef {(painel: loja.Painel, host: HTMLElement, nome: string, caminho: loja.Caminho) => HTMLElement} Campo */

/**
 * Entrada numérica que avisa quando o digitado não é um número aceito.
 * @param {unknown} valor
 * @param {string} nome
 * @param {GravarNumero} gravar
 */
export const numero = (valor, nome, gravar) => entradaDeNumero(valor, nome, (lido, valido) => {
  // O estudo tipa o campo como número; o texto recusado fica nele até o responsável corrigir, e `medidas.mjs` o aponta.
  gravar(/** @type {number | null} */ (lido));
  if (!valido) loja.avisar(`${nome}: informe um número válido, sem valores negativos nem ponto de milhar.`);
});

/** @satisfies {Campo} */
export const numerico = (painel, host, nome, caminho) =>
  campo(host, nome, numero(loja.ler(caminho), nome, valor => loja.gravar(caminho, valor, painel)));

/** @satisfies {Campo} */
export const textual = (painel, host, nome, caminho) =>
  campo(host, nome, entradaDeTexto(loja.ler(caminho), nome, valor => loja.gravar(caminho, valor, painel)));

/** @satisfies {Campo} */
export const booleano = (painel, host, nome, caminho) =>
  confirmacao(host, nome, caixa(loja.ler(caminho), nome, valor => loja.gravar(caminho, valor, painel)));

/**
 * Lista de escolha. `nome` é como o leitor de tela a anuncia, quando o rótulo sozinho não basta; `ler` converte o texto escolhido.
 * @param {loja.Painel} painel
 * @param {HTMLElement} host
 * @param {string} rotulo
 * @param {loja.Caminho} caminho
 * @param {import('./dom.mjs').Opcao[]} opcoes
 * @param {{ nome?: string, ler?: (valor: string) => string | number }} [configuracao]
 */
export const escolhido = (painel, host, rotulo, caminho, opcoes, { nome = rotulo, ler = valor => valor } = {}) =>
  campo(host, rotulo, seletor(loja.ler(caminho), opcoes, nome, valor => loja.gravar(caminho, ler(valor), painel)));

/**
 * Os dois coeficientes de quem adota o critério personalizado. `gravar(chave)` devolve quem grava cada um.
 * @param {import('./documento.mjs').Coeficientes} valores
 * @param {(chave: 'perBed' | 'perCap') => GravarNumero} gravar
 * @param {string} [sufixo]
 */
export const coeficientes = (valores, gravar, sufixo = '') => [
  numero(valores.perBed, `${CAMPOS.parcela.perBed}${sufixo}`, gravar('perBed')),
  numero(valores.perCap, `${CAMPOS.parcela.perCap}${sufixo}`, gravar('perCap')),
];
