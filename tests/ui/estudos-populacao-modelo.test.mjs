import test from 'node:test';
import assert from 'node:assert/strict';
import * as estado from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/estado.mjs';

const quarto = (id, fonteId = 'v1') => ({ id, origem: { fonteId }, lido: { nome: 'Suíte', unidade: '101' },
  adotado: { incluir: true, uso: 'dormitorio', dormitorios: 1, revisado: false }, pendencias: [] });
const estudo = () => { const e = estado.novoEstudo(); e.coleta.fonteSelecionadaId = 'v1'; return e; };

test('estudo novo começa por modelo com valores manuais ausentes', () => {
  const e = estado.novoEstudo();
  assert.equal(e.populacao.modo, 'modelo');
  assert.deepEqual(e.populacao.manual, { pessoas: null, perCap: null });
});

test('mostra população reconhecida da prévia sem aplicar, revisar ou substituir valores manuais', () => {
  const e = estudo(); e.populacao.manual = { pessoas: 80, perCap: 200 };
  const p = { fontes: [{ id: 'v1' }], ambientes: [quarto('a'), quarto('b')], pendencias: [] };
  const antes = structuredClone({ e, p });
  const r = estado.resumoPopulacaoModelo(e, p);
  assert.equal(r.pessoasAgua, 4);
  assert.equal(r.reconhecidos, 2);
  assert.equal(r.revisaoPendente, true);
  assert.deepEqual({ e, p }, antes);
  assert.equal(e.ambientes.length, 0);
});

test('ambiente desconhecido torna estimativa parcial e ausência não vira zero', () => {
  const e = estudo(); e.ambientes = [quarto('a'), { ...quarto('b'), adotado: { incluir: true, uso: null } }];
  const r = estado.resumoPopulacaoModelo(e);
  assert.equal(r.pessoasAgua, 2);
  assert.equal(r.parcial, true);
  assert.ok(r.pendencias.length);
  e.ambientes = [];
  assert.equal(estado.resumoPopulacaoModelo(e).pessoasAgua, null);
});

test('seletor limita estimativa à origem escolhida sem apagar dados anteriores', () => {
  const e = estudo(); e.ambientes = [quarto('a'), quarto('b', 'host')];
  assert.equal(estado.resumoPopulacaoModelo(e).pessoasAgua, 2);
  e.coleta.fonteSelecionadaId = 'host';
  assert.equal(estado.resumoPopulacaoModelo(e).pessoasAgua, 2);
  e.coleta.fonteSelecionadaId = null;
  assert.equal(estado.resumoPopulacaoModelo(e).pessoasAgua, null);
  assert.equal(e.ambientes.length, 2);
});

test('consolidação separa parcelas por fonte para o seletor não somar arquiteturas distintas', () => {
  const e = estudo(); e.ambientes = [quarto('a'), quarto('b', 'host')];
  for (const a of e.ambientes) Object.assign(a.adotado, { revisado: true, unidadeId: '101' });
  const r = estado.consolidarAmbientes(e);
  assert.equal(r.populacao.parcelas.length, 2);
  assert.ok(r.populacao.parcelas.every(p => p.quantidade === 1 && p.origemIds.length === 1));
  assert.equal(new Set(r.populacao.parcelas.map(p => p.id)).size, 2);
});

test('prévia de outra fonte não substitui correções adotadas da fonte atual', () => {
  const e = estudo(); e.ambientes = [quarto('a')];
  e.ambientes[0].adotado.dormitorios = 3;
  const p = { fontes: [{ id: 'host' }], ambientes: [quarto('b', 'host')], pendencias: [] };
  assert.equal(estado.resumoPopulacaoModelo(e, p).pessoasAgua, 6);
});

test('GUID duplicado não duplica população e zero explícito é distinto de ausência', () => {
  const e = estudo(); e.ambientes = [quarto('a'), quarto('b')];
  for (const a of e.ambientes) a.origem.ifcGuid = 'mesmo-guid';
  const r = estado.resumoPopulacaoModelo(e);
  assert.equal(r.pessoasAgua, null);
  assert.equal(r.parcial, true);
  e.ambientes = [quarto('c')]; e.ambientes[0].adotado.dormitorios = 0;
  assert.equal(estado.resumoPopulacaoModelo(e).pessoasAgua, 0);
});
