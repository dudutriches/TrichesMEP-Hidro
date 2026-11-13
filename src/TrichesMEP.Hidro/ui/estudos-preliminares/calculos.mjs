import { ocupacoes, catalogoTanques, dimensoesTanques, tiposComerciais, indicadoresResiduos, fatoresComerciais, contentores } from './catalogo.mjs';
export { ocupacoes, catalogoTanques, tiposComerciais, referencia } from './catalogo.mjs';

const objeto = v => v !== null && typeof v === 'object' && !Array.isArray(v);
const seguro = v => typeof v === 'number' && Number.isFinite(v) && v >= 0 && v <= Number.MAX_SAFE_INTEGER;
const erro = (pendencias, campo, mensagem) => pendencias.push({ campo, mensagem });
const numero = (valor, padrao, campo, pendencias, positivo = false, inteiro = false) => {
  const v = valor === undefined ? padrao : valor;
  if (!seguro(v) || (positivo && v <= 0) || (inteiro && !Number.isSafeInteger(v))) {
    erro(pendencias, campo, `Informe ${campo}: número finito ${positivo ? 'positivo' : 'não negativo'}${inteiro ? ', inteiro' : ''} dentro da faixa segura.`);
    return null;
  }
  return v;
};
const validarResultado = (v, campo, pendencias) => {
  if (!seguro(v)) { erro(pendencias, campo, 'O resultado excede a faixa numérica segura.'); return null; }
  return v;
};
const retorno = (pendencias, dados) => ({ ok: !pendencias.length, pendencias, ...dados });
const somar = valores => valores.reduce((s, v) => s + v, 0);
const rotulos = { seco: 'Recicláveis secos', rejeito: 'Rejeito', organico: 'Orgânico', vidro: 'Vidro' };
const fracoes = ['rejeito', 'seco', 'vidro', 'organico'];

// Sem ceil na população principal: preserva 0,1333 pessoa/m² da referência.
export function calcularPopulacao(entradas) {
  const pendencias = [];
  if (!Array.isArray(entradas) || !entradas.length)
    return retorno([{ campo: 'populacao.parcelas', mensagem: 'Informe ao menos uma parcela de população.' }], { pessoasAgua: null, consumoLdia: null, parcelas: [] });
  const parcelas = entradas.map((valor, indice) => {
    const p = objeto(valor) ? valor : {};
    const campo = `populacao.parcelas.${indice}`, antes = pendencias.length;
    const regra = ocupacoes.find(o => o.id === p.criterio);
    if (!regra) erro(pendencias, `${campo}.criterio`, 'Escolha um critério de população disponível.');
    const quantidade = numero(p.quantidade, null, `${campo}.quantidade`, pendencias);
    const repeticoes = numero(p.repeticoes, 1, `${campo}.repeticoes`, pendencias, true, true);
    const perBed = regra?.id === 'custom' ? numero(p.perBed, null, `${campo}.perBed`, pendencias, true) : regra?.perBed;
    const perCap = regra?.id === 'custom' ? numero(p.perCap, null, `${campo}.perCap`, pendencias, true) : regra?.perCap;
    let pessoasAgua = null, consumoLdia = null, memoria = '';
    if (pendencias.length === antes) {
      pessoasAgua = validarResultado(quantidade * repeticoes * perBed, campo, pendencias);
      consumoLdia = validarResultado(pessoasAgua * perCap, campo, pendencias);
      memoria = `${quantidade} ${regra.baseLabel} × ${repeticoes} repetições × ${perBed} = ${pessoasAgua} ${regra.popTermo}; × ${perCap} ${regra.capUnit} = ${consumoLdia} L/dia. Critério do Recalque: ${regra.fonte || 'personalizado'}.`;
    }
    return { ...p, quantidade, repeticoes, pessoasAgua, consumoLdia, perCap, perBed, memoria };
  });
  const pessoasAgua = validarResultado(somar(parcelas.map(p => p.pessoasAgua || 0)), 'populacao.total', pendencias);
  const consumoLdia = validarResultado(somar(parcelas.map(p => p.consumoLdia || 0)), 'consumo.total', pendencias);
  return retorno(pendencias, { pessoasAgua: pendencias.length ? null : pessoasAgua, consumoLdia: pendencias.length ? null : consumoLdia, parcelas });
}

export function calcularConsumo(estudo = {}) {
  const populacao = calcularPopulacao(estudo?.populacao?.parcelas);
  const pendencias = [...populacao.pendencias];
  const c = estudo?.consumo || {}, a = c.complementos || {}, modelo = c.complementosModelo || {};
  const areasComunsM2 = numero(a.areasComunsM2, 0, 'consumo.areasComunsM2', pendencias);
  const lojasM2 = numero(a.lojasM2, 0, 'consumo.lojasM2', pendencias);
  const areasModeloM2 = numero(modelo.areasComunsM2, 0, 'consumo.modelo.areasComunsM2', pendencias);
  const lojasModeloM2 = numero(modelo.lojasM2, 0, 'consumo.modelo.lojasM2', pendencias);
  const divisor = numero(a.lojasDivisor, 7.5, 'consumo.lojasDivisor', pendencias, true);
  const zeladores = numero(a.zeladores, 0, 'consumo.zeladores', pendencias, false, true);
  const maquinas = numero(a.lavanderiaMaquinas, 0, 'consumo.lavanderiaMaquinas', pendencias, false, true);
  const lmaquina = numero(a.lavanderiaLmaquina, 3000, 'consumo.lavanderiaLmaquina', pendencias, true);
  const residencial = populacao.parcelas.find(p => ocupacoes.find(o => o.id === p.criterio)?.dorm);
  const lzeladoria = numero(a.zeladoriaLdiaPorPessoa, residencial?.perCap || 200, 'consumo.zeladoriaLdiaPorPessoa', pendencias, true);
  const comuns = Math.ceil(areasComunsM2 + areasModeloM2), lojas = Math.ceil((lojasM2 + lojasModeloM2) / divisor);
  const complementos = [
    { id: 'areasComuns', pessoasAgua: comuns, consumoLdia: comuns * 5, memoria: `ceil(${areasComunsM2} + ${areasModeloM2} m²) × 5 L/pessoa·dia = ${comuns * 5} L/dia.` },
    { id: 'lojas', pessoasAgua: lojas, consumoLdia: lojas * 50, memoria: `ceil((${lojasM2} + ${lojasModeloM2} m²) ÷ ${divisor}) × 50 L/pessoa·dia = ${lojas * 50} L/dia.` },
    { id: 'zeladoria', pessoasAgua: zeladores, consumoLdia: zeladores * lzeladoria, memoria: `${zeladores} pessoas × ${lzeladoria} L/pessoa·dia = ${zeladores * lzeladoria} L/dia.` },
    { id: 'lavanderia', pessoasAgua: 0, consumoLdia: maquinas * lmaquina, memoria: `${maquinas} máquinas × ${lmaquina} L/máquina·dia = ${maquinas * lmaquina} L/dia (sem acréscimo de população).` },
  ];
  let estimadoLdia = validarResultado(populacao.consumoLdia + somar(complementos.map(p => p.consumoLdia)), 'consumo.estimadoLdia', pendencias);
  const pessoasAgua = validarResultado(populacao.pessoasAgua + somar(complementos.map(p => p.pessoasAgua)), 'consumo.pessoasAgua', pendencias);
  if (!populacao.ok || pendencias.length) estimadoLdia = null;
  const adotadoLdia = c.adotadoLdia == null ? null : numero(c.adotadoLdia, null, 'consumo.adotadoLdia', pendencias);
  if (c.adotadoLdia == null) erro(pendencias, 'consumo.adotadoLdia', 'Aplique explicitamente o consumo estimado ou informe o consumo adotado em L/dia.');
  return retorno(pendencias, { estimadoLdia, adotadoLdia, pessoasAgua: estimadoLdia === null ? null : pessoasAgua, parcelas: [...populacao.parcelas, ...complementos], memorias: [...populacao.parcelas, ...complementos].map(p => p.memoria) });
}

// Mesmo conjunto e ordem da referência: menor sobra, preferindo pelo menos duas células.
function configuracoesTanques(volume, tamanhos, maxN) {
  if (volume <= 0) return [];
  const unicos = [...new Set(tamanhos)].sort((a, b) => b - a);
  const todas = unicos.map(tamanhoL => ({ tamanhoL, quantidade: Math.ceil(volume / tamanhoL) }))
    .map(c => ({ ...c, totalL: c.tamanhoL * c.quantidade, sobraL: c.tamanhoL * c.quantidade - volume })).filter(c => c.quantidade <= maxN);
  let grupo = todas.filter(c => c.quantidade >= 2);
  if (grupo.length < 2) grupo = todas;
  if (!grupo.length) {
    const tamanhoL = unicos[0], quantidade = Math.ceil(volume / tamanhoL);
    grupo = [{ tamanhoL, quantidade, totalL: tamanhoL * quantidade, sobraL: tamanhoL * quantidade - volume }];
  }
  grupo.sort((a, b) => a.sobraL - b.sobraL || a.quantidade - b.quantidade);
  const menorQuantidade = [...grupo].sort((a, b) => a.quantidade - b.quantidade || b.tamanhoL - a.tamanhoL)[0];
  return [...new Set([...grupo.slice(0, 3), menorQuantidade, ...grupo])].slice(0, 6);
}

function grupoReservatorio(id, necessarioL, entrada, pendencias) {
  const maxN = id === 'inf' ? 10 : 3;
  const configuracoes = Object.entries(catalogoTanques).flatMap(([marca, tamanhos]) =>
    configuracoesTanques(necessarioL, tamanhos, maxN).map(c => ({ ...c, marca, modo: 'automatico', dimensoes: dimensoesTanques[marca]?.[c.tamanhoL] || null })));
  const primeiras = Object.keys(catalogoTanques).map(m => configuracoes.find(c => c.marca === m)).filter(Boolean)
    .sort((a, b) => a.sobraL - b.sobraL || a.quantidade - b.quantidade);
  const selecao = entrada.adotados?.[id];
  const selecionados = selecao == null ? (primeiras.length ? [primeiras[0]] : []) : (Array.isArray(selecao) ? selecao : [selecao]);
  const adotados = selecionados.map((p, indice) => {
    const campo = `reservatorios.adotados.${id}.${indice}`;
    if (!objeto(p)) { erro(pendencias, campo, 'Configuração de tanque inválida.'); return { totalL: 0 }; }
    const tamanhoL = numero(p.tamanhoL, null, `${campo}.tamanhoL`, pendencias, true);
    const quantidade = numero(p.quantidade, null, `${campo}.quantidade`, pendencias, true, true);
    const utilL = numero(p.utilL, tamanhoL, `${campo}.utilL`, pendencias, true);
    const personalizado = p.marca === 'Personalizado';
    const catalogados = catalogoTanques[p.marca] || Object.keys(dimensoesTanques[p.marca] || {}).map(Number);
    if (!personalizado && !catalogados.includes(tamanhoL)) erro(pendencias, `${campo}.marca`, 'Marca e volume não correspondem ao catálogo da referência.');
    if (utilL > tamanhoL) erro(pendencias, `${campo}.utilL`, 'Volume útil não pode superar a capacidade nominal.');
    const totalL = validarResultado(utilL * quantidade, campo, pendencias);
    return { marca: p.marca, tamanhoL, quantidade, utilL, totalL, sobraL: totalL - necessarioL, modo: personalizado ? 'personalizado' : selecao == null ? 'automatico' : 'manual', dimensoes: dimensoesTanques[p.marca]?.[tamanhoL] || null };
  });
  const adotadoL = validarResultado(somar(adotados.map(p => p.totalL || 0)), `reservatorios.${id}.adotadoL`, pendencias);
  const sobraL = adotadoL - necessarioL;
  if (sobraL < 0) erro(pendencias, `reservatorios.${id}`, `Capacidade insuficiente: déficit de ${-sobraL} L.`);
  return { id, necessarioL, adotadoL, sobraL, atende: sobraL >= 0 && !pendencias.some(p => p.campo.includes(`.${id}`)), configuracoes, adotados, celulasSugeridas: necessarioL > 4000 ? 2 : 1, memoria: `${id}: necessário ${necessarioL} L; adotado ${adotadoL} L úteis; sobra ${sobraL} L.` };
}

export function calcularReservatorios(entrada = {}, consumoLdia) {
  const pendencias = []; entrada = objeto(entrada) ? entrada : {};
  const consumo = numero(consumoLdia, null, 'reservatorios.consumoLdia', pendencias);
  const dias = numero(entrada.dias, 2, 'reservatorios.dias', pendencias, true);
  const inferiorPercentual = numero(entrada.inferiorPercentual, 60, 'reservatorios.inferiorPercentual', pendencias);
  if (inferiorPercentual > 100) erro(pendencias, 'reservatorios.inferiorPercentual', 'O percentual inferior deve estar entre 0 e 100%.');
  const rtiL = numero(entrada.rtiL, 0, 'reservatorios.rtiL', pendencias);
  const configuracao = entrada.configuracao ?? 'dividido';
  if (!['dividido', 'unico'].includes(configuracao)) erro(pendencias, 'reservatorios.configuracao', 'Escolha inferior/superior ou reservatório único.');
  let consumoL = validarResultado(consumo * dias, 'reservatorios.consumoL', pendencias);
  const inferiorL = consumoL * inferiorPercentual / 100, superiorL = consumoL * (100 - inferiorPercentual) / 100 + rtiL;
  const unicoL = validarResultado(consumoL + rtiL, 'reservatorios.unicoL', pendencias);
  if (pendencias.length) return retorno(pendencias, { consumoL: null, inferiorL: null, superiorL: null, unicoL: null, configuracao, grupos: [] });
  const papeis = configuracao === 'unico' ? [['unico', unicoL]] : [['inf', inferiorL], ['sup', superiorL]];
  const grupos = papeis.map(([id, v]) => grupoReservatorio(id, v, entrada, pendencias));
  return retorno(pendencias, { consumoL, inferiorL, superiorL, unicoL, configuracao, dias, inferiorPercentual, rtiL, grupos, memoria: `${consumo} L/dia × ${dias} dias = ${consumoL} L de consumo. Inferior ${inferiorPercentual}%; superior ${100 - inferiorPercentual}% + ${rtiL} L RTI. Único ${unicoL} L.` });
}

function tamanhosContentores(volumeL, fracao, opcoes) {
  let tamanhos;
  if (fracao === 'seco') tamanhos = volumeL <= 1000 ? [240] : [1000];
  if (fracao === 'organico') tamanhos = [120];
  if (fracao === 'rejeito') tamanhos = volumeL <= 1000 || !opcoes.regiaoNorte ? [240] : [240, 1000];
  if (fracao === 'vidro') tamanhos = volumeL <= 2000 || opcoes.coletaSeletivaVidro !== false ? [240, 660, 1000] : [];
  return tamanhos;
}

function alternativasContentores(volumeL, fracao, opcoes) {
  if (volumeL <= 0) return [];
  const tamanhos = tamanhosContentores(volumeL, fracao, opcoes);
  if (!tamanhos.length) return [{ pev: true }];
  const todas = tamanhos.map(tamanhoL => { const quantidade = Math.ceil(volumeL / tamanhoL); return { tamanhoL, quantidade, totalL: tamanhoL * quantidade, sobraL: tamanhoL * quantidade - volumeL, dimensoes: contentores[tamanhoL] }; });
  const ateOito = todas.filter(c => c.quantidade <= 8);
  const pool = ateOito.length ? ateOito : todas;
  pool.sort((a, b) => a.sobraL - b.sobraL || a.quantidade - b.quantidade);
  const sem660 = pool.findIndex(c => c.tamanhoL !== 660);
  if (sem660 > 0) pool.unshift(...pool.splice(sem660, 1));
  return pool;
}

// A referência usa centímetros e escolhe o arranjo mais próximo de um quadrado.
function layoutDeposito(porTamanho, comprimentoMinimoM) {
  const itens = [];
  for (const tamanhoL of [1000, 660, 240, 120])
    for (let i = 0; i < porTamanho[tamanhoL]; i++) itens.push({ tamanhoL, ...contentores[tamanhoL] });
  if (!itens.length) return null;
  const manobra = Math.max(75, ...itens.map(c => c.profundidadeCm));
  const largMin = Math.max(180, Math.round((comprimentoMinimoM || 0) * 100));
  const arranjos = [];
  for (let cols = Math.ceil(itens.length / 2); cols <= itens.length; cols++) {
    const rows = []; for (let i = 0; i < itens.length; i += cols) rows.push(itens.slice(i, i + cols));
    const largArr = Math.max(...rows.map(r => somar(r.map(c => c.larguraCm)) + (r.length - 1) * 10));
    const prof = somar(rows.map(r => Math.max(...r.map(c => c.profundidadeCm)))) + (rows.length - 1) * 15;
    const larg = Math.max(largArr, largMin), total = prof + manobra;
    arranjos.push({ colunas: cols, fileiras: rows, larg, largArr, prof, total, score: Math.abs(larg - total) + cols * 0.01 });
  }
  const validos = arranjos.filter(a => a.total <= 500);
  const pool = validos.length ? validos : [...arranjos].sort((a, b) => a.total - b.total).slice(0, 1);
  pool.sort((a, b) => a.score - b.score);
  const escolhido = pool[0];
  return { larguraM: escolhido.larg / 100, profundidadeM: escolhido.total / 100, profundidadeFileirasM: escolhido.prof / 100, manobraM: manobra / 100, areaM2: escolhido.larg * escolhido.total / 10000, limitouProfundidade: !validos.length, layout: { colunas: escolhido.colunas, fileiras: escolhido.fileiras } };
}

export function calcularResiduos(entrada = {}) {
  const pendencias = []; entrada = objeto(entrada) ? entrada : {};
  const unidades = entrada.unidades || {};
  const populacaoUnidades = somar([1, 2, 3, 4].map(i => numero(unidades[`u${i}`], 0, `residuos.unidades.u${i}`, pendencias, false, true) * (i + 1)));
  const temUnidades = [1, 2, 3, 4].some(i => unidades[`u${i}`] !== undefined);
  const populacao = entrada.populacao == null ? (temUnidades ? populacaoUnidades : null) : numero(entrada.populacao, null, 'residuos.populacao', pendencias);
  const comercial = entrada.comercial || {};
  if (populacao === null && !comercial.ativo) erro(pendencias, 'residuos.populacao', 'Informe população para resíduos ou quantidades de unidades.');
  const p = populacao ?? 0;
  const testadaM = numero(entrada.testadaM, 0, 'residuos.testadaM', pendencias);
  const alturaSacosM = numero(entrada.alturaSacosM, 1.2, 'residuos.alturaSacosM', pendencias, true);
  const frequencias = { seco: 1, rejeito: 3, organico: 2, ...entrada.frequencias };
  const vidroIndicador = entrada.vidroIndicador === undefined ? 4 : entrada.vidroIndicador;
  const indicadores = {};
  for (const fracao of ['seco', 'rejeito', 'organico']) {
    const f = frequencias[fracao];
    if (!Number.isSafeInteger(f) || !Object.hasOwn(indicadoresResiduos[fracao], f)) erro(pendencias, `residuos.frequencias.${fracao}`, `Frequência não suportada para ${rotulos[fracao]}.`);
    indicadores[fracao] = indicadoresResiduos[fracao][f];
  }
  if (![2, 4].includes(vidroIndicador)) erro(pendencias, 'residuos.vidroIndicador', 'Adote indicador de vidro de 4 ou 2 L/pessoa; não é frequência de coleta.');
  indicadores.vidro = vidroIndicador;
  const volumesL = Object.fromEntries(Object.entries(indicadores).map(([fracao, indicador]) => [fracao, p * indicador]));
  const grupos = [{ id: 'residencial', label: 'Residencial', volumesL, memorias: fracoes.map(f => `${rotulos[f]}: ${p} pessoas × ${indicadores[f]} L/pessoa = ${volumesL[f]} L de dimensionamento${f === 'vidro' ? ' (indicador de vidro)' : ` (${frequencias[f]} coletas/semana)`}.`) }];
  if (comercial.ativo) {
    const tipo = tiposComerciais.find(t => t.id === (comercial.tipo === undefined ? 1 : comercial.tipo));
    const areaM2 = numero(comercial.areaM2, 0, 'residuos.comercial.areaM2', pendencias);
    if (!tipo) erro(pendencias, 'residuos.comercial.tipo', 'Selecione um tipo comercial disponível.');
    else if (tipo.special) erro(pendencias, 'residuos.comercial.tipo', `${tipo.label}: dimensione por quartos/leitos pelo método residencial e adote explicitamente a população; não se aplica n×A×f×K.`);
    else {
      const cf = { seco: 1, rejeito: 6, organico: 2, ...comercial.frequencias };
      const v = { vidro: numero(comercial.vidroL, 0, 'residuos.comercial.vidroL', pendencias) }, memorias = [];
      for (const [fracao, k] of [['seco', tipo.K1], ['rejeito', tipo.K2], ['organico', tipo.K3]]) {
        const f = cf[fracao];
        if (!Number.isSafeInteger(f) || !Object.hasOwn(fatoresComerciais, f)) erro(pendencias, `residuos.comercial.frequencias.${fracao}`, 'Frequência comercial não suportada.');
        v[fracao] = tipo.n * areaM2 * fatoresComerciais[f] * k;
        memorias.push(`${rotulos[fracao]}: n ${tipo.n} × ${areaM2} m² × f ${fatoresComerciais[f]} (${f} coletas/semana) × K ${k} = ${v[fracao]} L de dimensionamento.`);
      }
      memorias.push(`Vidro comercial informado: ${v.vidro} L de dimensionamento.`);
      grupos.push({ id: 'comercial', label: tipo.label, volumesL: v, memorias });
    }
  }
  for (const g of grupos) for (const [f, v] of Object.entries(g.volumesL)) validarResultado(v, `residuos.${g.id}.${f}`, pendencias);
  validarResultado(populacaoUnidades, 'residuos.populacaoUnidades', pendencias);
  if (pendencias.length) return retorno(pendencias, { populacao: null, populacaoUnidades, grupos: [], fluxos: [], totais: null, deposito: null });
  const combinar = comercial.ativo && comercial.combinar && grupos.length === 2;
  const fontes = combinar ? [{ id: 'combinado', volumesL: Object.fromEntries(fracoes.map(f => [f, somar(grupos.map(g => g.volumesL[f]))])), memorias: fracoes.map(f => `${rotulos[f]}: ${grupos[0].volumesL[f]} L residencial + ${grupos[1].volumesL[f]} L comercial.`) }] : grupos;
  const fluxos = fontes.flatMap(g => fracoes.map(fracao => {
    const volumeL = g.volumesL[fracao], alternativas = alternativasContentores(volumeL, fracao, entrada);
    let adotado = alternativas[0] || null;
    const escolha = entrada.adotados?.[`${g.id}:${fracao}`];
    if (escolha != null) {
      const campo = `residuos.adotados.${g.id}:${fracao}`;
      const tamanhoL = numero(escolha.tamanhoL, null, `${campo}.tamanhoL`, pendencias, true);
      const quantidade = numero(escolha.quantidade, null, `${campo}.quantidade`, pendencias, true, true);
      // 660 L exige escolha explícita; alternativas filtradas por até oito não restringem uma escolha manual.
      const valido = tamanhosContentores(volumeL, fracao, entrada).includes(tamanhoL);
      if (!valido) erro(pendencias, campo, 'Contentor não permitido para esta fração, região e volume.');
      const totalL = validarResultado(tamanhoL * quantidade, campo, pendencias);
      adotado = { tamanhoL, quantidade, totalL, sobraL: totalL - volumeL, dimensoes: contentores[tamanhoL] };
      if (totalL < volumeL) erro(pendencias, campo, `Capacidade insuficiente: déficit de ${volumeL - totalL} L.`);
    }
    return { grupo: g.id, fracao, volumeL, alternativas, adotado, memoria: g.memorias.find(m => m.startsWith(`${rotulos[fracao]}:`)) };
  }));
  const totais = { quantidade: 0, capacidadeL: 0, areaPisoM2: 0, pev: 0, porTamanho: { 120: 0, 240: 0, 660: 0, 1000: 0 } };
  for (const f of fluxos) {
    const c = f.adotado; if (!c) continue;
    if (c.pev) { totais.pev++; continue; }
    totais.quantidade += c.quantidade; totais.capacidadeL += c.totalL;
    if (c.dimensoes) { totais.porTamanho[c.tamanhoL] += c.quantidade; totais.areaPisoM2 += c.quantidade * c.dimensoes.larguraCm * c.dimensoes.profundidadeCm / 10000; }
  }
  for (const [k, v] of Object.entries(totais)) if (typeof v === 'number') validarResultado(v, `residuos.totais.${k}`, pendencias);
  const comprimentoMinimoM = testadaM <= 0 ? null : testadaM <= 10 ? 1.3 : testadaM <= 15 ? 1.9 : testadaM <= 25 ? 2.5 : 3.15;
  // ponytail: limite explícito evita expandir milhares de objetos de croqui; revisar o estudo acima de mil contentores.
  if (totais.quantidade > 1000) erro(pendencias, 'residuos.deposito', 'Mais de 1.000 contentores: revisar capacidade e estudo de implantação antes de gerar croqui.');
  const layout = totais.quantidade <= 1000 ? layoutDeposito(totais.porTamanho, comprimentoMinimoM) : null;
  const volumeDimensionamentoL = validarResultado(somar(fluxos.map(f => f.volumeL)), 'residuos.volumeDimensionamentoL', pendencias);
  const deposito = { testadaM, comprimentoMinimoM, alturaSacosM, areaPisoM2: totais.areaPisoM2, volumeDimensionamentoL, recuoCaminhao: volumeDimensionamentoL > 2400, pendenciaTestada: !comprimentoMinimoM, ...layout };
  if (!comprimentoMinimoM && totais.quantidade > 0) erro(pendencias, 'residuos.testadaM', 'Informe a testada para conferir o comprimento mínimo do depósito externo.');
  if (layout?.limitouProfundidade) erro(pendencias, 'residuos.deposito', 'Arranjo excede o limite de profundidade de 5 m da referência.');
  return retorno(pendencias, { populacao: p, populacaoUnidades, grupos, fluxos, totais, deposito });
}

export function calcularEstudo(estudo = {}) {
  const populacao = calcularPopulacao(estudo?.populacao?.parcelas);
  const consumo = calcularConsumo(estudo);
  const reservatorios = calcularReservatorios(estudo?.reservatorios, consumo.adotadoLdia);
  const residuos = calcularResiduos(estudo?.residuos);
  const pendencias = [...populacao.pendencias, ...consumo.pendencias, ...reservatorios.pendencias, ...residuos.pendencias];
  for (const [campo, chave] of [['adotadaAgua', 'pessoasAguaAdotadas'], ['adotadaResiduos', 'pessoasResiduosAdotadas']]) {
    const valor = estudo?.populacao?.[campo];
    populacao[chave] = valor == null ? null : numero(valor, null, `populacao.${campo}`, pendencias);
  }
  const coleta = estudo?.coleta;
  const temImportacao = populacao.parcelas.some(p => Array.isArray(p.origemIds) && p.origemIds.length) || (estudo?.ambientes || []).length > 0;
  if (temImportacao && !coleta?.fontes?.length) erro(pendencias, 'coleta.fontes', 'Confirme a origem das parcelas importadas antes de concluir.');
  if (temImportacao && !coleta?.revalidada) erro(pendencias, 'coleta.revalidada', 'Revalide os dados da arquitetura vinculada.');
  if (coleta) {
    pendencias.push(...(Array.isArray(coleta.pendencias) ? coleta.pendencias : []));
    if (coleta.exigeRecoleta) erro(pendencias, 'coleta.exigeRecoleta', 'Recolha e confira a arquitetura vinculada para atualizar este estudo aberto.');
    if (coleta.fontes?.length) {
      if (!coleta.revalidada) erro(pendencias, 'coleta.revalidada', 'Revalide os dados da arquitetura vinculada.');
      if (coleta.fontes.length > 1 && !coleta.ocorrenciasDistintasConfirmadas) erro(pendencias, 'coleta.ocorrenciasDistintasConfirmadas', 'Confirme quais origens representam ocorrências distintas.');
    }
  }
  for (const a of estudo?.ambientes || []) if (a.adotado?.incluir !== false) {
    // Diagnósticos lidos permanecem na origem. Após revisão e consolidação,
    // os bloqueios vigentes são os de coleta.pendencias, derivados dos valores adotados.
    if (!a.adotado?.revisado || !coleta?.revalidada)
      pendencias.push(...(Array.isArray(a.pendencias) ? a.pendencias : []).map((p, i) =>
        typeof p === 'string' ? { campo: `ambientes.${a.id || ''}.diagnostico.${i}`, mensagem: p } : p));
    if (!a.adotado?.revisado) erro(pendencias, `ambientes.${a.id || ''}.revisado`, 'Revise a ocorrência da arquitetura antes de concluir.');
  }
  const unicas = [...new Map(pendencias.map(p => [`${p.campo}:${p.mensagem}`, p])).values()];
  return { populacao, consumo, reservatorios, residuos, pendencias: unicas, completo: !unicas.length };
}
