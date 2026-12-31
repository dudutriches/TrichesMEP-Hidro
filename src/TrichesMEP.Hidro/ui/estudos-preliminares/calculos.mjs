// @ts-check
// Motor dos estudos: população, consumo, reservatórios e resíduos. Sem tela e sem estado: recebe um estudo, lê pelo
// dono do documento e devolve { ok, pendencias, … }. As memórias de cálculo saem como frases com valores (memoria.mjs).
import { ocupacoes, CRITERIO_PERSONALIZADO, catalogoTanques, dimensoesTanques, MARCA_PERSONALIZADA } from './catalogo.mjs';
import { completarEstudo, completarParcelas, completarReservatorios, ehObjeto, calculaPelasParcelas,
  parcelaImportada, GRUPOS_DA_CONFIGURACAO, mensagemDaPendencia } from './documento.mjs';
import { linhaConta, ambientesDaOrigem, somarAmbientes, criterioDoDormitorio, dormitoriosValidos, quantidadeDaOcupacao,
  COMPLEMENTO_DO_USO, usoComplementar, linhasDaPrevia, PreviaRecusada, pendenciasDaArquitetura, mensagemComAmbiente, nomesNasMensagens } from './arquitetura.mjs';
import { numero, validarResultado, erro, retorno, somar, capacidadeNecessaria, menorSobra, conferirCapacidade } from './medidas.mjs';
import { memoria } from './memoria.mjs';
import { CAMPOS, campoDoItem, nomeDoReservatorio, botaoAdicionarTanque } from './rotulos.mjs';
import { residuosDoEstudo, residuosUsamOrigem } from './calculo-residuos.mjs';
export { calcularResiduos, unidadesPelaArquitetura, populacaoDeResiduosPelasUnidades, avisoDeOrigemDosResiduos } from './calculo-residuos.mjs';

/** @import { Estudo, EstudoCompleto, Ambiente, Parcela, Manual, Pendencia, Previa, SecaoDoEstudo } from './documento.mjs' */
/** @import { EntradaReservatorios, Reservatorios, Tanque, GrupoReservatorio } from './documento.mjs' */
/** @import { DimensoesTanque } from './catalogo.mjs' */
/** @import { Memoria } from './memoria.mjs' */
/** @import { RegrasNumero } from './medidas.mjs' */

/**
 * @typedef {ReturnType<typeof calcularEstudo>} ResultadoEstudo
 * @typedef {import('./calculo-residuos.mjs').ContentorCalculado} ContentorCalculado
 * @typedef {import('./calculo-residuos.mjs').Deposito} Deposito
 */

// ---------- População de água ----------

/** @param {number} indice @param {string} [chave] */
const campoDaParcela = (indice, chave) => `populacao.parcelas.${indice}${chave ? `.${chave}` : ''}`;

/** @typedef {keyof typeof CAMPOS.parcela} CampoDaParcela */
/** @type {Record<CampoDaParcela, RegrasNumero>} */
const REGRAS_DA_PARCELA = {
  quantidade: { nome: CAMPOS.parcela.quantidade },
  repeticoes: { nome: CAMPOS.parcela.repeticoes, positivo: true, inteiro: true },
  perBed: { nome: CAMPOS.parcela.perBed, positivo: true },
  perCap: { nome: CAMPOS.parcela.perCap, positivo: true },
};

/**
 * Como a mensagem chama a parcela: a que veio do modelo, pelos ambientes; a digitada, pelo lugar na tabela.
 * @param {Ambiente[]} ambientes
 */
function nomesDasParcelas(ambientes) {
  const porId = new Map(ambientes.map(a => [a.id, a])), nomeDe = nomesNasMensagens(ambientes);
  /** @param {Parcela} parcela @param {number} indice */
  return ({ origemIds, descricao }, indice) => {
    const [primeiro, ...demais] = origemIds.flatMap(id => porId.get(id) ?? []);
    if (!primeiro) return `Parcela ${indice + 1}${descricao ? ` (${descricao})` : ''}`;
    return `${nomeDe(primeiro)}${demais.length ? ` e mais ${demais.length} ambiente${demais.length > 1 ? 's' : ''}` : ''}`;
  };
}

/**
 * Sem arredondar a população por parcela, para preservar 0,1333 pessoa/m² da referência.
 * @param {Partial<Parcela>[]} entradas
 * @param {object} [mensagens] O que as pendências dizem.
 * @param {(parcela: Parcela, indice: number) => string} [mensagens.nomeDe] De quem é a pendência; vazio, ela sai sem nome.
 * @param {Partial<Record<CampoDaParcela, RegrasNumero>>} [mensagens.regras] Campo que a tela chama ou confere de outro jeito.
 * @param {typeof campoDaParcela} [mensagens.campoDe]
 */
function calcularParcelas(entradas, { nomeDe = nomesDasParcelas([]), regras = {}, campoDe = campoDaParcela } = {}) {
  /** @type {Pendencia[]} */
  const pendencias = [];
  if (!Array.isArray(entradas) || !entradas.length)
    return retorno([{ campo: 'populacao.parcelas', mensagem: 'Informe ao menos uma parcela de população.' }], { pessoasAgua: null, consumoLdia: null, parcelas: [] });
  const parcelas = completarParcelas(entradas).map((p, indice) => {
    /** @type {Pendencia[]} */
    const daParcela = [];
    /** @param {CampoDaParcela} chave */
    const medir = chave => numero(p[chave], campoDe(indice, chave), daParcela, regras[chave] ?? REGRAS_DA_PARCELA[chave]);
    const regra = ocupacoes.find(o => o.id === p.criterio);
    if (!regra) erro(daParcela, campoDe(indice, 'criterio'), 'Escolha um critério de população disponível.');
    const quantidade = medir('quantidade'), repeticoes = medir('repeticoes');
    const informado = regra?.id === CRITERIO_PERSONALIZADO;
    const perBed = informado ? medir('perBed') : regra?.perBed;
    const perCap = informado ? medir('perCap') : regra?.perCap;
    // Coeficiente que falta no catálogo vira pendência: a parcela não some calada do total.
    if (regra && !informado && (perBed == null || perCap == null)) erro(daParcela, campoDe(indice, 'criterio'), 'Critério sem coeficiente.');
    let populacao = null, consumoLdia = null, conta = null;
    if (regra && quantidade !== null && repeticoes !== null && perBed != null && perCap != null) {
      populacao = validarResultado(quantidade * repeticoes * perBed, campoDe(indice), daParcela);
      consumoLdia = validarResultado((populacao ?? 0) * perCap, campoDe(indice), daParcela);
      conta = memoria`${quantidade} ${regra.baseLabel} × ${repeticoes} repetições × ${perBed} = ${populacao} ${regra.popTermo}; × ${perCap} ${regra.capUnit} = ${consumoLdia} L/dia. Critério do Recalque: ${regra.fonte || 'personalizado'}.`;
    }
    if (daParcela.length) {
      const nome = nomeDe(p, indice);
      pendencias.push(...daParcela.map(({ campo, mensagem }) => ({ campo, mensagem: nome ? `${nome}: ${mensagem}` : mensagem })));
    }
    const criterioAdotado = { nome: regra?.label ?? p.criterio, base: regra?.baseLabel, termo: informado ? 'pessoas' : regra?.popTermo, unidadeDoConsumo: regra?.capUnit, fonte: regra?.fonte };
    return { ...p, quantidade, repeticoes, populacao, pessoasAgua: regra?.foraDaPopulacao ? 0 : populacao, consumoLdia, perCap, perBed, memoria: conta, criterioAdotado };
  });
  const pessoasAgua = validarResultado(somar(parcelas.map(p => p.pessoasAgua || 0)), 'populacao.total', pendencias);
  const consumoLdia = validarResultado(somar(parcelas.map(p => p.consumoLdia || 0)), 'consumo.total', pendencias);
  return retorno(pendencias, { pessoasAgua: pendencias.length ? null : pessoasAgua, consumoLdia: pendencias.length ? null : consumoLdia, parcelas });
}

/** @param {Partial<Parcela>[]} entradas */
export const calcularPopulacao = entradas => calcularParcelas(entradas);

// A população manual é uma parcela de critério personalizado com uma pessoa por unidade: assim entra no consumo e na
// zeladoria como qualquer outra. As pendências apontam e chamam os dois campos da tela.
/** @param {Manual} manual */
function populacaoManual(manual) {
  /** @type {Record<string, string>} */
  const campos = { quantidade: 'populacao.manual.pessoas', perCap: 'populacao.manual.perCap' };
  const r = calcularParcelas([{ id: 'populacao-manual', descricao: 'População informada manualmente', criterio: CRITERIO_PERSONALIZADO,
    quantidade: manual.pessoas, repeticoes: 1, perBed: 1, perCap: manual.perCap }], {
    nomeDe: () => '',
    regras: { quantidade: { nome: CAMPOS.populacaoManual.pessoas }, perCap: { nome: CAMPOS.populacaoManual.perCap, positivo: true } },
    campoDe: (indice, chave = '') => campos[chave] ?? `populacao.manual${chave ? `.${chave}` : ''}`,
  });
  const [parcela] = r.parcelas;
  parcela.criterioAdotado = { ...parcela.criterioAdotado, base: 'pessoas', unidadeDoConsumo: 'L/pessoa·dia', fonte: 'Informado pelo responsável' };
  if (r.ok && parcela.perCap != null) parcela.memoria = memoria`${r.pessoasAgua} pessoas × ${parcela.perCap} L/pessoa·dia = ${r.consumoLdia} L/dia. População informada manualmente.`;
  return r;
}

/**
 * Confere se a parcela consolidada ainda corresponde aos valores adotados e revisados dos seus ambientes de origem.
 * @param {Parcela} parcela
 * @param {Ambiente[]} origens
 */
function parcelaSincronizada(parcela, origens) {
  if ((parcela.repeticoes ?? 1) !== 1 || !origens.every(a => a.adotado.revisado)) return false;
  const personalizado = parcela.criterio === CRITERIO_PERSONALIZADO;
  /** @param {Ambiente['adotado']} a */
  const mesmosCoeficientes = a => !personalizado ||
    ((a.perBed ?? null) === (parcela.perBed ?? null) && (a.perCap ?? null) === (parcela.perCap ?? null));
  if (origens.every(a => a.adotado.uso === 'dormitorio')) {
    return origens.every(a => dormitoriosValidos(a.adotado) && criterioDoDormitorio(a.adotado) === parcela.criterio && mesmosCoeficientes(a.adotado)) &&
      origens.reduce((soma, a) => soma + (a.adotado.dormitorios ?? 0), 0) === parcela.quantidade;
  }
  if (origens.length === 1 && origens[0].adotado.uso === 'ocupacao') {
    const a = origens[0].adotado;
    return Boolean(a.criterio) && a.criterio === parcela.criterio && quantidadeDaOcupacao(a) === parcela.quantidade && mesmosCoeficientes(a);
  }
  return false;
}

// Pela arquitetura entram só as parcelas consolidadas da origem selecionada; parcelas digitadas ficam guardadas.
/** @param {EstudoCompleto} estudo */
function populacaoDaOrigem(estudo) {
  /** @type {Pendencia[]} */
  const pendencias = [];
  const parcelas = [], fonte = estudo.coleta.fonteSelecionadaId;
  if (estudo.populacao.modo !== 'modelo') erro(pendencias, 'populacao.modo', 'Escolha população pelo modelo ou informada manualmente.');
  else if (!fonte) erro(pendencias, 'coleta.fonteSelecionadaId', 'Escolha a arquitetura para calcular a população.');
  else {
    const ambientes = new Map(estudo.ambientes.map(a => [a.id, a]));
    /** @type {Set<string>} */
    const cobertos = new Set();
    for (const [i, parcela] of estudo.populacao.parcelas.entries()) {
      if (!parcelaImportada(parcela)) continue;
      const origens = parcela.origemIds.flatMap(id => ambientes.get(id) ?? []);
      // A parcela é de uma origem só: sem ambiente da selecionada, é de outra. A que perdeu todos na releitura só é dela com certeza quando não há outra.
      if (origens.length ? !origens.some(a => !a.origem.fonteId || a.origem.fonteId === fonte) : estudo.coleta.fontes.length > 1) continue;
      if (origens.length < parcela.origemIds.length || origens.some(a => a.origem.fonteId !== fonte))
        erro(pendencias, `populacao.parcelas.${i}.origemIds`, 'Consolide novamente os ambientes: a parcela tem origens misturadas ou não identificadas.');
      else {
        const repetida = origens.some(a => cobertos.has(a.id));
        for (const a of origens) cobertos.add(a.id);
        if (!origens.every(linhaConta)) erro(pendencias, `populacao.parcelas.${i}.origemIds`, 'Consolide novamente os ambientes após alterar as ocorrências incluídas.');
        else if (repetida || !parcelaSincronizada(parcela, origens))
          erro(pendencias, `populacao.parcelas.${i}.origemIds`, 'Consolide novamente os ambientes após revisar ou alterar a classificação.');
        else parcelas.push(parcela);
      }
    }
    // Só pede nova consolidação o ambiente que ela aproveitaria agora: o que ela recusa já tem a própria pendência.
    for (const id of somarAmbientes(estudo).parcelas.flatMap(p => p.origemIds)) {
      if (cobertos.has(id) || ambientes.get(id)?.origem.fonteId !== fonte) continue;
      erro(pendencias, `ambientes.${id}`, 'Consolide novamente os ambientes após revisar ou alterar a classificação.');
    }
  }
  const r = calcularParcelas(parcelas, { nomeDe: nomesDasParcelas(estudo.ambientes) });
  return pendencias.length ? retorno([...pendencias, ...r.pendencias], { pessoasAgua: null, consumoLdia: null, parcelas: r.parcelas }) : r;
}

// A escolha da base muda só a entrada do cálculo; parcelas e valores guardados não são apagados.
/** @param {EstudoCompleto} estudo */
function populacaoDoEstudo(estudo) {
  if (calculaPelasParcelas(estudo)) return calcularParcelas(estudo.populacao.parcelas, { nomeDe: nomesDasParcelas(estudo.ambientes) });
  return estudo.populacao.modo === 'manual' ? populacaoManual(estudo.populacao.manual) : populacaoDaOrigem(estudo);
}

/** @param {Estudo} estudo */
export const calcularPopulacaoEstudo = estudo => populacaoDoEstudo(completarEstudo(estudo));

/**
 * População que a origem selecionada daria se as linhas fossem adotadas como estão: as da prévia, quando ela relê essa
 * origem, como ficariam depois de aplicá-la; senão, as que já estão no estudo. É uma estimativa para a tela: não aplica
 * a prévia nem confirma revisão.
 * @param {Estudo} documento
 * @param {Previa | null} [previa]
 */
export function estimarPopulacaoDoModelo(documento, previa = null) {
  const estudo = completarEstudo(documento), fonteId = estudo.coleta.fonteSelecionadaId, parcelas = [];
  /** @type {Pendencia[]} */
  const pendencias = [];
  /** @param {string} campo @param {string} mensagem */
  const avisar = (campo, mensagem) => pendencias.push({ campo, mensagem });
  const resumo = { pessoasAgua: /** @type {number | null} */ (null), pendencias, parcial: false, totalAmbientes: 0, reconhecidos: 0, revisaoPendente: false };
  if (!fonteId) {
    avisar('coleta.fonteSelecionadaId', 'Escolha a arquitetura que será analisada.');
    return resumo;
  }
  let ambientes = estudo.ambientes;
  if (previa?.fontes?.some(f => f.id === fonteId)) {
    try { ambientes = linhasDaPrevia(estudo, previa); } catch (recusa) {
      if (!(recusa instanceof PreviaRecusada)) throw recusa;
      avisar('coleta.previa', recusa.message);
      return { ...resumo, parcial: true };
    }
    for (const p of previa.pendencias ?? []) avisar('coleta.previa', mensagemDaPendencia(p));
  }
  const { linhas, repetidas, nomeDe } = ambientesDaOrigem(ambientes, fonteId);
  resumo.totalAmbientes = linhas.length;
  for (const linha of linhas) {
    const a = linha.adotado, nome = nomeDe(linha);
    resumo.revisaoPendente ||= !a.revisado;
    if (repetidas.has(linha)) {
      avisar(`ambientes.${linha.id}.ifcGuid`, `Identidade IFC repetida em ${nome}; não incluída na estimativa.`);
      continue;
    }
    for (const p of linha.pendencias) avisar(`ambientes.${linha.id}`, mensagemComAmbiente(nome, p));
    if (usoComplementar(a.uso)) continue; // Complementos de consumo têm quadro próprio.
    let quantidade, criterio, regra;
    if (a.uso === 'dormitorio') { quantidade = a.dormitorios; criterio = criterioDoDormitorio(a); regra = { nome: 'a quantidade de dormitórios', inteiro: true }; }
    else if (a.uso === 'ocupacao') { quantidade = quantidadeDaOcupacao(a); criterio = a.criterio; regra = { nome: 'a quantidade adotada' }; }
    else {
      avisar(`ambientes.${linha.id}.uso`, `Classifique ${nome} para completar a população.`);
      continue;
    }
    if (criterio === null) { avisar(`ambientes.${linha.id}.criterio`, `Escolha o critério de ${nome}.`); continue; }
    const parcela = { id: linha.id, criterio, quantidade, repeticoes: 1, perBed: a.perBed, perCap: a.perCap };
    // Aqui a parcela é o ambiente: a pendência aponta a linha dele.
    const r = calcularParcelas([parcela], { nomeDe: () => nome, regras: { quantidade: regra }, campoDe: () => `ambientes.${linha.id}` });
    if (r.ok) { parcelas.push(parcela); resumo.reconhecidos++; }
    else pendencias.push(...r.pendencias);
  }
  if (parcelas.length) resumo.pessoasAgua = calcularParcelas(parcelas).pessoasAgua;
  else avisar('populacao.modelo', 'População não determinada. Complete a leitura ou informe a população manualmente.');
  resumo.parcial = pendencias.length > 0;
  return resumo;
}

// ---------- Consumo ----------

const CONSUMO_POR_AREA_COMUM_L = 5, CONSUMO_POR_PESSOA_DE_LOJA_L = 50, CONSUMO_DE_ZELADORIA_L = 200;

// As áreas do modelo somam aos complementos digitados. Estudo anterior à escolha da base usa o que a consolidação
// guardou; com a base no modelo, valem as áreas revisadas da origem selecionada; na população manual, nenhuma.
/** @param {EstudoCompleto} estudo @param {Pendencia[]} pendencias */
function areasDoModelo(estudo, pendencias) {
  if (calculaPelasParcelas(estudo)) return estudo.consumo.complementosModelo;
  const areas = { areasComunsM2: 0, lojasM2: 0 }, fonte = estudo.coleta.fonteSelecionadaId;
  if (estudo.populacao.modo !== 'modelo' || !fonte) return areas;
  const { linhas, repetidas, nomeDe } = ambientesDaOrigem(estudo.ambientes, fonte);
  for (const linha of linhas) {
    const a = linha.adotado, nome = nomeDe(linha);
    if (!usoComplementar(a.uso)) continue;
    if (repetidas.has(linha)) { erro(pendencias, `ambientes.${linha.id}.ifcGuid`, `Resolva o GUID IFC duplicado de ${nome} antes de calcular o complemento.`); continue; }
    if (!a.revisado) { erro(pendencias, `ambientes.${linha.id}.revisado`, `Revise a área de ${nome} antes de calcular o complemento.`); continue; }
    const area = numero(a.areaM2, `ambientes.${linha.id}.areaM2`, pendencias, { nome: `a área adotada de ${nome}, em m²` });
    if (area !== null) areas[COMPLEMENTO_DO_USO[a.uso]] += area;
  }
  return areas;
}

/**
 * @param {EstudoCompleto} estudo
 * @param {ReturnType<typeof populacaoDoEstudo>} populacao
 */
function consumoDoEstudo(estudo, populacao) {
  const pendencias = [...populacao.pendencias], c = estudo.consumo, a = c.complementos, modelo = areasDoModelo(estudo, pendencias);
  const { complementos: campos } = CAMPOS;
  const areasComunsM2 = numero(a.areasComunsM2, 'consumo.areasComunsM2', pendencias, { nome: campos.areasComunsM2 });
  const lojasM2 = numero(a.lojasM2, 'consumo.lojasM2', pendencias, { nome: campos.lojasM2 });
  const areasModeloM2 = numero(modelo.areasComunsM2, 'consumo.modelo.areasComunsM2', pendencias, { nome: 'as áreas comuns consolidadas da arquitetura, em m²' });
  const lojasModeloM2 = numero(modelo.lojasM2, 'consumo.modelo.lojasM2', pendencias, { nome: 'as lojas consolidadas da arquitetura, em m²' });
  const divisor = numero(a.lojasDivisor, 'consumo.lojasDivisor', pendencias, { nome: campos.lojasDivisor, positivo: true });
  const zeladores = numero(a.zeladores, 'consumo.zeladores', pendencias, { nome: campos.zeladores, inteiro: true });
  const maquinas = numero(a.lavanderiaMaquinas, 'consumo.lavanderiaMaquinas', pendencias, { nome: campos.lavanderiaMaquinas, inteiro: true });
  const lmaquina = numero(a.lavanderiaLmaquina, 'consumo.lavanderiaLmaquina', pendencias, { nome: campos.lavanderiaLmaquina, positivo: true });
  // Sem consumo informado (ausente, ou null do campo apagado), o zelador consome como o morador da primeira parcela
  // residencial do estudo.
  const residencial = populacao.parcelas.find(p => ocupacoes.find(o => o.id === p.criterio)?.dorm);
  const lzeladoria = numero(a.zeladoriaLdiaPorPessoa ?? (residencial?.perCap || CONSUMO_DE_ZELADORIA_L),
    'consumo.zeladoriaLdiaPorPessoa', pendencias, { nome: campos.zeladoriaLdiaPorPessoa, positivo: true });
  // Complemento com entrada pendente sai sem conta nem memória: a memória não mostra null nem NaN, e a soma, que o
  // conta como zero, não vira infinito. Qualquer pendência impede adotar o total estimado.
  const comuns = Math.ceil((areasComunsM2 ?? 0) + (areasModeloM2 ?? 0));
  const lojas = Math.ceil(((lojasM2 ?? 0) + (lojasModeloM2 ?? 0)) / (divisor ?? 0));
  const consumoComuns = comuns * CONSUMO_POR_AREA_COMUM_L, consumoLojas = lojas * CONSUMO_POR_PESSOA_DE_LOJA_L;
  const consumoZeladoria = (zeladores ?? 0) * (lzeladoria ?? 0), consumoLavanderia = (maquinas ?? 0) * (lmaquina ?? 0);
  /**
   * @param {(number | null)[]} entradas
   * @param {{ id: 'areasComuns' | 'lojas' | 'zeladoria' | 'lavanderia', pessoasAgua: number | null,
   *   consumoLdia: number | null, memoria: Memoria | null }} complemento
   */
  const seInformado = (entradas, complemento) =>
    entradas.includes(null) ? { ...complemento, pessoasAgua: null, consumoLdia: null, memoria: null } : complemento;
  const complementos = [
    seInformado([areasComunsM2, areasModeloM2], { id: 'areasComuns', pessoasAgua: comuns, consumoLdia: consumoComuns,
      memoria: memoria`arredondar para cima (${areasComunsM2} + ${areasModeloM2} m²) × ${CONSUMO_POR_AREA_COMUM_L} L/pessoa·dia = ${consumoComuns} L/dia.` }),
    seInformado([lojasM2, lojasModeloM2, divisor], { id: 'lojas', pessoasAgua: lojas, consumoLdia: consumoLojas,
      memoria: memoria`arredondar para cima ((${lojasM2} + ${lojasModeloM2} m²) ÷ ${divisor}) × ${CONSUMO_POR_PESSOA_DE_LOJA_L} L/pessoa·dia = ${consumoLojas} L/dia.` }),
    seInformado([zeladores, lzeladoria], { id: 'zeladoria', pessoasAgua: zeladores, consumoLdia: consumoZeladoria,
      memoria: memoria`${zeladores} pessoas × ${lzeladoria} L/pessoa·dia = ${consumoZeladoria} L/dia.` }),
    seInformado([maquinas, lmaquina], { id: 'lavanderia', pessoasAgua: 0, consumoLdia: consumoLavanderia,
      memoria: memoria`${maquinas} máquinas × ${lmaquina} L/máquina·dia = ${consumoLavanderia} L/dia (sem acréscimo de população).` }),
  ];
  let estimadoLdia = validarResultado((populacao.consumoLdia ?? 0) + somar(complementos.map(p => p.consumoLdia ?? 0)), 'consumo.estimadoLdia', pendencias);
  const pessoasAgua = validarResultado((populacao.pessoasAgua ?? 0) + somar(complementos.map(p => p.pessoasAgua ?? 0)), 'consumo.pessoasAgua', pendencias);
  if (!populacao.ok || pendencias.length) estimadoLdia = null;
  // O consumo adotado é sempre uma decisão explícita: o estimado nunca o substitui sozinho.
  const adotadoLdia = c.adotadoLdia == null ? null : numero(c.adotadoLdia, 'consumo.adotadoLdia', pendencias, { nome: CAMPOS.consumoAdotado });
  if (c.adotadoLdia == null) erro(pendencias, 'consumo.adotadoLdia', 'Aplique explicitamente o consumo estimado ou informe o consumo adotado em L/dia.');
  // Adotar menos é do responsável e não trava o estudo, mas é dito. O botão adota o estimado arredondado ao litro.
  const adotadoAbaixoDoEstimado = estimadoLdia !== null && adotadoLdia !== null && adotadoLdia < Math.round(estimadoLdia);
  return retorno(pendencias, { estimadoLdia, adotadoLdia, adotadoAbaixoDoEstimado, pessoasAgua: estimadoLdia === null ? null : pessoasAgua, complementos });
}

/** @param {Estudo} documento */
export function calcularConsumo(documento) {
  const estudo = completarEstudo(documento);
  return consumoDoEstudo(estudo, populacaoDoEstudo(estudo));
}

// ---------- Reservatórios ----------

/** Limite de células da sugestão. A configuração escolhida pelo responsável não tem limite. */
const MAXIMO_DE_TANQUES = { inf: 10, sup: 3, unico: 3 };

/**
 * Mesmo conjunto e ordem da referência, com menor sobra e preferência por pelo menos duas células.
 * @param {number} volume
 * @param {readonly number[]} tamanhos
 * @param {number} maxN
 */
function configuracoesTanques(volume, tamanhos, maxN) {
  if (volume <= 0) return [];
  const unicos = [...new Set(tamanhos)].sort((a, b) => b - a);
  const todas = unicos.map(tamanhoL => capacidadeNecessaria(volume, tamanhoL)).filter(c => c.quantidade <= maxN);
  let grupo = todas.filter(c => c.quantidade >= 2);
  if (grupo.length < 2) grupo = todas;
  if (!grupo.length) grupo = [capacidadeNecessaria(volume, unicos[0])];
  grupo.sort(menorSobra);
  const menorQuantidade = [...grupo].sort((a, b) => a.quantidade - b.quantidade || b.tamanhoL - a.tamanhoL)[0];
  return [...new Set([...grupo.slice(0, 3), menorQuantidade, ...grupo])].slice(0, 6);
}

/**
 * Um item inválido do arquivo é exibido apenas com seu total zerado e uma pendência. `limiteExcedido` é o máximo de
 * células do reservatório, na alternativa e na sugestão que passam dele.
 * @typedef {Partial<Tanque> & { totalL: number | null, sobraL?: number, dimensoes?: DimensoesTanque | null, limiteExcedido?: number }} TanqueCalculado
 * @param {GrupoReservatorio} id
 * @param {number} necessarioL
 * @param {Reservatorios['adotados'][GrupoReservatorio]} adocao
 * @param {Pendencia[]} pendencias
 */
function grupoReservatorio(id, necessarioL, adocao, pendencias) {
  const limite = MAXIMO_DE_TANQUES[id], posicao = nomeDoReservatorio[id].toLowerCase();
  const configuracoes = Object.entries(catalogoTanques).flatMap(([marca, tamanhos]) =>
    configuracoesTanques(necessarioL, tamanhos, limite).map(c => ({ ...c, marca, dimensoes: dimensoesTanques[marca]?.[c.tamanhoL] || null,
      // Quem já adotou não tem limite de células, e a lista dele sai sem a marca.
      ...(adocao == null && c.quantidade > limite ? { limiteExcedido: limite } : {}) })));
  const cabem = configuracoes.filter(c => c.quantidade <= limite);
  const sugestao = [...(cabem.length ? cabem : configuracoes)].sort(menorSobra).slice(0, 1);
  /** @type {(Tanque | null)[]} */
  const escolhidos = adocao ?? sugestao;
  // Reservatório sem volume não recebe sugestão.
  const sugerido = adocao == null && escolhidos.length > 0;
  if (sugerido && !cabem.length) {
    const [{ quantidade, tamanhoL }] = sugestao;
    erro(pendencias, `reservatorios.adotados.${id}`, `Reservatório ${posicao}: nenhum tanque do catálogo atende com até ${limite} células. A sugestão tem ${quantidade} × ${tamanhoL.toLocaleString('pt-BR')} L. Adote a configuração do projeto em “${botaoAdicionarTanque(id)}”.`);
  }
  // `atende` fala da capacidade, e a da sugestão basta mesmo acima do limite.
  const antes = pendencias.length;
  /** @type {TanqueCalculado[]} */
  const adotados = escolhidos.map((p, indice) => {
    const campo = `reservatorios.adotados.${id}.${indice}`, tanque = `Tanque ${posicao} ${indice + 1}`;
    if (!ehObjeto(p)) { erro(pendencias, campo, 'Configuração de tanque inválida.'); return { totalL: 0 }; }
    if (p.tamanhoL == null) erro(pendencias, `${campo}.tamanhoL`, `${tanque}: escolha o volume.`);
    const tamanhoL = p.tamanhoL == null ? null : numero(p.tamanhoL, `${campo}.tamanhoL`, pendencias, { nome: `${tanque}: volume (L)`, positivo: true });
    const quantidade = numero(p.quantidade, `${campo}.quantidade`, pendencias, { nome: campoDoItem(tanque, CAMPOS.tanque.quantidade), positivo: true, inteiro: true });
    // Sem volume útil informado (ausente, ou null do campo apagado), vale a capacidade nominal. Enquanto falta o volume,
    // o útil, a marca e a capacidade do reservatório não têm o que conferir.
    const utilL = tamanhoL === null ? null : numero(p.utilL ?? tamanhoL, `${campo}.utilL`, pendencias, { nome: campoDoItem(tanque, CAMPOS.tanque.utilL), positivo: true });
    // A marca vem do arquivo: só as chaves do próprio catálogo contam ("constructor" ou "__proto__" não são marcas).
    const medidas = Object.hasOwn(dimensoesTanques, p.marca) ? dimensoesTanques[p.marca] : undefined;
    const catalogados = Object.hasOwn(catalogoTanques, p.marca) ? catalogoTanques[p.marca] : Object.keys(medidas ?? {}).map(Number);
    if (p.marca !== MARCA_PERSONALIZADA && tamanhoL !== null && !catalogados.includes(tamanhoL)) erro(pendencias, `${campo}.marca`, `${tanque}: marca e volume não correspondem ao catálogo da referência.`);
    if ((utilL ?? 0) > (tamanhoL ?? 0)) erro(pendencias, `${campo}.utilL`, `${tanque}: volume útil não pode superar a capacidade nominal.`);
    // O volume útil que a tela recusou não é zero: o total do tanque fica por conhecer.
    const totalL = typeof p.utilL === 'string' ? null : validarResultado((utilL ?? 0) * (quantidade ?? 0), campo, pendencias);
    const dimensoes = tamanhoL === null ? null : medidas?.[tamanhoL] ?? null;
    // A sugestão que passa do limite leva a mesma marca que tem na lista de alternativas.
    return { marca: p.marca, tamanhoL, quantidade, utilL, totalL, sobraL: (totalL ?? 0) - necessarioL, dimensoes,
      ...(sugerido && !cabem.length ? { limiteExcedido: limite } : {}) };
  });
  const adotadoL = validarResultado(somar(adotados.map(p => p.totalL || 0)), `reservatorios.${id}.adotadoL`, pendencias);
  const sobraL = (adotadoL ?? 0) - necessarioL;
  // Sem o volume, a quantidade ou o total de um tanque não há o que comparar.
  if (adotados.every(tanque => tanque.tamanhoL !== null && tanque.quantidade !== null && tanque.totalL !== null)) conferirCapacidade(sobraL, `Reservatório ${posicao}`, `reservatorios.${id}`, pendencias);
  return { id, necessarioL, adotadoL, sobraL, atende: pendencias.length === antes, configuracoes, adotados, sugerido,
    memoria: memoria`${nomeDoReservatorio[id]}: necessário ${necessarioL} L; ${sugerido ? 'sugerido' : 'adotado'} ${adotadoL} L úteis; sobra ${sobraL} L.` };
}

/**
 * @typedef {object} ReservatoriosCalculados
 * @property {boolean} ok
 * @property {Pendencia[]} pendencias
 * @property {Reservatorios['configuracao']} configuracao
 * @property {number | null} consumoL
 * @property {number | null} inferiorL
 * @property {number | null} superiorL
 * @property {number | null} unicoL
 * @property {number} [dias]
 * @property {number} [inferiorPercentual]
 * @property {number} [superiorPercentual]
 * @property {number} [rtiL]
 * @property {ReturnType<typeof grupoReservatorio>[]} grupos
 */

/**
 * @param {Reservatorios} entrada
 * @param {number | null} consumoLdia
 * @returns {ReservatoriosCalculados}
 */
function reservatoriosDe(entrada, consumoLdia) {
  /** @type {Pendencia[]} */
  const pendencias = [];
  const { reservatorios: campos } = CAMPOS;
  // Consumo por adotar ou inválido já tem a pendência dele; aqui só não há reserva a calcular.
  const consumo = consumoLdia === null ? 0 : numero(consumoLdia, 'reservatorios.consumoLdia', pendencias, { nome: CAMPOS.consumoAdotado }) ?? 0;
  const dias = numero(entrada.dias, 'reservatorios.dias', pendencias, { nome: campos.dias, positivo: true }) ?? 0;
  const inferiorPercentual = numero(entrada.inferiorPercentual, 'reservatorios.inferiorPercentual', pendencias, { nome: campos.inferiorPercentual }) ?? 0;
  if (inferiorPercentual > 100) erro(pendencias, 'reservatorios.inferiorPercentual', 'O percentual inferior deve estar entre 0 e 100%.');
  const rtiL = numero(entrada.rtiL, 'reservatorios.rtiL', pendencias, { nome: campos.rtiL }) ?? 0;
  const { configuracao } = entrada, grupos = GRUPOS_DA_CONFIGURACAO[configuracao];
  if (!Object.hasOwn(GRUPOS_DA_CONFIGURACAO, configuracao)) erro(pendencias, 'reservatorios.configuracao', 'Escolha inferior/superior ou reservatório único.');
  const consumoL = validarResultado(consumo * dias, 'reservatorios.consumoL', pendencias) ?? 0;
  const superiorPercentual = 100 - inferiorPercentual;
  const necessarioL = { inf: consumoL * inferiorPercentual / 100, sup: consumoL * superiorPercentual / 100 + rtiL, unico: validarResultado(consumoL + rtiL, 'reservatorios.unicoL', pendencias) ?? 0 };
  if (consumoLdia === null || pendencias.length) return { ok: false, pendencias, consumoL: null, inferiorL: null, superiorL: null, unicoL: null, configuracao, grupos: [] };
  return retorno(pendencias, { consumoL, inferiorL: necessarioL.inf, superiorL: necessarioL.sup, unicoL: necessarioL.unico, configuracao, dias,
    inferiorPercentual, superiorPercentual, rtiL, grupos: grupos.map(id => grupoReservatorio(id, necessarioL[id], entrada.adotados[id], pendencias)) });
}

/** @param {EntradaReservatorios} entrada @param {number | null} consumoLdia */
export const calcularReservatorios = (entrada, consumoLdia) => reservatoriosDe(completarReservatorios(entrada), consumoLdia);

// ---------- Estudo ----------

/** @param {Estudo} documento */
export function calcularEstudo(documento) {
  const estudo = completarEstudo(documento);
  const populacao = populacaoDoEstudo(estudo), consumo = consumoDoEstudo(estudo, populacao);
  const reservatorios = reservatoriosDe(estudo.reservatorios, consumo.adotadoLdia), residuos = residuosDoEstudo(estudo);
  const pendencias = [...populacao.pendencias, ...consumo.pendencias, ...reservatorios.pendencias, ...residuos.pendencias];
  // As populações registradas são informativas: não entram em conta nenhuma, mas precisam ser números.
  for (const campo of /** @type {const} */ (['adotadaAgua', 'adotadaResiduos']))
    if (estudo.populacao[campo] != null) numero(estudo.populacao[campo], `populacao.${campo}`, pendencias, { nome: CAMPOS.populacaoRegistrada[campo] });
  // Com água manual e resíduos informados pelo responsável, a arquitetura guardada não entra em cálculo nenhum.
  const usaArquitetura = estudo.populacao.modo !== 'manual' || residuosUsamOrigem(estudo);
  if (usaArquitetura) pendencias.push(...pendenciasDaArquitetura(estudo, populacao.parcelas.some(parcelaImportada)));
  const unicas = [...new Map(pendencias.map(p => [`${p.campo}:${p.mensagem}`, p])).values()];
  return { populacao, consumo, reservatorios, residuos, pendencias: unicas, completo: !unicas.length };
}

// As pendências de população, consumo e reservatórios são do estudo de água; as de resíduos, do de resíduos; as de
// coleta e ambientes valem para os dois.
/** @param {string} campo */
function estudoDaPendencia(campo) {
  if (campo.startsWith('residuos.') || campo === 'populacao.adotadaResiduos') return 'residuos';
  return /^(populacao|consumo|reservatorios)\./.test(campo) ? 'agua' : null;
}

/**
 * Pendências e situação de um dos dois estudos dentro do resultado.
 * @param {ResultadoEstudo} resultado
 * @param {SecaoDoEstudo} qual
 */
export function recorteDoResultado(resultado, qual) {
  const pendencias = (resultado.pendencias ?? []).filter(p => [null, qual].includes(estudoDaPendencia(String(p.campo ?? ''))));
  const partes = qual === 'residuos' ? [resultado.residuos] : [resultado.populacao, resultado.consumo, resultado.reservatorios];
  return { pendencias, completo: !pendencias.length && partes.every(parte => parte?.ok === true) };
}
