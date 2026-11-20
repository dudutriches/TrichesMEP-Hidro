// Peças de DOM das telas: elementos, controles de formulário e tabelas. Os controles só avisam que mudaram;
// quem os cria decide o que fazer com o valor.
import { lerNumero, formatarNumero } from '../comum/numeros.mjs';
import { numeroNaoNegativo } from './documento.mjs';

export const $ = id => document.getElementById(id);

export function el(tag, texto, classe) {
  const no = document.createElement(tag);
  if (texto !== undefined) no.textContent = texto;
  if (classe) no.className = classe;
  return no;
}

export function entradaDeTexto(valor, nome, mudar, tag = 'input') {
  const entrada = el(tag);
  entrada.value = valor ?? '';
  entrada.setAttribute('aria-label', nome);
  entrada.addEventListener('change', () => mudar(entrada.value));
  return entrada;
}

/** Campo numérico. O que não for número sem sinal marca o campo e chega como `mudar(null, false)`: vazio não é zero. */
export function entradaDeNumero(valor, nome, mudar) {
  const entrada = el('input');
  entrada.value = valor === null || valor === undefined ? '' : formatarNumero(valor);
  entrada.setAttribute('aria-label', nome);
  entrada.setAttribute('inputmode', 'decimal');
  entrada.addEventListener('change', () => {
    const lido = lerNumero(entrada.value), valido = numeroNaoNegativo(lido);
    entrada.setAttribute('aria-invalid', String(!valido));
    mudar(valido ? lido : null, valido);
  });
  return entrada;
}

/** Lista de escolha. Cada opção é [valor, rótulo] ou [valor, rótulo, { desabilitada }]. */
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

export function caixa(valor, nome, mudar) {
  const marca = el('input');
  marca.type = 'checkbox';
  marca.checked = Boolean(valor);
  marca.setAttribute('aria-label', nome);
  marca.addEventListener('change', () => mudar(marca.checked));
  return marca;
}

/** Rótulo em cima, controle embaixo. */
export function campo(host, nome, controle) {
  const rotulo = el('label', undefined, 'entrada');
  rotulo.append(el('span', nome), controle);
  host.append(rotulo);
  return controle;
}

/** Caixa de marcar com o texto ao lado. */
export function confirmacao(host, nome, marca) {
  const rotulo = el('label', undefined, 'confirmacao');
  rotulo.append(marca, el('span', nome));
  host.append(rotulo);
  return marca;
}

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

export function celula(linha, ...nos) {
  const td = el('td');
  td.append(...nos);
  linha.append(td);
  return td;
}

export function botao(rotulo, aoClicar) {
  const b = el('button', rotulo, 'botao');
  b.type = 'button';
  b.addEventListener('click', aoClicar);
  return b;
}
