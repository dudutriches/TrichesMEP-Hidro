import test from 'node:test';
import assert from 'node:assert/strict';
import * as motor from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/calculos.mjs';
import { consolidarAmbientes, editarAdocao } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/arquitetura.mjs';
import { escreverMemoria } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/memoria.mjs';

const ambiente = (id, fonteId, adotado) => ({ id, origem: { fonteId }, lido: { nome: id },
  adotado: { incluir: true, revisado: true, ...adotado }, pendencias: [] });
const linha = (id, nome, numero, nivel, adotado, fonteId = 'v1') => ({ ...ambiente(id, fonteId, adotado), lido: { nome, numero, nivel } });
const estudo = () => ({
  coleta: { fonteSelecionadaId: 'v1', fontes: [{ id: 'v1' }, { id: 'host' }], revalidada: true, ocorrenciasDistintasConfirmadas: false, pendencias: [] },
  ambientes: [ambiente('a', 'v1', { uso: 'dormitorio', dormitorios: 1, unidadeId: '101' }),
    ambiente('b', 'host', { uso: 'dormitorio', dormitorios: 2, unidadeId: '101' }),
    ambiente('c', 'v1', { uso: 'areaComum', areaM2: 2.1 }), ambiente('d', 'v1', { uso: 'loja', areaM2: 15 }),
    ambiente('e', 'host', { uso: 'areaComum', areaM2: 1000 })],
  populacao: { modo: 'modelo', manual: { pessoas: 80, perCap: 150 }, adotadaAgua: 999,
    parcelas: [{ id: 'v1', criterio: 'multifam', quantidade: 1, origemIds: ['a'] },
      { id: 'host', criterio: 'multifam', quantidade: 2, origemIds: ['b'] },
      { id: 'antiga-manual', criterio: 'multifam', quantidade: 1000 }] },
  consumo: { complementos: { areasComunsM2: 1, lojasM2: 7.5 }, complementosModelo: { areasComunsM2: 9999, lojasM2: 9999 }, adotadoLdia: 12055 },
  reservatorios: { dias: 2 },
  residuos: { populacao: null, unidades: { u1: 1, u2: 1 }, unidadesModelo: { u1: 1, u2: 1 }, unidadesEditadas: false, testadaM: 12 },
});
const populacao = motor.calcularPopulacaoEstudo;

test('manual substitui toda população de água e mantém apenas complementos explícitos', () => {
  const e = estudo(); e.populacao.modo = 'manual'; const antes = structuredClone(e);
  const r = motor.calcularEstudo(e);
  assert.equal(r.populacao.pessoasAgua, 80);
  assert.equal(r.populacao.consumoLdia, 12000);
  assert.equal(r.populacao.parcelas.length, 1);
  const memoria = escreverMemoria(r.populacao.parcelas[0].memoria);
  assert.match(memoria, /80 pessoas × 150 L\/pessoa·dia = 12\.000 L\/dia/);
  assert.doesNotMatch(memoria, /dormitório/i);
  assert.equal(r.consumo.estimadoLdia, 12055);
  assert.equal(r.consumo.pessoasAgua, 82);
  assert.equal(r.residuos.populacao, 2);
  assert.deepEqual(e, antes);
});

test('manual exige pessoas e per capita válidos; zero pessoas explícito continua válido', () => {
  for (const pessoas of [undefined, null, '', -1, NaN, Infinity, '80']) {
    const e = estudo(); e.populacao.modo = 'manual'; e.populacao.manual.pessoas = pessoas;
    const r = populacao(e); assert.equal(r.ok, false); assert.equal(r.pessoasAgua, null);
    assert.ok(r.pendencias.some(p => p.campo === 'populacao.manual.pessoas'));
  }
  for (const perCap of [undefined, null, '', -1, 0, NaN, Infinity, '150']) {
    const e = estudo(); e.populacao.modo = 'manual'; e.populacao.manual.perCap = perCap;
    const r = populacao(e); assert.equal(r.ok, false); assert.equal(r.consumoLdia, null);
    assert.ok(r.pendencias.some(p => p.campo === 'populacao.manual.perCap'));
  }
  const e = estudo(); e.populacao.modo = 'manual'; e.populacao.manual = { pessoas: 0, perCap: 150 };
  assert.equal(populacao(e).pessoasAgua, 0); assert.equal(populacao(e).ok, true);
});

test('modelo escolhe uma única fonte, exclui parcelas manuais ocultas e permite alternar sem perder dados', () => {
  const e = estudo(), antes = structuredClone(e);
  assert.equal(populacao(e).pessoasAgua, 2);
  e.coleta.fonteSelecionadaId = 'host'; assert.equal(populacao(e).pessoasAgua, 4);
  e.populacao.modo = 'manual'; assert.equal(populacao(e).pessoasAgua, 80);
  e.populacao.modo = 'modelo'; e.coleta.fonteSelecionadaId = 'v1';
  assert.equal(populacao(e).pessoasAgua, 2); assert.deepEqual(e, antes);
});

test('modelo ausente ou não consolidado é indeterminado; modo desconhecido não vira legado', () => {
  for (const alterar of [e => { e.coleta.fonteSelecionadaId = null; }, e => { e.populacao.parcelas = []; },
    e => { e.populacao.parcelas = [e.populacao.parcelas[2]]; }, e => { e.populacao.modo = 'automatico-invalido'; }]) {
    const e = estudo(); alterar(e); const r = populacao(e);
    assert.equal(r.ok, false); assert.equal(r.pessoasAgua, null); assert.ok(r.pendencias.length);
  }
});

test('parcela histórica mista ou sem correspondência exige reconsolidar sem usar o total agregado', () => {
  for (const origemIds of [['a', 'b'], ['a', 'apagado']]) {
    const e = estudo(); e.populacao.parcelas = [{ criterio: 'multifam', quantidade: 3, origemIds }];
    const r = populacao(e); assert.equal(r.ok, false); assert.equal(r.pessoasAgua, null);
    assert.ok(r.pendencias.some(p => /consolid/i.test(p.mensagem)));
  }
});

test('edição ou reclassificação de ambiente antes de reconsolidar invalida parcela antiga e impede dupla contagem', () => {
  const e = estudo();
  e.ambientes = [ambiente('amb-1', 'v1', { uso: 'dormitorio', dormitorios: 1, areaM2: 100, unidadeId: '101' })];
  e.consumo.complementos = { areasComunsM2: 0, lojasM2: 0 };
  const consolidado = consolidarAmbientes(e);
  assert.equal(populacao(consolidado).pessoasAgua, 2);
  assert.equal(motor.calcularConsumo(consolidado).estimadoLdia, 400);

  const editado = structuredClone(consolidado);
  editarAdocao(editado, 0, 'dormitorios', 3);
  assert.equal(editado.ambientes[0].adotado.revisado, false);
  const p = populacao(editado);
  assert.equal(p.ok, false);
  assert.equal(p.pessoasAgua, null);
  assert.equal(motor.calcularConsumo(editado).estimadoLdia, null);
  editado.ambientes[0].adotado.revisado = true;
  assert.equal(populacao(editado).ok, false);
  assert.equal(motor.calcularConsumo(consolidarAmbientes(editado)).estimadoLdia, 1200);

  editarAdocao(consolidado, 0, 'uso', 'areaComum');
  consolidado.ambientes[0].adotado.revisado = true;
  const consumo = motor.calcularConsumo(consolidado);
  assert.equal(consumo.ok, false);
  assert.equal(consumo.estimadoLdia, null);
  assert.equal(consumo.pessoasAgua, null);

  const novoDormitorio = consolidarAmbientes(estudo());
  editarAdocao(novoDormitorio, 2, 'uso', 'dormitorio');
  editarAdocao(novoDormitorio, 2, 'dormitorios', 2);
  editarAdocao(novoDormitorio, 2, 'unidadeId', '102');
  novoDormitorio.ambientes[2].adotado.revisado = true;
  assert.equal(populacao(novoDormitorio).ok, false);
  assert.equal(motor.calcularConsumo(novoDormitorio).estimadoLdia, null);
  assert.equal(populacao(consolidarAmbientes(novoDormitorio)).pessoasAgua, 6);
});

test('só pede nova consolidação quando ela muda a população: o que falta em um ambiente não esconde a conta dos outros', () => {
  const novo = () => {
    const e = estudo();
    e.ambientes = [ambiente('q1', 'v1', { uso: 'dormitorio', dormitorios: 1, unidadeId: '101' }), ambiente('q2', 'v1', { uso: 'dormitorio', dormitorios: 1, unidadeId: '102' }),
      ambiente('semUso', 'v1', {}), ambiente('semArea', 'v1', { uso: 'areaComum' }), ambiente('semQuantidade', 'v1', { uso: 'ocupacao', criterio: 'casanEscritorio' }),
      ambiente('porRevisar', 'v1', { uso: 'dormitorio', dormitorios: 1, unidadeId: '103', revisado: false })];
    return consolidarAmbientes(e);
  };
  const pedidos = e => populacao(e).pendencias.filter(p => p.mensagem.startsWith('Consolide novamente')).map(p => p.campo);
  const consolidado = novo();
  assert.deepEqual([populacao(consolidado).pessoasAgua, populacao(consolidado).consumoLdia, pedidos(consolidado)], [4, 800, []]);
  assert.deepEqual(consolidado.coleta.pendencias.map(p => p.campo), ['ambientes.semUso.uso', 'ambientes.semArea.areaM2', 'ambientes.semQuantidade.quantidade', 'ambientes.porRevisar']);
  // Corrigido sem consolidar, o ambiente já entraria na conta: a população fica pendente até a nova consolidação.
  for (const [indice, valores] of [[2, { uso: 'dormitorio', dormitorios: 1 }], [3, { uso: 'dormitorio', dormitorios: 1 }], [4, { quantidade: 6 }], [5, {}]]) {
    const e = novo();
    for (const [chave, valor] of Object.entries(valores)) editarAdocao(e, indice, chave, valor);
    e.ambientes[indice].adotado.revisado = true;
    assert.deepEqual([populacao(e).pessoasAgua, pedidos(e)], [null, [`ambientes.${e.ambientes[indice].id}`]]);
    assert.deepEqual([populacao(consolidarAmbientes(e)).pessoasAgua, pedidos(consolidarAmbientes(e))], [indice === 4 ? 10 : 6, []]);
  }
});

test('complementos do modelo usam áreas adotadas/revisadas da fonte, nunca o agregado antigo', () => {
  const e = estudo(); const antes = structuredClone(e); const r = motor.calcularConsumo(e);
  assert.equal(r.estimadoLdia, 570); assert.equal(r.pessoasAgua, 9); assert.deepEqual(e, antes);
  e.ambientes[2].adotado.revisado = false;
  assert.equal(motor.calcularConsumo(e).estimadoLdia, null);
  assert.ok(motor.calcularConsumo(e).pendencias.some(p => p.campo.includes('ambientes.c')));
  e.populacao.modo = 'manual'; e.consumo.complementosModelo = { areasComunsM2: -1, lojasM2: null };
  assert.equal(motor.calcularConsumo(e).estimadoLdia, 12055);
});

test('área excluída não entra no complemento e área adotada inválida permanece pendente', () => {
  const e = estudo(); e.ambientes[2].adotado.incluir = false;
  assert.equal(motor.calcularConsumo(e).estimadoLdia, 555);
  e.ambientes[3].adotado.areaM2 = null;
  assert.equal(motor.calcularConsumo(e).estimadoLdia, null);
});

test('resíduos do modelo acompanham a origem sem somar a mesma unidade de arquiteturas diferentes', () => {
  const e = estudo(); const antes = structuredClone(e);
  const r = motor.calcularEstudo(e).residuos;
  assert.equal(r.populacao, 2);
  assert.deepEqual(r.unidades, { u1: 1, u2: 0, u3: 0, u4: 0 });
  r.unidades.u1 = 999;
  assert.deepEqual(e, antes); // O memorial recebe um snapshot independente das entradas guardadas.
  e.coleta.fonteSelecionadaId = 'host'; assert.equal(motor.calcularEstudo(e).residuos.populacao, 3);
  e.coleta.fonteSelecionadaId = 'v1'; assert.deepEqual(e, antes);
});

test('com a água manual, o dormitório com critério de outra ocupação conta nos resíduos e não deve a escolha, antes e depois de consolidar', () => {
  const e = estudo(); e.populacao = { ...e.populacao, modo: 'manual', manual: { pessoas: 4, perCap: 200 }, parcelas: [] };
  e.ambientes = [ambiente('q1', 'v1', { uso: 'dormitorio', criterio: 'casanEscritorio', dormitorios: 1, unidadeId: '101' })]; e.coleta.ocorrenciasDistintasConfirmadas = true;
  const pedidos = x => [...x.coleta.pendencias, ...motor.calcularEstudo(x).pendencias].filter(p => p.campo === 'ambientes.q1.criterio').length;
  const consolidado = consolidarAmbientes(e);
  assert.deepEqual([pedidos(e), pedidos(consolidado)], [0, 0]);
  assert.deepEqual([consolidado.coleta.revalidada, consolidado.residuos.unidadesModelo.u1, motor.calcularEstudo(consolidado).residuos.populacao], [true, 1, 2]);
  // Com a base no modelo, ou nas parcelas do estudo antigo, a população de água precisa do critério; a contagem de unidades, não.
  for (const modo of ['modelo', undefined]) {
    consolidado.populacao.modo = modo;
    const { coleta, populacao: { parcelas }, residuos } = consolidarAmbientes(consolidado);
    assert.ok(pedidos(consolidado) > 0, String(modo));
    assert.deepEqual([coleta.pendencias.map(p => p.campo), parcelas, residuos.unidadesModelo.u1], [['ambientes.q1.criterio'], [], 1], String(modo));
  }
});

test('resíduos manuais prevalecem e não recebem a população de água', () => {
  const e = estudo(); e.populacao.modo = 'manual';
  e.residuos.populacao = 21; e.residuos.justificativaPopulacao = 'Conferência própria';
  assert.equal(motor.calcularEstudo(e).residuos.populacao, 21);
  e.residuos.populacao = null; e.residuos.unidadesEditadas = true; e.residuos.unidades = { u2: 10 };
  assert.equal(motor.calcularEstudo(e).residuos.populacao, 30);
});

test('falta de unidade ou revisão não transforma resíduos derivados em zero confirmado', () => {
  for (const alterar of [a => { a.unidadeId = ''; }, a => { a.revisado = false; }]) {
    const e = estudo(); alterar(e.ambientes[0].adotado);
    const r = motor.calcularEstudo(e); assert.equal(r.residuos.ok, false);
    assert.equal(r.residuos.populacao, null); assert.equal(r.completo, false);
  }
});

test('cada conta diz o ambiente por revisar: nome e número, e o pavimento quando os dois se repetem', () => {
  const e = estudo(), suite = { uso: 'dormitorio', revisado: false }, loja = { uso: 'loja', revisado: false };
  // A repetição está em outra origem e num ambiente excluído: não entram na conta, mas estão na tabela.
  e.ambientes = [linha('a', 'Suíte', '101', 'Térreo', suite), linha('b', 'Suíte', '102', 'Térreo', suite), linha('c', 'Suíte', '101', 'Superior', suite, 'host'),
    linha('d', 'Loja', '1', 'Térreo', loja), linha('e', 'Loja', '2', 'Térreo', loja), linha('f', 'Loja', '1', 'Superior', { ...loja, incluir: false })];
  const r = motor.calcularEstudo(e), mensagens = lista => lista.map(p => p.mensagem).filter(m => m.startsWith('Revise '));
  assert.deepEqual(mensagens(r.consumo.pendencias), ['Loja 1 (Térreo)', 'Loja 2'].map(nome => `Revise a área de ${nome} antes de calcular o complemento.`));
  assert.deepEqual(mensagens(r.residuos.pendencias), ['Suíte 101 (Térreo)', 'Suíte 102'].map(nome => `Revise o ambiente ${nome} antes de calcular as unidades de resíduos.`));
  const concluir = resultado => mensagens(resultado.pendencias).filter(m => m.endsWith(' concluir.')), pedidos = nomes => nomes.map(nome => `Revise o ambiente ${nome} antes de concluir.`);
  assert.deepEqual(concluir(r), pedidos(['Suíte 101 (Térreo)', 'Suíte 102', 'Loja 1 (Térreo)', 'Loja 2']));
  // A conta antiga, pelas parcelas guardadas, soma as origens e cobra também a outra.
  delete e.populacao.modo;
  assert.deepEqual(concluir(motor.calcularEstudo(e)), pedidos(['Suíte 101 (Térreo)', 'Suíte 102', 'Suíte 101 (Superior)', 'Loja 1 (Térreo)', 'Loja 2']));
});

test('GUID repetido, número inválido e unidade ausente dizem o ambiente, e o pavimento quando ele se repete', () => {
  const e = estudo(), suite = { uso: 'dormitorio', dormitorios: 1 }, loja = { uso: 'loja', areaM2: 10 };
  e.ambientes = [linha('a', 'Suíte', '101', 'Térreo', suite), linha('b', 'Suíte', '101', 'Superior', suite), linha('c', 'Suíte', '101', 'Ático', { uso: 'dormitorio' }), linha('d', 'Suíte', '101', 'Subsolo', suite),
    linha('e', 'Loja', '1', 'Térreo', loja), linha('f', 'Loja', '1', 'Superior', loja), linha('g', 'Loja', '1', 'Subsolo', { uso: 'loja' })];
  e.ambientes[0].origem.ifcGuid = e.ambientes[1].origem.ifcGuid = 'suite-repetida';
  e.ambientes[4].origem.ifcGuid = e.ambientes[5].origem.ifcGuid = 'loja-repetida';
  // Sem consolidar, a Suíte do Subsolo, já revisada, pediria também a nova consolidação.
  const r = motor.calcularEstudo(consolidarAmbientes(e)), dosAmbientes = lista => lista.filter(p => p.campo.startsWith('ambientes.')).map(p => [p.campo, p.mensagem]);
  assert.deepEqual(dosAmbientes(r.consumo.pendencias), [
    ['ambientes.e.ifcGuid', 'Resolva o GUID IFC duplicado de Loja 1 (Térreo) antes de calcular o complemento.'],
    ['ambientes.f.ifcGuid', 'Resolva o GUID IFC duplicado de Loja 1 (Superior) antes de calcular o complemento.'],
    ['ambientes.g.areaM2', 'Informe a área adotada de Loja 1 (Subsolo), em m²: número finito não negativo dentro da faixa segura.']]);
  assert.deepEqual(dosAmbientes(r.residuos.pendencias), [
    ['ambientes.a.ifcGuid', 'Resolva o GUID IFC duplicado de Suíte 101 (Térreo) antes de calcular as unidades de resíduos.'],
    ['ambientes.b.ifcGuid', 'Resolva o GUID IFC duplicado de Suíte 101 (Superior) antes de calcular as unidades de resíduos.'],
    ['ambientes.c.dormitorios', 'Informe a quantidade de dormitórios de Suíte 101 (Ático): número finito não negativo, inteiro dentro da faixa segura.'],
    ['ambientes.d.unidadeId', 'Identifique a unidade de Suíte 101 (Subsolo) ou informe a população de resíduos manualmente.']]);
});

test('manual não precisa selecionar fonte quando nenhum cálculo depende do modelo', () => {
  const e = estudo(); e.populacao.modo = 'manual'; e.coleta.fonteSelecionadaId = null;
  e.coleta.revalidada = false; e.residuos.populacao = 21; e.residuos.justificativaPopulacao = 'Conferência independente';
  e.ambientes[0].adotado.revisado = false;
  const r = motor.calcularEstudo(e); assert.equal(r.completo, true);
  assert.equal(r.populacao.pessoasAgua, 80); assert.equal(r.residuos.populacao, 21);
  e.residuos.populacao = null;
  assert.equal(motor.calcularEstudo(e).completo, false);
});

test('modo ausente ou null conserva integralmente o cálculo legado das parcelas e complementos', () => {
  const e = estudo(); delete e.populacao.modo;
  assert.deepEqual(populacao(e), motor.calcularPopulacao(e.populacao.parcelas));
  assert.equal(motor.calcularEstudo(e).residuos.populacao, 5);
  const legado = motor.calcularEstudo(e); e.populacao.modo = null;
  assert.deepEqual(motor.calcularEstudo(e), legado);
});

test('sem dormitórios reconhecidos os resíduos ficam indeterminados; zero explícito permanece válido', () => {
  for (const ambientes of [[], [ambiente('x', 'v1', { uso: null })]]) {
    const e = estudo(); e.ambientes = ambientes;
    const r = motor.calcularEstudo(e).residuos;
    assert.equal(r.ok, false); assert.equal(r.populacao, null);
    assert.ok(r.pendencias.some(p => p.campo === 'residuos.unidadesModelo'));
  }
  const e = estudo(); e.ambientes[0].adotado.dormitorios = 0;
  assert.equal(motor.calcularEstudo(e).residuos.populacao, 0);
  e.residuos.populacao = 0; e.ambientes = [];
  assert.equal(motor.calcularEstudo(e).residuos.populacao, 0);
});

test('GUID duplicado da fonte impede reintroduzir áreas ou unidades duplicadas no cálculo efetivo', () => {
  const e = estudo(); e.ambientes[2].origem.ifcGuid = 'area-duplicada';
  e.ambientes.push({ ...structuredClone(e.ambientes[2]), id: 'c-copia' });
  let r = motor.calcularConsumo(e); assert.equal(r.estimadoLdia, null);
  assert.ok(r.pendencias.some(p => p.campo.endsWith('.ifcGuid')));
  e.ambientes[0].origem.ifcGuid = 'quarto-duplicado';
  e.ambientes.push({ ...structuredClone(e.ambientes[0]), id: 'a-copia' });
  r = motor.calcularEstudo(e).residuos; assert.equal(r.populacao, null);
  assert.ok(r.pendencias.some(p => p.campo.endsWith('.ifcGuid')));
});

test('GUID de outra fonte ou ocorrência excluída não bloqueia o modelo selecionado', () => {
  const e = estudo(); e.ambientes[0].origem.ifcGuid = e.ambientes[1].origem.ifcGuid = 'mesmo-guid';
  const excluida = structuredClone(e.ambientes[0]); excluida.id = 'excluida'; excluida.adotado.incluir = false;
  e.ambientes.push(excluida);
  const r = motor.calcularEstudo(e).residuos;
  assert.equal(r.populacao, 2); assert.equal(r.fonteModeloId, 'v1');
  e.residuos.populacao = 21;
  assert.equal(motor.calcularEstudo(e).residuos.fonteModeloId, null);
});
