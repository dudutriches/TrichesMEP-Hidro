// @ts-check
// O que vale para o estudo inteiro: identificação, mensagens, tema, resumo calculado e os comandos do cabeçalho.
import { referencia } from './catalogo.mjs';
import { MEMORIAL_INTEGRADO, MEMORIAL_DE_RESIDUOS } from './memorial.mjs';
import { renderizarResultado } from './resultado-tela.mjs';
import * as loja from './loja.mjs';
import * as sessao from './sessao.mjs';
import { $, el } from './dom.mjs';
import { textual } from './campos.mjs';

const { estado } = loja;
/** @type {[keyof import('./documento.mjs').Identificacao, string][]} */
const IDENTIFICACAO = [['obra', 'Obra'], ['cliente', 'Cliente'], ['responsavel', 'Responsável técnico'], ['registro', 'Registro profissional'],
  ['art', 'ART'], ['endereco', 'Endereço'], ['revisao', 'Revisão']];

/** @param {loja.Painel} painel */
function desenharIdentificacao(painel) {
  const host = $('campos-identificacao');
  host.replaceChildren();
  textual(painel, host, 'Nome do estudo', ['nome']);
  for (const [chave, nome] of IDENTIFICACAO) textual(painel, host, nome, ['identificacao', chave]);
}

// O resumo só aparece enquanto vale para o estudo como está; qualquer mudança pede novo cálculo.
function desenharResultado() {
  if (estado.calculoAtual && estado.calculo) $('painel-resultado').innerHTML = renderizarResultado(estado.calculo, estado.aba);
  else $('painel-resultado').replaceChildren(el('p', 'Premissas alteradas. Calcule novamente para atualizar o resumo.', 'vazio'));
}

function desenharTema() {
  document.documentElement.setAttribute('data-tema', estado.escuro ? 'escuro' : 'claro');
  $('btn-tema').textContent = estado.escuro ? 'Tema claro' : 'Tema escuro';
}

const mensagemDescarte = 'Este estudo tem alterações não salvas. Deseja descartá-las e continuar?';
const podeDescartar = () => !estado.alterado || confirm(mensagemDescarte);

// No X e no Alt+F4, o campo pode ainda aguardar o evento change que um clique no botão já dispararia.
function mensagemAoFechar() {
  const campo = document.activeElement;
  if (campo?.matches('input, textarea')) {
    const entrada = /** @type {HTMLInputElement | HTMLTextAreaElement} */ (campo);
    entrada.blur();
    if (entrada.isConnected) entrada.focus({ preventScroll: true });
  }
  return estado.alterado ? mensagemDescarte : '';
}

export function iniciarEstudo() {
  Object.assign(globalThis, { mensagemAoFechar });
  loja.observar([['estudo', 'nome'], ['estudo', 'identificacao']], desenharIdentificacao);
  loja.observar([['calculo'], ['aba']], desenharResultado);
  loja.observar([['tema']], desenharTema);
  loja.observar([['mensagem']], () => { $('mensagem').textContent = estado.mensagem; });
  loja.observar([['versao']], () => { $('versao').textContent = estado.versao; });
  $('referencia').textContent = `${referencia.arquivo} · ${referencia.tabelasVersao} · SHA-256 ${referencia.sha256}`;
  $('btn-calcular').addEventListener('click', loja.recalcular);
  $('btn-salvar').addEventListener('click', sessao.salvar);
  $('btn-abrir').addEventListener('click', () => { if (podeDescartar()) sessao.abrir(); });
  $('btn-tutorial').addEventListener('click', () => sessao.abrirTutorial(estado.aba === 'residuos' ? 3 : 2));
  $('btn-fechar').addEventListener('click', () => { if (podeDescartar()) sessao.fechar(); });
  $('btn-pdf').addEventListener('click', () => sessao.exportarPdf(MEMORIAL_INTEGRADO));
  $('btn-pdf-residuos').addEventListener('click', () => sessao.exportarPdf(MEMORIAL_DE_RESIDUOS));
  $('btn-tema').addEventListener('click', () => sessao.gravarTema(loja.alternarTema()));
}
