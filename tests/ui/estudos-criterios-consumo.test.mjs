import { test } from 'node:test';
import assert from 'node:assert/strict';
import { instalarDomFalso, disparar, encontrarTodos } from './dom-falso.mjs';
import { renderizarCriterios } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/criterios-consumo.mjs';
import { ocupacoes } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/catalogo.mjs';

function montar() {
  const doc = instalarDomFalso(), host = doc.createElement('div'), usados = [];
  doc.body.append(host);
  renderizarCriterios(host, id => usados.push(id));
  const busca = encontrarTodos(host, no => no.tagName === 'INPUT')[0];
  return { host, usados, filtrar(termo) { busca.value = termo; disparar(busca, 'input'); },
    linhas() { return encontrarTodos(host, no => no.hasAttribute('data-criterio')); } };
}

test('busca normaliza acentos e pesquisa fonte, unidade e observação sem adotar critérios', () => {
  const tela = montar();
  assert.equal(tela.linhas().length, 37);
  assert.equal(tela.linhas().some(no => no.getAttribute('data-criterio') === 'custom'), false);
  tela.filtrar('  SAUDE ');
  assert.deepEqual(tela.linhas().map(no => no.getAttribute('data-criterio')), ['saudeInter', 'saudeSemInter', 'petSaude', 'cozinhaSaude']);
  tela.filtrar('CASAN');
  assert.equal(tela.linhas().length, 16);
  tela.filtrar('L/pessoa·periodo');
  assert.deepEqual(tela.linhas().map(no => no.getAttribute('data-criterio')), ['educacional']);
  tela.filtrar('funcionario');
  assert.deepEqual(tela.linhas().map(no => no.getAttribute('data-criterio')), ['saudeInter', 'saudeSemInter', 'mercado']);
  tela.filtrar('sem-correspondencia');
  assert.equal(tela.linhas().length, 0);
  assert.match(tela.host.textContent, /0 de 37 critérios/);
  assert.equal(encontrarTodos(tela.host, no => no.classList.contains('vazio'))[0].hidden, false);
  assert.deepEqual(tela.usados, []);
});

test('somente o clique explícito informa o identificador do critério e conserva o catálogo', () => {
  const antes = JSON.stringify(ocupacoes), tela = montar();
  tela.filtrar('Residência coletiva');
  assert.deepEqual(tela.usados, []);
  const botao = encontrarTodos(tela.host, no => no.tagName === 'BUTTON')[0];
  assert.match(botao.getAttribute('aria-label'), /Residência coletiva.*Vigilância Sanitária/);
  disparar(botao, 'click');
  assert.deepEqual(tela.usados, ['coletiva']);
  assert.equal(JSON.stringify(ocupacoes), antes);
});

test('saúde e lavanderias conservam unidades, fatores e notas próprios da referência', () => {
  const tela = montar();
  const celulas = id => tela.linhas().find(no => no.getAttribute('data-criterio') === id).children.map(no => no.textContent);
  assert.deepEqual(celulas('saudeInter').slice(1, 3), ['120', 'L/leito·dia']);
  assert.match(celulas('saudeInter')[3], /1 Leitos \/ unidade.*Acrescentar 50 L\/dia por funcionário/);
  assert.deepEqual(celulas('lavanderia').slice(1, 3), ['30', 'L/kg de roupa']);
  assert.deepEqual(celulas('casanLavanderia').slice(1, 3), ['3000', 'L/máquina·dia']);
  assert.match(celulas('comercial')[3], /^0,1333 Pessoas \/ m²/);
  assert.deepEqual(tela.usados, []);
});
