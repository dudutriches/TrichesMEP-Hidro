// @ts-check
// As unidades residenciais contam pela origem ou pelos valores adotados no estudo.
// O dimensionamento também recebe resíduos comerciais e pode combinar as frações.
import { tiposComerciais, indicadoresResiduos, indicadoresVidro, fatoresComerciais,
  contentores, pessoasPorUnidade, criteriosDoDeposito } from './catalogo.mjs';
import { completarEstudo, completarResiduos, copiar, modoEscolhido, chaveDoFluxo, FAIXAS_DE_UNIDADE, FRACOES_COM_COLETA } from './documento.mjs';
import { ambientesDaOrigem, contarUnidades, origemUnica, unidadeInformada } from './arquitetura.mjs';
import { numero, validarResultado, erro, retorno, somar, capacidadeNecessaria, menorSobra, conferirCapacidade } from './medidas.mjs';
import { memoria } from './memoria.mjs';
import { CAMPOS, FRACOES, campoDoItem, nomeDaFracaoNoCalculo, nomeDoFluxo, rotuloDasUnidades, JUSTIFICATIVA_PELAS_UNIDADES } from './rotulos.mjs';

/** @import { Estudo, EstudoCompleto, Pendencia, EntradaResiduos, Residuos, GrupoResiduos, Fracao } from './documento.mjs' */
/** @import { DimensoesContentor } from './catalogo.mjs' */
/** @import { Memoria } from './memoria.mjs' */

// O croqui desenha contentor por contentor; acima disto o estudo pede revisão antes de qualquer arranjo.
const MAXIMO_DE_CONTENTORES = 1000;
// Dos contentores de vidro, o de 660 L só entra por escolha explícita, mesmo quando teria a menor sobra.
const TAMANHO_SO_POR_ESCOLHA_L = 660;

/** @type {Record<Fracao, (volumeL: number, entrada: Residuos) => number[]>} */
const TAMANHOS_DA_FRACAO = {
  seco: volumeL => volumeL <= 1000 ? [240] : [1000],
  organico: () => [120],
  rejeito: (volumeL, { regiaoNorte }) => volumeL <= 1000 || !regiaoNorte ? [240] : [240, 1000],
  vidro: (volumeL, { coletaSeletivaVidro }) => volumeL <= 2000 || coletaSeletivaVidro !== false ? [240, TAMANHO_SO_POR_ESCOLHA_L, 1000] : [],
};

/**
 * O PEV dispensa contentor no depósito. Na escolha manual os valores inválidos
 * ficam nulos para que a tela mostre a pendência junto à fração.
 * @typedef {{ pev: true, dimensoes?: never, tamanhoL?: never, quantidade?: never, totalL?: never, sobraL?: never }
 *   | { pev?: false, tamanhoL: number | null, quantidade: number | null, totalL: number | null,
 *       sobraL: number, dimensoes?: DimensoesContentor }} ContentorCalculado
 */

/**
 * @param {number} volumeL
 * @param {number[]} tamanhos
 * @returns {ContentorCalculado[]}
 */
function alternativasContentores(volumeL, tamanhos) {
  if (volumeL <= 0) return [];
  if (!tamanhos.length) return [{ pev: true }];
  const todas = tamanhos.map(tamanhoL => ({ ...capacidadeNecessaria(volumeL, tamanhoL), dimensoes: contentores[tamanhoL] }));
  const ateOito = todas.filter(c => c.quantidade <= 8);
  const pool = ateOito.length ? ateOito : todas;
  pool.sort(menorSobra);
  const semEscolha = pool.findIndex(c => c.tamanhoL !== TAMANHO_SO_POR_ESCOLHA_L);
  if (semEscolha > 0) pool.unshift(...pool.splice(semEscolha, 1));
  return pool;
}

/**
 * A referência usa centímetros e escolhe o arranjo mais próximo de um quadrado.
 * @param {Record<number, number>} porTamanho
 * @param {number | null} comprimentoMinimoM
 */
function layoutDeposito(porTamanho, comprimentoMinimoM) {
  const itens = [], deposito = criteriosDoDeposito;
  for (const tamanhoL of Object.keys(contentores).map(Number).sort((a, b) => b - a))
    for (let i = 0; i < porTamanho[tamanhoL]; i++) itens.push({ tamanhoL, ...contentores[tamanhoL] });
  if (!itens.length) return null;
  const manobra = Math.max(deposito.manobraMinimaCm, ...itens.map(c => c.profundidadeCm));
  const largMin = Math.max(deposito.larguraMinimaCm, Math.round((comprimentoMinimoM || 0) * 100));
  const arranjos = [];
  for (let cols = Math.ceil(itens.length / 2); cols <= itens.length; cols++) {
    const rows = []; for (let i = 0; i < itens.length; i += cols) rows.push(itens.slice(i, i + cols));
    const largArr = Math.max(...rows.map(r => somar(r.map(c => c.larguraCm)) + (r.length - 1) * deposito.folgaLateralCm));
    const prof = somar(rows.map(r => Math.max(...r.map(c => c.profundidadeCm)))) + (rows.length - 1) * deposito.folgaEntreFileirasCm;
    const larg = Math.max(largArr, largMin), total = prof + manobra;
    arranjos.push({ fileiras: rows, larg, prof, total, score: Math.abs(larg - total) + cols * 0.01 });
  }
  const validos = arranjos.filter(a => a.total <= deposito.profundidadeMaximaCm);
  const pool = validos.length ? validos : [...arranjos].sort((a, b) => a.total - b.total).slice(0, 1);
  pool.sort((a, b) => a.score - b.score);
  const escolhido = pool[0];
  return { larguraM: escolhido.larg / 100, profundidadeM: escolhido.total / 100, profundidadeFileirasM: escolhido.prof / 100, manobraM: manobra / 100,
    areaM2: escolhido.larg * escolhido.total / 10000, limitouProfundidade: !validos.length,
    layout: { fileiras: escolhido.fileiras } };
}

/**
 * @typedef {{ testadaM: number, comprimentoMinimoM: number | null, areaPisoM2: number,
 *   recuoCaminhao: boolean } & Partial<NonNullable<ReturnType<typeof layoutDeposito>>>} Deposito
 * @typedef {{ id: GrupoResiduos, volumesL: Record<Fracao, number | null>, memorias: Record<Fracao, Memoria> }} GrupoCalculado
 */

/**
 * @template T
 * @param {(fracao: Fracao) => T} obter
 */
function porFracao(obter) {
  return /** @type {Record<Fracao, T>} */ (Object.fromEntries(FRACOES.map(f => [f, obter(f)])));
}

/**
 * @param {Residuos} entrada
 * @param {number} p População residencial.
 * @param {Pendencia[]} pendencias
 */
function gruposDeResiduos({ comercial, frequencias, vidroIndicador }, p, pendencias) {
  const indicadores = { seco: 0, rejeito: 0, organico: 0, vidro: vidroIndicador };
  for (const fracao of FRACOES_COM_COLETA) {
    const f = frequencias[fracao];
    if (!Number.isSafeInteger(f) || !Object.hasOwn(indicadoresResiduos[fracao], f)) erro(pendencias, `residuos.frequencias.${fracao}`, `Frequência não suportada para ${nomeDaFracaoNoCalculo[fracao]}.`);
    else indicadores[fracao] = indicadoresResiduos[fracao][f];
  }
  if (!indicadoresVidro.includes(vidroIndicador)) erro(pendencias, 'residuos.vidroIndicador', `Adote indicador de vidro de ${indicadoresVidro.join(' ou ')} L/pessoa; não é frequência de coleta.`);
  const volumesL = /** @type {Record<Fracao, number>} */ (Object.fromEntries(Object.entries(indicadores).map(([fracao, indicador]) => [fracao, p * indicador])));
  /** @type {GrupoCalculado[]} */
  const grupos = [{ id: 'residencial', volumesL, memorias: porFracao(f => f === 'vidro'
    ? memoria`${nomeDaFracaoNoCalculo[f]}: ${p} pessoas × ${indicadores[f]} L/pessoa = ${volumesL[f]} L de dimensionamento (indicador de vidro).`
    : memoria`${nomeDaFracaoNoCalculo[f]}: ${p} pessoas × ${indicadores[f]} L/pessoa = ${volumesL[f]} L de dimensionamento (${frequencias[f]} coletas/semana).`) }];
  if (comercial.ativo) {
    const tipo = tiposComerciais.find(t => t.id === comercial.tipo);
    const areaM2 = numero(comercial.areaM2, 'residuos.comercial.areaM2', pendencias, { nome: CAMPOS.comercial.areaM2 });
    if (!tipo) erro(pendencias, 'residuos.comercial.tipo', 'Selecione um tipo comercial disponível.');
    else if (tipo.special || tipo.K1 == null || tipo.K2 == null || tipo.K3 == null) erro(pendencias, 'residuos.comercial.tipo', `${tipo.label}: dimensione por quartos/leitos pelo método residencial e adote explicitamente a população; não se aplica n×A×f×K.`);
    else {
      const vidro = numero(comercial.vidroL, 'residuos.comercial.vidroL', pendencias, { nome: CAMPOS.comercial.vidroL });
      const v = { vidro, seco: 0, rejeito: 0, organico: 0 };
      const memorias = /** @type {Record<Fracao, Memoria>} */ ({});
      const coeficientes = /** @type {const} */ ([['seco', tipo.K1], ['rejeito', tipo.K2], ['organico', tipo.K3]]);
      for (const [fracao, k] of coeficientes) {
        const f = comercial.frequencias[fracao];
        if (!Number.isSafeInteger(f) || !Object.hasOwn(fatoresComerciais, f)) { erro(pendencias, `residuos.comercial.frequencias.${fracao}`, 'Frequência comercial não suportada.'); continue; }
        v[fracao] = tipo.n * (areaM2 ?? 0) * fatoresComerciais[f] * k;
        memorias[fracao] = memoria`${nomeDaFracaoNoCalculo[fracao]}: n ${tipo.n} × ${areaM2} m² × f ${fatoresComerciais[f]} (${f} coletas/semana) × K ${k} = ${v[fracao]} L de dimensionamento.`;
      }
      memorias.vidro = memoria`Vidro comercial informado: ${v.vidro} L de dimensionamento.`;
      grupos.push({ id: 'comercial', volumesL: v, memorias });
    }
  }
  for (const g of grupos) for (const [f, v] of Object.entries(g.volumesL)) validarResultado(v, `residuos.${g.id}.${f}`, pendencias);
  return grupos;
}

/**
 * @param {GrupoCalculado} grupo
 * @param {Fracao} fracao
 * @param {Residuos} entrada
 * @param {Pendencia[]} pendencias
 */
function fluxoDaFracao(grupo, fracao, entrada, pendencias) {
  const volumeL = grupo.volumesL[fracao] ?? 0, chave = chaveDoFluxo(grupo.id, fracao);
  const permitidos = TAMANHOS_DA_FRACAO[fracao](volumeL, entrada), alternativas = alternativasContentores(volumeL, permitidos);
  /** @type {ContentorCalculado | null} */
  let adotado = alternativas.at(0) ?? null;
  const escolha = entrada.adotados[chave];
  // PEV e fração sem volume não têm contentor que o responsável possa adotar.
  const sugerido = escolha == null && adotado?.tamanhoL != null;
  if (escolha != null) {
    // As alternativas param em oito peças; a escolha do responsável vale para qualquer tamanho permitido à fração.
    const campo = `residuos.adotados.${chave}`, nome = nomeDoFluxo({ fracao, grupo: grupo.id });
    const tamanhoL = numero(escolha.tamanhoL, `${campo}.tamanhoL`, pendencias, { nome: campoDoItem(nome, CAMPOS.contentor.tamanhoL), positivo: true });
    const quantidade = numero(escolha.quantidade, `${campo}.quantidade`, pendencias, { nome: campoDoItem(nome, CAMPOS.contentor.quantidade), positivo: true, inteiro: true });
    if (tamanhoL !== null && !permitidos.includes(tamanhoL)) erro(pendencias, campo, `${nome}: contentor não permitido para esta fração, região e volume.`);
    const totalL = validarResultado((tamanhoL ?? 0) * (quantidade ?? 0), campo, pendencias), sobraL = (totalL ?? 0) - volumeL;
    // Sem um dos dois não há total a comparar, e a pendência é a do campo.
    if (tamanhoL !== null && quantidade !== null) conferirCapacidade(sobraL, nome, campo, pendencias);
    adotado = { tamanhoL, quantidade, totalL, sobraL, dimensoes: tamanhoL === null ? undefined : contentores[tamanhoL] };
  }
  return { chave, grupo: grupo.id, fracao, volumeL, alternativas, adotado, sugerido, memoria: grupo.memorias[fracao] };
}

/**
 * @param {ReturnType<typeof fluxoDaFracao>[]} fluxos
 * @param {number} testadaM
 * @param {Pendencia[]} pendencias
 */
function dimensionarDeposito(fluxos, testadaM, pendencias) {
  const totais = { quantidade: 0, capacidadeL: 0, areaPisoM2: 0, pev: 0, porTamanho: Object.fromEntries(Object.keys(contentores).map(tamanhoL => [tamanhoL, 0])) };
  for (const { adotado: c } of fluxos) {
    if (!c) continue;
    if (c.pev) { totais.pev++; continue; }
    const quantidade = c.quantidade ?? 0;
    totais.quantidade += quantidade; totais.capacidadeL += c.totalL ?? 0;
    if (c.dimensoes && c.tamanhoL !== null) {
      totais.porTamanho[c.tamanhoL] += quantidade;
      totais.areaPisoM2 += quantidade * c.dimensoes.larguraCm * c.dimensoes.profundidadeCm / 10000;
    }
  }
  for (const [k, v] of Object.entries(totais)) if (typeof v === 'number') validarResultado(v, `residuos.totais.${k}`, pendencias);
  const comprimentoMinimoM = testadaM <= 0 ? null : testadaM <= 10 ? 1.3 : testadaM <= 15 ? 1.9 : testadaM <= 25 ? 2.5 : 3.15;
  const cabeNoCroqui = totais.quantidade <= MAXIMO_DE_CONTENTORES;
  if (!cabeNoCroqui) erro(pendencias, 'residuos.deposito', `Mais de ${MAXIMO_DE_CONTENTORES.toLocaleString('pt-BR')} contentores: revisar capacidade e estudo de implantação antes de gerar croqui.`);
  const layout = cabeNoCroqui ? layoutDeposito(totais.porTamanho, comprimentoMinimoM) : null;
  const volumeDimensionamentoL = validarResultado(somar(fluxos.map(f => f.volumeL)), 'residuos.volumeDimensionamentoL', pendencias);
  /** @type {Deposito} */
  const deposito = { testadaM, comprimentoMinimoM, areaPisoM2: totais.areaPisoM2, recuoCaminhao: (volumeDimensionamentoL ?? 0) > criteriosDoDeposito.volumeComRecuoL, ...layout };
  if (!comprimentoMinimoM && totais.quantidade > 0) erro(pendencias, 'residuos.testadaM', 'Informe a testada para conferir o comprimento mínimo do depósito externo.');
  if (layout?.limitouProfundidade) erro(pendencias, 'residuos.deposito', `Arranjo excede o limite de profundidade de ${criteriosDoDeposito.profundidadeMaximaCm / 100} m da referência.`);
  return { totais, deposito };
}

/** @param {Pendencia[]} pendencias @param {number | null} populacaoUnidades */
function residuosPendentes(pendencias, populacaoUnidades) {
  return retorno(pendencias, { populacao: null, populacaoUnidades, foraDasUnidades: null, grupos: [], fluxos: [], combinado: false, totais: null, deposito: null });
}

/** @param {Residuos} entrada */
function residuosDe(entrada) {
  /** @type {Pendencia[]} */
  const pendencias = [];
  const { unidades, comercial } = entrada;
  // Faixa não informada soma zero; nenhuma das quatro informada é população não informada.
  const populacaoUnidades = FAIXAS_DE_UNIDADE.every(faixa => unidades[faixa] === undefined) ? null : somar(FAIXAS_DE_UNIDADE.map((faixa, i) =>
    (unidades[faixa] === undefined ? 0 : numero(unidades[faixa], `residuos.unidades.${faixa}`, pendencias, { nome: rotuloDasUnidades(i + 1), inteiro: true }) ?? 0) * pessoasPorUnidade(i + 1)));
  const populacao = entrada.populacao == null ? populacaoUnidades : numero(entrada.populacao, 'residuos.populacao', pendencias, { nome: CAMPOS.residuos.populacao });
  if (populacao === null && entrada.populacao == null && !comercial.ativo) erro(pendencias, 'residuos.populacao', 'Informe população para resíduos ou quantidades de unidades.');
  const p = populacao ?? 0;
  const testadaM = numero(entrada.testadaM, 'residuos.testadaM', pendencias, { nome: CAMPOS.residuos.testadaM });
  numero(entrada.alturaSacosM, 'residuos.alturaSacosM', pendencias, { nome: CAMPOS.residuos.alturaSacosM, positivo: true });
  const grupos = gruposDeResiduos(entrada, p, pendencias);
  validarResultado(populacaoUnidades, 'residuos.populacaoUnidades', pendencias);
  if (pendencias.length || testadaM === null) return residuosPendentes(pendencias, populacaoUnidades);

  // Combinados, residencial e comercial dividem os contentores de cada fração; os grupos continuam explicando as parcelas.
  const combinado = comercial.ativo && comercial.combinar && grupos.length === 2;
  /** @type {GrupoCalculado[]} */
  const fontes = combinado ? [{ id: 'combinado', volumesL: porFracao(f => somar(grupos.map(g => g.volumesL[f] ?? 0))),
    memorias: porFracao(f => memoria`${nomeDaFracaoNoCalculo[f]}: ${grupos[0].volumesL[f]} L residencial + ${grupos[1].volumesL[f]} L comercial.`) }] : grupos;
  const fluxos = fontes.flatMap(grupo => FRACOES.map(fracao => fluxoDaFracao(grupo, fracao, entrada, pendencias)));
  const { totais, deposito } = dimensionarDeposito(fluxos, testadaM, pendencias);
  // Como no consumo de água, adotar menos é do responsável e não trava o estudo, mas é dito. Adotar mais só é dito quando a justificativa são as unidades.
  const diferenca = p - (populacaoUnidades ?? p);
  const foraDasUnidades = diferenca < 0 ? 'abaixo' : diferenca > 0 && entrada.justificativaPopulacao === JUSTIFICATIVA_PELAS_UNIDADES ? 'acima' : null;
  return retorno(pendencias, { populacao: p, populacaoUnidades, foraDasUnidades, grupos, fluxos, combinado, totais, deposito });
}

/** @param {EntradaResiduos} entrada */
export const calcularResiduos = entrada => residuosDe(completarResiduos(entrada));

// A origem selecionada só conta unidades quando a base da população já é uma das novas e há arquitetura em jogo.
/** @param {EstudoCompleto} estudo */
const origemContaUnidades = estudo => modoEscolhido(estudo) &&
  (estudo.populacao.modo === 'modelo' || Boolean(estudo.coleta.fonteSelecionadaId) || estudo.ambientes.length > 0);
// As quantidades editadas pelo responsável prevalecem sobre a contagem da origem. A população adotada não: a tela e o
// memorial mostram as unidades ao lado dela.
/** @param {EstudoCompleto} estudo */
const unidadesSeguemOrigem = estudo => origemContaUnidades(estudo) && estudo.residuos.unidadesEditadas !== true;
/** @param {EstudoCompleto} estudo Com a população adotada, a contagem da origem não entra na conta. */
export const residuosUsamOrigem = estudo => unidadesSeguemOrigem(estudo) && estudo.residuos.populacao == null;
/** @param {EstudoCompleto} estudo Os resíduos podem usar o modelo também com a população de água informada à mão. */
export const avisoDeOrigemDosResiduos = estudo => residuosUsamOrigem(estudo) ? origemUnica(estudo.coleta, 'O cálculo dos resíduos', 'dele') : null;

/** @param {EstudoCompleto} estudo */
function unidadesDaOrigem(estudo) {
  /** @type {Pendencia[]} */
  const pendencias = [];
  /** @type {Map<string, number>} */
  const dormitoriosPorUnidade = new Map();
  const fonteId = estudo.coleta.fonteSelecionadaId;
  let residenciais = 0;
  if (!fonteId) erro(pendencias, 'coleta.fonteSelecionadaId', 'Escolha a arquitetura para calcular as unidades de resíduos ou informe os dados de resíduos manualmente.');
  else {
    const { linhas, repetidas, nomeDe } = ambientesDaOrigem(estudo.ambientes, fonteId);
    for (const linha of linhas) {
      const a = linha.adotado, nome = nomeDe(linha);
      if (a.uso !== 'dormitorio') continue;
      if (repetidas.has(linha)) { erro(pendencias, `ambientes.${linha.id}.ifcGuid`, `Resolva o GUID IFC duplicado de ${nome} antes de calcular as unidades de resíduos.`); continue; }
      if (!a.revisado) { erro(pendencias, `ambientes.${linha.id}.revisado`, `Revise o ambiente ${nome} antes de calcular as unidades de resíduos.`); continue; }
      const dormitorios = numero(a.dormitorios, `ambientes.${linha.id}.dormitorios`, pendencias, { inteiro: true, nome: `a quantidade de dormitórios de ${nome}` });
      if (dormitorios === null) continue;
      if (dormitorios === 0) { residenciais++; continue; }
      const unidade = unidadeInformada(a);
      if (!unidade) { erro(pendencias, `ambientes.${linha.id}.unidadeId`, `Identifique a unidade de ${nome} ou informe a população de resíduos manualmente.`); continue; }
      residenciais++;
      dormitoriosPorUnidade.set(unidade, (dormitoriosPorUnidade.get(unidade) || 0) + dormitorios);
    }
  }
  if (!residenciais) erro(pendencias, 'residuos.unidadesModelo', 'Unidades residenciais não determinadas. Complete os ambientes ou informe os dados de resíduos manualmente.');
  const contagem = contarUnidades(dormitoriosPorUnidade);
  for (const mensagem of contagem.foraDaFaixa) erro(pendencias, 'residuos.populacao', mensagem);
  return { fonteId: fonteId ?? null, pendencias, unidades: pendencias.length ? null : contagem.unidades };
}

// `unidades` são as quantidades do estudo, como estão guardadas ou como a origem as conta; null enquanto a revisão dos
// ambientes não as determina, o que só impede o cálculo sem população adotada. `fonteModeloId`: a origem que entrou na conta.
/** @param {EstudoCompleto} estudo */
export function residuosDoEstudo(estudo) {
  if (!unidadesSeguemOrigem(estudo)) return { ...residuosDe(estudo.residuos), unidades: copiar(estudo.residuos.unidades), fonteModeloId: null };
  const { fonteId, unidades, pendencias } = unidadesDaOrigem(estudo), usaOrigem = residuosUsamOrigem(estudo), fonteModeloId = usaOrigem ? fonteId : null;
  if (!unidades && usaOrigem) return { ...residuosPendentes(pendencias, null), unidades, fonteModeloId };
  return { ...residuosDe({ ...estudo.residuos, unidades: unidades ?? {} }), unidades, fonteModeloId };
}

/**
 * O que a origem selecionada dá às unidades de resíduos, para a tela. `adotada`: as unidades do estudo são essa contagem;
 * `unidades`: a contagem, ou null enquanto a origem não conta unidades ou os ambientes não a determinam.
 * @param {Estudo} documento
 */
export function unidadesPelaArquitetura(documento) {
  const estudo = completarEstudo(documento);
  if (!origemContaUnidades(estudo)) return { adotada: false, fonteId: null, unidades: null };
  const { fonteId, unidades } = unidadesDaOrigem(estudo);
  return { adotada: unidadesSeguemOrigem(estudo), fonteId, unidades };
}

/**
 * População residencial de resíduos que o estudo teria sem a população adotada pelo responsável.
 * @param {Estudo} documento
 */
export function populacaoDeResiduosPelasUnidades(documento) {
  const estudo = completarEstudo(documento);
  estudo.residuos.populacao = null;
  return residuosDoEstudo(estudo).populacao;
}
