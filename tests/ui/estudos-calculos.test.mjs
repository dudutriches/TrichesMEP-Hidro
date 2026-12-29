import test from 'node:test';
import assert from 'node:assert/strict';

import * as motor from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/calculos.mjs';
import * as catalogo from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/catalogo.mjs';
import { escreverMemoria } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/memoria.mjs';
import { porQueNaoAtende, totalDe } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/escrita.mjs';
import { gerarMemorial } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/impressao.mjs';
import { completarEstudo } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/documento.mjs';
import { consolidarAmbientes } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/arquitetura.mjs';
const parcela = (criterio = 'multifam', quantidade = 20, extra = {}) => ({ id: 'p1', criterio, quantidade, repeticoes: 1, ...extra });
const estudo = () => ({ populacao: { parcelas: [parcela()] }, consumo: { complementos: {}, adotadoLdia: 8000 }, reservatorios: { dias: 2, inferiorPercentual: 60, rtiL: 5000, configuracao: 'dividido', adotados: {} }, residuos: { unidades: { u2: 10 }, testadaM: 12 } });
const residuos = extra => motor.calcularResiduos({ unidades: { u2: 10 }, testadaM: 12, ...extra });

test('separa 40 pessoas para água, 8000 L/dia e 30 pessoas para resíduos', () => {
  const r = motor.calcularEstudo(estudo());
  assert.equal(r.populacao.pessoasAgua, 40);
  assert.equal(r.consumo.estimadoLdia, 8000);
  assert.equal(r.residuos.populacao, 30);
  assert.equal(r.reservatorios.consumoL, 16000);
  assert.equal(r.reservatorios.inferiorL, 9600);
  assert.equal(r.reservatorios.superiorL, 11400);
  assert.equal(r.reservatorios.unicoL, 21000);
  assert.equal(r.completo, true);
});

test('preserva coeficientes dos 38 usos, sem ceil por parcela, e só soma na população o que é pessoa', () => {
  const casos = [
    ['multifam', 2, 400], ['unifam', 2, 400], ['coletiva', 4, 1200], ['transit', 2, 240],
    ['reuniaoSent', 1, 5], ['reuniaoPe', 2, 10], ['saudeInter', 1, 120], ['saudeSemInter', 1, 10],
    ['educacional', 1, 25], ['comercial', 0.1333, 6.665], ['alimentacao', 1, 25], ['lavacao', 1, 150],
    ['automotivo', 0.1, 5], ['estacionamento', 1, 5], ['mercado', 0.5, 2.5], ['deposito', 0.02, 1],
    ['petSaude', 1, 25], ['cavalarica', 1, 100], ['lavanderia', 1, 30], ['cozinhaSaude', 1, 25],
    ['areasAdmin', 0.1333, 6.665], ['casanBaln', 2, 500], ['casanDemais', 2, 400], ['casanAeroporto', 1, 15],
    ['casanBanheiro', 1, 25], ['casanBar', 1, 15], ['casanColegioInterno', 1, 180], ['casanEscola', 1, 80],
    ['casanEscritorio', 1, 50], ['casanHospEmp', 1, 50], ['casanHospResid', 1, 400], ['casanHotelHosp', 1, 200],
    ['casanHotelEmp', 1, 50], ['casanIndustria', 1, 100], ['casanLavanderia', 1, 3000], ['casanLojas', 1, 60],
    ['casanRestaurante', 1, 40], ['custom', 3, 270],
  ];
  // Refeições, veículos, animais, cavalos, quilos de roupa e máquinas.
  const foraDaPopulacao = ['alimentacao', 'lavacao', 'estacionamento', 'petSaude', 'cavalarica', 'lavanderia', 'cozinhaSaude', 'casanLavanderia', 'casanRestaurante'];
  assert.equal(catalogo.ocupacoes?.length, 38);
  for (const [id, contagem, litros] of casos) {
    const r = motor.calcularPopulacao([parcela(id, 1, id === 'custom' ? { perBed: 3, perCap: 90 } : {})]);
    assert.equal(r.ok, true, id);
    assert.equal(r.parcelas[0].populacao, contagem, id);
    assert.equal(r.pessoasAgua, foraDaPopulacao.includes(id) ? 0 : contagem, id);
    assert.ok(Math.abs(r.consumoLdia - litros) < 1e-10, id);
  }
});

test('refeição, veículo e máquina levam o termo do critério e não somam na população; o consumo é o mesmo', () => {
  const s = estudo();
  s.populacao.parcelas = [parcela(), parcela('alimentacao', 149), parcela('estacionamento', 30), parcela('casanLavanderia', 2), parcela('custom', 4, { perBed: 2, perCap: 100 })];
  const linhas = r => r.populacao.parcelas.map(p => [p.populacao, p.criterioAdotado.termo, p.consumoLdia]);
  const r = motor.calcularEstudo(s);
  assert.deepEqual(linhas(r), [[40, 'habitantes', 8000], [149, 'refeições', 3725], [30, 'veículos', 150], [2, 'máquinas', 6000], [8, 'pessoas', 800]]);
  assert.equal(r.populacao.pessoasAgua, 48);
  assert.equal(r.consumo.pessoasAgua, 48);
  assert.equal(r.consumo.estimadoLdia, 18675);
  s.populacao = { modo: 'manual', manual: { pessoas: 80, perCap: 150 }, parcelas: [] };
  assert.deepEqual(linhas(motor.calcularEstudo(s)), [[80, 'pessoas', 12000]]);
  assert.equal(motor.calcularEstudo(s).consumo.pessoasAgua, 80);
});

test('comercial principal 7,5 m² conserva 0,99975 pessoas e 49,9875 L/dia', () => {
  const r = motor.calcularPopulacao([parcela('comercial', 7.5)]);
  assert.ok(Math.abs(r.pessoasAgua - 0.99975) < 1e-10);
  assert.ok(Math.abs(r.consumoLdia - 49.9875) < 1e-10);
});

test('complementos arredondam áreas e lojas para cima e somam lavanderia sem pessoas', () => {
  const s = estudo();
  s.consumo.complementos = { areasComunsM2: 1.1, lojasM2: 7.51, lojasDivisor: 7.5, zeladores: 2, lavanderiaMaquinas: 1, lavanderiaLmaquina: 3000 };
  const r = motor.calcularConsumo(s);
  assert.equal(r.pessoasAgua, 46);
  assert.equal(r.estimadoLdia, 11510);
  assert.deepEqual(r.complementos.map(c => c.id), ['areasComuns', 'lojas', 'zeladoria', 'lavanderia']);
  assert.ok(r.complementos.every(c => escreverMemoria(c.memoria)));
});

test('consumo adotado permanece distinto e alimenta reserva única', () => {
  const s = estudo(); s.consumo.adotadoLdia = 9000; s.reservatorios.configuracao = 'unico';
  const r = motor.calcularEstudo(s);
  assert.equal(r.consumo.estimadoLdia, 8000);
  assert.equal(r.consumo.adotadoLdia, 9000);
  assert.equal(r.reservatorios.unicoL, 23000);
  assert.deepEqual(r.reservatorios.grupos.map(g => g.id), ['unico']);
});

test('consumo adotado abaixo do estimado, arredondado ao litro como o botão o adota, é apontado sem virar pendência', () => {
  const s = estudo(); s.populacao.parcelas = [parcela('multifam', 40)];
  const r = motor.calcularEstudo(s);
  assert.deepEqual([r.consumo.estimadoLdia, r.consumo.adotadoLdia, r.consumo.adotadoAbaixoDoEstimado], [16000, 8000, true]);
  assert.deepEqual([r.completo, r.pendencias], [true, []]);
  // 62 m² × 6,665 L = 413,23 L/dia, que o botão adota como 413; 61 m² dão 406,565, adotados como 407.
  for (const [m2, adotadoLdia, abaixo] of [[62, 413, false], [62, 412, true], [61, 407, false], [61, 406, true], [62, 5000, false], [62, null, false], [null, 1, false]]) {
    s.populacao.parcelas = [parcela('comercial', m2)]; s.consumo.adotadoLdia = adotadoLdia;
    assert.equal(motor.calcularConsumo(s).adotadoAbaixoDoEstimado, abaixo, `${m2} m², ${adotadoLdia} L/dia`);
  }
});

test('consumo estimado só alimenta reservatórios após adoção explícita', () => {
  const s = estudo(); s.consumo.adotadoLdia = null;
  let r = motor.calcularEstudo(s);
  assert.equal(r.consumo.estimadoLdia, 8000);
  assert.equal(r.consumo.adotadoLdia, null);
  assert.equal(r.reservatorios.consumoL, null);
  assert.equal(r.completo, false);
  assert.ok(r.consumo.pendencias.some(p => p.campo === 'consumo.adotadoLdia'));
  assert.equal(s.consumo.adotadoLdia, null);
  s.consumo.adotadoLdia = 8000;
  r = motor.calcularEstudo(s);
  assert.equal(r.reservatorios.consumoL, 16000);
  assert.equal(r.completo, true);
});

test('consumo adotado ausente difere de zero explícito e resultado forjado não supre adoção', () => {
  const s = estudo(); delete s.consumo.adotadoLdia;
  s.resultado = { consumo: { adotadoLdia: 8000 }, reservatorios: { consumoL: 16000 }, completo: true };
  const ausente = motor.calcularEstudo(s);
  assert.equal(ausente.consumo.estimadoLdia, 8000);
  assert.equal(ausente.consumo.adotadoLdia, null);
  assert.equal(ausente.reservatorios.consumoL, null);
  s.consumo.adotadoLdia = 0;
  const zero = motor.calcularEstudo(s);
  assert.equal(zero.consumo.adotadoLdia, 0);
  assert.equal(zero.reservatorios.consumoL, 0);
  assert.equal(zero.consumo.pendencias.some(p => p.campo === 'consumo.adotadoLdia'), false);
});

test('repetição explícita multiplica somente a parcela e conserva entrada', () => {
  const p = [parcela('multifam', 2, { repeticoes: 10 })]; const antes = structuredClone(p);
  assert.equal(motor.calcularPopulacao(p).pessoasAgua, 40);
  assert.deepEqual(p, antes);
});

test('entrada inválida e estouro não produzem totais definitivos', () => {
  for (const quantidade of [null, NaN, -1, Infinity, '20', Number.MAX_SAFE_INTEGER]) {
    const r = motor.calcularPopulacao([parcela('multifam', quantidade)]);
    assert.equal(r.ok, false, String(quantidade)); assert.equal(r.pessoasAgua, null); assert.ok(r.pendencias.length);
  }
  for (const p of [parcela('inexistente'), parcela('custom'), parcela('multifam', 1, { repeticoes: 0 }), parcela('multifam', 1, { repeticoes: 1.5 })])
    assert.equal(motor.calcularPopulacao([p]).ok, false);
  assert.equal(motor.calcularPopulacao([]).ok, false);
});

test('opcional apagado (null) vale como não informado: útil igual ao nominal e zeladoria pelo per capita residencial', () => {
  const s = estudo();
  s.reservatorios.adotados.inf = [{ marca: 'Fortlev', tamanhoL: 5000, quantidade: 2, utilL: null }];
  s.consumo.complementos = { zeladores: 1, zeladoriaLdiaPorPessoa: null };
  const r = motor.calcularEstudo(s);
  assert.equal(r.reservatorios.grupos.find(g => g.id === 'inf').adotadoL, 10000);
  assert.equal(r.consumo.complementos.find(p => p.id === 'zeladoria').consumoLdia, 200);
  assert.deepEqual(r.pendencias.filter(p => /utilL|zeladoria/.test(p.campo)), []);
});

test('volume útil recusado pela tela não vale zero: a pendência é a do campo, sem falta de capacidade inventada', () => {
  const s = estudo(); s.reservatorios.adotados.inf = [{ marca: 'Fortlev', tamanhoL: 10000, quantidade: 1, utilL: '9.600' }];
  const r = motor.calcularEstudo(s), inf = r.reservatorios.grupos.find(g => g.id === 'inf');
  assert.deepEqual(r.pendencias.map(p => p.campo), ['reservatorios.adotados.inf.0.utilL']);
  assert.deepEqual([inf.atende, porQueNaoAtende(inf.adotados, inf.sobraL), totalDe(inf.adotados, inf.adotadoL)], [false, 'Configuração com pendência', null]);
});

test('parcela inferior recusada pela tela sai do memorial como não informada, sem "%"', () => {
  const s = completarEstudo(estudo()); s.reservatorios.inferiorPercentual = 'x';
  assert.match(gerarMemorial({ estudo: s, memorial: 'integrado' }), /Inferior = reserva × parcela não informada\./);
});

test('complemento com entrada pendente fica sem conta e sem memória, sem pendência em cascata', () => {
  const s = estudo(); s.consumo.complementos = { lojasM2: 30, lojasDivisor: 0, zeladores: null };
  const r = motor.calcularEstudo(s);
  const lojas = r.consumo.complementos.find(p => p.id === 'lojas'), zeladoria = r.consumo.complementos.find(p => p.id === 'zeladoria');
  assert.deepEqual([lojas.consumoLdia, lojas.memoria, zeladoria.consumoLdia, zeladoria.memoria], [null, null, null, null]);
  assert.deepEqual(r.pendencias.filter(p => p.campo.startsWith('consumo.')).map(p => p.campo), ['consumo.lojasDivisor', 'consumo.zeladores']);
});

test('todo critério do catálogo, menos o personalizado, traz os dois coeficientes', () => {
  // Sem coeficiente, a parcela vira pendência no cálculo; aqui o catálogo é conferido antes de chegar à tela.
  for (const regra of catalogo.ocupacoes.filter(o => o.id !== catalogo.CRITERIO_PERSONALIZADO))
    assert.ok(Number.isFinite(regra.perBed) && Number.isFinite(regra.perCap), regra.id);
});

test('marca com nome de membro de Object vinda do arquivo vira pendência, sem derrubar o cálculo', () => {
  for (const marca of ['constructor', '__proto__', 'toString']) {
    const s = estudo(); s.reservatorios.adotados.inf = [{ marca, tamanhoL: 5000, quantidade: 2 }];
    let r; assert.doesNotThrow(() => { r = motor.calcularEstudo(s); }, marca);
    assert.ok(r.pendencias.some(p => p.campo === 'reservatorios.adotados.inf.0.marca'), marca);
  }
});

test('reserva insuficiente usa volume útil e registra déficit', () => {
  const s = estudo(); s.reservatorios.adotados.inf = { marca: 'Fortlev', tamanhoL: 5000, quantidade: 2, utilL: 4500 };
  const r = motor.calcularEstudo(s);
  const g = r.reservatorios.grupos.find(g => g.id === 'inf');
  assert.equal(g.adotadoL, 9000); assert.equal(g.sobraL, -600); assert.equal(g.atende, false);
  assert.equal(r.completo, false); assert.ok(r.pendencias.some(p => p.campo.includes('inf')));
});

test('catálogo e personalizado preservam escolhas, células e dimensões disponíveis', () => {
  const r = motor.calcularReservatorios({ dias: 2, inferiorPercentual: 60, rtiL: 0, configuracao: 'unico', adotados: { unico: [{ marca: 'Personalizado', tamanhoL: 4000, quantidade: 3 }, { marca: 'Fortlev · Cisterna', tamanhoL: 5000, quantidade: 1 }] } }, 8000);
  assert.equal(r.ok, true); assert.equal(r.grupos[0].adotadoL, 17000);
  assert.equal(r.grupos[0].adotados[1].dimensoes.a, 1.51);
  assert.ok(r.grupos[0].configuracoes.length > 3);
});

test('sugestão automática conserva preferência por duas células e não adota cisterna especial', () => {
  const r = motor.calcularReservatorios({ dias: 2, configuracao: 'unico' }, 8000);
  const g = r.grupos[0];
  assert.equal(g.adotados[0].tamanhoL, 10000); assert.equal(g.adotados[0].quantidade, 2);
  assert.equal(g.adotados[0].marca, 'Fortlev'); assert.equal(g.adotadoL, 20000);
});

test('o cálculo diz se o tanque e o contentor são sugestão ou adoção do responsável', () => {
  const unico = (adotados, consumoLdia = 8000) => motor.calcularReservatorios({ configuracao: 'unico', adotados: { unico: adotados } }, consumoLdia).grupos[0];
  const daSugestao = { marca: 'Fortlev', tamanhoL: 10000, quantidade: 2 };
  assert.equal(unico(null).sugerido, true);
  assert.equal(unico([daSugestao]).sugerido, false, 'A mesma configuração, escolhida pelo responsável, é adoção');
  assert.equal(unico([]).sugerido, false, 'Lista vazia também é do responsável');
  assert.equal(unico(null, 0).sugerido, false, 'Sem volume, nada é sugerido');
  assert.equal(escreverMemoria(unico(null).memoria), 'Único: necessário 16.000 L; sugerido 20.000 L úteis; sobra 4.000 L.');
  assert.equal(escreverMemoria(unico([daSugestao]).memoria), 'Único: necessário 16.000 L; adotado 20.000 L úteis; sobra 4.000 L.');
  // Vidro em PEV e fração sem volume não têm contentor que o responsável possa adotar.
  const fluxos = entrada => residuos(entrada).fluxos.map(f => [f.fracao, f.sugerido]);
  assert.deepEqual(fluxos({ populacao: 600, coletaSeletivaVidro: false, adotados: { 'residencial:seco': { tamanhoL: 1000, quantidade: 8 } } }),
    [['rejeito', true], ['seco', false], ['vidro', false], ['organico', true]]);
  assert.deepEqual(fluxos({ populacao: 0 }), [['rejeito', false], ['seco', false], ['vidro', false], ['organico', false]]);
});

/** O grupo de reservatório do consumo dado, com as pendências que são dele. Sem `adotados`, vale a sugestão. */
const reservatorio = (id, consumoLdia, adotados = null) => {
  const r = motor.calcularReservatorios({ configuracao: id === 'unico' ? 'unico' : 'dividido', adotados: { [id]: adotados } }, consumoLdia);
  return { ...r.grupos.find(g => g.id === id), avisos: r.pendencias.filter(p => p.campo.split('.').includes(id)) };
};
const configuracaoCurta = c => [c.marca, c.quantidade, c.tamanhoL];

test('a sugestão é a de menor sobra dentro do limite de células, e a que passa dele fica na lista, marcada', () => {
  // Pela sobra, sem olhar o limite, sairiam 11 × 20.000 L embaixo e 4 × 20.000 L em cima e no único.
  for (const [id, consumoLdia, sugestao] of [['inf', 180000, ['Bakof Tec', 9, 25000]], ['sup', 95000, ['Fortlev', 3, 30000]], ['unico', 38000, ['Fortlev', 3, 30000]]]) {
    const g = reservatorio(id, consumoLdia);
    assert.deepEqual(g.adotados.map(configuracaoCurta), [sugestao], id);
    assert.deepEqual(g.avisos, [], id);
  }
  assert.deepEqual(reservatorio('unico', 38000).configuracoes.map(c => [...configuracaoCurta(c), c.limiteExcedido]),
    [['Fortlev', 3, 30000, undefined], ['Acqualimp', 4, 20000, 3], ['Bakof Tec', 3, 30000, undefined]]);
  assert.deepEqual(reservatorio('inf', 180000).configuracoes.filter(c => c.limiteExcedido).map(c => [...configuracaoCurta(c), c.limiteExcedido]), [['Acqualimp', 11, 20000, 10]]);
  const adotado = reservatorio('unico', 38000, [{ marca: 'Acqualimp', tamanhoL: 20000, quantidade: 4 }]);
  assert.deepEqual(adotado.configuracoes.map(configuracaoCurta), reservatorio('unico', 38000).configuracoes.map(configuracaoCurta));
  assert.ok(adotado.configuracoes.every(c => !c.limiteExcedido), 'A lista de quem já adotou sai sem a marca');
});

test('sem tanque dentro do limite de células, a sugestão continua, e a pendência diz o que resolve', () => {
  for (const [id, consumoLdia, mensagem] of [
    ['inf', 300000, 'Reservatório inferior: nenhum tanque do catálogo atende com até 10 células. A sugestão tem 12 × 30.000 L. Adote a configuração do projeto em “Adicionar tanque inferior”.'],
    ['sup', 113000, 'Reservatório superior: nenhum tanque do catálogo atende com até 3 células. A sugestão tem 5 × 20.000 L. Adote a configuração do projeto em “Adicionar tanque superior”.'],
    ['unico', 200000, 'Reservatório único: nenhum tanque do catálogo atende com até 3 células. A sugestão tem 20 × 20.000 L. Adote a configuração do projeto em “Adicionar tanque único”.'],
  ]) {
    const g = reservatorio(id, consumoLdia);
    assert.deepEqual(g.avisos, [{ campo: `reservatorios.adotados.${id}`, mensagem }]);
    assert.equal(g.sugerido, true, id);
    assert.equal(g.atende, true, 'A capacidade basta: o que falta é a escolha do responsável');
    // A sugestão leva a marca do limite, como a alternativa igual a ela na lista.
    const [{ marca, tamanhoL, quantidade, limiteExcedido }] = g.adotados;
    assert.equal(limiteExcedido, id === 'inf' ? 10 : 3, id);
    // Adotar resolve, inclusive a própria sugestão: a escolha do responsável não tem limite de células.
    for (const adotado of [{ marca, tamanhoL, quantidade }, { marca: catalogo.MARCA_PERSONALIZADA, tamanhoL: 10000, quantidade: 60 }]) {
      const comAdocao = reservatorio(id, consumoLdia, [adotado]);
      assert.deepEqual(comAdocao.avisos, [], id);
      assert.ok(!('limiteExcedido' in comAdocao.adotados[0]), id);
    }
  }
  assert.deepEqual(reservatorio('unico', 0).avisos, [], 'Sem volume não há o que adotar');
});

test('não aceita reserva inválida, marca falsa nem capacidade útil maior que nominal', () => {
  for (const entrada of [{ dias: -1 }, { dias: null }, { inferiorPercentual: 101 }, { rtiL: NaN }, { configuracao: 'outra' }, { configuracao: 'unico', adotados: { unico: { marca: 'Inexistente', tamanhoL: 5000, quantidade: 2 } } }, { configuracao: 'unico', adotados: { unico: { marca: 'Fortlev', tamanhoL: 5000, quantidade: 2, utilL: 6000 } } }])
    assert.equal(motor.calcularReservatorios(entrada, 8000).ok, false);
  assert.equal(motor.calcularReservatorios({}, null).ok, false);
});

const NAO_NEGATIVO = 'número finito não negativo dentro da faixa segura.', NAO_NEGATIVO_INTEIRO = 'número finito não negativo, inteiro dentro da faixa segura.';
const POSITIVO = 'número finito positivo dentro da faixa segura.', POSITIVO_INTEIRO = 'número finito positivo, inteiro dentro da faixa segura.';

test('a pendência chama o campo pelo rótulo da tela, com a parcela, o tanque ou a fração na frente; o endereço fica em campo', () => {
  const contentor = 'residuos.adotados.residencial';
  for (const [mudar, ...esperadas] of [
    // Com o consumo adotado vazio, o reservatório não repete a pendência dele.
    [s => { s.populacao = { modo: 'manual', manual: { pessoas: null, perCap: null } }; s.consumo.adotadoLdia = null; },
      ['populacao.manual.pessoas', `Informe População informada (pessoas): ${NAO_NEGATIVO}`],
      ['populacao.manual.perCap', `Informe Consumo por pessoa (L/pessoa·dia): ${POSITIVO}`],
      ['consumo.adotadoLdia', 'Aplique explicitamente o consumo estimado ou informe o consumo adotado em L/dia.']],
    [s => { s.consumo.adotadoLdia = -1; }, ['consumo.adotadoLdia', `Informe Consumo adotado (L/dia): ${NAO_NEGATIVO}`]],
    [s => { s.populacao.parcelas = [parcela('multifam', null, { descricao: 'Torre A' }), parcela('custom', 3), parcela('inexistente'), parcela('multifam', 1, { repeticoes: 1.5 })]; },
      ['populacao.parcelas.0.quantidade', `Parcela 1 (Torre A): Informe Quantidade da parcela: ${NAO_NEGATIVO}`],
      ['populacao.parcelas.1.perBed', `Parcela 2: Informe Pessoas por unidade: ${POSITIVO}`],
      ['populacao.parcelas.1.perCap', `Parcela 2: Informe Consumo por pessoa (L/dia): ${POSITIVO}`],
      ['populacao.parcelas.2.criterio', 'Parcela 3: Escolha um critério de população disponível.'],
      ['populacao.parcelas.3.repeticoes', `Parcela 4: Informe Repetições da parcela: ${POSITIVO_INTEIRO}`]],
    [s => { s.consumo.complementos = { areasComunsM2: null, lojasM2: null, lojasDivisor: null, zeladores: 1.5, zeladoriaLdiaPorPessoa: 0, lavanderiaMaquinas: 1.5, lavanderiaLmaquina: null }; },
      ['consumo.areasComunsM2', `Informe Áreas comuns manuais (m²): ${NAO_NEGATIVO}`],
      ['consumo.lojasM2', `Informe Lojas complementares manuais (m²): ${NAO_NEGATIVO}`],
      ['consumo.lojasDivisor', `Informe Área por pessoa nas lojas (m²/pessoa): ${POSITIVO}`],
      ['consumo.zeladores', `Informe Zeladoria (pessoas): ${NAO_NEGATIVO_INTEIRO}`],
      ['consumo.lavanderiaMaquinas', `Informe Lavanderia (máquinas): ${NAO_NEGATIVO_INTEIRO}`],
      ['consumo.lavanderiaLmaquina', `Informe Lavanderia (L/máquina·dia): ${POSITIVO}`],
      ['consumo.zeladoriaLdiaPorPessoa', `Informe Consumo zeladoria (L/pessoa·dia, opcional): ${POSITIVO}`]],
    [s => { Object.assign(s.reservatorios, { dias: null, inferiorPercentual: null, rtiL: null }); },
      ['reservatorios.dias', `Informe Autonomia (dias): ${POSITIVO}`],
      ['reservatorios.inferiorPercentual', `Informe Parcela inferior (%): ${NAO_NEGATIVO}`],
      ['reservatorios.rtiL', `Informe RTI informada (L): ${NAO_NEGATIVO}`]],
    // Enquanto falta o volume, o útil, a marca e a capacidade não têm o que conferir.
    [s => { s.reservatorios.adotados.sup = [{ marca: 'Fortlev', tamanhoL: null, quantidade: 1 }]; },
      ['reservatorios.adotados.sup.0.tamanhoL', 'Tanque superior 1: escolha o volume.']],
    [s => { s.reservatorios.adotados.sup = [{ marca: 'Fortlev', tamanhoL: 7500, quantidade: 2 }, { marca: 'Personalizado', tamanhoL: 0, quantidade: null }]; },
      ['reservatorios.adotados.sup.1.tamanhoL', `Informe Tanque superior 2: volume (L): ${POSITIVO}`],
      ['reservatorios.adotados.sup.1.quantidade', `Informe Tanque superior 2: quantidade: ${POSITIVO_INTEIRO}`]],
    [s => { s.reservatorios.adotados = { inf: [{ marca: 'Fortlev', tamanhoL: 1234, quantidade: 1 }], sup: [{ marca: 'Personalizado', tamanhoL: 5000, quantidade: 1, utilL: 6000 }, { marca: 'Personalizado', tamanhoL: 5400, quantidade: 1, utilL: 0 }] }; },
      ['reservatorios.adotados.inf.0.marca', 'Tanque inferior 1: marca e volume não correspondem ao catálogo da referência.'],
      ['reservatorios.inf', 'Reservatório inferior: capacidade insuficiente, faltam 8.366 L.'],
      ['reservatorios.adotados.sup.0.utilL', 'Tanque superior 1: volume útil não pode superar a capacidade nominal.'],
      ['reservatorios.adotados.sup.1.utilL', `Informe Tanque superior 2: volume útil por tanque (L, opcional): ${POSITIVO}`],
      ['reservatorios.sup', 'Reservatório superior: capacidade insuficiente, faltam 5.400 L.']],
    [s => { Object.assign(s.residuos, { populacao: -1, unidades: { u1: 1.5, u2: 1.5 }, testadaM: null, alturaSacosM: 0, comercial: { ativo: true, tipo: 0, areaM2: null, frequencias: { seco: 1, rejeito: 6, organico: 2 } } }); },
      ['residuos.unidades.u1', `Informe Unidades de 1 dormitório: ${NAO_NEGATIVO_INTEIRO}`],
      ['residuos.unidades.u2', `Informe Unidades de 2 dormitórios: ${NAO_NEGATIVO_INTEIRO}`],
      ['residuos.populacao', `Informe População residencial adotada para resíduos (pessoas): ${NAO_NEGATIVO}`],
      ['residuos.testadaM', `Informe Testada do depósito (m): ${NAO_NEGATIVO}`],
      ['residuos.alturaSacosM', `Informe Altura para sacos (m): ${POSITIVO}`],
      ['residuos.comercial.areaM2', `Informe Área comercial (m²): ${NAO_NEGATIVO}`]],
    // 81 pessoas × 5,8 = 469,8 L de rejeito, e um contentor de 240 L. Sem a quantidade ou a capacidade, não há total a comparar.
    [s => { s.residuos.unidades = { u2: 27 }; s.residuos.adotados = { 'residencial:rejeito': { tamanhoL: 240, quantidade: 1 }, 'residencial:seco': { tamanhoL: 1000, quantidade: null }, 'residencial:organico': { quantidade: 2 } }; },
      [`${contentor}:rejeito`, 'Rejeito · Residencial: capacidade insuficiente, faltam 229,8 L.'],
      [`${contentor}:seco.quantidade`, `Informe Recicláveis secos · Residencial: quantidade de contentores: ${POSITIVO_INTEIRO}`],
      [`${contentor}:organico.tamanhoL`, `Informe Orgânicos · Residencial: capacidade por contentor (L): ${POSITIVO}`]],
    [s => { Object.assign(s.populacao, { adotadaAgua: -1, adotadaResiduos: -1 }); },
      ['populacao.adotadaAgua', `Informe População de água registrada (pessoas, informativo): ${NAO_NEGATIVO}`],
      ['populacao.adotadaResiduos', `Informe População resíduos a transferir (pessoas, opcional): ${NAO_NEGATIVO}`]],
  ]) {
    const s = estudo(); mudar(s);
    assert.deepEqual(motor.calcularEstudo(s).pendencias.map(p => [p.campo, p.mensagem]), esperadas);
  }
  assert.equal(motor.calcularReservatorios({}, null).pendencias.length, 0, 'Sem consumo, quem diz é o consumo');
  assert.equal(motor.calcularReservatorios({}, -1).pendencias[0].mensagem, `Informe Consumo adotado (L/dia): ${NAO_NEGATIVO}`);
});

const numeros = (no, caminho) => no !== null && typeof no === 'object' ? Object.entries(no).flatMap(([chave, valor]) => numeros(valor, [...caminho, chave]))
  : no === null || typeof no === 'number' ? [caminho] : [];

test('o campo de número em branco gera só a pendência que o pede; fora da faixa é só o resultado que existe', () => {
  const s = completarEstudo(estudo());
  s.populacao = { ...s.populacao, modo: 'manual', manual: { pessoas: 40, perCap: 200 } };
  s.reservatorios.adotados = { inf: [{ marca: 'Personalizado', tamanhoL: 9600, quantidade: 1, utilL: 9600 }], sup: [{ marca: 'Personalizado', tamanhoL: 11400, quantidade: 1, utilL: 11400 }], unico: null };
  Object.assign(s.residuos.comercial, { ativo: true, areaM2: 100, vidroL: 10 });
  const completo = motor.calcularEstudo(s);
  assert.deepEqual(completo.pendencias, []);
  s.residuos.adotados = Object.fromEntries(completo.residuos.fluxos.map(({ chave, adotado: { tamanhoL, quantidade } }) => [chave, { tamanhoL, quantidade }]));
  let pedidos = 0;
  for (const caminho of numeros(s, [])) {
    const alterado = structuredClone(s), chave = caminho.at(-1);
    caminho.slice(0, -1).reduce((no, parte) => no[parte], alterado)[chave] = null;
    const campos = motor.calcularEstudo(alterado).pendencias.map(p => p.campo);
    if (!campos.length) continue; // Opcional, ou guardado sem entrar na conta.
    assert.deepEqual(campos.map(campo => campo.split('.').at(-1)), [chave], caminho.join('.'));
    pedidos++;
  }
  assert.ok(pedidos > 40, String(pedidos));
  const foraDaFaixa = residuos({ populacao: Number.MAX_SAFE_INTEGER }).pendencias.filter(p => p.mensagem === 'O resultado excede a faixa numérica segura.');
  assert.deepEqual(foraDaFaixa.map(p => p.campo), ['seco', 'rejeito', 'organico', 'vidro'].map(fracao => `residuos.residencial.${fracao}`));
});

test('nenhum número ausente ou inválido do estudo põe o endereço interno numa mensagem', () => {
  const ambiente = (id, adotado) => ({ id, origem: { fonteId: 'v1' }, lido: { nome: 'Sala', numero: id }, adotado: { incluir: true, revisado: true, ...adotado }, pendencias: [] });
  const s = completarEstudo(estudo());
  s.coleta = { ...s.coleta, fonteSelecionadaId: 'v1', fontes: [{ id: 'v1' }] };
  s.ambientes = [ambiente('1', { uso: 'dormitorio', dormitorios: 1, unidadeId: '101', criterio: 'custom', perBed: 2, perCap: 200 }), ambiente('2', { uso: 'areaComum', areaM2: 10 }),
    ambiente('3', { uso: 'loja', areaM2: 10 }), ambiente('4', { uso: 'ocupacao', criterio: 'custom', quantidade: 3, perBed: 1, perCap: 50 })];
  s.populacao.manual = { pessoas: 40, perCap: 200 };
  s.reservatorios.adotados = { inf: [{ marca: 'Personalizado', tamanhoL: 9600, quantidade: 1, utilL: 9600 }], sup: [{ marca: 'Fortlev', tamanhoL: 7500, quantidade: 2 }], unico: null };
  Object.assign(s.residuos.comercial, { ativo: true, areaM2: 100, vidroL: 10 });
  s.residuos.adotados = { 'residencial:seco': { tamanhoL: 240, quantidade: 2 }, 'comercial:rejeito': { tamanhoL: 240, quantidade: 1 } };
  const caminhos = ['ambientes', 'populacao', 'consumo', 'reservatorios', 'residuos'].flatMap(secao => numeros(s[secao], [secao]));
  assert.ok(caminhos.length > 50, String(caminhos.length));
  let mensagens = 0;
  for (const modo of ['modelo', 'manual', undefined]) for (const caminho of caminhos) for (const valor of [null, -1, 1.5]) {
    const alterado = structuredClone(s); alterado.populacao.modo = modo;
    caminho.slice(0, -1).reduce((no, chave) => no[chave], alterado)[caminho.at(-1)] = valor;
    const consolidado = consolidarAmbientes(alterado);
    for (const { mensagem } of [...consolidado.coleta.pendencias, ...motor.estimarPopulacaoDoModelo(alterado).pendencias, ...[alterado, consolidado].flatMap(e => motor.calcularEstudo(e).pendencias)]) {
      assert.doesNotMatch(mensagem, /\b(?:populacao|consumo|reservatorios|residuos|ambientes)\.[a-z]/, `${modo} ${caminho.join('.')} = ${valor}`);
      mensagens++;
    }
  }
  assert.ok(mensagens > 300, String(mensagens));
});

test('frequência altera volume acumulado; vidro 4/2 é indicador, não frequência', () => {
  const r = residuos({ frequencias: { seco: 2, rejeito: 6, organico: 2 }, vidroIndicador: 2 });
  assert.equal(r.ok, true);
  assert.deepEqual(r.grupos[0].volumesL, { seco: 195, rejeito: 87, organico: 57, vidro: 60 });
  assert.ok(r.fluxos.every(f => escreverMemoria(f.memoria)));
});

test('mix residencial admite população explícita sem substituir quantidade de unidades', () => {
  assert.equal(residuos({ unidades: { u1: 1, u2: 1, u3: 1, u4: 1 } }).populacao, 14);
  const r = residuos({ populacao: 21 }); assert.equal(r.populacao, 21); assert.equal(r.populacaoUnidades, 30);
});

test('população de resíduos adotada fora da calculada pelas unidades é apontada sem virar pendência', () => {
  const peloBotao = { justificativaPopulacao: 'Critério residencial por unidades de 1/2/3/4 dormitórios da referência.' };
  // As 10 unidades de 2 dormitórios dão 30 pessoas.
  for (const [entrada, lado] of [[{ populacao: 29 }, 'abaixo'], [{ populacao: 0 }, 'abaixo'], [{ populacao: 30 }, null], [{ populacao: 31 }, null], [{}, null],
    [{ populacao: 29, ...peloBotao }, 'abaixo'], [{ populacao: 30, ...peloBotao }, null], [{ populacao: 31, ...peloBotao }, 'acima'], [peloBotao, null],
    [{ populacao: 31, justificativaPopulacao: 'Contagem do síndico.' }, null], [{ populacao: 21, unidades: {}, ...peloBotao }, null],
    [{ populacao: 21, unidades: {} }, null], [{ unidades: {}, comercial: { ativo: true, areaM2: 100, tipo: 1 } }, null]]) {
    const r = residuos(entrada);
    assert.deepEqual([r.foraDasUnidades, r.pendencias], [lado, []], JSON.stringify(entrada));
  }
});

test('comercial aplica n×A×f×K sem normalizar coeficientes e combina por fração', () => {
  const com = { ativo: true, areaM2: 100, tipo: 1, frequencias: { seco: 1, rejeito: 6, organico: 2 }, vidroL: 10, combinar: false };
  const separado = residuos({ comercial: com });
  assert.deepEqual(separado.grupos[1].volumesL, { seco: 294, rejeito: 21, organico: 4.2, vidro: 10 });
  assert.equal(separado.fluxos.length, 8);
  const junto = residuos({ comercial: { ...com, combinar: true } });
  assert.equal(junto.fluxos.length, 4);
  assert.equal(junto.fluxos.find(f => f.fracao === 'seco').volumeL, 684);
  assert.equal(junto.totais.quantidade, 6);
  assert.equal(separado.totais.quantidade, 10);
});

test('660 L fica alternativa mesmo quando teria menor sobra', () => {
  const f = residuos({ populacao: 165 }).fluxos.find(f => f.fracao === 'vidro');
  assert.equal(f.volumeL, 660); assert.equal(f.adotado.tamanhoL, 240);
  assert.ok(f.alternativas.some(a => a.tamanhoL === 660));
});

test('vidro maior que 2000 L sem coleta seletiva vai para PEV sem área falsa', () => {
  const r = residuos({ populacao: 600, coletaSeletivaVidro: false });
  assert.equal(r.fluxos.find(f => f.fracao === 'vidro').adotado.pev, true);
  assert.equal(r.totais.pev, 1); assert.equal(r.totais.porTamanho[660], 0);
});

test('região controla contentor de rejeito acima de 1000 L', () => {
  const sul = residuos({ populacao: 200 }); const norte = residuos({ populacao: 200, regiaoNorte: true });
  assert.deepEqual(sul.fluxos.find(f => f.fracao === 'rejeito').alternativas.map(c => c.tamanhoL), [240]);
  assert.ok(norte.fluxos.find(f => f.fracao === 'rejeito').alternativas.some(c => c.tamanhoL === 1000));
});

test('depósito conserva base, folgas, acesso e limite de profundidade da referência', () => {
  const r = residuos({ testadaM: 12 });
  assert.equal(r.deposito.comprimentoMinimoM, 1.9);
  assert.equal(r.totais.quantidade, 5);
  assert.ok(Math.abs(r.totais.areaPisoM2 - 2.0272) < 1e-10);
  // Quatro colunas: |262−222|=40 cm; três: |194−243|=49 cm.
  assert.equal(r.deposito.larguraM, 2.62); assert.equal(r.deposito.profundidadeM, 2.22);
  assert.equal(r.deposito.manobraM, 0.76); assert.equal(r.deposito.areaM2, 5.8164);
  assert.equal(r.deposito.recuoCaminhao, false);
  assert.equal(residuos({ populacao: 200 }).deposito.recuoCaminhao, true);
});

test('tipos especiais e dados ausentes exigem revisão sem falso completo', () => {
  assert.equal(residuos({ comercial: { ativo: true, areaM2: 100, tipo: 9 } }).ok, false);
  assert.equal(motor.calcularResiduos({}).ok, false);
  for (const extra of [{ populacao: null, unidades: { u1: -1 } }, { populacao: NaN }, { frequencias: { seco: 4 } }, { frequencias: { rejeito: 1 } }, { frequencias: { organico: 6 } }, { vidroIndicador: 3 }, { testadaM: -1 }, { alturaSacosM: 0 }, { comercial: { ativo: true, tipo: 99 } }])
    assert.equal(residuos(extra).ok, false);
});

test('pendências de coleta e ambientes nunca desaparecem do resumo', () => {
  const s = estudo(); s.coleta = { fontes: [{ id: 'a' }], revalidada: false, ocorrenciasDistintasConfirmadas: false, pendencias: [{ campo: 'origem', mensagem: 'Rever origem.' }] };
  s.ambientes = [{ adotado: { incluir: true, revisado: false }, pendencias: [{ campo: 'area', mensagem: 'Área ambígua.' }] }];
  const r = motor.calcularEstudo(s);
  assert.equal(r.completo, false); assert.ok(r.pendencias.length >= 4);
});

test('complementos do modelo somam aos manuais sem contar unidadesModelo novamente', () => {
  const s = estudo(); s.consumo.complementosModelo = { areasComunsM2: 2, lojasM2: 15 };
  s.consumo.complementos = { areasComunsM2: 1, lojasM2: 7.5 };
  s.residuos.unidadesModelo = { u2: 10 };
  const r = motor.calcularEstudo(s);
  assert.equal(r.consumo.estimadoLdia, 8165); assert.equal(r.residuos.populacao, 30);
});

test('memória comercial segue a fração e o valor exibidos', () => {
  const r = residuos({ comercial: { ativo: true, areaM2: 100, tipo: 1 } });
  const f = r.fluxos.find(f => f.grupo === 'comercial' && f.fracao === 'rejeito');
  assert.equal(f.volumeL, 21); assert.ok(escreverMemoria(f.memoria).startsWith('Rejeito:')); assert.ok(escreverMemoria(f.memoria).includes('21 L'));
});

test('adoção manual de contentor preserva escolha explícita 660 L e rejeita déficit', () => {
  const r = residuos({ populacao: 165, adotados: { 'residencial:vidro': { tamanhoL: 660, quantidade: 1 } } });
  assert.equal(r.ok, true); assert.equal(r.fluxos.find(f => f.fracao === 'vidro').adotado.tamanhoL, 660);
  const insuficiente = residuos({ adotados: { 'residencial:seco': { tamanhoL: 240, quantidade: 1 } } });
  assert.equal(insuficiente.ok, false); assert.ok(insuficiente.pendencias.some(p => p.mensagem.includes('insuficiente')));
  assert.equal(residuos({ adotados: { 'residencial:seco': { tamanhoL: 1000, quantidade: 1 } } }).ok, false);
});

test('escolha manual admite tamanho permitido mesmo fora do corte automático de oito peças', () => {
  const r = residuos({ populacao: 500, adotados: { 'residencial:vidro': { tamanhoL: 240, quantidade: 9 } } });
  assert.equal(r.ok, true); assert.equal(r.fluxos.find(f => f.fracao === 'vidro').adotado.totalL, 2160);
});

test('estouros derivados e excesso de contentores exigem revisão sem expandir o croqui', () => {
  assert.equal(residuos({ populacao: Number.MAX_SAFE_INTEGER }).ok, false);
  const r = residuos({ populacao: 100000 });
  assert.equal(r.ok, false); assert.equal(r.deposito.layout, undefined);
  assert.equal(motor.calcularReservatorios({ dias: 2 }, Number.MAX_SAFE_INTEGER).ok, false);
});

test('parcela importada sem confirmação de coleta nunca conclui como estudo manual', () => {
  const s = estudo(); s.populacao.parcelas[0].origemIds = ['vinculo:ambiente'];
  assert.equal(motor.calcularEstudo(s).completo, false);
  s.coleta = { fontes: [], revalidada: true, ocorrenciasDistintasConfirmadas: true, pendencias: [] };
  assert.equal(motor.calcularEstudo(s).completo, false);
});

test('diagnóstico original resolvido por revisão e revalidação permanece na proveniência sem bloquear conclusão', () => {
  const s = estudo();
  s.coleta = { fontes: [{ id: 'arquitetura' }], revalidada: true, pendencias: [] };
  s.ambientes = [{ id: 'a1', adotado: { incluir: true, revisado: true, unidadeId: '101' }, pendencias: ['Unidade não identificada.', { campo: 'area', mensagem: 'Área original ausente.' }] }];
  const antes = structuredClone(s);
  const r = motor.calcularEstudo(s);
  assert.equal(r.completo, true);
  assert.deepEqual(r.pendencias, []);
  assert.deepEqual(s, antes);
});

test('diagnósticos originais ainda não resolvidos chegam à interface como campo e mensagem', () => {
  for (const [revisado, revalidada] of [[false, true], [true, false]]) {
    const s = estudo();
    s.coleta = { fontes: [{ id: 'arquitetura' }], revalidada, pendencias: [] };
    s.ambientes = [{ id: 'a1', adotado: { incluir: true, revisado }, pendencias: ['Unidade não identificada.', { campo: 'area', mensagem: 'Área original ausente.' }] }];
    const antes = structuredClone(s);
    const r = motor.calcularEstudo(s);
    assert.equal(r.completo, false);
    assert.ok(r.pendencias.every(p => typeof p.campo === 'string' && typeof p.mensagem === 'string'));
    // Este ambiente não tem nome nem número: a mensagem leva a identidade dele.
    assert.deepEqual(r.pendencias.filter(p => p.mensagem.startsWith('a1: ')), [
      { campo: 'ambientes.a1.diagnostico.0', mensagem: 'a1: Unidade não identificada.' }, { campo: 'area', mensagem: 'a1: Área original ausente.' }]);
    assert.deepEqual(s, antes);
  }
});

test('revisão da linha nunca elimina pendências adotadas nem exigência de recoleta', () => {
  const s = estudo();
  s.coleta = { fontes: [{ id: 'arquitetura' }], revalidada: true, exigeRecoleta: true, pendencias: [] };
  s.ambientes = [{ id: 'a1', adotado: { incluir: true, revisado: true }, pendencias: ['Diagnóstico original preservado.'] }];
  let r = motor.calcularEstudo(s);
  assert.equal(r.completo, false);
  assert.ok(r.pendencias.some(p => p.campo === 'coleta.exigeRecoleta'));
  s.coleta.exigeRecoleta = false;
  s.coleta.pendencias = [{ campo: 'coleta.leituraParcialConfirmada', mensagem: 'Confirme e justifique a complementação da leitura parcial.' }];
  r = motor.calcularEstudo(s);
  assert.equal(r.completo, false);
  assert.deepEqual(r.pendencias, s.coleta.pendencias);
  assert.deepEqual(s.ambientes[0].pendencias, ['Diagnóstico original preservado.']);
});
