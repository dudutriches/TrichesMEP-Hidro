// @ts-check
// Peças de DOM das telas: elementos, controles de formulário e tabelas. Os controles só avisam que mudaram;
// quem os cria decide o que fazer com o valor.
import { lerNumero, formatarNumero } from '../comum/numeros.mjs';
import { numeroNaoNegativo } from './documento.mjs';

// Os testes da página conferem os IDs do index.html. Alguns controles têm propriedades específicas de sua tag.
/** @overload @param {`btn-${string}`} id @returns {HTMLButtonElement} */
/** @overload @param {`detalhes-${string}`} id @returns {HTMLDetailsElement} */
/** @overload @param {'substituir-correcoes'} id @returns {HTMLInputElement} */
/** @overload @param {string} id @returns {HTMLElement} */
/** @param {string} id */
export function $(id) {
  const elemento = document.getElementById(id);
  if (!elemento) throw new Error(`Elemento ausente nos Estudos Preliminares: #${id}.`);
  return elemento;
}

/**
 * @template {keyof HTMLElementTagNameMap} Tag
 * @param {Tag} tag
 * @param {string | null} [texto]
 * @param {string} [classe]
 */
export function el(tag, texto, classe) {
  const no = document.createElement(tag);
  if (texto !== undefined) no.textContent = texto;
  if (classe) no.className = classe;
  return no;
}

/**
 * @param {unknown} valor
 * @param {string} nome
 * @param {(texto: string) => void} mudar
 * @param {'input' | 'textarea'} [tag]
 */
export function entradaDeTexto(valor, nome, mudar, tag = 'input') {
  const entrada = el(tag);
  entrada.value = String(valor ?? '');
  entrada.setAttribute('aria-label', nome);
  entrada.addEventListener('change', () => mudar(entrada.value));
  return entrada;
}

/**
 * Campo numérico. O que não for número sem sinal marca o campo e chega como `mudar(texto, false)`: o cálculo o recusa em
 * vez de assumir o padrão, e o campo redesenhado o mostra. Vazio chega como null: não é zero.
 * @param {unknown} valor
 * @param {string} nome
 * @param {(valor: number | string | null, valido: boolean) => void} mudar
 */
export function entradaDeNumero(valor, nome, mudar) {
  const entrada = el('input');
  const recusado = typeof valor === 'string';
  entrada.value = recusado ? valor : formatarNumero(valor);
  if (recusado) entrada.setAttribute('aria-invalid', 'true');
  entrada.setAttribute('aria-label', nome);
  entrada.setAttribute('inputmode', 'decimal');
  entrada.addEventListener('change', () => {
    const lido = lerNumero(entrada.value), valido = numeroNaoNegativo(lido);
    entrada.setAttribute('aria-invalid', String(!valido));
    mudar(valido ? lido : entrada.value.trim() || null, valido);
  });
  return entrada;
}

/** @typedef {[valor: string | number, rotulo: string, controle?: { desabilitada: boolean }]} Opcao */

/**
 * @param {unknown} valor
 * @param {readonly Opcao[]} opcoes
 * @param {string} nome
 * @param {(valor: string) => void} mudar
 */
export function seletor(valor, opcoes, nome, mudar) {
  const lista = el('select');
  lista.setAttribute('aria-label', nome);
  for (const [valorDaOpcao, rotulo, { desabilitada = false } = {}] of opcoes) {
    const opcao = el('option', rotulo);
    opcao.value = String(valorDaOpcao);
    opcao.disabled = desabilitada;
    lista.append(opcao);
  }
  lista.value = String(valor ?? '');
  lista.addEventListener('change', () => mudar(lista.value));
  return lista;
}

/**
 * @param {unknown} valor
 * @param {string} nome
 * @param {(marcado: boolean) => void} mudar
 */
export function caixa(valor, nome, mudar) {
  const marca = el('input');
  marca.type = 'checkbox';
  marca.checked = Boolean(valor);
  marca.setAttribute('aria-label', nome);
  marca.addEventListener('change', () => mudar(marca.checked));
  return marca;
}

/**
 * Rótulo em cima, controle embaixo.
 * @template {HTMLElement} Controle
 * @param {HTMLElement} host
 * @param {string} nome
 * @param {Controle} controle
 */
export function campo(host, nome, controle) {
  const rotulo = el('label', undefined, 'entrada');
  rotulo.append(el('span', nome), controle);
  host.append(rotulo);
  return controle;
}

/**
 * Caixa de marcar com o texto ao lado.
 * @param {HTMLElement} host
 * @param {string} nome
 * @param {HTMLInputElement} marca
 */
export function confirmacao(host, nome, marca) {
  const rotulo = el('label', undefined, 'confirmacao');
  rotulo.append(marca, el('span', nome));
  host.append(rotulo);
  return marca;
}

/**
 * @param {HTMLElement} host
 * @param {string[]} cabecalhos
 */
export function tabela(host, cabecalhos) {
  const quadro = el('table'), cabeca = el('thead'), linha = el('tr'), corpo = el('tbody');
  for (const titulo of cabecalhos) {
    const th = el('th', titulo);
    th.setAttribute('scope', 'col');
    linha.append(th);
  }
  cabeca.append(linha);
  quadro.append(cabeca, corpo);
  host.append(quadro);
  return corpo;
}

/**
 * @param {HTMLTableRowElement} linha
 * @param {...Node} nos
 */
export function celula(linha, ...nos) {
  const td = el('td');
  td.append(...nos);
  linha.append(td);
  return td;
}

/**
 * @param {string} rotulo
 * @param {() => void} aoClicar
 */
export function botao(rotulo, aoClicar) {
  const b = el('button', rotulo, 'botao');
  b.type = 'button';
  b.addEventListener('click', aoClicar);
  return b;
}
