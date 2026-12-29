import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { disparar, encontrar, instalarDomFalso, montarIdsDoHtml } from './dom-falso.mjs';
import { novoEstudo } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/documento.mjs';
import { iniciarResiduos } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/secao-residuos.mjs';
import * as loja from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/loja.mjs';

const doc = instalarDomFalso();
montarIdsDoHtml(doc, readFileSync(new URL('../../src/TrichesMEP.Hidro/ui/estudos-preliminares/index.html', import.meta.url), 'utf8'));
iniciarResiduos();

const fontes = ['A', 'B'].map(id => ({ id, nome: `Torre ${id}`, carregado: true }));
const ambas = { u1: 1, u2: 0, u3: 0, u4: 1 };
function duasTorres(modo = 'modelo') {
  const e = novoEstudo();
  Object.assign(e.coleta, { fontes, fonteSelecionadaId: 'A', ocorrenciasDistintasConfirmadas: true });
  Object.assign(e.populacao, { modo, manual: { pessoas: 40, perCap: 200 } });
  e.ambientes = fontes.map(({ id }) => ({
    id, origem: { fonteId: id }, lido: { nome: 'Quarto' },
    adotado: { incluir: true, revisado: true, uso: 'dormitorio', dormitorios: id === 'A' ? 1 : 4, unidadeId: '101' },
  }));
  e.consumo.adotadoLdia = 8000;
  e.residuos.testadaM = 12;
  return e;
}

function carregar(estudo) {
  loja.receberCarga({ estudo, fontes, aba: 'residuos' });
  loja.consolidar();
}

function usarModelo() {
  const usar = encontrar(doc.body, e => e.tagName === 'BUTTON' && e.textContent === 'Usar contagem do modelo');
  assert.equal(usar.disabled, false);
  disparar(usar, 'click');
}

for (const modo of ['modelo', 'manual']) {
  test(`água pelo modo ${modo}: reconsolidar após usar a contagem da torre A deixa os resíduos seguirem a torre B`, () => {
    carregar(duasTorres(modo));
    usarModelo();
    assert.equal(loja.recalcular().residuos.populacao, 2);
    loja.consolidar();
    loja.escolherOrigem('B');
    const r = loja.recalcular();
    assert.deepEqual(r.pendencias, []);
    assert.equal(r.populacao.pessoasAgua, modo === 'modelo' ? 8 : 40);
    assert.deepEqual([r.residuos.fonteModeloId, r.residuos.populacao], ['B', 5]);
    assert.equal(loja.obterEstudo().residuos.unidadesEditadas, false);
    assert.deepEqual(loja.obterEstudo().residuos.unidadesModelo, ambas);
  });
}

test('salvar a contagem de A, trocar a torre e depois reconsolidar não prende o cálculo em A', () => {
  carregar(duasTorres());
  usarModelo();
  loja.escolherOrigem('B');
  carregar(loja.obterEstudo());
  assert.equal(loja.recalcular().residuos.populacao, 5);
  loja.consolidar();
  loja.escolherOrigem('A');
  assert.equal(loja.recalcular().residuos.populacao, 2);
});

test('a contagem digitada após usar a torre A permanece manual ao consolidar e trocar de torre', () => {
  carregar(duasTorres());
  usarModelo();
  const campo = encontrar(doc.body, e => e.getAttribute('aria-label') === 'Unidades de 1 dormitório');
  campo.value = '3';
  disparar(campo, 'change');
  carregar(loja.obterEstudo());
  loja.escolherOrigem('B');
  assert.equal(loja.obterEstudo().residuos.unidadesEditadas, true);
  assert.equal(loja.recalcular().residuos.populacao, 6);
  usarModelo();
  loja.consolidar();
  assert.equal(loja.recalcular().residuos.populacao, 5);
});

test('com uma torre só, a contagem do modelo continua acompanhando os ambientes que mudam depois', () => {
  const e = duasTorres();
  e.coleta.fontes = [fontes[0]]; e.ambientes = [e.ambientes[0], structuredClone(e.ambientes[0])];
  Object.assign(e.ambientes[1], { id: 'A2' }); e.ambientes[1].adotado.unidadeId = '102';
  carregar(e);
  usarModelo();
  loja.consolidar();
  assert.equal(loja.recalcular().residuos.populacao, 4);
  loja.editarAdocao(1, 'dormitorios', 3);
  loja.gravar(['ambientes', 1, 'adotado', 'revisado'], true);
  loja.consolidar();
  assert.equal(loja.recalcular().residuos.populacao, 6);
});

test('o estudo salvo depois do botão e antes de consolidar, por versão que não o distinguia da edição, segue a torre escolhida', () => {
  // A 1.0.5 grava a contagem da torre A sem a marca de edição, ao lado da soma das duas.
  const e = duasTorres();
  Object.assign(e.residuos, { unidades: { u1: 1, u2: 0, u3: 0, u4: 0 }, unidadesModelo: ambas, unidadesEditadas: false });
  carregar(e);
  loja.escolherOrigem('B');
  assert.equal(loja.recalcular().residuos.populacao, 5);
});

test('o arquivo antigo com contagem divergente sem marca de edição mantém a escolha manual', () => {
  const e = duasTorres();
  e.residuos.unidadesModelo = ambas;
  e.residuos.unidades = { u2: 10 };
  delete e.residuos.unidadesEditadas;
  carregar(e);
  loja.escolherOrigem('B');
  assert.equal(loja.obterEstudo().residuos.unidadesEditadas, true);
  assert.equal(loja.recalcular().residuos.populacao, 30);
});

test('a população de resíduos adotada prevalece até o responsável limpar o campo', () => {
  const e = duasTorres();
  Object.assign(e.residuos, { populacao: 21, justificativaPopulacao: 'Conferência manual' });
  carregar(e);
  usarModelo();
  loja.consolidar();
  loja.escolherOrigem('B');
  assert.equal(loja.recalcular().residuos.populacao, 21);
  loja.gravar(['residuos', 'populacao'], null);
  assert.equal(loja.recalcular().residuos.populacao, 5);
});

test('ao voltar às parcelas preservadas, a contagem automática soma as duas torres', () => {
  carregar(duasTorres());
  usarModelo();
  loja.calcularPelasParcelasGuardadas();
  assert.equal(loja.recalcular().residuos.populacao, 7);
  loja.consolidar();
  assert.equal(loja.recalcular().residuos.populacao, 7);
});
