import test from 'node:test';
import assert from 'node:assert/strict';
import { novoEstudo } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/documento.mjs';
import { aplicarPrevia, consolidarAmbientes } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/arquitetura.mjs';
import { calcularEstudo, estimarPopulacaoDoModelo } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/calculos.mjs';

const quarto = (id, fonteId = 'v1') => ({ id, origem: { fonteId }, lido: { nome: 'Suíte', unidade: '101' },
  adotado: { incluir: true, uso: 'dormitorio', dormitorios: 1, revisado: false }, pendencias: [] });
const estudo = () => { const e = novoEstudo(); e.coleta.fonteSelecionadaId = 'v1'; return e; };

test('estudo novo começa por modelo com valores manuais ausentes', () => {
  const e = novoEstudo();
  assert.equal(e.populacao.modo, 'modelo');
  assert.deepEqual(e.populacao.manual, { pessoas: null, perCap: null });
});

test('mostra população reconhecida da prévia sem aplicar, revisar ou substituir valores manuais', () => {
  const e = estudo(); e.populacao.manual = { pessoas: 80, perCap: 200 };
  const p = { fontes: [{ id: 'v1' }], ambientes: [quarto('a'), quarto('b')], pendencias: [] };
  const antes = structuredClone({ e, p });
  const r = estimarPopulacaoDoModelo(e, p);
  assert.equal(r.pessoasAgua, 4);
  assert.equal(r.reconhecidos, 2);
  assert.equal(r.revisaoPendente, true);
  assert.deepEqual({ e, p }, antes);
  assert.equal(e.ambientes.length, 0);
});

test('ambiente desconhecido torna estimativa parcial e ausência não vira zero', () => {
  const e = estudo(); e.ambientes = [quarto('a'), { ...quarto('b'), adotado: { incluir: true, uso: null } }];
  const r = estimarPopulacaoDoModelo(e);
  assert.equal(r.pessoasAgua, 2);
  assert.equal(r.parcial, true);
  assert.ok(r.pendencias.length);
  e.ambientes = [];
  assert.equal(estimarPopulacaoDoModelo(e).pessoasAgua, null);
});

test('o ambiente em "Ignorar" não conta nem é cobrado, incluído ou não: a consolidação, o cálculo e a estimativa saem como sem ele', () => {
  const respostas = e => { const { coleta, populacao, consumo, residuos } = consolidarAmbientes(e);
    return { consolidado: { coleta, populacao, consumo, residuos }, calculo: calcularEstudo(consolidarAmbientes(e)), estimativa: estimarPopulacaoDoModelo(e) }; };
  for (const modo of ['modelo', undefined]) {
    const sem = estudo(), suite = quarto('a'); sem.populacao.modo = modo;
    Object.assign(suite.adotado, { unidadeId: '101', revisado: true });
    sem.coleta.fontes = [{ id: 'v1' }]; sem.ambientes = [suite]; sem.consumo.adotadoLdia = 400; sem.residuos.testadaM = 12;
    const esperado = respostas(sem);
    assert.deepEqual([esperado.calculo.completo, esperado.estimativa.parcial], [true, false]);
    for (const incluir of [true, false]) for (const revisado of [true, false]) {
      const com = structuredClone(sem);
      com.ambientes.push({ ...quarto('shaft'), adotado: { incluir, revisado, uso: 'ignorar' }, pendencias: ['Área não identificada.'] });
      assert.deepEqual(respostas(com), esperado, JSON.stringify({ modo, incluir, revisado }));
    }
  }
});

test('a refeição que o modelo traz é reconhecida e não vira pessoa na estimativa', () => {
  const e = estudo(); e.ambientes = [quarto('a'), { ...quarto('b'), adotado: { incluir: true, uso: 'ocupacao', criterio: 'casanRestaurante', quantidade: 149 } }];
  const r = estimarPopulacaoDoModelo(e);
  assert.equal(r.pessoasAgua, 2);
  assert.equal(r.reconhecidos, 2);
  assert.equal(r.parcial, false);
});

test('seletor limita estimativa à origem escolhida sem apagar dados anteriores', () => {
  const e = estudo(); e.ambientes = [quarto('a'), quarto('b', 'host')];
  assert.equal(estimarPopulacaoDoModelo(e).pessoasAgua, 2);
  e.coleta.fonteSelecionadaId = 'host';
  assert.equal(estimarPopulacaoDoModelo(e).pessoasAgua, 2);
  e.coleta.fonteSelecionadaId = null;
  assert.equal(estimarPopulacaoDoModelo(e).pessoasAgua, null);
  assert.equal(e.ambientes.length, 2);
});

test('consolidação separa parcelas por fonte para o seletor não somar arquiteturas distintas', () => {
  const e = estudo(); e.ambientes = [quarto('a'), quarto('b', 'host')];
  for (const a of e.ambientes) Object.assign(a.adotado, { revisado: true, unidadeId: '101' });
  const r = consolidarAmbientes(e);
  assert.equal(r.populacao.parcelas.length, 2);
  assert.ok(r.populacao.parcelas.every(p => p.quantidade === 1 && p.origemIds.length === 1));
  assert.equal(new Set(r.populacao.parcelas.map(p => p.id)).size, 2);
});

test('prévia de outra fonte não substitui correções adotadas da fonte atual', () => {
  const e = estudo(); e.ambientes = [quarto('a')];
  e.ambientes[0].adotado.dormitorios = 3;
  const p = { fontes: [{ id: 'host' }], ambientes: [quarto('b', 'host')], pendencias: [] };
  assert.equal(estimarPopulacaoDoModelo(e, p).pessoasAgua, 6);
});

test('com a prévia pendente, a população reconhecida é a que fica depois de aplicar: quem não mudou conserva a correção', () => {
  const linha = (id, nome) => ({ id, origem: { fonteId: 'v1' }, lido: { nome, numero: id }, adotado: { incluir: true }, pendencias: [] });
  const ler = sala => ({ fontes: [{ id: 'v1' }], ambientes: [linha('1', 'Dormitório'), linha('2', 'Circulação'), linha('3', sala)], pendencias: [] });
  const e = aplicarPrevia(estudo(), ler('Sala')), correcoes = [{}, { uso: 'areaComum' }, { uso: 'ocupacao', criterio: 'casanEscritorio', quantidade: 6 }];
  e.ambientes.forEach((a, i) => Object.assign(a.adotado, correcoes[i], { revisado: true }));
  const reconhecida = (estudo, previa) => {
    const { pessoasAgua, reconhecidos, totalAmbientes, revisaoPendente, pendencias } = estimarPopulacaoDoModelo(estudo, previa);
    return [pessoasAgua, reconhecidos, totalAmbientes, revisaoPendente, pendencias.map(p => p.mensagem)];
  };
  // 1 dormitório × 2 pessoas + 6 pessoas do escritório = 8. A circulação é área comum e entra no consumo, não na população.
  assert.deepEqual(reconhecida(e, ler('Sala')), [8, 2, 3, false, []]);
  const mudou = ler('Sala de estar'), soODormitorio = [2, 1, 3, true, ['Classifique Sala de estar 3 para completar a população.']];
  assert.deepEqual([reconhecida(e, mudou), reconhecida(aplicarPrevia(e, mudou, true))], [soODormitorio, soODormitorio]);
});

test('a prévia que não pode entrar no estudo é recusada também na estimativa', () => {
  for (const ambientes of [undefined, {}, [null], [quarto('a'), quarto('a')]]) {
    const { pessoasAgua, parcial, pendencias } = estimarPopulacaoDoModelo(estudo(), { fontes: [{ id: 'v1' }], ambientes });
    assert.deepEqual([pessoasAgua, parcial, pendencias.map(p => p.campo)], [null, true, ['coleta.previa']]);
  }
});

test('GUID duplicado não duplica população e zero explícito é distinto de ausência', () => {
  const e = estudo(); e.ambientes = [quarto('a'), quarto('b')];
  for (const a of e.ambientes) a.origem.ifcGuid = 'mesmo-guid';
  const r = estimarPopulacaoDoModelo(e);
  assert.equal(r.pessoasAgua, null);
  assert.equal(r.parcial, true);
  e.ambientes = [quarto('c')]; e.ambientes[0].adotado.dormitorios = 0;
  assert.equal(estimarPopulacaoDoModelo(e).pessoasAgua, 0);
});

test('as pendências da estimativa dizem o ambiente por nome e número', () => {
  const e = estudo(), linha = (id, numero, adotado, ifcGuid) => ({ id, origem: { fonteId: 'v1', ifcGuid }, lido: { nome: 'Suíte', numero },
    adotado: { incluir: true, ...adotado }, pendencias: [] });
  e.ambientes = [linha('a', '101', {}, 'mesmo-guid'), linha('b', '102', {}, 'mesmo-guid'), linha('c', '103', { uso: null }), linha('d', '104', { uso: 'dormitorio' })];
  assert.deepEqual(estimarPopulacaoDoModelo(e).pendencias.filter(p => p.campo.startsWith('ambientes.')).map(p => p.mensagem.split(':')[0]), [
    'Identidade IFC repetida em Suíte 101; não incluída na estimativa.', 'Identidade IFC repetida em Suíte 102; não incluída na estimativa.',
    'Classifique Suíte 103 para completar a população.', 'Suíte 104']);
});

test('na estimativa, o número que falta no ambiente diz o campo da tabela, e não o endereço da parcela', () => {
  for (const [adotado, ...mensagens] of [
    [{ uso: 'ocupacao', criterio: 'casanEscritorio' }, 'Suíte 104: Informe a quantidade adotada: número finito não negativo dentro da faixa segura.'],
    [{ uso: 'ocupacao', areaM2: 25 }, 'Suíte 104: Escolha um critério de população disponível.'],
    [{ uso: 'dormitorio', dormitorios: 1.5 }, 'Suíte 104: Informe a quantidade de dormitórios: número finito não negativo, inteiro dentro da faixa segura.'],
    [{ uso: 'ocupacao', criterio: 'custom', quantidade: 3 }, 'Suíte 104: Informe Pessoas por unidade: número finito positivo dentro da faixa segura.',
      'Suíte 104: Informe Consumo por pessoa (L/dia): número finito positivo dentro da faixa segura.']]) {
    const e = estudo(); e.ambientes = [{ ...quarto('a'), lido: { nome: 'Suíte', numero: '104' }, adotado: { incluir: true, ...adotado } }];
    assert.deepEqual(estimarPopulacaoDoModelo(e).pendencias.filter(p => p.campo.startsWith('ambientes.')), mensagens.map(mensagem => ({ campo: 'ambientes.a', mensagem })));
  }
});

test('na estimativa, nome e número repetidos ganham o pavimento, também na prévia não aplicada', () => {
  const niveis = ['Térreo', 'Superior'], apontado = 'Área ausente ou Room não delimitado.';
  const ambientes = niveis.map(nivel => ({ id: nivel, origem: { fonteId: 'v1' }, lido: { nome: 'Sala', numero: '1', nivel }, adotado: { incluir: true }, pendencias: [apontado] }));
  for (const r of [estimarPopulacaoDoModelo({ ...estudo(), ambientes }), estimarPopulacaoDoModelo(estudo(), { fontes: [{ id: 'v1' }], ambientes, pendencias: [] })])
    assert.deepEqual(r.pendencias.filter(p => p.campo.startsWith('ambientes.')), niveis.flatMap(nivel => [
      { campo: `ambientes.${nivel}`, mensagem: `Sala 1 (${nivel}): ${apontado}` },
      { campo: `ambientes.${nivel}.uso`, mensagem: `Classifique Sala 1 (${nivel}) para completar a população.` }]));
});
