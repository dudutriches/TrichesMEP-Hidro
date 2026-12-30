import { test } from 'node:test';
import assert from 'node:assert/strict';
import { gerarMemorial } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/impressao.mjs';
import { renderizarResultado } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/resultado-tela.mjs';
import { escapar } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/escrita.mjs';
import { novoEstudo } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/documento.mjs';
import { consolidarAmbientes } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/arquitetura.mjs';
import { calcularEstudo } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/calculos.mjs';
// As verificações históricas abaixo mantêm o cálculo anterior por parcelas.
const estudoLegado = () => { const estudo = novoEstudo(); delete estudo.populacao.modo; return estudo; };
test('memorial recalcula adotados; escapa texto e ignora resultado forjado', () => {
  const e=estudoLegado(); e.nome='<img src=x onerror=alert(1)>';e.populacao.parcelas=[{id:'m',descricao:'Residencial',criterio:'multifam',quantidade:20,repeticoes:1}];
  e.consumo.adotadoLdia=9000; e.reservatorios.adotados.inf={marca:'Personalizado',tamanhoL:100,quantidade:1};e.resultado={completo:true,consumo:{adotadoLdia:99999}};
  const html=gerarMemorial({estudo:e,memorial:'integrado',emitidoUtc:'2026-11-04T00:00:00Z'});
  assert.ok(html.includes('&lt;img src=x onerror=alert(1)&gt;'));assert.ok(!html.includes('<img src=x'));assert.ok(!html.includes('99.999'));
  assert.match(html,/9\.000/);assert.match(html,/PRELIMINAR/);assert.match(html,/Pendências/);assert.match(html,/Insuficiente/i);
});
test('resíduos tem critérios, frequências e croqui de depósito', () => {
  const e=estudoLegado();e.residuos.populacao=30;
  const html=gerarMemorial({estudo:e,memorial:'residuos'});
  assert.match(html,/Resíduos sólidos/);assert.match(html,/Frequências/);assert.match(html,/Depósito/);assert.match(html,/recalque-49/);
});
test('escape preserva aspas/apóstrofos e situação usa classe gerada localmente', () => {
  assert.equal(escapar('&<>"\''),'&amp;&lt;&gt;&quot;&#39;');
  const html=renderizarResultado({completo:true,residuos:{ok:true}},'residuos');
  assert.ok(html.includes('class="situacao ok"'));
  assert.ok(!html.includes('${'));
});
test('resumo e memorial incluem população dos complementos no total de água', () => {
  const estudo = estudoLegado();
  estudo.populacao.parcelas = [{
    id: 'residencial', descricao: 'Residencial', criterio: 'multifam',
    quantidade: 20, repeticoes: 1, origemIds: [],
  }];
  estudo.consumo.complementos.zeladores = 2;
  estudo.consumo.complementos.lojasM2 = 75;
  const resultado = calcularEstudo(estudo);
  assert.equal(resultado.populacao.pessoasAgua, 40);
  assert.equal(resultado.consumo.pessoasAgua, 52);
  assert.equal(resultado.consumo.estimadoLdia, 8900);
  const total = /<span>População de água<\/span><strong>52 <small>pessoas<\/small>/;
  assert.match(renderizarResultado(resultado, 'agua'), total);
  const memorial = gerarMemorial({ estudo, memorial: 'integrado' }).replace(/<[^>]+>/g, ' ').replace(/\s+/g, ' ');
  assert.match(memorial, /População de água\s+52\s+pessoas/);
});

test('a parcela sai no termo do critério e o total de população só em pessoas, na tela e no memorial', () => {
  const estudo = estudoLegado();
  estudo.populacao.parcelas = [
    { id: 'r', descricao: 'Residencial', criterio: 'multifam', quantidade: 20, repeticoes: 1 },
    { id: 's', descricao: 'Salão', criterio: 'alimentacao', quantidade: 149, repeticoes: 1 },
    { id: 'c', descricao: 'Sem quantidade', criterio: 'multifam', quantidade: null, repeticoes: 1 },
  ];
  const [comPendencia] = textosDoEstudo(estudo);
  assert.ok(comPendencia.includes(' Sem quantidade Não informado Não informado '));
  estudo.populacao.parcelas.pop();
  const [agua, , integrado] = textosDoEstudo(estudo);
  assert.ok(agua.includes(' População de água 40 pessoas Consumo estimado 11.725 L/dia '));
  assert.ok(agua.includes(' Parcela População água Consumo (L/dia) Memória Residencial 40 habitantes 8.000 '));
  assert.ok(agua.includes(' Salão 149 refeições 3.725 '));
  assert.ok(integrado.includes(' Residência multifamiliar 20 × 1 repetições × 2 40 habitantes 8.000 L/dia Salão Serviços de alimentação 149 × 1 repetições × 1 149 refeições 3.725 L/dia '));
  assert.ok(integrado.includes(' P i população da parcela, em pessoas ou no que o critério conta, como refeições e veículos '));
  assert.ok(integrado.includes(' k i população por unidade da base do critério '));
  assert.ok(integrado.includes(' População das parcelas = 40 pessoas .'));
  assert.ok(integrado.includes(' População de água, incluindo complementos = 40 pessoas .'));
  assert.ok(integrado.includes(' População de água 40 pessoas Parcelas e complementos do estudo '));
  for (const texto of [agua, integrado]) assert.doesNotMatch(texto, /1[48]9 pessoas/);
});

test('a medida que falta sai sem a unidade, na tela e nos memoriais, e a população diz "não informada"', () => {
  const [agua, residuos, integrado, soResiduos] = textosDoEstudo(novoEstudo()), faltam = (texto, trechos) => trechos.filter(trecho => !texto.includes(trecho));
  assert.deepEqual(faltam(agua, [' População de água Não informada Consumo estimado Não informado Consumo adotado Não informado Pendências']), []);
  assert.deepEqual(faltam(residuos, [' População de resíduos Não informada Pendências', ' Manobra: não informada.']), []);
  assert.deepEqual(faltam(integrado, [' População das parcelas = não informada .', ' Consumo estimado = não informado .', ' População de água, incluindo complementos = não informada .', ' C adotado = não informado .',
    // Sem o consumo adotado, a reserva e a divisão dela não têm conta a mostrar.
    ' autonomia informada, em dias Cálculo pendente: confira os dados e as premissas.', ' reserva técnica informado, em L Cálculo pendente: confira os dados e as premissas.',
    ' População de água Não informada Parcelas e complementos do estudo Consumo estimado Não informado Estimativa pelos critérios adotados Consumo adotado Não informado ']), []);
  for (const memorial of [integrado, soResiduos]) assert.deepEqual(faltam(memorial, [' + 5 × Não informado = não informada .', ' População de resíduos adotada = não informada .',
    ' Total de contentores: não informado. ', ' Área de piso (base dos contentores): não informada.', ' Manobra: não informada.', ' População de resíduos Não informada ', ' Contentores Não informado ', ' Área do depósito Não informada ']), []);

  const completo = estudoComVolumes(), semUnidade = /ão informad[oa] ?(?:%|pessoas|unidades|dias|fluxos|m\b|L\b)/;
  for (const emBranco of [s => { s.populacao.parcelas[0].quantidade = null; }, s => { Object.assign(s.reservatorios, { dias: null, inferiorPercentual: null, rtiL: null }); },
    s => { s.reservatorios.adotados.inf = [{ marca: 'Fortlev', tamanhoL: null, quantidade: 1 }]; }, s => { s.residuos.adotados['residencial:seco'] = { tamanhoL: null, quantidade: 2 }; },
    s => { Object.assign(s.residuos.comercial, { ativo: true, areaM2: null }); }, s => { s.residuos.vidroIndicador = null; }, s => { Object.assign(s, novoEstudo()); }]) {
    const estudo = structuredClone(completo); emBranco(estudo);
    for (const texto of textosDoEstudo(estudo)) assert.doesNotMatch(texto, semUnidade, String(emBranco));
  }
});

test('documentos usam capa Triches e corpo numerado sem cartões da interface', () => {
  for (const memorial of ['integrado', 'residuos']) {
    const html = gerarMemorial({ estudo: estudoLegado(), memorial, emitidoUtc: '2026-11-04T12:00:00Z' });
    assert.match(html, /class="mem-capa"/);
    assert.match(html, /triches-capa\.png/);
    assert.match(html, /triches-cabecalho\.png/);
    assert.match(html, /triches-rodape\.png/);
    assert.match(html, /class="mem-documento"/);
    assert.match(html, /<thead class="mem-cabecalho"/);
    assert.match(html, /<tfoot class="mem-rodape"/);
    assert.match(html, /class="mem-capitulo"/);
    assert.match(html, /class="mem-assinaturas"/);
    assert.ok(!html.includes('class="resumo-valor"'));
    assert.ok(!html.includes('<details>'));
  }
});

test('memorial apresenta equação, variáveis e substituição preservando valores calculados', () => {
  const estudo = estudoLegado();
  estudo.populacao.parcelas = [{ id: 'r', descricao: 'Dez apartamentos', criterio: 'multifam', quantidade: 2, repeticoes: 10 }];
  estudo.consumo.adotadoLdia = 8000;
  estudo.reservatorios.rtiL = 5000;
  estudo.residuos.unidades.u2 = 10;
  const html = gerarMemorial({ estudo, memorial: 'integrado' });
  assert.match(html, /class="mem-equacao"/);
  assert.match(html, /class="mem-variaveis"/);
  assert.match(html, /class="mem-calculo"/);
  const texto = html.replace(/<[^>]+>/g, ' ').replace(/\s+/g, ' ');
  for (const valor of ['8.000', '16.000', '9.600', '11.400', '21.000']) assert.ok(texto.includes(valor));
  assert.match(texto, /População de água\s+40\s+pessoas/);
  assert.match(texto, /População de resíduos\s+30\s+pessoas/);
});

test('memorial de resíduos não inclui água e conserva premissas e origem escapadas', () => {
  const estudo = estudoLegado();
  estudo.identificacao.obra = 'Obra <script>indesejado</script>';
  estudo.coleta.fontes = [{ nome: 'Arquitetura <b>origem</b>', tipo: 'IFC', id: 'vinculo-123' }];
  estudo.coleta.avisos = [{ mensagem: 'Área não obtida; revisão manual.' }];
  estudo.coleta.justificativaLeitura = '<img src=x onerror=alert(1)>';
  estudo.residuos.unidades.u2 = 10;
  const html = gerarMemorial({ estudo, memorial: 'residuos', emitidoUtc: '2026-11-04T12:00:00Z' });
  assert.ok(!html.includes('População de água'));
  assert.ok(!html.includes('Reserva de consumo'));
  assert.ok(!html.includes('<script>indesejado'));
  assert.ok(!html.includes('<img src=x'));
  assert.match(html, /Obra &lt;script&gt;indesejado&lt;\/script&gt;/);
  assert.match(html, /Arquitetura &lt;b&gt;origem&lt;\/b&gt;/);
  assert.match(html, /vinculo-123/);
  assert.match(html, /Área não obtida; revisão manual/);
  assert.match(html, /Unidades residenciais adotadas/);
  assert.match(html, /Frequências residenciais/);
});

test('ambos os memoriais omitem quadro e dados individuais dos ambientes sem alterar o estudo', () => {
  const estudo = estudoLegado();
  estudo.coleta.fontes = [{ nome: 'Arquitetura vinculada', tipo: 'IFC', id: 'fonte-arquitetura' }];
  estudo.coleta.revalidada = true;
  estudo.ambientes = [{
    id: 'ROOM_SENTINELA_ID',
    origem: { fonteId: 'fonte-arquitetura', elementoId: 'ROOM_SENTINELA_ELEMENTO', elementoUniqueId: 'ROOM_SENTINELA_UNIQUE' },
    lido: { nome: 'ROOM_SENTINELA_NOME', numero: 'ROOM_SENTINELA_NUMERO', area: { valorOriginal: 'AREA_SENTINELA_ORIGINAL', unidadeOriginal: 'm²' } },
    adotado: { incluir: false, revisado: true, areaM2: 987654.321, unidadeId: 'ROOM_SENTINELA_UNIDADE' }, pendencias: [],
  }];
  const original = structuredClone(estudo);
  for (const memorial of ['integrado', 'residuos']) {
    const html = gerarMemorial({ estudo, memorial });
    assert.ok(!html.includes('ROOM_SENTINELA'));
    assert.ok(!html.includes('AREA_SENTINELA'));
    assert.ok(!html.includes('987.654'));
    assert.ok(!html.includes('Ambiente / origem'));
    assert.ok(!html.includes('Área adotada (m²)'));
    assert.ok(!html.includes('mem-tabela-ambientes'));
    assert.match(html, /Arquitetura vinculada/);
    assert.match(html, /Arquitetura revalidada: Sim/);
    // As pendências de água continuam; o memorial de resíduos, completo neste estudo, não as herda.
    if (memorial === 'integrado') assert.match(html, /PRELIMINAR/);
    const manual = gerarMemorial({ estudo: estudoLegado(), memorial });
    assert.ok(!manual.includes('Identificação da instância'));
    assert.match(manual, /preenchido manualmente/);
  }
  assert.deepEqual(estudo, original);
});

const textoDocumento = html => html.replace(/<[^>]+>/g, ' ').replace(/\s+/g, ' ');
const estudoComVolumes = () => {
  const estudo = estudoLegado();
  estudo.populacao.parcelas = [{ id: 'r', descricao: 'Residencial', criterio: 'multifam', quantidade: 2, repeticoes: 10 }];
  estudo.consumo.adotadoLdia = 8000;
  estudo.reservatorios.rtiL = 5000;
  estudo.residuos.unidades.u2 = 10;
  estudo.residuos.testadaM = 12;
  return estudo;
};

test('frações têm cards com uma memória localizada por fluxo e total de contentores', () => {
  const estudo = estudoComVolumes();
  const html = gerarMemorial({ estudo, memorial: 'residuos' });
  assert.equal((html.match(/class="mem-fracao-card/g) ?? []).length, 4);
  for (const memoria of [
    'Rejeito: 30 pessoas × 5,8 L/pessoa = 174 L',
    'Recicláveis secos: 30 pessoas × 13 L/pessoa = 390 L',
    'Vidro: 30 pessoas × 4 L/pessoa = 120 L',
    'Orgânico: 30 pessoas × 1,9 L/pessoa = 57 L',
  ]) assert.equal(textoDocumento(html).split(memoria).length - 1, 1, memoria);
  for (const cor of ['#9aa3ab', '#5b9bd5', '#4caf72', '#a9744f']) assert.ok(html.includes(cor));
  assert.match(html, /class="mem-total-fracao"/);
  assert.match(textoDocumento(html), /5 unidades.*1\.080 L/);
  assert.ok(!html.includes('5.8 L/pessoa'));
});

test('reservatórios mostram adoção completa e até três alternativas por grupo com remissão às demais', () => {
  const estudo = estudoComVolumes(), resultado = calcularEstudo(estudo);
  const html = gerarMemorial({ estudo });
  assert.equal((html.match(/class="mem-adocao-grupo"/g) ?? []).length, resultado.reservatorios.grupos.length);
  const adotadas = resultado.reservatorios.grupos.reduce((s, g) => s + g.adotados.length, 0);
  assert.equal((html.match(/class="mem-reservatorio-card/g) ?? []).length, resultado.reservatorios.grupos.length * 3 + adotadas);
  assert.equal((html.match(/class="mem-reservatorio-card mem-adotada"/g) ?? []).length, adotadas);
  const separadores = resultado.reservatorios.grupos.reduce((s, g) => s + Math.max(0, Math.min(3, g.configuracoes.length) - 1), 0);
  assert.equal((html.match(/class="mem-alternativa-ou"/g) ?? []).length, separadores);
  assert.equal((html.match(/class="mem-alternativas-grupo"/g) ?? []).length, resultado.reservatorios.grupos.length);
  assert.match(html, /3 de \d+ alternativas de catálogo/);
  assert.match(html, /Demais opções disponíveis na tela e nos dados do estudo/);
  assert.ok(!html.includes('mem-tabela-reservatorios'));
  for (const g of resultado.reservatorios.grupos) for (const c of g.adotados) {
    assert.ok(textoDocumento(html).includes(`${c.marca} · ${c.quantidade} × ${c.tamanhoL.toLocaleString('pt-BR')} L`));
  }
});

test('adoção mista apresenta sobra e situação uma vez para o conjunto, sem déficit por peça', () => {
  const estudo = estudoComVolumes();
  estudo.reservatorios.adotados.inf = [
    { marca: 'Personalizado', tamanhoL: 5000, quantidade: 1 },
    { marca: 'Personalizado', tamanhoL: 5000, quantidade: 1 },
  ];
  const html = gerarMemorial({ estudo });
  const cards = [...html.matchAll(/<article class="mem-reservatorio-card mem-adotada">[\s\S]*?<\/article>/g)].map(m => m[0]);
  assert.equal(cards.length, 3);
  for (const card of cards) {
    assert.ok(!card.includes('Sobra / déficit'));
    assert.ok(!card.includes('-4.600'));
    assert.ok(!card.includes('Capacidade suficiente'));
  }
  assert.match(textoDocumento(html), /Conjunto inferior:.*10\.000 L.*400 L.*Capacidade suficiente/);
});

const SUGESTAO = 'Sugestão do cálculo, ainda não adotada pelo responsável', COM_SUGESTAO = 'Inclui sugestão do cálculo, ainda não adotada pelo responsável';
/** O texto da tela de cada aba e o dos dois memoriais. */
const textosDoEstudo = estudo => {
  const resultado = calcularEstudo(estudo);
  return [renderizarResultado(resultado, 'agua'), renderizarResultado(resultado, 'residuos'),
    gerarMemorial({ estudo, memorial: 'integrado' }), gerarMemorial({ estudo, memorial: 'residuos' })].map(textoDocumento);
};
const adotarTudo = estudo => {
  estudo.reservatorios.adotados = { inf: [{ marca: 'Fortlev', tamanhoL: 5000, quantidade: 2 }], sup: [{ marca: 'Fortlev', tamanhoL: 7500, quantidade: 2 }], unico: null };
  for (const { chave, adotado } of calcularEstudo(estudo).residuos.fluxos) estudo.residuos.adotados[chave] = { tamanhoL: adotado.tamanhoL, quantidade: adotado.quantidade };
  return estudo;
};
const vezes = (texto, trecho) => texto.split(trecho).length - 1;

test('tanque e contentor que ninguém escolheu saem como sugestão na tela, nos cartões, nas contas, nos totais e no resumo', () => {
  const [agua, residuos, integrado, soResiduos] = textosDoEstudo(estudoComVolumes());
  for (const texto of [agua, residuos, integrado, soResiduos])
    assert.doesNotMatch(texto, /configuração adotada|volumes necessários e adotados|Adotado \(L\)|; adotado|alterar a adoção|contentores adotados|Adotar |Soma das adoções/i);
  // Tela: uma sugestão por reservatório e por fração, na tabela, e a memória de cada reservatório.
  assert.match(agua, /Reservatórios · volumes necessários e configuração Grupo Necessário \(L\) Capacidade \(L\) Sobra \/ déficit \(L\) Situação Configuração Inferior/);
  assert.equal(vezes(agua, SUGESTAO), 2);
  assert.match(agua, /Inferior: necessário 9\.600 L; sugerido 9\.750 L úteis; sobra 150 L\./);
  assert.match(residuos, /Volume \(L\) Contentores Alternativas/);
  assert.equal(vezes(residuos, SUGESTAO), 4);
  // Memorial de água: título, cartão, conta, nota das alternativas e resumo.
  assert.match(integrado, /Volumes necessários e configuração Inferior — necessário 9\.600 L/);
  assert.match(integrado, new RegExp(`${SUGESTAO} · Inferior .* Conjunto inferior: necessário 9\\.600 L; sugerido 9\\.750 L úteis ; sobra / déficit 150 L \\. Capacidade suficiente`));
  assert.equal(vezes(integrado, 'seleção de apresentação, sem alterar a sugestão.'), 2);
  assert.match(integrado, new RegExp(`Reservatório inferior 9\\.750 L úteis Necessário 9\\.600 L; capacidade suficiente para o volume calculado\\. ${SUGESTAO}`));
  assert.match(integrado, new RegExp(`5 unidades · 1\\.080 L 0 fluxos de vidro em PEV, separados\\. ${COM_SUGESTAO}`));
  // Resíduos: o cartão da fração e o total saem nos dois memoriais; o resumo por fração, só no de resíduos.
  for (const memorial of [integrado, soResiduos]) {
    assert.match(memorial, /Volumes de dimensionamento e contentores V f =/);
    assert.match(memorial, new RegExp(`${SUGESTAO}: Contentor · 1 × 240 L = 240 L \\. Sobra / déficit: 66 L`));
    assert.match(memorial, new RegExp(`Total de contentores: 5 unidades · 1\\.080 L úteis\\. .*${COM_SUGESTAO}\\. Área de piso`));
  }
  assert.match(soResiduos, /Rejeito · Residencial 174 L Sugerido: Contentor · 1 × 240 L ; capacidade 240 L/);
  assert.match(soResiduos, /Inclui sugestão do cálculo; PEV contabilizado separadamente/);
});

test('com tudo adotado pelo responsável, a tela e os memoriais dizem adotado e não falam em sugestão', () => {
  const [agua, residuos, integrado, soResiduos] = textosDoEstudo(adotarTudo(estudoComVolumes()));
  for (const texto of [agua, residuos, integrado, soResiduos]) assert.doesNotMatch(texto, /suger|sugest/i);
  assert.match(agua, /Reservatórios · volumes necessários e adotados Grupo Necessário \(L\) Adotado \(L\) Sobra \/ déficit \(L\) Situação Configuração adotada Inferior/);
  assert.match(agua, /Inferior: necessário 9\.600 L; adotado 10\.000 L úteis; sobra 400 L\./);
  assert.match(residuos, /Contentores adotados Alternativas/);
  assert.match(integrado, /Volumes necessários e configuração adotada Inferior/);
  assert.match(integrado, /Configuração adotada · Inferior .* Conjunto inferior: necessário 9\.600 L; adotado 10\.000 L úteis ;/);
  assert.equal(vezes(integrado, 'seleção de apresentação, sem alterar a adoção.'), 2);
  assert.match(integrado, /Reservatório inferior 10\.000 L úteis Necessário 9\.600 L; capacidade suficiente/);
  assert.match(integrado, /5 unidades · 1\.080 L 0 fluxos de vidro em PEV/);
  for (const memorial of [integrado, soResiduos]) {
    assert.match(memorial, /Volumes de dimensionamento e contentores adotados/);
    assert.match(memorial, /Adotar Contentor · 1 × 240 L = 240 L/);
  }
  assert.match(soResiduos, /Soma das adoções; PEV contabilizado separadamente/);
});

test('com um grupo adotado e outro só sugerido, cada um diz o que é, e nenhum título vale por adoção', () => {
  const estudo = estudoComVolumes(), adotado = adotarTudo(estudoComVolumes());
  estudo.reservatorios.adotados.inf = adotado.reservatorios.adotados.inf;
  estudo.residuos.adotados['residencial:seco'] = adotado.residuos.adotados['residencial:seco'];
  const [agua, residuos, integrado, soResiduos] = textosDoEstudo(estudo);
  assert.match(agua, /Situação Configuração Inferior 9\.600 10\.000 400 Capacidade suficiente Fortlev/);
  assert.match(agua, new RegExp(`Superior 11\\.400 .* Capacidade suficiente ${SUGESTAO}: `));
  assert.equal(vezes(agua, SUGESTAO), 1);
  assert.match(residuos, /Contentores Alternativas/);
  assert.match(residuos, /Residencial Recicláveis secos 390 Contentor · 2 × 240 L/);
  assert.equal(vezes(residuos, SUGESTAO), 3);
  assert.match(integrado, /Configuração adotada · Inferior/);
  assert.match(integrado, new RegExp(`${SUGESTAO} · Superior`));
  assert.match(integrado, /Conjunto inferior: necessário 9\.600 L; adotado .* Conjunto superior: necessário 11\.400 L; sugerido /);
  assert.match(integrado, /Volumes necessários e configuração Inferior/);
  for (const memorial of [integrado, soResiduos]) {
    assert.match(memorial, /Adotar Contentor · 2 × 240 L = 480 L/);
    assert.match(memorial, /Volumes de dimensionamento e contentores V f =/);
    assert.match(memorial, new RegExp(`${COM_SUGESTAO}\\. Área de piso`));
  }
  assert.match(soResiduos, /Inclui sugestão do cálculo; PEV contabilizado separadamente/);
});

test('consumo adotado abaixo do estimado avisa no resumo da tela, na seção do consumo e no resumo do memorial', () => {
  const estudo = adotarTudo(estudoComVolumes()), aviso = 'Consumo adotado (8.000 L/dia) abaixo do estimado (16.000 L/dia)';
  for (const texto of textosDoEstudo(estudo)) assert.doesNotMatch(texto, /abaixo do estimado/);
  estudo.populacao.parcelas[0].quantidade = 4;
  const [agua, residuos, integrado, soResiduos] = textosDoEstudo(estudo);
  assert.ok(agua.includes(` Consumo adotado 8.000 L/dia ${aviso}. População e consumo por parcela `));
  assert.ok(integrado.includes(` C adotado = 8.000 L/dia . ${aviso}. O consumo adotado é informado `));
  assert.ok(integrado.includes(` Consumo adotado 8.000 L/dia Valor aplicado explicitamente pelo responsável. ${aviso} Reservatório inferior `));
  assert.deepEqual([agua, residuos, integrado, soResiduos].map(texto => vezes(texto, 'abaixo do estimado')), [1, 0, 2, 0]);
  for (const texto of [agua, integrado]) assert.match(texto, /Cálculo atualizado — confira critérios e premissas/);
});

test('o aviso do consumo diz o estimado com que compara: o arredondado ao litro, que o botão adota', () => {
  const estudo = adotarTudo(estudoComVolumes());
  const avisos = (quantidade, adotadoLdia) => {
    estudo.populacao.parcelas = [{ id: 'l', descricao: 'Loja', criterio: 'comercial', quantidade, repeticoes: 1, origemIds: [] }];
    estudo.consumo.adotadoLdia = adotadoLdia;
    return textosDoEstudo(estudo).map(texto => texto.match(/Consumo adotado \([^)]*\) abaixo do estimado \([^)]*\)/g) ?? []);
  };
  // 61 m² × 0,1333 × 50 L = 406,565 L/dia, que o botão adota como 407; 62 m² dão 413,23, que ele adota como 413.
  for (const [quantidade, adotado, aviso] of [[61, 406.8, 'Consumo adotado (406,8 L/dia) abaixo do estimado (407 L/dia)'],
    [62, 412.9, 'Consumo adotado (412,9 L/dia) abaixo do estimado (413 L/dia)']]) assert.deepEqual(avisos(quantidade, adotado), [[aviso], [], [aviso, aviso], []]);
  for (const [quantidade, adotado] of [[61, 407], [62, 413]]) assert.deepEqual(avisos(quantidade, adotado), [[], [], [], []]);
});

test('população de resíduos adotada abaixo da calculada pelas unidades avisa no resumo da tela, no critério de geração e no resumo dos dois memoriais', () => {
  const estudo = adotarTudo(estudoComVolumes()), aviso = 'População de resíduos adotada (30 pessoas) abaixo da calculada pelas unidades (60 pessoas)';
  estudo.residuos.populacao = 30;
  for (const texto of textosDoEstudo(estudo)) assert.doesNotMatch(texto, /abaixo da calculada/);
  estudo.residuos.unidades.u2 = 20;
  const [agua, residuos, integrado, soResiduos] = textosDoEstudo(estudo);
  assert.ok(residuos.includes(` População de resíduos 30 pessoas ${aviso}. Resíduos sólidos · volumes de dimensionamento `));
  for (const memorial of [integrado, soResiduos]) assert.ok(memorial.includes(` População de resíduos adotada = 30 pessoas . ${aviso}. `));
  assert.ok(integrado.includes(` População de resíduos 30 pessoas Critério residencial adotado. ${aviso} Contentores `));
  assert.ok(soResiduos.includes(` População de resíduos 30 pessoas População residencial adotada no estudo Abaixo da calculada pelas unidades `));
  assert.deepEqual([agua, residuos, integrado, soResiduos].map(texto => vezes(texto, 'abaixo da calculada')), [0, 1, 2, 1]);
  for (const texto of [residuos, integrado, soResiduos]) assert.match(texto, /Cálculo atualizado — confira critérios e premissas/);
});

test('a situação separa o que falta adotar, o que não tem capacidade e o que tem pendência, na tela e nos memoriais', () => {
  for (const [inferior, litros, situacao] of [
    [[], ['0', '-9.600'], 'Não adotado'],
    [[{ marca: 'Fortlev', tamanhoL: 5000, quantidade: 1 }], ['5.000', '-4.600'], 'Capacidade insuficiente'],
    // O volume que não é da marca basta, mas ainda tem de ser corrigido.
    [[{ marca: 'Fortlev', tamanhoL: 12345, quantidade: 1 }], ['12.345', '2.745'], 'Configuração com pendência'],
    [[{ marca: 'Fortlev', tamanhoL: 9600, quantidade: 1 }], ['9.600', '0'], 'Configuração com pendência']]) {
    const estudo = adotarTudo(estudoComVolumes()), [adotado, sobra] = litros;
    estudo.reservatorios.adotados.inf = inferior;
    const [agua, , integrado] = textosDoEstudo(estudo);
    assert.ok(agua.includes(`Inferior 9.600 ${adotado} ${sobra} ${situacao} `), situacao);
    assert.ok(agua.includes('Superior 11.400 15.000 3.600 Capacidade suficiente '));
    assert.ok(integrado.includes(`adotado ${adotado} L úteis ; sobra / déficit ${sobra} L . ${situacao}.`), situacao);
    assert.ok(integrado.includes(`Reservatório inferior ${adotado} L úteis Necessário 9.600 L; ${situacao.toLowerCase()} `), situacao);
    assert.ok(integrado.includes('Necessário 11.400 L; capacidade suficiente para o volume calculado '));
    for (const texto of [agua, integrado]) assert.equal(/não adotado/i.test(texto), situacao === 'Não adotado', situacao);
  }
  const estudo = adotarTudo(estudoComVolumes());
  estudo.residuos.adotados['residencial:seco'].quantidade = 1;
  const [, , , soResiduos] = textosDoEstudo(estudo);
  assert.match(soResiduos, /Recicláveis secos · Residencial 390 L Contentor · 1 × 240 L ; capacidade 240 L Capacidade insuficiente Vidro/);
  assert.match(soResiduos, /Rejeito · Residencial 174 L Contentor · 1 × 240 L ; capacidade 240 L Capacidade suficiente para o volume calculado Recicláveis/);
  assert.doesNotMatch(soResiduos, /não adotado/i);
});

test('sem a quantidade ou o volume, a situação é a pendência do campo, sem déficit nem capacidade de 0 L, na tela e nos memoriais', () => {
  const tanque = (tamanhoL, quantidade) => ({ marca: 'Fortlev', tamanhoL, quantidade });
  const semFalta = texto => assert.doesNotMatch(texto, /(?:C|; c)apacidade insuficiente|capacidade 0 L| 0 L úteis| -\d/);
  for (const inferior of [[tanque(10000, null)], [tanque(null, 2)], [tanque(5000, 1), tanque(5000, null)], [tanque(10000, 1), tanque(null, 1)]]) {
    const estudo = adotarTudo(estudoComVolumes());
    estudo.reservatorios.adotados.inf = inferior;
    const [agua, , integrado] = textosDoEstudo(estudo);
    assert.ok(agua.includes(' Inferior 9.600 Não informado Não informado Configuração com pendência Fortlev'));
    assert.deepEqual([vezes(agua, ' Inferior: necessário '), vezes(agua, ' Superior: necessário ')], [0, 1], 'A conta que supõe zero não aparece');
    assert.ok(integrado.includes('Conjunto inferior: necessário 9.600 L; adotado não informado ; sobra / déficit não informada . Configuração com pendência.'));
    assert.ok(integrado.includes(' Reservatório inferior Não informado Necessário 9.600 L; configuração com pendência '));
    assert.ok(integrado.includes('Volume útil desta configuração: não informado .'));
    for (const texto of [agua, integrado]) semFalta(texto);
  }
  for (const [seco, descrito] of [[{ tamanhoL: 240, quantidade: null }, 'Contentor · Não informado × 240 L'], [{ tamanhoL: null, quantidade: 2 }, 'Contentor · 2 × capacidade não informada']]) {
    const estudo = adotarTudo(estudoComVolumes());
    estudo.residuos.adotados['residencial:seco'] = seco;
    const [, , integrado, soResiduos] = textosDoEstudo(estudo);
    for (const memorial of [integrado, soResiduos]) {
      assert.ok(memorial.includes(`Adotar ${descrito} = não informado . Sobra / déficit: não informada .`), descrito);
      semFalta(memorial);
    }
    assert.ok(soResiduos.includes(` Recicláveis secos · Residencial 390 L ${descrito} Configuração com pendência Vidro`), descrito);
  }
});

test('a alternativa que passa do limite de células diz qual é o limite, na tela e no memorial de quem usa a sugestão', () => {
  const estudo = estudoComVolumes();
  Object.assign(estudo.reservatorios, { configuracao: 'unico', rtiL: 0 });
  estudo.consumo.adotadoLdia = 38000;
  const [agua, , integrado] = textosDoEstudo(estudo);
  for (const texto of [agua, integrado]) {
    assert.match(texto, /Acqualimp · 4 × 20\.000 L · passa do limite de 3 células altura/);
    assert.equal(vezes(texto, 'passa do limite'), 1);
  }
  estudo.reservatorios.adotados.unico = [{ marca: 'Acqualimp', tamanhoL: 20000, quantidade: 4 }];
  for (const texto of textosDoEstudo(estudo)) assert.doesNotMatch(texto, /passa do limite/);
});

test('a sugestão que passa do limite de células diz qual é o limite, como a alternativa igual a ela', () => {
  const estudo = estudoComVolumes();
  Object.assign(estudo.reservatorios, { configuracao: 'unico', rtiL: 0 });
  estudo.consumo.adotadoLdia = 200000;
  const [agua, , integrado] = textosDoEstudo(estudo);
  const sugerida = 'Acqualimp · 20 × 20.000 L · útil 20.000 L/un. · passa do limite de 3 células altura';
  assert.ok(agua.includes(`${SUGESTAO}: ${sugerida}`), 'Linha da sugestão na tela');
  assert.ok(integrado.includes(`${SUGESTAO} · Único ${sugerida}`), 'Cartão da sugestão no memorial');
});

test('a tela escreve a memória na notação do memorial, cada parcela uma vez; o memorial dá o coeficiente com as casas que ele tem', () => {
  const estudo = estudoComVolumes();
  estudo.populacao.parcelas = [{ id: 'c', descricao: 'Lojas', criterio: 'comercial', quantidade: 92.6, repeticoes: 1, origemIds: [] },
    { id: 'p', descricao: 'Alojamento', criterio: 'custom', quantidade: 8, repeticoes: 1, perBed: 1.375, perCap: 151.255, origemIds: [] }];
  estudo.consumo.complementos.areasComunsM2 = 2.1;
  estudo.residuos.populacao = 9;
  const [agua, residuos, integrado] = textosDoEstudo(estudo);
  // 92,6 × 0,1333 = 12,34358, e × 50 = 617,179 L/dia. 9 × 5,8 = 52,2 L, que o cálculo guarda como 52.199999999999996.
  for (const memoria of ['92,6 m² de área × 1 repetições × 0,1333 = 12,34358 habitantes; × 50 L/hab·dia = 617,179 L/dia.',
    'arredondar para cima (2,1 + 0 m²) × 5 L/pessoa·dia = 15 L/dia.']) assert.deepEqual([agua, integrado].map(texto => vezes(texto, memoria)), [1, 1], memoria);
  assert.deepEqual([residuos, integrado].map(texto => vezes(texto, 'Rejeito: 9 pessoas × 5,8 L/pessoa = 52,2 L de dimensionamento')), [1, 1]);
  // Na tela, o ponto só separa milhar: depois dele vêm três algarismos.
  for (const texto of [agua, residuos]) assert.doesNotMatch(texto, /\d\.(?!\d{3}(?!\d))\d|ceil\(/);
  assert.match(integrado, /Edificação comercial 92,6 × 1 repetições × 0,1333 .* Personalizado 8 × 1 repetições × 1,375 /);
  assert.match(integrado, /Personalizado dormitórios 151,255 L\/hab·dia/);
});

test('na tela, a conta de cada complemento e de cada reservatório começa pelo nome, o mesmo do memorial', () => {
  const estudo = estudoComVolumes(), contas = { 'Áreas comuns': 'arredondar para cima (0 + 0 m²) × 5 L', 'Lojas complementares': 'arredondar para cima ((0 + 0 m²) ÷ 7,5) × 50 L',
    Zeladoria: '0 pessoas × 200 L', Lavanderia: '0 máquinas × 3.000 L' };
  const [agua, , integrado] = textosDoEstudo(estudo);
  for (const [nome, conta] of Object.entries(contas)) assert.deepEqual([vezes(agua, ` ${nome}: ${conta}`), vezes(integrado, ` ${nome} ${conta}`)], [1, 1], nome);
  for (const reservatorio of [' Inferior: necessário 9.600 L; ', ' Superior: necessário 11.400 L; ']) assert.equal(vezes(agua, reservatorio), 1, reservatorio);
  estudo.reservatorios.configuracao = 'unico';
  // Com o campo em branco, o complemento não tem conta, e o nome não fica sozinho.
  estudo.consumo.complementos.zeladores = null;
  const [unico] = textosDoEstudo(estudo);
  assert.equal(vezes(unico, ' Único: necessário 21.000 L; '), 1);
  assert.equal(vezes(unico, 'Zeladoria:'), 0);
});

test('em milhares de litros, o resto da conta em ponto flutuante não aparece na memória nem na pendência de capacidade', () => {
  // O cálculo guarda 707 × 5,8 como 4100.599999999999, e 752 × 5,8 menos os 240 L do contentor como 4121.599999999999.
  for (const [pessoas, volume, falta] of [[707, '4.100,6', '3.860,6'], [752, '4.361,6', '4.121,6']]) {
    const estudo = estudoComVolumes();
    Object.assign(estudo.residuos, { populacao: pessoas, adotados: { 'residencial:rejeito': { tamanhoL: 240, quantidade: 1 } } });
    const [, ...textos] = textosDoEstudo(estudo);
    for (const texto of textos) {
      for (const trecho of [`Rejeito: ${pessoas} pessoas × 5,8 L/pessoa = ${volume} L de dimensionamento`,
        `Rejeito · Residencial: capacidade insuficiente, faltam ${falta} L.`]) assert.ok(texto.includes(trecho), trecho);
      assert.doesNotMatch(texto, /4\.100,59|,\d{7}/);
    }
  }
});

test('parcela do modelo sem coeficiente diz o ambiente e o campo, na tela e no memorial', () => {
  const estudo = novoEstudo(), ambiente = (numero, nome, adotado) => ({ id: `a${numero}`, origem: { fonteId: 'v1' }, lido: { nome, numero },
    adotado: { incluir: true, revisado: true, criterio: 'custom', ...adotado }, pendencias: [] });
  estudo.coleta.fontes = [{ id: 'v1', nome: 'Torre' }]; estudo.coleta.fonteSelecionadaId = 'v1';
  estudo.ambientes = [ambiente('1', 'Salão', { uso: 'ocupacao', quantidade: 30 }), ambiente('2', 'Sala', { uso: 'ocupacao', quantidade: 5, perBed: 1 }),
    ...['101', '102', '103'].map(numero => ambiente(numero, 'Suíte', { uso: 'dormitorio', dormitorios: 1, unidadeId: numero }))];
  const pendencias = [...['Salão 1', 'Suíte 101 e mais 2 ambientes'].flatMap(nome => [`${nome}: Informe Pessoas por unidade: `, `${nome}: Informe Consumo por pessoa (L/dia): `]),
    'Sala 2: Informe Consumo por pessoa (L/dia): '].map(inicio => `${inicio}número finito positivo dentro da faixa segura.`);
  const estudoAntigo = structuredClone(estudo); delete estudoAntigo.populacao.modo;
  for (const documento of [estudo, estudoAntigo]) {
    const [agua, , integrado] = textosDoEstudo(consolidarAmbientes(documento));
    for (const pendencia of pendencias) assert.deepEqual([agua, integrado].map(texto => vezes(texto, pendencia)), [1, 1], pendencia);
    assert.ok(integrado.includes(' Personalizado 5 × 1 repetições × 1 Não informado '));
    assert.ok(integrado.includes(' Personalizado 30 × 1 repetições × Não informado '));
    assert.ok(integrado.includes(' Personalizado dormitórios Não informado L/hab·dia '));
  }
});

test('croqui SVG usa pegadas, fileiras e cotas do layout calculado', () => {
  const estudo = estudoComVolumes(), r = calcularEstudo(estudo).residuos;
  const html = gerarMemorial({ estudo, memorial: 'residuos' });
  const svg = html.match(/<svg class="mem-croqui-svg"[\s\S]*?<\/svg>/)?.[0];
  assert.ok(svg, 'SVG de planta dimensionada ausente');
  assert.equal((svg.match(/class="mem-croqui-contentor"/g) ?? []).length, r.totais.quantidade);
  const largura = r.deposito.larguraM * 100, profundidade = r.deposito.profundidadeM * 100;
  assert.match(svg, new RegExp(`data-largura-cm="${largura}"`));
  assert.match(svg, new RegExp(`data-profundidade-cm="${profundidade}"`));
  for (const medida of [largura, profundidade, r.deposito.manobraM * 100]) {
    assert.ok(textoDocumento(svg).includes(`${medida.toLocaleString('pt-BR')} cm`));
  }
  assert.match(svg, /ESPAÇO DE MANOBRA/);
  const rects = [...svg.matchAll(/<g class="mem-croqui-contentor"><rect x="([\d.]+)" y="([\d.]+)" width="([\d.]+)" height="([\d.]+)"/g)]
    .map(m => m.slice(1).map(Number));
  const k = rects[0][2] / r.deposito.layout.fileiras[0][0].larguraCm;
  const perto = (real, esperado) => assert.ok(Math.abs(real - esperado) < 0.02, `${real} ≠ ${esperado}`);
  let i = 0, y = rects[0][1];
  for (const fileira of r.deposito.layout.fileiras) {
    let x = rects[0][0];
    for (const c of fileira) {
      const [xr, yr, largura, profundidade] = rects[i++];
      perto(xr, x); perto(yr, y); perto(largura, c.larguraCm * k); perto(profundidade, c.profundidadeCm * k);
      x += (c.larguraCm + 10) * k;
    }
    y += (Math.max(...fileira.map(c => c.profundidadeCm)) + 15) * k;
  }
  for (const [, atributos] of svg.matchAll(/<text\b([^>]*)>/g)) {
    const nomes = [...atributos.matchAll(/([\w-]+)="[^"]*"/g)].map(m => m[1]);
    assert.equal(new Set(nomes).size, nomes.length, 'Atributos SVG duplicados impedem aplicar cotas e alinhamentos.');
  }
  const vazio = gerarMemorial({ estudo: estudoLegado(), memorial: 'residuos' });
  assert.ok(!vazio.includes('class="mem-croqui-svg"'));
});

test('croqui do depósito: cotas na escala única, e nenhum texto encosta em outro, nas setas, nas linhas de extensão nem nas paredes, do pequeno ao muito largo', () => {
  // Caixa da tinta do texto: 0,61 em por caractere, 0,75 em acima da base e 0,05 abaixo, ou 0,25 com descendente; na Hanken 700 medida,
  // o texto mais largo do croqui é ESPAÇO DE MANOBRA (0,609 em por caractere), e o Ç desce 0,21 em.
  const atributo = (tag, nome) => tag.match(new RegExp(`\\s${nome}="([^"]*)"`))?.[1];
  const caixaDoTexto = ([, tag, valor]) => {
    const x = Number(atributo(tag, 'x')), y = Number(atributo(tag, 'y')), fonte = Number(atributo(tag, 'font-size') ?? 10);
    const comprimento = valor.length * 0.61 * fonte, inicio = atributo(tag, 'text-anchor') === 'start' ? 0 : -comprimento / 2;
    const desce = (/[çÇgjpqy,]/.test(valor) ? 0.25 : 0.05) * fonte;
    return atributo(tag, 'transform')?.startsWith('rotate(-90')
      ? { nome: valor, x1: x - 0.75 * fonte, x2: x + desce, y1: y - inicio - comprimento, y2: y - inicio }
      : { nome: valor, x1: x + inicio, x2: x + inicio + comprimento, y1: y - 0.75 * fonte, y2: y + desce };
  };
  const caixaDaSeta = ([, d]) => {
    const [x, y, ax, ay, bx, by] = d.match(/-?[\d.]+/g).map(Number), xs = [x, x + ax, x + ax + bx], ys = [y, y + ay, y + ay + by];
    return { nome: `seta ${d}`, x1: Math.min(...xs), x2: Math.max(...xs), y1: Math.min(...ys), y2: Math.max(...ys) };
  };
  const cruzam = (a, b) => a.x1 < b.x2 && b.x1 < a.x2 && a.y1 < b.y2 && b.y1 < a.y2;
  const perto = (real, esperado, oque) => assert.ok(Math.abs(real - esperado) < 0.01, `${oque}: ${real} ≠ ${esperado}`);
  const cm = metros => `${(metros * 100).toLocaleString('pt-BR')} cm`;
  // Formas do depósito (fileiras/manobra, em cm): 146/76 com 5 e 30 pessoas; 197/106 até 146 m de largura com rejeito 6x;
  // 167/76 com seco 6x, em que o "76 cm" sai para fora; 227/106, a mais funda, na região Norte.
  const casos = [
    ...[5, 30, 120, 300, 450].map(populacao => ({ populacao })),
    ...[600, 900, 1200, 1540, 3000].flatMap(populacao => [true, false].map(coletaSeletivaVidro => ({ populacao, coletaSeletivaVidro }))),
    { populacao: 450, frequencias: { seco: 6, rejeito: 2, organico: 2 } },
    { populacao: 800, regiaoNorte: true },
    { populacao: 5000, frequencias: { seco: 1, rejeito: 6, organico: 2 } },
  ];
  for (const entrada of casos) {
    const estudo = estudoComVolumes(), caso = JSON.stringify(entrada);
    Object.assign(estudo.residuos, entrada);
    const d = calcularEstudo(estudo).residuos.deposito;
    const svg = gerarMemorial({ estudo, memorial: 'residuos' }).match(/<svg class="mem-croqui-svg"[\s\S]*?<\/svg>/)?.[0] ?? '';
    const [largura, altura] = (svg.match(/viewBox="0 0 ([\d.]+) ([\d.]+)"/) ?? []).slice(1).map(Number);
    assert.ok(largura > 0, `${caso}: croqui ausente`);
    const cotas = [...svg.matchAll(/<text [^>]*font-weight="700" transform="rotate\(-90[^>]*>([^<]*)</g)].map(m => m[1]).sort();
    assert.deepEqual(cotas, [d.profundidadeFileirasM, d.manobraM, d.profundidadeM].map(cm).sort(), `${caso}: cotas verticais`);
    // Escala única: contorno e linhas de extensão no mesmo k da largura.
    const [, xd, y0, W, H] = (svg.match(/<rect x="([\d.]+)" y="([\d.]+)" width="([\d.]+)" height="([\d.]+)" fill="#fff"/) ?? []).map(Number);
    const k = W / (d.larguraM * 100);
    perto(H, d.profundidadeM * 100 * k, `${caso}: altura do depósito`);
    const textos = [...svg.matchAll(/<text\b([^>]*)>([^<]*)<\/text>/g)].map(caixaDoTexto);
    const setas = [...new Map([...svg.matchAll(/<path d="([^"]+)" fill="#189048"\/>/g)].map(m => [m[1], caixaDaSeta(m)])).values()];
    const pontos = [...svg.matchAll(/<circle cx="([\d.-]+)" cy="([\d.-]+)" r="([\d.]+)" fill="#189048"\/>/g)]
      .map(m => m.slice(1).map(Number)).map(([x, y, r]) => ({ nome: `ponto em y=${y}`, x1: x - r, x2: x + r, y1: y - r, y2: y + r }));
    const extensoes = [...svg.matchAll(/<line x1="([\d.-]+)" y1="([\d.-]+)" x2="([\d.-]+)" y2="[\d.-]+"[^>]*opacity="0.4"/g)]
      .map(([, x1, y, x2]) => ({ nome: `linha de extensão em y=${y}`, y: Number(y), x1: Number(x1), x2: Number(x2), y1: Number(y) - 0.4, y2: Number(y) + 0.4 }));
    [y0, y0 + d.profundidadeFileirasM * 100 * k, y0 + H].forEach((esperado, i) => perto(extensoes[i]?.y, esperado, `${caso}: linha de extensão ${i + 1}`));
    const marcas = [...setas, ...pontos];
    textos.forEach((t, i) => {
      assert.ok(t.x1 >= 0 && t.x2 <= largura && t.y1 >= 0 && t.y2 <= altura, `${caso}: "${t.nome}" sai do desenho`);
      for (const outro of [...textos.slice(i + 1), ...marcas, ...extensoes]) assert.ok(!cruzam(t, outro), `${caso}: "${t.nome}" encosta em "${outro.nome}"`);
    });
    marcas.forEach((s, i) => marcas.slice(i + 1).forEach(o => assert.ok(!cruzam(s, o), `${caso}: ${s.nome} cruza ${o.nome}`)));
    // O nome da faixa de manobra e os pontos não cruzam paredes (traço 1,5), tracejada (0,8) nem contentores.
    const yHc = y0 + d.profundidadeFileirasM * 100 * k;
    const tracos = [
      { nome: 'parede de cima', x1: xd, x2: xd + W, y1: y0 - 0.75, y2: y0 + 0.75 },
      { nome: 'parede de baixo', x1: xd, x2: xd + W, y1: y0 + H - 0.75, y2: y0 + H + 0.75 },
      { nome: 'parede da esquerda', x1: xd - 0.75, x2: xd + 0.75, y1: y0, y2: y0 + H },
      { nome: 'parede da direita', x1: xd + W - 0.75, x2: xd + W + 0.75, y1: y0, y2: y0 + H },
      { nome: 'tracejada', x1: xd, x2: xd + W, y1: yHc - 0.4, y2: yHc + 0.4 },
      ...[...svg.matchAll(/<g class="mem-croqui-contentor"><rect x="([\d.]+)" y="([\d.]+)" width="([\d.]+)" height="([\d.]+)"/g)]
        .map(m => m.slice(1).map(Number)).map(([x, y, w, h], i) => ({ nome: `contentor ${i + 1}`, x1: x, x2: x + w, y1: y, y2: y + h })),
    ];
    const nomeDaFaixa = textos.find(t => t.nome === 'ESPAÇO DE MANOBRA');
    assert.ok(nomeDaFaixa, `${caso}: nome da faixa de manobra ausente`);
    for (const alvo of [nomeDaFaixa, ...pontos]) for (const traco of tracos) assert.ok(!cruzam(alvo, traco), `${caso}: ${alvo.nome} cruza ${traco.nome}`);
    // Fora da faixa, o nome fica abaixo do depósito, e uma linha de chamada vai dele até dentro da faixa.
    const naFaixa = nomeDaFaixa.y1 > yHc && nomeDaFaixa.y2 < y0 + H;
    const chamada = [...svg.matchAll(/<line x1="([\d.]+)" y1="([\d.]+)" x2="\1" y2="([\d.]+)" stroke="#189048" stroke-width="0.8" \/>/g)]
      .map(m => m.slice(1).map(Number))
      .some(([x, topo, base]) => x > nomeDaFaixa.x1 && x < nomeDaFaixa.x2 && topo > yHc && topo < y0 + H && base > y0 + H && base <= nomeDaFaixa.y1);
    assert.ok(naFaixa || (nomeDaFaixa.y1 > y0 + H && chamada), `${caso}: nome da faixa de manobra fora dela, sem linha de chamada`);
  }
});

test('resumos distinguem integrado 3 colunas e resíduos 4 colunas com critérios e situações por grandeza', () => {
  const estudo = estudoComVolumes();
  for (const [memorial, colunas] of [['integrado', 3], ['residuos', 4]]) {
    const html = gerarMemorial({ estudo, memorial });
    const resumo = html.match(/<section class="mem-secao mem-resumo-final">[\s\S]*?<\/section>/)?.[0];
    const linhas = [...resumo.matchAll(/<tr>([\s\S]*?)<\/tr>/g)];
    assert.ok(linhas.length > 3);
    for (const [, linha] of linhas) assert.equal((linha.match(/<t[dh]\b/g) ?? []).length, colunas);
    if (memorial === 'residuos') {
      assert.match(resumo, /<th scope="col">Critério<\/th>/);
      assert.match(resumo, /<th scope="col">Situação<\/th>/);
      assert.match(resumo, /Conferência de implantação/);
      assert.ok(!resumo.includes('Conforme a norma'));
    }
  }
});

test('identificação tem três subquadros; assinatura usa data UTC por extenso e somente local informado', () => {
  const estudo = estudoComVolumes();
  estudo.identificacao.obra = '<img src=x onerror=alert(1)>';
  estudo.identificacao.responsavel = 'Ana <script>alert(1)</script>';
  estudo.coleta.fontes = [{ nome: 'Origem', tipo: 'IFC', id: 'vinculo-1234.56' }];
  const html = gerarMemorial({ estudo, emitidoUtc: '2026-11-05T00:30:00Z' });
  assert.equal((html.match(/class="mem-identificacao-quadro"/g) ?? []).length, 3);
  assert.match(html, /class="mem-local-data">5 de novembro de 2026\./);
  assert.ok(!html.includes('Florianópolis'));
  assert.match(html, /class="mem-assinatura-funcao">Responsável técnico:/);
  assert.match(html, /class="mem-assinatura-funcao">Cliente:/);
  assert.ok(!html.includes('<script>'));
  assert.ok(!html.includes('<img src=x'));
  assert.match(html, /vinculo-1234\.56/);
  assert.match(html, /<tfoot class="mem-rodape">[\s\S]*?class="mem-codigo">TR-EP-HID/);
  estudo.identificacao.local = 'São José <b>SC</b>';
  assert.match(gerarMemorial({ estudo, emitidoUtc: '2026-11-05T00:30:00Z' }), /São José &lt;b&gt;SC&lt;\/b&gt;, 5 de novembro de 2026\./);
});

test('cards preservam PEV, geração comercial combinada e cenário sem população residencial', () => {
  const estudo = estudoComVolumes();
  estudo.residuos.populacao = 600;
  estudo.residuos.coletaSeletivaVidro = false;
  let html = gerarMemorial({ estudo, memorial: 'residuos' });
  assert.match(html, /PEV — Ponto de Entrega Voluntária/);
  assert.match(html, /PEV de vidro: 1 fluxo/);
  estudo.residuos.populacao = 0;
  estudo.residuos.comercial = { ativo: true, tipo: 1, areaM2: 80, combinar: true };
  const resultado = calcularEstudo(estudo);
  html = gerarMemorial({ estudo, memorial: 'residuos' });
  assert.equal((html.match(/class="mem-fracao-card/g) ?? []).length, 4);
  assert.match(html, /Combinado/);
  assert.match(textoDocumento(html), /0 pessoas/);
  for (const f of resultado.residuos.fluxos) assert.ok(textoDocumento(html).includes(`${f.volumeL.toLocaleString('pt-BR', { maximumFractionDigits: 2 })} L`));
  const vidro = html.match(/<article class="mem-fracao-card[^>]*data-fracao="vidro"[\s\S]*?<\/article>/)?.[0];
  assert.match(vidro, /Vidro comercial informado: 0 L/);
  assert.ok(!vidro.includes('Orgânico:'));
  assert.match(textoDocumento(html), /Vidro · Combinado 0 L Não adotado Sem geração nesta parcela/);
});

test('notação das memórias preserva coeficiente e identificadores externos', () => {
  const estudo = estudoComVolumes();
  estudo.populacao.parcelas = [{ id: 'r', descricao: 'Comercial', criterio: 'comercial', quantidade: 75, repeticoes: 1 }];
  estudo.coleta.fontes = [{ nome: 'Fonte 5.8', tipo: 'IFC', id: 'vinculo-1234.56' }];
  const html = gerarMemorial({ estudo });
  assert.match(textoDocumento(html), /75 m² de área × 1 repetições × 0,1333 = 9,9975/);
  assert.match(html, /vinculo-1234\.56/);
  assert.match(html, /Fonte 5\.8/);
  assert.ok(!html.includes('ceil('));
});

test('fração comercial de vidro conserva a memória informada no modo separado', () => {
  const estudo = estudoComVolumes();
  estudo.residuos.comercial = { ativo: true, tipo: 1, areaM2: 80, vidroL: 123.4, combinar: false };
  const html = gerarMemorial({ estudo, memorial: 'residuos' });
  assert.equal((textoDocumento(html).match(/Vidro comercial informado: 123,4 L/g) ?? []).length, 1);
});

const estudoDuasOrigens = () => {
  const estudo = novoEstudo();
  estudo.coleta = { ...estudo.coleta, fonteSelecionadaId: 'v1', revalidada: true,
    fontes: [{ id: 'v1', nome: 'Arquitetura atual', tipo: 'RVT' }, { id: 'host', nome: 'Arquitetura anterior', tipo: 'IFC' }] };
  estudo.ambientes = [['a', 'v1', 1], ['b', 'host', 2]].map(([id, fonteId, dormitorios]) => ({
    id, origem: { fonteId }, lido: { nome: 'Suíte' }, pendencias: [],
    adotado: { incluir: true, revisado: true, uso: 'dormitorio', dormitorios, unidadeId: '101' },
  }));
  estudo.populacao.parcelas = [{ id: 'ativa', criterio: 'multifam', quantidade: 1, origemIds: ['a'] },
    { id: 'historica', criterio: 'comercial', quantidade: 75, origemIds: ['b'] }];
  estudo.residuos.unidades = { u1: 1, u2: 1, u3: 0, u4: 0 };
  estudo.residuos.testadaM = 12;
  return estudo;
};

test('memorial usa unidades e critérios efetivos da fonte ativa sem alterar o histórico', () => {
  const estudo = estudoDuasOrigens(), antes = structuredClone(estudo);
  for (const memorial of ['integrado', 'residuos']) {
    const texto = textoDocumento(gerarMemorial({ estudo, memorial }));
    assert.match(texto, /Unidades residenciais adotadas: 1 dormitório 1; 2 dormitórios 0/);
    assert.match(texto, /P unidades = 2 × 1 \+ 3 × 0 \+ 4 × 0 \+ 5 × 0 = 2 pessoas/);
    assert.match(texto, /Origem ativa.*Arquitetura atual/);
    assert.match(texto, /Histórico guardado.*Arquitetura anterior/);
    assert.ok(!texto.includes('Edificação comercial'));
  }
  assert.deepEqual(estudo, antes);
});

test('a revisão do memorial conta o ambiente em "Ignorar" entre os excluídos, também com a linha incluída', () => {
  const estudo = estudoDuasOrigens();
  estudo.ambientes.push({ id: 'c', origem: { fonteId: 'v1' }, lido: { nome: 'Shaft' }, adotado: { incluir: true, revisado: false, uso: 'ignorar' }, pendencias: [] });
  for (const memorial of ['integrado', 'residuos'])
    assert.match(textoDocumento(gerarMemorial({ estudo, memorial })), /Revisão: 1 registros incluídos; 1 incluídos e revisados; 1 excluídos\./);
});

test('a população do memorial diz que a conta usa uma origem só; confirmar origens distintas só aparece no estudo antigo', () => {
  const estudo = estudoDuasOrigens(); estudo.coleta.fontes[1].nome = 'Torre <B>';
  const capitulo = texto => texto.slice(texto.indexOf('Parcelas e critérios de ocupação'), texto.indexOf('Estimativa de consumo diário'));
  const aviso = 'O cálculo usa só Arquitetura atual. Ficam guardadas, fora da população, do consumo e dos resíduos: Torre &lt;B&gt;.';
  const integrado = textoDocumento(gerarMemorial({ estudo }));
  assert.equal(vezes(capitulo(integrado), aviso), 1); assert.equal(vezes(integrado, aviso), 1);
  for (const memorial of ['integrado', 'residuos']) assert.ok(!textoDocumento(gerarMemorial({ estudo, memorial })).includes('Origens distintas confirmadas'), memorial);
  delete estudo.populacao.modo;
  const antigo = textoDocumento(gerarMemorial({ estudo }));
  assert.match(antigo, /Arquitetura revalidada: Sim\. Origens distintas confirmadas: Não\./);
  assert.ok(!antigo.includes('O cálculo usa só'));
});

test('nos dois memoriais, o capítulo dos resíduos diz qual origem conta, também com a população informada à mão', () => {
  const estudo = estudoDuasOrigens(); estudo.coleta.fontes[1].nome = 'Torre <B>';
  const capitulo = texto => texto.slice(texto.indexOf('População residencial e critério de geração'), texto.indexOf('Volumes de dimensionamento e contentores'));
  const aviso = 'O cálculo dos resíduos usa só Arquitetura atual. Ficam guardadas, fora dele: Torre &lt;B&gt;.';
  const avisos = () => ['integrado', 'residuos'].map(memorial => vezes(capitulo(textoDocumento(gerarMemorial({ estudo, memorial }))), aviso));
  assert.deepEqual(avisos(), [1, 1]);
  estudo.populacao.modo = 'manual';
  assert.deepEqual(avisos(), [1, 1]);
  estudo.residuos.populacao = 21;
  assert.deepEqual(avisos(), [0, 0], 'A população adotada tira o modelo da conta');
});

test('memorial chama a parcela de ocupação pelo nome e número; a descrição já gravada só muda ao consolidar', () => {
  const estudo = novoEstudo(), linha = (id, numero, nivel) => ({ id, origem: { fonteId: 'v1' }, lido: { nome: 'Sala', numero, nivel }, pendencias: [],
    adotado: { incluir: true, revisado: true, uso: 'ocupacao', criterio: 'casanEscritorio', quantidade: 3 } });
  estudo.coleta.fonteSelecionadaId = 'v1';
  estudo.ambientes = [linha('a', '101', 'Térreo'), linha('b', '101', 'Superior'), linha('c', '102', 'Superior')];
  estudo.populacao.parcelas = [{ id: 'modelo-a', descricao: 'Sala', criterio: 'casanEscritorio', quantidade: 3, repeticoes: 1, origemIds: ['a'] }];
  const parcelas = e => [...gerarMemorial({ estudo: e }).matchAll(/<p class="mem-parcela">(Sala[^<]*)<\/p>/g)].map(m => m[1]);
  assert.deepEqual(parcelas(estudo), ['Sala']);
  assert.deepEqual(parcelas(consolidarAmbientes(estudo)), ['Sala 101', 'Sala 101', 'Sala 102']); // A descrição não leva o pavimento.
});

test('memorial identifica população manual e seus coeficientes sem adotar parcelas guardadas', () => {
  const estudo = estudoDuasOrigens(); estudo.populacao.modo = 'manual';
  estudo.populacao.manual = { pessoas: 80, perCap: 150 };
  estudo.residuos.populacao = 21; estudo.residuos.justificativaPopulacao = 'Conferência independente';
  const antes = structuredClone(estudo), texto = textoDocumento(gerarMemorial({ estudo }));
  assert.match(texto, /População de água informada manualmente/);
  assert.match(texto, /População informada manualmente/);
  assert.match(texto, /Personalizado pessoas 150 L\/pessoa·dia/);
  assert.ok(!texto.includes('80 dormitórios'));
  assert.match(texto, /Histórico guardado.*Arquitetura atual.*Arquitetura anterior/);
  assert.ok(!texto.includes('Origem ativa'));
  assert.ok(!texto.includes('Edificação comercial'));
  assert.deepEqual(estudo, antes);
});

test('memorial separa água manual da origem ativa das unidades de resíduos', () => {
  const estudo = estudoDuasOrigens(); estudo.populacao.modo = 'manual';
  estudo.populacao.manual = { pessoas: 80, perCap: 150 };
  const texto = textoDocumento(gerarMemorial({ estudo }));
  assert.match(texto, /População de água informada manualmente/);
  assert.match(texto, /Origem ativa.*Arquitetura atual/);
  assert.match(texto, /P unidades = 2 × 1 \+ 3 × 0 \+ 4 × 0 \+ 5 × 0 = 2 pessoas/);
});

test('memorial não apresenta zeros parciais como unidades adotadas quando a leitura não determina população', () => {
  const estudo = estudoDuasOrigens(); estudo.ambientes = []; estudo.populacao.parcelas = [];
  const texto = textoDocumento(gerarMemorial({ estudo, memorial: 'residuos' }));
  assert.match(texto, /Unidades residenciais adotadas: 1 dormitório Não informado; 2 dormitórios Não informado/);
  assert.match(texto, /P unidades = 2 × Não informado/);
  assert.ok(!texto.includes('= 0 pessoas'));
});

test('memorial de resíduos não herda pendências nem PRELIMINAR do estudo de água', () => {
  const estudo = estudoLegado(); estudo.residuos.populacao = 30; estudo.residuos.testadaM = 12; // Água sem parcelas nem consumo adotado.
  const residuos = textoDocumento(gerarMemorial({ estudo, memorial: 'residuos' }));
  assert.ok(!residuos.includes('PRELIMINAR'));
  assert.ok(!residuos.includes('Aplique explicitamente o consumo estimado'));
  assert.match(residuos, /Cálculo atualizado/);
  assert.match(textoDocumento(gerarMemorial({ estudo, memorial: 'integrado' })), /PRELIMINAR/);
});

test('resultado por aba separa blocos e pendências, mantendo aviso do estudo integrado incompleto', () => {
  const resultado = { completo: false, populacao: { ok: true, parcelas: [] }, consumo: { ok: true },
    reservatorios: { ok: true }, residuos: { ok: false },
    pendencias: [{ campo: 'residuos.testadaM', mensagem: 'PENDENCIA_RESIDUOS' }] };
  const agua = renderizarResultado(resultado, 'agua');
  assert.match(agua, /População de água/); assert.match(agua, /Reservatórios/);
  assert.ok(!agua.includes('População de resíduos')); assert.ok(!agua.includes('Depósito'));
  assert.ok(!agua.includes('PENDENCIA_RESIDUOS')); assert.match(agua, /integrado.*PRELIMINAR/);
  resultado.residuos.ok = true; resultado.consumo.ok = false;
  resultado.pendencias = [{ campo: 'consumo.adotadoLdia', mensagem: 'PENDENCIA_AGUA' }];
  const residuos = renderizarResultado(resultado, 'residuos');
  assert.match(residuos, /População de resíduos/); assert.match(residuos, /Depósito/);
  assert.ok(!residuos.includes('População de água')); assert.ok(!residuos.includes('Reservatórios'));
  assert.ok(!residuos.includes('PENDENCIA_AGUA')); assert.match(residuos, /integrado.*PRELIMINAR/);
});

test('pendências comuns de coleta continuam visíveis e bloqueiam as duas abas', () => {
  const resultado = { completo: false, populacao: { ok: true }, consumo: { ok: true },
    reservatorios: { ok: true }, residuos: { ok: true },
    pendencias: [{ campo: 'coleta.exigeRecoleta', mensagem: 'ARQUITETURA_DESATUALIZADA' }] };
  for (const qual of ['agua', 'residuos']) {
    const html = renderizarResultado(resultado, qual);
    assert.match(html, /ARQUITETURA_DESATUALIZADA/);
    assert.ok(!html.includes('class="situacao ok"'));
  }
});
