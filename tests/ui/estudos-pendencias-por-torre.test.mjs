import test from 'node:test';
import assert from 'node:assert/strict';
import { novoEstudo } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/documento.mjs';
import { gerarMemorial } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/impressao.mjs';
import * as loja from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/loja.mjs';

const fontes = ['A', 'B'].map(id => ({ id, nome: `Torre ${id}`, carregado: true }));
const quarto = (torre, numero, dormitorios) => ({
  id: `${torre}${numero}`, origem: { fonteId: torre }, lido: { nome: 'Dormitório', numero: `${torre}${numero}`, parametros: [dormitorios] },
  adotado: { incluir: true, revisado: true, uso: 'dormitorio', dormitorios, unidadeId: `${torre}${numero}` }, pendencias: [],
});

/** @param ambientes Já consolidados, com a Torre A na conta. */
function consolidado(ambientes, modo = 'modelo') {
  const estudo = novoEstudo(), lidas = fontes.filter(f => ambientes.some(a => a.origem.fonteId === f.id));
  Object.assign(estudo.coleta, { fontes: lidas.map(({ id, nome }) => ({ id, nome })), fonteSelecionadaId: 'A', ocorrenciasDistintasConfirmadas: true });
  Object.assign(estudo.populacao, { modo, manual: { pessoas: 40, perCap: 200 } });
  estudo.ambientes = ambientes;
  estudo.consumo.adotadoLdia = 8000;
  estudo.residuos.testadaM = 12;
  loja.receberCarga({ estudo, fontes, aba: 'residuos' });
  loja.consolidar();
}
/** Torre A com uma unidade de 1 dormitório (2 pessoas) e Torre B com uma de 4 e outra de 1 (10 e 7 pessoas): só a A na conta. */
const duasTorres = modo => consolidado([quarto('A', '101', 1), quarto('B', '101', 4), quarto('B', '102', 1)], modo);

const lida = torre => ({ fontes: [{ id: torre, nome: `Torre ${torre}` }], pendencias: [], ambientes: loja.obterEstudo().ambientes.filter(a => a.origem.fonteId === torre) });
/** Como a janela recebe a leitura e o clique em "Aplicar prévia". */
function reler(torre, mudar = previa => previa) {
  loja.receberCarga({ estudo: loja.obterEstudo(), fontes, aba: 'agua', previa: mudar(lida(torre)) });
  loja.aplicarPreviaAtual(true);
}
/** Como o C# devolve o arquivo (ServicoEstudosPreliminares.ExigirRecoleta). */
function reabrir(avisos = []) {
  const aberto = loja.obterEstudo();
  Object.assign(aberto.coleta, { avisos, revalidada: false, ocorrenciasDistintasConfirmadas: false, exigeRecoleta: true, fontesDesatualizadas: aberto.coleta.fontes.map(f => f.id) });
  loja.receberEstudoAberto(aberto, false);
}
const comAviso = previa => ({ ...previa, pendencias: ['Vínculo aninhado não incluído.'] });
function conferirLeitura() {
  loja.justificarLeitura('Conferido no local');
  loja.confirmarNaColeta('leituraParcialConfirmada', true);
}
const indiceDe = id => loja.obterEstudo().ambientes.findIndex(a => a.id === id);
function editar(id, valores, revisado = true) {
  for (const [chave, valor] of Object.entries(valores)) loja.editarAdocao(indiceDe(id), chave, valor);
  loja.gravar(['ambientes', indiceDe(id), 'adotado', 'revisado'], revisado);
}
function situacao(torre) {
  if (torre !== undefined) loja.escolherOrigem(torre);
  const r = loja.recalcular();
  return [r.completo, r.populacao.pessoasAgua, r.residuos.populacao, r.pendencias.map(p => p.mensagem)];
}
const memorialRevalidado = () => ['integrado', 'residuos'].map(memorial => gerarMemorial({ estudo: loja.obterEstudo(), memorial }).match(/Arquitetura revalidada: (Sim|Não)/)[1]);

const POR_CONSOLIDAR = 'Arquitetura por consolidar. Revise os ambientes e clique em “Consolidar dados revisados”.';
const CINCO = torre => `A unidade ${torre}101 tem 5 dormitórios. Adote e justifique a população de resíduos.`;
const LIVRE = [true, 2, 2, []];

test('a unidade fora da faixa na torre que não entra na conta não trava a escolhida, e volta a ser cobrada com a torre dela', () => {
  duasTorres();
  assert.deepEqual(situacao('A'), LIVRE);
  editar('B101', { dormitorios: 5 });
  loja.consolidar();
  assert.deepEqual([situacao('A'), memorialRevalidado()], [LIVRE, ['Sim', 'Sim']]);
  const daB = situacao('B');
  assert.deepEqual([daB, memorialRevalidado()], [[false, 12, null, [CINCO('B'), POR_CONSOLIDAR]], ['Não', 'Não']]);
  assert.deepEqual([situacao('A'), situacao('B')], [LIVRE, daB], 'Ir e voltar não perde nem espalha a pendência');
  // Adotar a população da B resolve a pendência dela, e apagar a traz de volta.
  loja.aplicarPopulacaoDeResiduos();
  assert.equal(situacao('B')[0], false, 'Sem população que as unidades determinem, o botão não adota nada');
  loja.gravar(['residuos', 'populacao'], 9); loja.gravar(['residuos', 'justificativaPopulacao'], 'Lotação da cobertura');
  assert.deepEqual(situacao('B'), [true, 12, 9, []]);
  loja.gravar(['residuos', 'populacao'], null);
  assert.deepEqual(situacao('B'), daB);
  // As parcelas guardadas somam as duas torres: a pendência da B também é da conta.
  loja.escolherOrigem('A'); loja.calcularPelasParcelasGuardadas();
  assert.ok(situacao()[3].includes(CINCO('B')));
});

test('controle: a mesma unidade na torre escolhida continua a travar', () => {
  duasTorres();
  editar('A101', { dormitorios: 5 });
  loja.consolidar();
  assert.deepEqual(situacao('A'), [false, 10, null, [CINCO('A'), POR_CONSOLIDAR]]);
  assert.deepEqual(situacao('B'), [true, 10, 7, []]);
});

test('o que falta em qualquer ambiente é cobrado só da torre dele, antes e depois de consolidar', () => {
  for (const [valores, revisado, falta] of [
    [{ uso: null }, true, 'Classifique o uso de Dormitório %101 ou exclua essa linha.'],
    [{ dormitorios: null }, true, 'Informe a quantidade de dormitórios de Dormitório %101.'],
    [{ unidadeId: null }, true, 'Identifique a unidade de Dormitório %101 ou adote uma população de resíduos justificada.'],
    [{ uso: 'loja', areaM2: null }, true, 'Informe a área adotada de Dormitório %101, em m².'],
    [{ dormitorios: 2 }, false, 'Revise o ambiente Dormitório %101 antes de aplicar.']]) {
    for (const [torre, outra, livre] of [['B', 'A', LIVRE], ['A', 'B', [true, 10, 7, []]]]) {
      duasTorres();
      const mensagem = falta.replace('%', torre), caso = `${torre}: ${mensagem}`;
      editar(`${torre}101`, valores, revisado);
      assert.deepEqual(situacao(outra), livre, `${caso} Antes de consolidar`);
      assert.ok(situacao(torre)[3].includes('Ambientes editados. Revise e consolide os dados novamente.'), caso);
      loja.consolidar();
      assert.deepEqual(situacao(outra), livre, caso);
      assert.ok(situacao(torre)[3].includes(mensagem), caso);
    }
  }
});

test('editar uma torre e depois a outra pede consolidar nas duas', () => {
  duasTorres();
  editar('A101', { dormitorios: 1 }); editar('B101', { dormitorios: 4 });
  for (const torre of ['A', 'B']) assert.ok(situacao(torre)[3].includes(POR_CONSOLIDAR), torre);
  loja.consolidar();
  assert.deepEqual([situacao('A'), situacao('B')], [LIVRE, [true, 10, 7, []]]);
});

test('ler a outra torre, com ambiente retirado e aviso por conferir, não trava a escolhida', () => {
  duasTorres();
  reler('B', previa => comAviso({ ...previa, ambientes: previa.ambientes.slice(0, 1) }));
  assert.deepEqual(situacao('A'), LIVRE);
  assert.ok(situacao('B')[3].includes(POR_CONSOLIDAR));
  loja.consolidar();
  assert.deepEqual(situacao('A'), LIVRE);
  assert.ok(situacao('B')[3].some(m => m.startsWith('A leitura registrou informações não obtidas')));
  // O memorial da A fecha sem o aviso da leitura da B.
  const conferencia = () => /Vínculo aninhado não incluído|Conferência manual/.test(gerarMemorial({ estudo: loja.obterEstudo(), memorial: 'integrado' }));
  assert.equal(conferencia(), true);
  situacao('A');
  assert.equal(conferencia(), false);
  // Controle: o mesmo na torre da conta trava.
  duasTorres();
  reler('A', comAviso);
  assert.ok(situacao('A')[3].includes(POR_CONSOLIDAR));
  loja.consolidar();
  assert.ok(situacao('A')[3].some(m => m.startsWith('A leitura registrou informações não obtidas')));
});

test('a torre que nunca foi consolidada não passa por consolidada quando a outra muda', () => {
  duasTorres();
  reler('A'); reler('B');
  editar('B101', { dormitorios: 3 });
  for (const torre of ['A', 'B']) assert.ok(situacao(torre)[3].includes(POR_CONSOLIDAR), torre);
});

test('reler uma torre não apaga o que a consolidação deixou por resolver na outra', () => {
  duasTorres();
  editar('B102', { uso: null });
  loja.consolidar();
  reler('A');
  const [completo, , , mensagens] = situacao('B');
  assert.deepEqual([completo, mensagens.includes('Classifique o uso de Dormitório B102 ou exclua essa linha.')], [false, true]);
});

test('a conferência da leitura é uma só: ler a outra torre a desfaz, e a escolhida com aviso volta a pedi-la', () => {
  duasTorres();
  reler('A', comAviso);
  conferirLeitura();
  loja.consolidar();
  assert.deepEqual(situacao('A'), LIVRE);
  reler('B');
  assert.ok(situacao('A')[3].includes(POR_CONSOLIDAR));
  // O aviso do arquivo antigo não diz de que torre é: vale para todas.
  duasTorres();
  reabrir(['Vínculo aninhado não incluído.']);
  reler('A'); reler('B');
  conferirLeitura();
  loja.consolidar();
  assert.deepEqual(situacao('A'), LIVRE);
  reler('B');
  assert.ok(situacao('A')[3].includes(POR_CONSOLIDAR));
});

test('conferir o aviso da outra torre não reabre a escolhida, que não tem aviso', () => {
  duasTorres();
  reler('B', comAviso);
  loja.justificarLeitura('Conferido no local');
  assert.deepEqual(situacao('A'), LIVRE);
  loja.confirmarNaColeta('leituraParcialConfirmada', true);
  assert.deepEqual([situacao('A'), situacao('B')[0]], [LIVRE, false]);
});

test('a parcela que perdeu ambientes na releitura pede consolidar de novo na torre dela, e não na outra', () => {
  const trocada = previa => ({ ...previa, ambientes: [quarto(previa.fontes[0].id, '103', 1)] }), semUma = previa => ({ ...previa, ambientes: previa.ambientes.slice(1) });
  for (const mudar of [semUma, trocada]) {
    consolidado([quarto('A', '101', 1), quarto('A', '102', 1)]);
    reler('A', mudar);
    const [completo, pessoas, , mensagens] = situacao('A');
    assert.deepEqual([completo, pessoas, mensagens.includes('Consolide novamente os ambientes: a parcela tem origens misturadas ou não identificadas.')], [false, null, true]);
    duasTorres();
    reler('B', mudar);
    assert.deepEqual(situacao('A'), LIVRE);
  }
});

test('o estudo reaberto pede reler a torre escolhida, e não a que está fora da conta', () => {
  duasTorres();
  reabrir();
  const pedeReler = torre => situacao(torre)[3].includes('Recolha e confira a arquitetura vinculada para atualizar este estudo aberto.');
  assert.deepEqual([pedeReler('A'), pedeReler('B')], [true, true]);
  reler('A');
  assert.ok(situacao('A')[3].includes(POR_CONSOLIDAR), 'Relida, ainda falta consolidar');
  loja.consolidar();
  assert.deepEqual([situacao('A'), pedeReler('B')], [LIVRE, true]);
});

test('com a água informada à mão, os resíduos também só cobram a torre escolhida', () => {
  duasTorres('manual');
  editar('B101', { dormitorios: 5 });
  loja.consolidar();
  assert.deepEqual(situacao('A'), [true, 40, 2, []]);
  assert.deepEqual(situacao('B'), [false, 40, null, [CINCO('B'), POR_CONSOLIDAR]]);
});

test('sem origem escolhida, todas as pendências continuam à vista', () => {
  duasTorres();
  editar('B101', { dormitorios: 5 });
  loja.consolidar();
  assert.ok(situacao('')[3].includes(CINCO('B')));
});
