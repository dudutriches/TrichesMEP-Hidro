import test from 'node:test';
import assert from 'node:assert/strict';
import { novoEstudo } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/documento.mjs';
import { aplicarPrevia, consolidarAmbientes } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/arquitetura.mjs';
import { calcularEstudo, calcularPopulacao } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/calculos.mjs';

const ambiente = (id, fonteId, unidade = '101', dormitorios = 1) => ({
  id, origem: { projetoId: 'projeto', fonteId, elementoUniqueId: id },
  lido: { nome: 'Dormitório', numero: id, unidade, area: { valorM2: 12, natureza: 'liquida' } },
  adotado: { incluir: true, uso: 'dormitorio', dormitorios, unidadeId: unidade, areaM2: 12, revisado: true }, pendencias: [],
});
const lido = (id, nome, numero, adotado) => ({ ...ambiente(id, 'v1'), lido: { nome, numero }, adotado: { incluir: true, revisado: true, ...adotado } });
const previa = (ambientes, fonteId = 'v1') => ({ ambientes, fontes: [{ id: fonteId, nome: fonteId }], coletadoUtc: '2026-11-04T00:00:00Z', pendencias: [] });

test('estudo novo distingue ausência de zero e congela origem do Recalque', () => {
  const a = novoEstudo(), b = novoEstudo();
  assert.equal(a.tipo, 'TrichesMEP.EstudosPreliminares');
  assert.equal(a.consumo.adotadoLdia, null);
  assert.equal(a.reservatorios.dias, 2);
  assert.equal(a.referencia.sha256, 'FA254900C768E06D7499E555F09B2BAA9099F22BF726DF0206A97B0BA5297BA1');
  a.populacao.parcelas.push({ id: 'manual' });
  assert.equal(b.populacao.parcelas.length, 0);
});

test('prévia não confirma classificação e recoleta igual preserva correções sem duplicar', () => {
  const p = previa([ambiente('a', 'v1')]);
  const a = aplicarPrevia(novoEstudo(), p);
  assert.equal(a.ambientes[0].adotado.revisado, false);
  a.ambientes[0].adotado.areaM2 = 15;
  a.ambientes[0].adotado.revisado = true;
  const b = aplicarPrevia(a, p);
  assert.equal(b.ambientes.length, 1);
  assert.equal(b.ambientes[0].adotado.areaM2, 15);
  assert.equal(p.ambientes[0].adotado.areaM2, 12);
});

test('mudança na origem pede substituição explícita e mantém original ao cancelar', () => {
  const a = aplicarPrevia(novoEstudo(), previa([ambiente('a', 'v1')]));
  a.ambientes[0].adotado.areaM2 = 16;
  a.ambientes[0].adotado.revisado = true;
  const p = previa([ambiente('a', 'v1')]);
  p.ambientes[0].lido.area.valorM2 = 13;
  assert.throws(() => aplicarPrevia(a, p), /substitu|correç/i);
  assert.equal(a.ambientes[0].adotado.areaM2, 16);
  assert.equal(aplicarPrevia(a, p, true).ambientes[0].adotado.areaM2, 13);
});

test('instâncias distintas permanecem distintas e reconsolidação não soma pavimentos novamente', () => {
  let a = aplicarPrevia(novoEstudo(), previa([ambiente('a', 'v1'), ambiente('b', 'v1')]));
  a = aplicarPrevia(a, previa([ambiente('c', 'v2'), ambiente('d', 'v2')], 'v2'));
  for (const row of a.ambientes) row.adotado.revisado = true;
  a.coleta.ocorrenciasDistintasConfirmadas = true;
  const b = consolidarAmbientes(a), c = consolidarAmbientes(b);
  assert.equal(b.populacao.parcelas.reduce((s, p) => s + p.quantidade, 0), 4);
  assert.deepEqual(c.populacao.parcelas, b.populacao.parcelas);
  assert.equal(b.residuos.unidades.u2, 2);
  assert.equal(a.populacao.parcelas.length, 0);
});

test('projeto atual e vínculo separam a mesma identidade de elemento e preservam adoções e parcelas manuais', () => {
  const estudo = novoEstudo();
  const manual = { id: 'manual', criterio: 'multifam', quantidade: 3, repeticoes: 1, origemIds: [] };
  estudo.populacao.parcelas = [manual];
  estudo.consumo.adotadoLdia = 1234;
  estudo.residuos.unidades.u2 = 12;
  estudo.residuos.unidadesEditadas = true;
  const linhas = ['host', 'v1'].map(fonteId => {
    const a = ambiente(`projeto/${fonteId}/mesmo-elemento`, fonteId, '101');
    a.origem.elementoUniqueId = 'mesmo-elemento';
    return a;
  });
  const p = { ...previa(linhas), fontes: [{ id: 'host', nome: 'Projeto atual' }, { id: 'v1', nome: 'Vínculo' }] };
  let atual = aplicarPrevia(estudo, p);
  assert.equal(estudo.ambientes.length, 0);
  assert.equal(atual.ambientes.length, 2);
  assert.equal(atual.coleta.ocorrenciasDistintasConfirmadas, false);
  for (const row of atual.ambientes) Object.assign(row.adotado, { areaM2: 15, revisado: true });
  atual = aplicarPrevia(atual, p);
  assert.ok(atual.ambientes.every(a => a.adotado.areaM2 === 15 && a.adotado.revisado));
  atual.coleta.ocorrenciasDistintasConfirmadas = true;
  atual = consolidarAmbientes(atual);
  assert.equal(atual.residuos.unidadesModelo.u1, 2);
  assert.equal(atual.residuos.unidades.u2, 12);
  assert.equal(atual.consumo.adotadoLdia, 1234);
  assert.deepEqual(atual.populacao.parcelas.find(p => p.id === 'manual'), manual);
  const vinculo = structuredClone(atual.ambientes.find(a => a.origem.fonteId === 'v1'));
  const hostAlterado = structuredClone(linhas[0]);
  hostAlterado.lido.area.valorM2 = 14;
  const recoleta = previa([hostAlterado], 'host');
  assert.throws(() => aplicarPrevia(atual, recoleta), /substitu|correç/i);
  const atualizado = aplicarPrevia(atual, recoleta, true);
  assert.deepEqual(atualizado.ambientes.find(a => a.origem.fonteId === 'v1'), vinculo);
  assert.deepEqual(atualizado.populacao.parcelas.find(p => p.id === 'manual'), manual);
  assert.equal(atualizado.consumo.adotadoLdia, 1234);
  assert.equal(atualizado.residuos.unidades.u2, 12);
});

test('consolidação preserva parcelas manuais, separa áreas auxiliares e não exige área para contar dormitório', () => {
  const a = novoEstudo();
  a.populacao.parcelas = [{ id: 'manual', criterio: 'casanHotelEmp', quantidade: 2, repeticoes: 1, origemIds: [] }];
  const quarto = ambiente('a', 'v1'); quarto.lido.area.valorM2 = null; quarto.adotado.areaM2 = null;
  const loja = ambiente('b', 'v1'); loja.adotado = { incluir: true, uso: 'loja', areaM2: 80, revisado: true };
  a.ambientes = [quarto, loja];
  const b = consolidarAmbientes(a);
  assert.equal(b.populacao.parcelas.find(x => x.id === 'manual').quantidade, 2);
  assert.equal(b.consumo.complementosModelo.lojasM2, 80);
  assert.equal(b.consumo.complementos.lojasM2, 0);
  assert.equal(b.coleta.pendencias.length, 0);
});

test('consolidação apara espaços em unidadeId igual ao cálculo de resíduos', () => {
  const a = novoEstudo();
  a.coleta.fontes = [{ id: 'v1' }];
  a.coleta.fonteSelecionadaId = 'v1';
  a.ambientes = [ambiente('a', 'v1', '101'), ambiente('b', 'v1', ' 101 ')];
  const b = consolidarAmbientes(a);
  const unidades = { u1: 0, u2: 1, u3: 0, u4: 0 };
  assert.deepEqual(b.residuos.unidades, unidades);
  assert.deepEqual(b.residuos.unidadesModelo, unidades);
  assert.equal(b.residuos.unidadesEditadas, false);
  assert.equal(calcularEstudo(b).residuos.populacao, 3);
  b.residuos.unidadesEditadas = true;
  assert.equal(calcularEstudo(b).residuos.populacao, 3);
});

test('unidade ausente não vira população de lixo confirmada, permitindo adoção justificada', () => {
  const a = novoEstudo(); a.ambientes = [ambiente('a', 'v1', null)];
  const b = consolidarAmbientes(a);
  assert.ok(b.coleta.pendencias.some(p => /unidade/i.test(p.mensagem)));
  assert.equal(b.coleta.revalidada, false);
  b.residuos.populacao = 2; b.residuos.justificativaPopulacao = 'Contagem manual conferida';
  assert.equal(consolidarAmbientes(b).coleta.pendencias.length, 0);
});

test('abertura exige recoleta, mesmo que as linhas guardadas estejam revisadas', () => {
  const a = novoEstudo(); a.ambientes = [ambiente('a', 'v1')]; a.coleta.exigeRecoleta = true;
  assert.equal(consolidarAmbientes(a).coleta.revalidada, false);
});

test('identidade duplicada na mesma prévia é recusada', () => {
  assert.throws(() => aplicarPrevia(novoEstudo(), previa([ambiente('a', 'v1'), ambiente('a', 'v1')])), /duplicad|repetid/i);
});

test('área bruta não é adotada automaticamente e exclusão técnica da prévia é preservada', () => {
  const bruto = ambiente('a', 'v1'); bruto.lido.area.natureza = 'bruta';
  const excluido = ambiente('b', 'v1'); excluido.adotado.incluir = false;
  const a = aplicarPrevia(novoEstudo(), previa([bruto, excluido]));
  assert.equal(a.ambientes[0].adotado.areaM2, null);
  assert.equal(a.ambientes[1].adotado.incluir, false);
});

test('leitura incompleta exige complementação manual identificada e conferida', () => {
  const p = previa([]); p.pendencias = ['IFC sem IfcSpace: complete o estudo manualmente.'];
  const a = aplicarPrevia(novoEstudo(), p);
  a.populacao.parcelas = [{ id: 'manual', criterio: 'multifam', quantidade: 20, repeticoes: 1, origemIds: [] }];
  let b = consolidarAmbientes(a);
  assert.equal(b.coleta.revalidada, false);
  assert.ok(b.coleta.pendencias.some(p => /complet|leitura/i.test(p.mensagem)));
  a.coleta.leituraParcialConfirmada = true;
  assert.equal(consolidarAmbientes(a).coleta.revalidada, false);
  a.coleta.justificativaLeitura = '10 unidades de dois dormitórios, conferidas manualmente na planta.';
  a.residuos.unidades.u2 = 10;
  b = consolidarAmbientes(a);
  assert.equal(b.coleta.revalidada, true);
  assert.equal(b.residuos.unidades.u2, 10);
  assert.equal(b.coleta.avisos.length, 1);
});

test('reconsolidação preserva contagem manual de unidades e atualiza somente o rastro do modelo', () => {
  const a = novoEstudo(); a.residuos.unidades.u2 = 10;
  assert.equal(consolidarAmbientes(a).residuos.unidades.u2, 10);
  a.ambientes = [ambiente('a', 'v1', '101', 2)];
  const b = consolidarAmbientes(a);
  assert.equal(b.residuos.unidadesModelo.u2, 1);
  assert.equal(b.residuos.unidades.u2, 10);
});

test('consolidar estudo sem contagem de unidades no arquivo segue o modelo, sem marcar edição', () => {
  const a = novoEstudo(); delete a.residuos.unidades;
  a.ambientes = [ambiente('a', 'v1', '101', 2)];
  const b = consolidarAmbientes(a);
  assert.equal(b.residuos.unidadesEditadas, false);
  assert.equal(b.residuos.unidades.u2, 1);
});

test('releitura tira os avisos das origens relidas e mantém os das outras', () => {
  const mensagens = estudo => estudo.coleta.avisos.map(p => typeof p === 'string' ? p : p.mensagem);
  let a = aplicarPrevia(novoEstudo(), { ...previa([ambiente('a', 'v1')]), pendencias: ['AVISO_V1'] });
  a = aplicarPrevia(a, { ...previa([ambiente('b', 'v2')], 'v2'), pendencias: ['AVISO_V2'] });
  a = aplicarPrevia(a, previa([ambiente('a', 'v1')]));
  assert.deepEqual(mensagens(a), ['AVISO_V2']);
  // Aviso gravado antes do registro de origem conta como de todas as origens do estudo.
  const legado = aplicarPrevia(novoEstudo(), previa([ambiente('a', 'v1')]));
  legado.coleta.avisos = ['AVISO_ANTIGO'];
  assert.deepEqual(mensagens(aplicarPrevia(legado, previa([ambiente('a', 'v1')]))), []);
});

test('recoletar uma origem não revalida outras origens antigas preservadas', () => {
  const a = novoEstudo(); a.ambientes = [ambiente('a', 'v1'), ambiente('b', 'v2')];
  a.coleta.fontes = [{ id: 'v1' }, { id: 'v2' }];
  a.coleta.exigeRecoleta = true; a.coleta.fontesDesatualizadas = ['v1', 'v2'];
  let b = aplicarPrevia(a, previa([ambiente('a', 'v1')]));
  b.coleta.ocorrenciasDistintasConfirmadas = true;
  assert.equal(b.coleta.exigeRecoleta, true);
  assert.deepEqual(b.coleta.fontesDesatualizadas, ['v2']);
  assert.equal(consolidarAmbientes(b).coleta.revalidada, false);
  b = aplicarPrevia(b, previa([ambiente('b', 'v2')], 'v2'));
  b.coleta.ocorrenciasDistintasConfirmadas = true;
  assert.equal(consolidarAmbientes(b).coleta.revalidada, true);
});

test('GUID repetido na mesma instância exige excluir ou resolver a representação duplicada', () => {
  const a = novoEstudo(); a.ambientes = [ambiente('a', 'v1'), ambiente('b', 'v1')];
  a.ambientes.forEach(r => r.origem.ifcGuid = 'duplicado');
  assert.deepEqual(consolidarAmbientes(a).coleta.pendencias.map(p => p.mensagem),
    ['GUID IFC de Dormitório b duplicado na mesma instância. Exclua a representação equivalente ou resolva a identidade antes de consolidar.']);
  a.ambientes[1].adotado.incluir = false;
  assert.equal(consolidarAmbientes(a).coleta.pendencias.length, 0);
});

test('as mensagens da consolidação dizem o ambiente por nome e número', () => {
  const a = novoEstudo(), porRevisar = { revisado: false };
  a.ambientes = [lido('a', 'Suíte', '101', porRevisar), lido('b', 'Suíte', '102', porRevisar), lido('c', 'Suíte 103', '103', porRevisar),
    lido('d', 'Hall', null, porRevisar), lido('e', null, null, porRevisar),
    lido('f', 'Suíte', '104', { uso: 'dormitorio' }), lido('g', 'Suíte', '105', { uso: 'dormitorio', dormitorios: 1 }),
    lido('h', 'Loja', '3', { uso: 'loja' }), lido('i', 'Sala', '7', { uso: 'ocupacao' }), lido('j', 'Sala', '8', {})];
  assert.deepEqual(consolidarAmbientes(a).coleta.pendencias.map(p => p.mensagem), [
    'Revise o ambiente Suíte 101 antes de aplicar.', 'Revise o ambiente Suíte 102 antes de aplicar.', 'Revise o ambiente Suíte 103 antes de aplicar.',
    'Revise o ambiente Hall antes de aplicar.', 'Revise o ambiente e antes de aplicar.',
    'Informe a quantidade de dormitórios de Suíte 104.', 'Identifique a unidade de Suíte 105 ou adote uma população de resíduos justificada.',
    'Informe a área adotada de Loja 3, em m².', 'Escolha o critério e a quantidade adotada de Sala 7.', 'Classifique o uso de Sala 8 ou exclua essa linha.']);
});

test('mensagem de nome e número repetidos no estudo ganha o pavimento', () => {
  const a = novoEstudo(), dormitorio = (id, numero, nivel, incluir = true) => {
    const linha = lido(id, 'Dormitório', numero, { incluir, revisado: false });
    return { ...linha, lido: { ...linha.lido, nivel } };
  };
  a.ambientes = [dormitorio('a', '101', '1º Pavimento'), dormitorio('b', '102', '1º Pavimento'), dormitorio('c', '101', 2), // O arquivo aberto pode não trazer texto.
    dormitorio('d', '101', null), dormitorio('e', '101', ' '), dormitorio('f', '103', '1º Pavimento'), dormitorio('g', '103', '2º Pavimento', false)]; // O excluído também está na tabela.
  assert.deepEqual(consolidarAmbientes(a).coleta.pendencias.map(p => p.mensagem),
    ['101 (1º Pavimento)', '102', '101 (2)', '101', '101', '103 (1º Pavimento)'].map(nome => `Revise o ambiente Dormitório ${nome} antes de aplicar.`));
  // Sem número, basta o nome repetido, e a repetição conta o ambiente de outra origem. O nome que não se repete fica sem o pavimento.
  const semNumero = (id, fonteId, nome, nivel) => ({ ...ambiente(id, fonteId), lido: { nome, nivel }, adotado: { incluir: true, revisado: false } });
  a.ambientes = [semNumero('a', 'v1', 'Hall', 'Térreo'), semNumero('b', 'v2', 'Hall', 'Superior'), semNumero('c', 'v1', 'Copa', 'Térreo')];
  assert.deepEqual(consolidarAmbientes(a).coleta.pendencias.map(p => p.mensagem),
    ['Hall (Térreo)', 'Hall (Superior)', 'Copa'].map(nome => `Revise o ambiente ${nome} antes de aplicar.`));
});

test('origem manual da contagem permanece quando o modelo passa pelo mesmo valor adotado', () => {
  let a = novoEstudo();
  a.ambientes = [ambiente('a', 'v1', '101', 2)];
  a = consolidarAmbientes(a);
  a.residuos.unidades.u2 = 2;
  a.ambientes.push(ambiente('b', 'v1', '102', 2));
  a = consolidarAmbientes(a);
  assert.equal(a.residuos.unidades.u2, 2);
  a.ambientes.push(ambiente('c', 'v1', '103', 2));
  a = consolidarAmbientes(a);
  assert.equal(a.residuos.unidadesModelo.u2, 3);
  assert.equal(a.residuos.unidades.u2, 2);
  assert.equal(a.residuos.unidadesEditadas, true);
});

test('consolidação conserva coeficientes personalizados e separa grupos com coeficientes diferentes', () => {
  const a = novoEstudo();
  const r1 = ambiente('a', 'v1', '101', 2), r2 = ambiente('b', 'v1', '102', 1);
  Object.assign(r1.adotado, { criterio: 'custom', perBed: 3, perCap: 180 });
  Object.assign(r2.adotado, { criterio: 'custom', perBed: 2, perCap: 250 });
  a.ambientes = [r1, r2];
  const b = consolidarAmbientes(a);
  assert.equal(b.populacao.parcelas.length, 2);
  const p = calcularPopulacao(b.populacao.parcelas);
  assert.equal(p.pessoasAgua, 8);
  assert.equal(p.consumoLdia, 1580);
  assert.equal(p.parcelas[0].consumoLdia, 1080);
});
