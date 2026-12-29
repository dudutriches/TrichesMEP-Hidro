import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { disparar, encontrar, instalarDomFalso, montarIdsDoHtml } from './dom-falso.mjs';
import { novoEstudo } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/documento.mjs';
import { gerarMemorial } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/impressao.mjs';
import { iniciarResiduos } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/secao-residuos.mjs';
import { renderizarResultado } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/resultado-tela.mjs';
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

const quantidades = () => [1, 2, 3, 4].map(n => encontrar(doc.body, e => e.getAttribute('aria-label') === `Unidades de ${n} dormitório${n > 1 ? 's' : ''}`).value);
const unidadesNoMemorial = memorial => gerarMemorial({ estudo: loja.obterEstudo(), memorial }).replace(/<[^>]+>/g, ' ').replace(/\s+/g, ' ')
  .match(/Unidades residenciais adotadas: [^.]*\.|P unidades = 2 × [^.]*\. População de resíduos adotada = [^.]*\./g);

test('com a população aplicada pelo botão, a aba, o cálculo e os memoriais seguem mostrando as unidades da torre escolhida, e não a soma', () => {
  carregar(duasTorres());
  assert.deepEqual(quantidades(), ['1', '0', '0', '0']);
  loja.aplicarPopulacaoDeResiduos();
  for (const [torre, contagem, unidades, conta] of [
    ['A', [1, 0, 0, 0], 'Unidades residenciais adotadas: 1 dormitório 1; 2 dormitórios 0; 3 dormitórios 0; 4 dormitórios 0.', '2 × 1 + 3 × 0 + 4 × 0 + 5 × 0 = 2'],
    ['B', [0, 0, 0, 1], 'Unidades residenciais adotadas: 1 dormitório 0; 2 dormitórios 0; 3 dormitórios 0; 4 dormitórios 1.', '2 × 0 + 3 × 0 + 4 × 0 + 5 × 1 = 5']]) {
    loja.escolherOrigem(torre);
    const { populacao, unidades: usadas } = loja.recalcular().residuos;
    assert.deepEqual([populacao, Object.values(usadas), quantidades()], [2, contagem, contagem.map(String)], torre);
    for (const memorial of ['integrado', 'residuos'])
      assert.deepEqual(unidadesNoMemorial(memorial), [unidades, `P unidades = ${conta} pessoas . População de resíduos adotada = 2 pessoas .`], `${torre} ${memorial}`);
  }
  assert.deepEqual(loja.obterEstudo().residuos.unidadesModelo, ambas);
});

// Onde o aviso sai: a aba, o critério de geração e o resumo dos dois memoriais. O resumo do memorial de resíduos leva só o rótulo.
const avisosDaPopulacao = () => {
  const estudo = loja.obterEstudo();
  return [renderizarResultado(loja.recalcular(), 'residuos'), ...['integrado', 'residuos'].map(memorial => gerarMemorial({ estudo, memorial }))]
    .map(html => html.replace(/<[^>]+>/g, ' ').replace(/\s+/g, ' ').match(/População de resíduos adotada \([^)]*\) \S+ da calculada pelas unidades \([^)]*\)|(?:Abaixo|Acima) da calculada pelas unidades/g) ?? []);
};
const emTodos = (aviso, rotulo) => [[aviso], [aviso, aviso], [aviso, rotulo]];
const SEM_AVISO = [[], [], []];

test('a população aplicada pelo botão numa torre avisa nas outras, para mais e para menos', () => {
  carregar(duasTorres());
  loja.escolherOrigem('B');
  loja.aplicarPopulacaoDeResiduos();
  assert.deepEqual(avisosDaPopulacao(), SEM_AVISO);
  loja.escolherOrigem('A');
  assert.deepEqual(avisosDaPopulacao(), emTodos('População de resíduos adotada (5 pessoas) acima da calculada pelas unidades (2 pessoas)', 'Acima da calculada pelas unidades'));
  assert.deepEqual([loja.recalcular().completo, loja.recalcular().residuos.populacao], [true, 5], 'O aviso não trava nem muda a conta');
  loja.aplicarPopulacaoDeResiduos();
  assert.deepEqual(avisosDaPopulacao(), SEM_AVISO);
  loja.escolherOrigem('B');
  assert.deepEqual(avisosDaPopulacao(), emTodos('População de resíduos adotada (2 pessoas) abaixo da calculada pelas unidades (5 pessoas)', 'Abaixo da calculada pelas unidades'));
});

test('o modelo que encolhe depois do botão avisa que a população adotada passou da das unidades', () => {
  carregar(duasTorres());
  loja.escolherOrigem('B');
  loja.aplicarPopulacaoDeResiduos();
  loja.editarAdocao(1, 'dormitorios', 2);
  loja.gravar(['ambientes', 1, 'adotado', 'revisado'], true);
  loja.consolidar();
  assert.deepEqual(avisosDaPopulacao(), emTodos('População de resíduos adotada (5 pessoas) acima da calculada pelas unidades (3 pessoas)', 'Acima da calculada pelas unidades'));
});

test('a população maior que a das unidades só avisa com a justificativa do botão, também no estudo gravado pela 1.0.5', () => {
  for (const [justificativaPopulacao, avisa] of [['Critério residencial por unidades de 1/2/3/4 dormitórios da referência.', true],
    ['Lotação informada pela construtora.', false], ['População adotada explicitamente pelo responsável.', false]]) {
    const e = duasTorres();
    Object.assign(e.residuos, { populacao: 12, justificativaPopulacao });
    carregar(e);
    assert.deepEqual(avisosDaPopulacao(), avisa ? emTodos('População de resíduos adotada (12 pessoas) acima da calculada pelas unidades (2 pessoas)', 'Acima da calculada pelas unidades') : SEM_AVISO, justificativaPopulacao);
  }
});

test('com a população de resíduos adotada, a origem que não determina as unidades não trava o cálculo nem vira zero unidade', () => {
  const e = duasTorres(); e.ambientes[0].adotado.dormitorios = 5;
  Object.assign(e.residuos, { populacao: 6, justificativaPopulacao: 'Cobertura de 5 dormitórios' });
  carregar(e);
  const { residuos, completo } = loja.recalcular();
  assert.deepEqual([completo, residuos.populacao, residuos.unidades, residuos.populacaoUnidades], [true, 6, null, null]);
  assert.deepEqual(quantidades(), ['', '', '', '']);
  assert.doesNotMatch(doc.getElementById('campos-residuos').textContent, /preencha manualmente/, 'Com a população adotada, nada falta preencher');
  assert.equal(unidadesNoMemorial('residuos')[1], 'P unidades = 2 × Não informado + 3 × Não informado + 4 × Não informado + 5 × Não informado = não informada . População de resíduos adotada = 6 pessoas .');
});

test('ao voltar às parcelas preservadas, a contagem automática soma as duas torres', () => {
  carregar(duasTorres());
  usarModelo();
  loja.calcularPelasParcelasGuardadas();
  assert.equal(loja.recalcular().residuos.populacao, 7);
  loja.consolidar();
  assert.equal(loja.recalcular().residuos.populacao, 7);
});
