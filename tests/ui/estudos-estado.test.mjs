import test from 'node:test';
import assert from 'node:assert/strict';
import { novoEstudo } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/documento.mjs';
import { aplicarPrevia, consolidarAmbientes, editarAdocao, justificarLeitura, linhasDaPrevia } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/arquitetura.mjs';
import { calcularEstudo, calcularPopulacao, estimarPopulacaoDoModelo } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/calculos.mjs';
import { gerarMemorial } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/impressao.mjs';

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

test('circulação e loja sem unidade não devem nada; o dormitório tem de dizer de qual unidade é', () => {
  const e = aplicarPrevia(novoEstudo(), previa([lido('a', 'Dormitório', '1'), lido('b', 'Circulação', '1'), lido('c', 'Loja', '1')]));
  e.coleta.fonteSelecionadaId = 'v1';
  const adotados = [{ uso: 'dormitorio', dormitorios: 1 }, { uso: 'areaComum', areaM2: 12 }, { uso: 'loja', areaM2: 30 }];
  e.ambientes.forEach((a, i) => Object.assign(a.adotado, adotados[i], { revisado: true }));
  const daUnidade = lista => lista.filter(p => /unidade/i.test(p.mensagem)).map(p => p.campo);
  assert.deepEqual(consolidarAmbientes(e).coleta.pendencias, [{ campo: 'ambientes.a.unidadeId', mensagem: 'Identifique a unidade de Dormitório 1 ou adote uma população de resíduos justificada.', origens: ['v1'] }]);
  e.ambientes[0].adotado.unidadeId = '101';
  const consolidado = consolidarAmbientes(e);
  assert.deepEqual([consolidado.coleta.pendencias, daUnidade(calcularEstudo(consolidado).pendencias)], [[], []]);
});

test('Room não posicionado chega desmarcado e não conta na estimativa, na população, nos resíduos nem nas pendências', () => {
  // Como o ColetorEstudosPreliminares o entrega.
  const semLugar = { ...lido('b', 'Suíte', '2', { incluir: false }), pendencias: ['Room não posicionado.'] };
  const p = previa([lido('a', 'Suíte', '1'), semLugar]), estudo = novoEstudo();
  estudo.coleta.fonteSelecionadaId = 'v1';
  const { pessoasAgua, totalAmbientes, pendencias } = estimarPopulacaoDoModelo(estudo, p);
  assert.deepEqual([pessoasAgua, totalAmbientes, pendencias], [2, 1, []]);
  const e = aplicarPrevia(estudo, p);
  assert.deepEqual(e.ambientes.map(a => [a.id, a.adotado.incluir, a.pendencias]), [['a', true, []], ['b', false, ['Room não posicionado.']]]);
  Object.assign(e.ambientes[0].adotado, { revisado: true, unidadeId: '101' });
  const fechar = () => {
    const consolidado = consolidarAmbientes(e), r = calcularEstudo(consolidado);
    return [r.populacao.pessoasAgua, r.residuos.unidades?.u1, [...consolidado.coleta.pendencias, ...r.pendencias].filter(x => x.mensagem.includes('Suíte 2')).length];
  };
  assert.deepEqual(fechar(), [2, 1, 0]);
  // Quem o marca à mão passa a responder por ele.
  e.ambientes[1].adotado.incluir = true;
  assert.ok(fechar()[2] > 0);
});

test('vira dormitório o ambiente cujo nome começa pelo do quarto; quem só cita o quarto espera classificação', () => {
  const viram = ['Dormitório 1', 'DORM. 01', 'Dorm 2', 'Suíte Master', 'DEMI-SUÍTE', 'Demi Suíte 2', 'Semi suíte', 'Semissuíte', 'semi-dormitório', 'Quarto de Serviço', '  Quarto 3 ',
    '1º Dormitório', '2ª Suíte', '3o Quarto', '01 - Dormitório', '101 – Quarto', '102. Dorm', '12 Suíte', 'Master Suíte', '1ª Suíte Master'];
  const naoViram = ['Banho Suíte', 'BWC Suíte 1', 'Closet da Suíte', 'Sacada Suíte', 'Varanda Quarto 2', 'Hall Quartos', 'Circulação Dormitórios', 'Dormitórios', '3 Dormitórios', '1º Pavimento - Quarto', '01 - Banho Suíte', 'Master Banho', 'Semi-enterrado', 'Sala', null];
  const adotados = [...viram, ...naoViram].map(nome => {
    const { uso, dormitorios } = aplicarPrevia(novoEstudo(), previa([lido('a', nome, '1')])).ambientes[0].adotado;
    return [nome, uso, dormitorios];
  });
  assert.deepEqual(adotados, [...viram.map(nome => [nome, 'dormitorio', 1]), ...naoViram.map(nome => [nome, null, null])]);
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

test('a releitura conserva a adoção de quem não mudou; só alterado ou retirado pede autorização', () => {
  const lidos = () => Array.from({ length: 9 }, (_, i) => ambiente(`a${i}`, 'v1', `10${i}`));
  const a = aplicarPrevia(novoEstudo(), previa(lidos()));
  for (const linha of a.ambientes) Object.assign(linha.adotado, { uso: 'ocupacao', criterio: 'casanEscritorio', quantidade: 3, areaM2: 15, revisado: true });
  const revisado = consolidarAmbientes(a), adotados = revisado.ambientes.map(linha => linha.adotado);
  assert.equal(revisado.coleta.revalidada, true);

  const umAlterado = previa(lidos()); umAlterado.ambientes[4].lido.area.valorM2 = 13;
  assert.throws(() => aplicarPrevia(revisado, umAlterado), { message: 'A origem mudou: perdem as correções os ambientes alterados (1) e os retirados (0). Marque “Autorizar substituir correções adotadas” para aplicar.' });
  const b = aplicarPrevia(revisado, umAlterado, true);
  const inicial = { incluir: true, uso: 'dormitorio', areaM2: 13, dormitorios: 1, unidadeId: '104', revisado: false };
  assert.deepEqual(b.ambientes.map(linha => linha.adotado), adotados.map((adotado, i) => i === 4 ? inicial : adotado));
  assert.equal(b.coleta.revalidada, false);

  const doisRetirados = previa(lidos().slice(2));
  assert.throws(() => aplicarPrevia(revisado, doisRetirados), { message: /alterados \(0\) e os retirados \(2\)/ });
  assert.deepEqual(aplicarPrevia(revisado, doisRetirados, true).ambientes.map(linha => linha.adotado), adotados.slice(2));

  const soUmNovo = previa([...lidos(), ambiente('z', 'v1', '110')]);
  assert.deepEqual(aplicarPrevia(revisado, soUmNovo).ambientes.map(linha => linha.adotado.revisado), [...Array(9).fill(true), false]);
});

// O mesmo IfcSpace, com os mesmos parâmetros, como cada versão do coletor o descreve: a 1.0.5 punha o Name no nome e não lia
// número, pavimento nem área.
const espacoIfc = (id, { unidade = null, nome = 'Dormitório', area = 12.08 } = {}) => {
  const parametros = [{ nome: 'IfcName', valorOriginal: id }, { nome: 'LongNameOverride', valorOriginal: nome }, { nome: 'NetFloorArea(BaseQuantities)', valorOriginal: area },
    { nome: 'Apartamento', valorOriginal: '101' }];
  const linha = lido => ({ id, origem: { fonteId: 'v1', elementoId: id, ifcGuid: `guid-${id}` },
    lido: { ...lido, faseId: '1', opcaoId: '-1', unidade, entidadeIfc: 'IfcSpace', parametros }, adotado: { incluir: true }, pendencias: [] });
  return { v105: linha({ nome: id, numero: null, nivel: null, area: { natureza: 'ausente', valorM2: null } }),
    atual: linha({ nome, numero: id, nivel: 'Térreo', area: { natureza: 'liquida', valorM2: area } }) };
};

test('estudo de IFC salvo na 1.0.5: só o modo de ler mudou, e a releitura conserva revisões e valores digitados', () => {
  const ids = ['1', '2', '3', '4'], salvo = aplicarPrevia(novoEstudo(), previa(ids.map(id => espacoIfc(id).v105)));
  Object.assign(salvo.ambientes[0].adotado, { uso: 'dormitorio', dormitorios: 2, areaM2: 15, unidadeId: 'A', revisado: true });
  Object.assign(salvo.ambientes[1].adotado, { uso: 'areaComum', revisado: true });
  salvo.ambientes[2].adotado.revisado = true;
  const relida = previa(ids.map(id => espacoIfc(id).atual)), e = aplicarPrevia(JSON.parse(JSON.stringify(salvo)), relida);
  assert.deepEqual(e.ambientes.map(a => a.lido), relida.ambientes.map(a => a.lido));
  assert.deepEqual(e.ambientes.map(a => a.adotado), [
    { incluir: true, uso: 'dormitorio', areaM2: 15, dormitorios: 2, unidadeId: 'A', revisado: true },
    // A área que faltava vem do modelo; o uso escolhido não muda pelo nome.
    { incluir: true, uso: 'areaComum', areaM2: 12.08, dormitorios: null, unidadeId: null, revisado: true },
    // O uso pelo nome é palpite: a linha que o recebe espera a revisão, mesmo a já revisada sem uso.
    { incluir: true, uso: 'dormitorio', areaM2: 12.08, dormitorios: 1, unidadeId: null, revisado: false },
    { incluir: true, uso: 'dormitorio', areaM2: 12.08, dormitorios: 1, unidadeId: null, revisado: false },
  ]);
  // O que mudou no modelo continua a pedir autorização, também na primeira releitura: área, nome, fase.
  for (const mudado of [espacoIfc('4', { area: 20 }).atual, espacoIfc('4', { nome: 'Sala' }).atual, { ...relida.ambientes[3], lido: { ...relida.ambientes[3].lido, faseId: '2' } }])
    assert.throws(() => aplicarPrevia(salvo, previa([...relida.ambientes.slice(0, 3), mudado])), { message: /alterados \(1\) e os retirados \(0\)/ });
});

test('escolher o parâmetro de unidade depois de revisar leva a unidade lida a quem não a digitou, sem desfazer revisões', () => {
  const ler = unidade => previa(['1', '2', '3'].map(id => espacoIfc(id, { unidade }).atual));
  const e = aplicarPrevia(novoEstudo(), ler(null));
  for (const linha of e.ambientes) linha.adotado.revisado = true;
  editarAdocao(e, 1, 'unidadeId', 'B-7'); e.ambientes[1].adotado.revisado = true;
  editarAdocao(e, 2, 'areaM2', null); e.ambientes[2].adotado.revisado = true; // Área apagada de propósito não volta.
  const situacao = estudo => estudo.ambientes.map(({ adotado }) => [adotado.unidadeId, adotado.areaM2, adotado.revisado]);
  const comUnidade = aplicarPrevia(e, ler('101'));
  assert.deepEqual(situacao(comUnidade), [['101', 12.08, true], ['B-7', 12.08, true], ['101', null, true]]);
  // Outro parâmetro troca o que veio da leitura; ler sem parâmetro não apaga nada.
  assert.deepEqual(situacao(aplicarPrevia(comUnidade, ler('Torre 1'))).map(([unidade]) => unidade), ['Torre 1', 'B-7', 'Torre 1']);
  assert.deepEqual(situacao(aplicarPrevia(comUnidade, ler(null))), situacao(comUnidade));
});

function quartosComGuid(duplicado) {
  const quartos = [ambiente('a', 'v1'), ambiente('b', 'v1')];
  if (duplicado) quartos.push(ambiente('c', 'v1'));
  for (const linha of quartos.slice(1)) {
    linha.origem.ifcGuid = 'guid-b';
    linha.adotado.incluir = !duplicado;
    if (duplicado) linha.pendencias = ['Conflito de identidade'];
  }
  return previa(quartos);
}

test('corrigir o GUID duplicado devolve o quarto à prévia e exige revisão antes de consolidar', () => {
  const e = aplicarPrevia(novoEstudo(), quartosComGuid(true));
  e.coleta.fonteSelecionadaId = 'v1';
  e.ambientes[0].adotado.revisado = true;
  const corrigida = quartosComGuid(false);
  assert.throws(() => aplicarPrevia(e, corrigida), /alterados \(1\) e os retirados \(1\)/);
  const relido = aplicarPrevia(e, corrigida, true);
  assert.deepEqual(relido.ambientes, linhasDaPrevia(e, corrigida));
  assert.deepEqual(relido.ambientes.map(a => [a.adotado.incluir, a.adotado.revisado]), [[true, true], [true, false]]);
  assert.equal(consolidarAmbientes(relido).coleta.revalidada, false);
  relido.ambientes[1].adotado.revisado = true;
  const consolidado = consolidarAmbientes(relido);
  assert.equal(consolidado.coleta.revalidada, true);
  const resultado = calcularEstudo(consolidado);
  assert.equal(resultado.populacao.pessoasAgua, 4);
  assert.equal(resultado.consumo.estimadoLdia, 800);
});

test('o início do conflito retira a confirmação e a resolução preserva área e exclusão manuais', () => {
  const e = aplicarPrevia(novoEstudo(), quartosComGuid(false));
  editarAdocao(e, 1, 'areaM2', 16);
  editarAdocao(e, 1, 'incluir', false);
  e.ambientes[1].adotado.revisado = true;
  assert.throws(() => aplicarPrevia(e, quartosComGuid(true)), /alterados \(1\)/);
  const conflito = aplicarPrevia(e, quartosComGuid(true), true);
  assert.equal(conflito.ambientes[1].adotado.revisado, false);
  const resolvido = aplicarPrevia(JSON.parse(JSON.stringify(conflito)), quartosComGuid(false), true);
  assert.equal(resolvido.ambientes[1].adotado.incluir, false);
  assert.equal(resolvido.ambientes[1].adotado.areaM2, 16);
  editarAdocao(resolvido, 1, 'incluir', true);
  const novoConflito = aplicarPrevia(resolvido, quartosComGuid(true), true);
  assert.equal(novoConflito.ambientes[1].adotado.incluir, false);
  assert.equal(aplicarPrevia(novoConflito, quartosComGuid(false), true).ambientes[1].adotado.incluir, true);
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

test('com a base escolhida, a conta é de uma origem só e não pede confirmar origens distintas; o estudo antigo soma e pede', () => {
  const duasTorres = modo => {
    const estudo = novoEstudo();
    if (modo) estudo.populacao.modo = modo; else delete estudo.populacao.modo;
    Object.assign(estudo.populacao.manual, { pessoas: 50, perCap: 200 });
    Object.assign(estudo.coleta, { fontes: [{ id: 'a' }, { id: 'b' }], fonteSelecionadaId: 'a' });
    estudo.ambientes = [ambiente('1', 'a', '101', 4), ambiente('2', 'b', '101', 4)];
    const consolidado = consolidarAmbientes(estudo), confirmar = p => p.campo === 'coleta.ocorrenciasDistintasConfirmadas';
    // O estudo salvo com a confirmação por fazer: a conta não depende do que a consolidação gravou.
    const calculado = calcularEstudo({ ...consolidado, coleta: { ...consolidado.coleta, revalidada: true, pendencias: [] } });
    return [calculado.populacao.pessoasAgua, consolidado.coleta.pendencias.filter(confirmar).length, calculado.pendencias.filter(confirmar).length];
  };
  assert.deepEqual({ modelo: duasTorres('modelo'), manual: duasTorres('manual'), antigo: duasTorres() }, { modelo: [8, 0, 0], manual: [50, 0, 0], antigo: [16, 1, 1] });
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

test('adotar e justificar a população de resíduos resolve a unidade ausente ou fora da faixa sem consolidar de novo', () => {
  for (const modo of ['modelo', undefined]) for (const [unidade, dormitorios, mensagem] of [
    ['Cobertura', 5, 'A unidade Cobertura tem 5 dormitórios. Adote e justifique a população de resíduos.'],
    ['', 1, 'Identifique a unidade de Dormitório a ou adote uma população de resíduos justificada.']]) {
    const a = novoEstudo();
    Object.assign(a.coleta, { fontes: [{ id: 'v1', nome: 'Torre' }], fonteSelecionadaId: 'v1' });
    a.ambientes = [{ ...ambiente('a', 'v1', unidade, dormitorios), pendencias: ['Unidade a conferir.'] }];
    a.populacao.modo = modo; a.consumo.adotadoLdia = 400; a.residuos.testadaM = 12;
    let b = consolidarAmbientes(a);
    /** Cobra a unidade? Pede para consolidar? Está completo? O que o memorial diz? */
    const situacao = () => {
      const { pendencias, completo } = calcularEstudo(b), tem = achar => pendencias.some(achar);
      return [tem(p => p.mensagem === mensagem), tem(p => p.campo === 'coleta.revalidada'), completo, gerarMemorial({ estudo: b, memorial: 'residuos' }).match(/Arquitetura revalidada: (Sim|Não)/)[1]];
    };
    const caso = `${modo}, ${dormitorios} dormitórios`;
    assert.deepEqual(situacao(), [true, true, false, 'Não'], caso);
    b.residuos.populacao = 6;
    assert.deepEqual(situacao(), [true, true, false, 'Não'], `${caso}, sem justificar`);
    b.residuos.justificativaPopulacao = 'Cobertura conferida';
    assert.deepEqual(situacao(), [false, false, true, 'Sim'], `${caso}, justificada`);
    b.coleta.exigeRecoleta = true;
    assert.deepEqual(situacao(), [false, true, false, 'Não'], `${caso}, arquivo reaberto`);
    b.coleta.exigeRecoleta = false; b = consolidarAmbientes(b); b.residuos.populacao = null;
    assert.deepEqual(situacao(), [true, false, false, 'Sim'], `${caso}, população apagada depois de consolidar`);
  }
});

test('o estudo por consolidar diz o botão, e descrever a conferência manual pede nova consolidação', () => {
  const a = novoEstudo(); a.coleta.fontes = [{ id: 'v1', nome: 'Torre' }]; a.ambientes = [ambiente('a', 'v1')];
  assert.equal(calcularEstudo(a).pendencias.find(p => p.campo === 'coleta.revalidada').mensagem, 'Arquitetura por consolidar. Revise os ambientes e clique em “Consolidar dados revisados”.');
  const b = consolidarAmbientes(a); justificarLeitura(b, 'Área medida em planta');
  assert.deepEqual([b.coleta.revalidada, b.coleta.pendencias.map(p => p.campo)], [false, ['ambientes.reconsolidar']]);
});

test('dormitório salvo com critério de outra ocupação pede a escolha na consolidação e na estimativa, sem entrar na conta', () => {
  const a = novoEstudo(); a.coleta.fonteSelecionadaId = 'v1';
  a.ambientes = [ambiente('1', 'v1'), ambiente('2', 'v1')];
  for (const linha of a.ambientes) linha.adotado.criterio = 'casanEscritorio';
  const conferir = estudo => {
    const consolidado = consolidarAmbientes(estudo), estimativa = estimarPopulacaoDoModelo(estudo), { pessoasAgua, consumoLdia } = calcularEstudo(consolidado).populacao;
    const doCriterio = pendencias => pendencias.filter(p => p.campo.startsWith('ambientes.')).map(p => [p.campo, p.mensagem]);
    return { consolidacao: doCriterio(consolidado.coleta.pendencias), estimativa: doCriterio(estimativa.pendencias), estimada: estimativa.pessoasAgua, pessoasAgua, consumoLdia };
  };
  const escolher = id => [`ambientes.${id}.criterio`, `Escolha o critério de Dormitório ${id}.`];
  assert.deepEqual(conferir(a), { consolidacao: ['1', '2'].map(escolher), estimativa: ['1', '2'].map(escolher), estimada: null, pessoasAgua: null, consumoLdia: null });
  // Um corrigido, o outro não: a estimativa conta só o corrigido, 1 dormitório × 2 pessoas.
  delete a.ambientes[0].adotado.criterio;
  assert.deepEqual([conferir(a).consolidacao, conferir(a).estimativa, conferir(a).estimada], [[escolher('2')], [escolher('2')], 2]);
  // 2 dormitórios × 2 pessoas = 4 pessoas; 4 × 200 L = 800 L/dia. Com o critério do escritório saíam 2 × 1 = 2 pessoas e 2 × 50 = 100 L/dia.
  a.ambientes[1].adotado.criterio = 'multifam';
  assert.deepEqual(conferir(a), { consolidacao: [], estimativa: [], estimada: 4, pessoasAgua: 4, consumoLdia: 800 });
});

test('estudo já consolidado com dormitório e critério de outra ocupação: o cálculo pede a escolha, uma vez por dormitório', () => {
  let salvo = novoEstudo();
  Object.assign(salvo.coleta, { fontes: [{ id: 'v1' }], fonteSelecionadaId: 'v1' });
  salvo.ambientes = [ambiente('1', 'v1'), ambiente('2', 'v1'), ambiente('3', 'v1')];
  // O 3 é ocupação: o critério que não serve ao dormitório é o dele, e nada se pede.
  Object.assign(salvo.ambientes[2].adotado, { uso: 'ocupacao', criterio: 'casanEscritorio', quantidade: 6 });
  salvo.residuos.testadaM = 12; salvo.consumo.adotadoLdia = 1100;
  salvo = consolidarAmbientes(salvo);
  const pedidos = ['1', '2'].map(id => ({ campo: `ambientes.${id}.criterio`, mensagem: `Escolha o critério de Dormitório ${id}.` }));
  const conferir = estudo => { const { pendencias, completo } = calcularEstudo(estudo); return [pendencias, completo]; };
  for (const modo of ['modelo', undefined]) {
    const estudo = structuredClone(salvo); if (!modo) delete estudo.populacao.modo;
    assert.deepEqual(conferir(estudo), [[], true]);
    // Como as versões anteriores o gravavam: o critério do escritório no ambiente e na parcela, sem nenhuma pendência.
    for (const { adotado } of estudo.ambientes.slice(0, 2)) adotado.criterio = 'casanEscritorio';
    const doModelo = estudo.populacao.parcelas.findIndex(p => p.descricao === 'Dormitórios do modelo');
    estudo.populacao.parcelas[doModelo].criterio = 'casanEscritorio';
    // Pela origem selecionada, a parcela já não confere com os ambientes e também espera a nova consolidação.
    const daParcela = modo ? [{ campo: `populacao.parcelas.${doModelo}.origemIds`, mensagem: 'Consolide novamente os ambientes após revisar ou alterar a classificação.' }] : [];
    assert.deepEqual(conferir(estudo), [[...daParcela, ...pedidos], false]);
    // Consolidar de novo grava o mesmo pedido, e o resumo não o repete.
    const denovo = consolidarAmbientes(estudo);
    assert.deepEqual(denovo.coleta.pendencias, pedidos.map(pedido => ({ ...pedido, origens: ['v1'] })));
    assert.deepEqual(calcularEstudo(denovo).pendencias.filter(p => p.campo.endsWith('.criterio')), pedidos);
  }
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
  // Como a janela grava a contagem digitada: o valor e a marca de edição.
  a.residuos.unidades.u2 = 10; a.residuos.unidadesEditadas = true;
  b = consolidarAmbientes(a);
  assert.equal(b.coleta.revalidada, true);
  assert.equal(b.residuos.unidades.u2, 10);
  assert.equal(b.coleta.avisos.length, 1);
});

test('reconsolidação preserva contagem manual de unidades e atualiza somente o rastro do modelo', () => {
  const a = novoEstudo(); a.residuos.unidades.u2 = 10; a.residuos.unidadesEditadas = true;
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

test('a recusa da ocupação diz o que falta: o critério, a quantidade ou os dois', () => {
  const pendencias = adotado => {
    const a = novoEstudo(); a.ambientes = [lido('a', 'Sala', '8', { uso: 'ocupacao', ...adotado })];
    return consolidarAmbientes(a).coleta.pendencias.map(p => [p.campo, p.mensagem]);
  };
  const osDois = [['ambientes.a.quantidade', 'Escolha o critério e a quantidade adotada de Sala 8.']];
  const soCriterio = [['ambientes.a.criterio', 'Escolha o critério de Sala 8.']], soQuantidade = [['ambientes.a.quantidade', 'Informe a quantidade adotada de Sala 8.']];
  assert.deepEqual(pendencias({}), osDois);
  assert.deepEqual(pendencias({ quantidade: 3 }), soCriterio);
  assert.deepEqual(pendencias({ criterio: 'casanEscritorio' }), soQuantidade);
  assert.deepEqual(pendencias({ criterio: 'casanEscritorio', quantidade: 3 }), []);
  // A área adotada é a quantidade nos critérios por área. Sem critério escolhido, só ele falta com certeza.
  assert.deepEqual(pendencias({ areaM2: 25 }), soCriterio);
  assert.deepEqual(pendencias({ areaM2: 25, criterio: 'comercial' }), []);
  assert.deepEqual(pendencias({ areaM2: 25, criterio: 'casanEscritorio' }), soQuantidade);
  assert.deepEqual(pendencias({ criterio: 'comercial' }), soQuantidade);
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

test('nome e pavimento iguais, sem número, ganham o elemento, que a tabela também mostra', () => {
  const dormitorio = (elementoId, nivel) => {
    const linha = lido(`id-${elementoId}`, 'Dormitório', null, { uso: 'dormitorio', dormitorios: 1, revisado: false });
    return { ...linha, origem: { ...linha.origem, elementoId }, lido: { ...linha.lido, nivel } };
  };
  const a = { ...novoEstudo(), ambientes: [dormitorio('4711', 'Tipo'), dormitorio('4712', 'Tipo'), dormitorio('4713', 'Ático'), dormitorio('4714'), dormitorio('4715')] };
  a.coleta.fonteSelecionadaId = 'v1'; a.coleta.fontes = [{ id: 'v1' }];
  const nomes = ['Dormitório (Tipo, elemento 4711)', 'Dormitório (Tipo, elemento 4712)', 'Dormitório (Ático)', 'Dormitório (elemento 4714)', 'Dormitório (elemento 4715)'];
  assert.deepEqual(consolidarAmbientes(a).coleta.pendencias.map(p => p.mensagem), nomes.map(nome => `Revise o ambiente ${nome} antes de aplicar.`));
  const mensagens = calcularEstudo(a).pendencias.map(p => p.mensagem);
  for (const nome of nomes) for (const fim of ['calcular as unidades de resíduos.', 'concluir.'])
    assert.ok(mensagens.includes(`Revise o ambiente ${nome} antes de ${fim}`), `${nome} ${fim}`);
});

test('com casa decimal, a quantidade de dormitórios é pedida em número inteiro', () => {
  const a = novoEstudo();
  a.ambientes = [1.5, null, -1].map((dormitorios, i) => lido(`a${i}`, 'Suíte', String(i), { uso: 'dormitorio', dormitorios }));
  assert.deepEqual(consolidarAmbientes(a).coleta.pendencias.map(p => p.mensagem), ['Informe a quantidade de dormitórios de Suíte 0, em número inteiro.',
    'Informe a quantidade de dormitórios de Suíte 1.', 'Informe a quantidade de dormitórios de Suíte 2.']);
});

test('origem manual da contagem permanece quando o modelo passa pelo mesmo valor adotado', () => {
  let a = novoEstudo();
  a.ambientes = [ambiente('a', 'v1', '101', 2)];
  a = consolidarAmbientes(a);
  a.residuos.unidades.u2 = 2; a.residuos.unidadesEditadas = true;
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
