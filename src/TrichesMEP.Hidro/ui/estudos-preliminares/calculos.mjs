// @ts-check
// Motor dos estudos: população, consumo, reservatórios e resíduos. Sem tela e sem estado: recebe um estudo, lê pelo
// dono do documento e devolve { ok, pendencias, … }. As memórias de cálculo saem como frases com valores (memoria.mjs).
import { ocupacoes, CRITERIO_PERSONALIZADO, catalogoTanques, dimensoesTanques, MARCA_PERSONALIZADA, tiposComerciais,
  indicadoresResiduos, indicadoresVidro, fatoresComerciais, contentores, pessoasPorUnidade, criteriosDoDeposito } from './catalogo.mjs';
import { completarEstudo, completarParcelas, completarReservatorios, completarResiduos, copiar, ehObjeto, calculaPelasParcelas,
  modoEscolhido, parcelaImportada, chaveDoFluxo, GRUPOS_DA_CONFIGURACAO, FAIXAS_DE_UNIDADE, mensagemDaPendencia } from './documento.mjs';
import { linhaConta, identidadesRepetidas, contarUnidades, criterioDoDormitorio, dormitoriosValidos, quantidadeDaOcupacao,
  unidadeInformada, nomeDaLinha, COMPLEMENTO_DO_USO, usoComplementar, linhasDaPrevia, PreviaRecusada, pendenciasDaArquitetura } from './arquitetura.mjs';
import { memoria, TETO } from './memoria.mjs';
import { FRACOES, nomeDaFracaoNoCalculo } from './rotulos.mjs';

/** @import { Estudo, EstudoCompleto, Parcela, Manual, Pendencia, Previa } from './documento.mjs' */
/** @import { EntradaReservatorios, Reservatorios, Tanque, GrupoReservatorio } from './documento.mjs' */
/** @import { EntradaResiduos, Residuos, GrupoResiduos, Fracao } from './documento.mjs' */
/** @import { DimensoesTanque, DimensoesContentor } from './catalogo.mjs' */
/** @import { Memoria } from './memoria.mjs' */

/**
 * @typedef {ReturnType<typeof calcularEstudo>} ResultadoEstudo
 * @typedef {{ positivo?: boolean, inteiro?: boolean, nome?: string }} RegrasNumero
 */

/** @param {unknown} v @returns {v is number} */
const seguro = v => typeof v === 'number' && Number.isFinite(v) && v >= 0 && v <= Number.MAX_SAFE_INTEGER;
/** @param {Pendencia[]} pendencias @param {string} campo @param {string} mensagem */
const erro = (pendencias, campo, mensagem) => pendencias.push({ campo, mensagem });
/**
 * `nome` é como o campo aparece na mensagem, que na população manual difere do campo.
 * @param {unknown} valor
 * @param {string} campo
 * @param {Pendencia[]} pendencias
 * @param {RegrasNumero} [regras]
 */
function numero(valor, campo, pendencias, { positivo = false, inteiro = false, nome = campo } = {}) {
  if (!seguro(valor) || (positivo && valor <= 0) || (inteiro && !Number.isSafeInteger(valor))) {
    erro(pendencias, campo, `Informe ${nome}: número finito ${positivo ? 'positivo' : 'não negativo'}${inteiro ? ', inteiro' : ''} dentro da faixa segura.`);
    return null;
  }
  return valor;
}
/** @param {number | null} v @param {string} campo @param {Pendencia[]} pendencias */
const validarResultado = (v, campo, pendencias) => {
  if (!seguro(v)) { erro(pendencias, campo, 'O resultado excede a faixa numérica segura.'); return null; }
  return v;
};
/**
 * @template {object} T
 * @param {Pendencia[]} pendencias
 * @param {T} dados
 */
const retorno = (pendencias, dados) => ({ ok: !pendencias.length, pendencias, ...dados });
/** @param {number[]} valores */
const somar = valores => valores.reduce((s, v) => s + v, 0);
/** @param {number} valor */
const milhar = valor => valor.toLocaleString('pt-BR');

// ---------- População de água ----------

/** @param {number} indice @param {string} [chave] */
const campoDaParcela = (indice, chave) => `populacao.parcelas.${indice}${chave ? `.${chave}` : ''}`;

/**
 * Sem arredondar a população por parcela, para preservar 0,1333 pessoa/m² da referência.
 * @param {Partial<Parcela>[]} entradas
 * @param {typeof campoDaParcela} [campoDe]
 */
function calcularParcelas(entradas, campoDe = campoDaParcela) {
  /** @type {Pendencia[]} */
  const pendencias = [];
  if (!Array.isArray(entradas) || !entradas.length)
    return retorno([{ campo: 'populacao.parcelas', mensagem: 'Informe ao menos uma parcela de população.' }], { pessoasAgua: null, consumoLdia: null, parcelas: [] });
  const parcelas = completarParcelas(entradas).map((p, indice) => {
    /** @param {'quantidade' | 'repeticoes' | 'perBed' | 'perCap'} chave @param {RegrasNumero} [opcoes] */
    const medir = (chave, opcoes) => numero(p[chave], campoDe(indice, chave), pendencias, { ...opcoes, nome: campoDaParcela(indice, chave) });
    const regra = ocupacoes.find(o => o.id === p.criterio);
    if (!regra) erro(pendencias, campoDe(indice, 'criterio'), 'Escolha um critério de população disponível.');
    const quantidade = medir('quantidade');
    const repeticoes = medir('repeticoes', { positivo: true, inteiro: true });
    const informado = regra?.id === CRITERIO_PERSONALIZADO;
    const perBed = informado ? medir('perBed', { positivo: true }) : regra?.perBed;
    const perCap = informado ? medir('perCap', { positivo: true }) : regra?.perCap;
    // Coeficiente que falta no catálogo vira pendência: a parcela não some calada do total.
    if (regra && !informado && (perBed == null || perCap == null)) erro(pendencias, campoDe(indice, 'criterio'), 'Critério sem coeficiente.');
    let pessoasAgua = null, consumoLdia = null, conta = null;
    if (regra && quantidade !== null && repeticoes !== null && perBed != null && perCap != null) {
      pessoasAgua = validarResultado(quantidade * repeticoes * perBed, campoDe(indice), pendencias);
      consumoLdia = validarResultado((pessoasAgua ?? 0) * perCap, campoDe(indice), pendencias);
      conta = memoria`${quantidade} ${regra.baseLabel} × ${repeticoes} repetições × ${perBed} = ${pessoasAgua} ${regra.popTermo}; × ${perCap} ${regra.capUnit} = ${consumoLdia} L/dia. Critério do Recalque: ${regra.fonte || 'personalizado'}.`;
    }
    const criterioAdotado = { nome: regra?.label ?? p.criterio, base: regra?.baseLabel, unidadeDoConsumo: regra?.capUnit, fonte: regra?.fonte };
    return { ...p, quantidade, repeticoes, pessoasAgua, consumoLdia, perCap, perBed, memoria: conta, criterioAdotado };
  });
  const pessoasAgua = validarResultado(somar(parcelas.map(p => p.pessoasAgua || 0)), 'populacao.total', pendencias);
  const consumoLdia = validarResultado(somar(parcelas.map(p => p.consumoLdia || 0)), 'consumo.total', pendencias);
  return retorno(pendencias, { pessoasAgua: pendencias.length ? null : pessoasAgua, consumoLdia: pendencias.length ? null : consumoLdia, parcelas });
}

/** @param {Partial<Parcela>[]} entradas */
export const calcularPopulacao = entradas => calcularParcelas(entradas);

// A população manual é uma parcela de critério personalizado com uma pessoa por unidade: assim entra no consumo e na
// zeladoria como qualquer outra. As pendências apontam os campos da tela; o texto delas ainda cita o endereço da
// parcela, como sempre saiu na tela e no memorial.
/** @param {Manual} manual */
function populacaoManual(manual) {
  /** @type {Record<string, string>} */
  const campos = { quantidade: 'populacao.manual.pessoas', perCap: 'populacao.manual.perCap' };
  const r = calcularParcelas([{ id: 'populacao-manual', descricao: 'População informada manualmente', criterio: CRITERIO_PERSONALIZADO,
    quantidade: manual.pessoas, repeticoes: 1, perBed: 1, perCap: manual.perCap }],
  (indice, chave = '') => campos[chave] ?? `populacao.manual${chave ? `.${chave}` : ''}`);
  const [parcela] = r.parcelas;
  parcela.criterioAdotado = { ...parcela.criterioAdotado, base: 'pessoas', unidadeDoConsumo: 'L/pessoa·dia', fonte: 'Informado pelo responsável' };
  if (r.ok && parcela.perCap != null) parcela.memoria = memoria`${r.pessoasAgua} pessoas × ${parcela.perCap} L/pessoa·dia = ${r.consumoLdia} L/dia. População informada manualmente.`;
  return r;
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
    for (const [i, parcela] of estudo.populacao.parcelas.entries()) {
      if (!parcelaImportada(parcela)) continue;
      const origens = parcela.origemIds.map(id => ambientes.get(id));
      if (!origens.every(a => a !== undefined) || origens.some(a => !a.origem.fonteId) ||
          (origens.some(a => a.origem.fonteId === fonte) && origens.some(a => a.origem.fonteId !== fonte)))
        erro(pendencias, `populacao.parcelas.${i}.origemIds`, 'Consolide novamente os ambientes: a parcela tem origens misturadas ou não identificadas.');
      else if (origens.every(a => a.origem.fonteId === fonte)) {
        if (!origens.every(linhaConta)) erro(pendencias, `populacao.parcelas.${i}.origemIds`, 'Consolide novamente os ambientes após alterar as ocorrências incluídas.');
        else parcelas.push(parcela);
      }
    }
  }
  const r = calcularParcelas(parcelas);
  return pendencias.length ? retorno([...pendencias, ...r.pendencias], { pessoasAgua: null, consumoLdia: null, parcelas: r.parcelas }) : r;
}

// A escolha da base muda só a entrada do cálculo; parcelas e valores guardados não são apagados.
/** @param {EstudoCompleto} estudo */
function populacaoDoEstudo(estudo) {
  if (calculaPelasParcelas(estudo)) return calcularParcelas(estudo.populacao.parcelas);
  return estudo.populacao.modo === 'manual' ? populacaoManual(estudo.populacao.manual) : populacaoDaOrigem(estudo);
}

/** @param {Estudo} estudo */
export const calcularPopulacaoEstudo = estudo => populacaoDoEstudo(completarEstudo(estudo));

/**
 * População que a origem selecionada daria se as linhas fossem adotadas como estão: da prévia, quando ela relê essa
 * origem; senão, do que já está no estudo. É uma estimativa para a tela: não aplica a prévia nem confirma revisão.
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
  let linhas = estudo.ambientes;
  if (previa?.fontes?.some(f => f.id === fonteId)) {
    try { linhas = linhasDaPrevia(previa); } catch (recusa) {
      if (!(recusa instanceof PreviaRecusada)) throw recusa;
      avisar('coleta.previa', recusa.message);
      return { ...resumo, parcial: true };
    }
    for (const p of previa.pendencias ?? []) avisar('coleta.previa', mensagemDaPendencia(p));
  }
  linhas = linhas.filter(linha => linha.origem.fonteId === fonteId && linhaConta(linha));
  resumo.totalAmbientes = linhas.length;
  const repetidas = identidadesRepetidas(linhas).todas;
  for (const linha of linhas) {
    const a = linha.adotado, nome = nomeDaLinha(linha);
    resumo.revisaoPendente ||= !a.revisado;
    if (repetidas.has(linha)) {
      avisar(`ambientes.${linha.id}.ifcGuid`, `Identidade IFC repetida em ${nome}; não incluída na estimativa.`);
      continue;
    }
    for (const p of linha.pendencias) avisar(`ambientes.${linha.id}`, mensagemDaPendencia(p));
    if (usoComplementar(a.uso)) continue; // Complementos de consumo têm quadro próprio.
    let quantidade, criterio;
    if (a.uso === 'dormitorio') { quantidade = dormitoriosValidos(a) ? a.dormitorios : null; criterio = criterioDoDormitorio(a); }
    else if (a.uso === 'ocupacao') { quantidade = quantidadeDaOcupacao(a); criterio = a.criterio; }
    else {
      avisar(`ambientes.${linha.id}.uso`, `Classifique ${nome} para completar a população.`);
      continue;
    }
    const parcela = { id: linha.id, criterio, quantidade, repeticoes: 1, perBed: a.perBed, perCap: a.perCap };
    const r = calcularParcelas([parcela]);
    if (r.ok) { parcelas.push(parcela); resumo.reconhecidos++; }
    else for (const p of r.pendencias) avisar(`ambientes.${linha.id}`, `${nome}: ${p.mensagem}`);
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
  const daOrigem = estudo.ambientes.filter(linha => linha.origem.fonteId === fonte && linhaConta(linha));
  const repetidas = identidadesRepetidas(daOrigem).todas;
  for (const linha of daOrigem) {
    const a = linha.adotado;
    if (!usoComplementar(a.uso)) continue;
    if (repetidas.has(linha)) { erro(pendencias, `ambientes.${linha.id}.ifcGuid`, 'Resolva o GUID IFC duplicado antes de calcular o complemento.'); continue; }
    if (!a.revisado) { erro(pendencias, `ambientes.${linha.id}.revisado`, 'Revise a área do modelo antes de calcular o complemento.'); continue; }
    const area = numero(a.areaM2, `ambientes.${linha.id}.areaM2`, pendencias);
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
  const areasComunsM2 = numero(a.areasComunsM2, 'consumo.areasComunsM2', pendencias);
  const lojasM2 = numero(a.lojasM2, 'consumo.lojasM2', pendencias);
  const areasModeloM2 = numero(modelo.areasComunsM2, 'consumo.modelo.areasComunsM2', pendencias);
  const lojasModeloM2 = numero(modelo.lojasM2, 'consumo.modelo.lojasM2', pendencias);
  const divisor = numero(a.lojasDivisor, 'consumo.lojasDivisor', pendencias, { positivo: true });
  const zeladores = numero(a.zeladores, 'consumo.zeladores', pendencias, { inteiro: true });
  const maquinas = numero(a.lavanderiaMaquinas, 'consumo.lavanderiaMaquinas', pendencias, { inteiro: true });
  const lmaquina = numero(a.lavanderiaLmaquina, 'consumo.lavanderiaLmaquina', pendencias, { positivo: true });
  // Sem consumo informado (ausente, ou null do campo apagado), o zelador consome como o morador da primeira parcela
  // residencial do estudo.
  const residencial = populacao.parcelas.find(p => ocupacoes.find(o => o.id === p.criterio)?.dorm);
  const lzeladoria = numero(a.zeladoriaLdiaPorPessoa ?? (residencial?.perCap || CONSUMO_DE_ZELADORIA_L),
    'consumo.zeladoriaLdiaPorPessoa', pendencias, { positivo: true });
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
      memoria: memoria`${TETO}(${areasComunsM2} + ${areasModeloM2} m²) × ${CONSUMO_POR_AREA_COMUM_L} L/pessoa·dia = ${consumoComuns} L/dia.` }),
    seInformado([lojasM2, lojasModeloM2, divisor], { id: 'lojas', pessoasAgua: lojas, consumoLdia: consumoLojas,
      memoria: memoria`${TETO}((${lojasM2} + ${lojasModeloM2} m²) ÷ ${divisor}) × ${CONSUMO_POR_PESSOA_DE_LOJA_L} L/pessoa·dia = ${consumoLojas} L/dia.` }),
    seInformado([zeladores, lzeladoria], { id: 'zeladoria', pessoasAgua: zeladores, consumoLdia: consumoZeladoria,
      memoria: memoria`${zeladores} pessoas × ${lzeladoria} L/pessoa·dia = ${consumoZeladoria} L/dia.` }),
    seInformado([maquinas, lmaquina], { id: 'lavanderia', pessoasAgua: 0, consumoLdia: consumoLavanderia,
      memoria: memoria`${maquinas} máquinas × ${lmaquina} L/máquina·dia = ${consumoLavanderia} L/dia (sem acréscimo de população).` }),
  ];
  let estimadoLdia = validarResultado((populacao.consumoLdia ?? 0) + somar(complementos.map(p => p.consumoLdia ?? 0)), 'consumo.estimadoLdia', pendencias);
  const pessoasAgua = validarResultado((populacao.pessoasAgua ?? 0) + somar(complementos.map(p => p.pessoasAgua ?? 0)), 'consumo.pessoasAgua', pendencias);
  if (!populacao.ok || pendencias.length) estimadoLdia = null;
  // O consumo adotado é sempre uma decisão explícita: o estimado nunca o substitui sozinho.
  const adotadoLdia = c.adotadoLdia == null ? null : numero(c.adotadoLdia, 'consumo.adotadoLdia', pendencias);
  if (c.adotadoLdia == null) erro(pendencias, 'consumo.adotadoLdia', 'Aplique explicitamente o consumo estimado ou informe o consumo adotado em L/dia.');
  return retorno(pendencias, { estimadoLdia, adotadoLdia, pessoasAgua: estimadoLdia === null ? null : pessoasAgua, complementos });
}

/** @param {Estudo} documento */
export function calcularConsumo(documento) {
  const estudo = completarEstudo(documento);
  return consumoDoEstudo(estudo, populacaoDoEstudo(estudo));
}

// ---------- Reservatórios ----------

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

/**
 * Um item inválido do arquivo é exibido apenas com seu total zerado e uma pendência.
 * @typedef {Partial<Tanque> & { totalL: number | null, sobraL?: number, dimensoes?: DimensoesTanque | null }} TanqueCalculado
 * @param {GrupoReservatorio} id
 * @param {number} necessarioL
 * @param {Reservatorios['adotados'][GrupoReservatorio]} adocao
 * @param {Pendencia[]} pendencias
 */
function grupoReservatorio(id, necessarioL, adocao, pendencias) {
  const antes = pendencias.length;
  const configuracoes = Object.entries(catalogoTanques).flatMap(([marca, tamanhos]) =>
    configuracoesTanques(necessarioL, tamanhos, MAXIMO_DE_TANQUES[id]).map(c => ({ ...c, marca, dimensoes: dimensoesTanques[marca]?.[c.tamanhoL] || null })));
  const primeiras = Object.keys(catalogoTanques).map(m => configuracoes.find(c => c.marca === m)).filter(c => c !== undefined)
    .sort((a, b) => a.sobraL - b.sobraL || a.quantidade - b.quantidade);
  /** @type {(Tanque | null)[]} */
  const escolhidos = adocao ?? primeiras.slice(0, 1);
  /** @type {TanqueCalculado[]} */
  const adotados = escolhidos.map((p, indice) => {
    const campo = `reservatorios.adotados.${id}.${indice}`;
    if (!ehObjeto(p)) { erro(pendencias, campo, 'Configuração de tanque inválida.'); return { totalL: 0 }; }
    const tamanhoL = numero(p.tamanhoL, `${campo}.tamanhoL`, pendencias, { positivo: true });
    const quantidade = numero(p.quantidade, `${campo}.quantidade`, pendencias, { positivo: true, inteiro: true });
    // Sem volume útil informado (ausente, ou null do campo apagado), vale a capacidade nominal.
    const utilL = numero(p.utilL ?? tamanhoL, `${campo}.utilL`, pendencias, { positivo: true });
    // A marca vem do arquivo: só as chaves do próprio catálogo contam ("constructor" ou "__proto__" não são marcas).
    const medidas = Object.hasOwn(dimensoesTanques, p.marca) ? dimensoesTanques[p.marca] : undefined;
    const catalogados = Object.hasOwn(catalogoTanques, p.marca) ? catalogoTanques[p.marca] : Object.keys(medidas ?? {}).map(Number);
    if (p.marca !== MARCA_PERSONALIZADA && (tamanhoL === null || !catalogados.includes(tamanhoL))) erro(pendencias, `${campo}.marca`, 'Marca e volume não correspondem ao catálogo da referência.');
    if ((utilL ?? 0) > (tamanhoL ?? 0)) erro(pendencias, `${campo}.utilL`, 'Volume útil não pode superar a capacidade nominal.');
    const totalL = validarResultado((utilL ?? 0) * (quantidade ?? 0), campo, pendencias);
    const dimensoes = tamanhoL === null ? null : medidas?.[tamanhoL] ?? null;
    return { marca: p.marca, tamanhoL, quantidade, utilL, totalL, sobraL: (totalL ?? 0) - necessarioL, dimensoes };
  });
  const adotadoL = validarResultado(somar(adotados.map(p => p.totalL || 0)), `reservatorios.${id}.adotadoL`, pendencias);
  const sobraL = (adotadoL ?? 0) - necessarioL;
  if (sobraL < 0) erro(pendencias, `reservatorios.${id}`, `Capacidade insuficiente: déficit de ${-sobraL} L.`);
  return { id, necessarioL, adotadoL, sobraL, atende: pendencias.length === antes, configuracoes, adotados,
    memoria: memoria`${id}: necessário ${necessarioL} L; adotado ${adotadoL} L úteis; sobra ${sobraL} L.` };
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
  const consumo = numero(consumoLdia, 'reservatorios.consumoLdia', pendencias) ?? 0;
  const dias = numero(entrada.dias, 'reservatorios.dias', pendencias, { positivo: true }) ?? 0;
  const inferiorPercentual = numero(entrada.inferiorPercentual, 'reservatorios.inferiorPercentual', pendencias) ?? 0;
  if (inferiorPercentual > 100) erro(pendencias, 'reservatorios.inferiorPercentual', 'O percentual inferior deve estar entre 0 e 100%.');
  const rtiL = numero(entrada.rtiL, 'reservatorios.rtiL', pendencias) ?? 0;
  const { configuracao } = entrada, grupos = GRUPOS_DA_CONFIGURACAO[configuracao];
  if (!Object.hasOwn(GRUPOS_DA_CONFIGURACAO, configuracao)) erro(pendencias, 'reservatorios.configuracao', 'Escolha inferior/superior ou reservatório único.');
  const consumoL = validarResultado(consumo * dias, 'reservatorios.consumoL', pendencias) ?? 0;
  const superiorPercentual = 100 - inferiorPercentual;
  const necessarioL = { inf: consumoL * inferiorPercentual / 100, sup: consumoL * superiorPercentual / 100 + rtiL, unico: validarResultado(consumoL + rtiL, 'reservatorios.unicoL', pendencias) ?? 0 };
  if (pendencias.length) return retorno(pendencias, { consumoL: null, inferiorL: null, superiorL: null, unicoL: null, configuracao, grupos: [] });
  return retorno(pendencias, { consumoL, inferiorL: necessarioL.inf, superiorL: necessarioL.sup, unicoL: necessarioL.unico, configuracao, dias,
    inferiorPercentual, superiorPercentual, rtiL, grupos: grupos.map(id => grupoReservatorio(id, necessarioL[id], entrada.adotados[id], pendencias)) });
}

/** @param {EntradaReservatorios} entrada @param {number | null} consumoLdia */
export const calcularReservatorios = (entrada, consumoLdia) => reservatoriosDe(completarReservatorios(entrada), consumoLdia);

// ---------- Resíduos ----------

// O croqui desenha contentor por contentor; acima disto o estudo pede revisão antes de qualquer arranjo.
const MAXIMO_DE_CONTENTORES = 1000;
// Dos contentores de vidro, o de 660 L só entra por escolha explícita, mesmo quando teria a menor sobra.
const TAMANHO_SO_POR_ESCOLHA_L = 660;

/** @type {Record<Fracao, (volumeL: number, entrada: Residuos) => number[]>} */
const TAMANHOS_DA_FRACAO = {
  seco: volumeL => volumeL <= 1000 ? [240] : [1000],
  organico: () => [120],
  rejeito: (volumeL, { regiaoNorte }) => volumeL <= 1000 || !regiaoNorte ? [240] : [240, 1000],
  vidro: (volumeL, { coletaSeletivaVidro }) => volumeL <= 2000 || coletaSeletivaVidro !== false ? [240, 660, 1000] : [],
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
  const todas = tamanhos.map(tamanhoL => { const quantidade = Math.ceil(volumeL / tamanhoL); return { tamanhoL, quantidade, totalL: tamanhoL * quantidade, sobraL: tamanhoL * quantidade - volumeL, dimensoes: contentores[tamanhoL] }; });
  const ateOito = todas.filter(c => c.quantidade <= 8);
  const pool = ateOito.length ? ateOito : todas;
  pool.sort((a, b) => a.sobraL - b.sobraL || a.quantidade - b.quantidade);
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

/** @param {Residuos} entrada */
function residuosDe(entrada) {
  /** @type {Pendencia[]} */
  const pendencias = [];
  const { unidades, comercial, frequencias, vidroIndicador } = entrada;
  // Faixa não informada soma zero; nenhuma das quatro informada é população não informada.
  const populacaoUnidades = somar(FAIXAS_DE_UNIDADE.map((faixa, i) =>
    (unidades[faixa] === undefined ? 0 : numero(unidades[faixa], `residuos.unidades.${faixa}`, pendencias, { inteiro: true }) ?? 0) * pessoasPorUnidade(i + 1)));
  const temUnidades = FAIXAS_DE_UNIDADE.some(faixa => unidades[faixa] !== undefined);
  const populacao = entrada.populacao == null ? (temUnidades ? populacaoUnidades : null) : numero(entrada.populacao, 'residuos.populacao', pendencias);
  if (populacao === null && !comercial.ativo) erro(pendencias, 'residuos.populacao', 'Informe população para resíduos ou quantidades de unidades.');
  const p = populacao ?? 0;
  const testadaM = numero(entrada.testadaM, 'residuos.testadaM', pendencias);
  numero(entrada.alturaSacosM, 'residuos.alturaSacosM', pendencias, { positivo: true });
  const indicadores = { seco: 0, rejeito: 0, organico: 0, vidro: vidroIndicador };
  for (const fracao of /** @type {(keyof typeof indicadoresResiduos)[]} */ (Object.keys(indicadoresResiduos))) {
    const f = frequencias[fracao];
    if (!Number.isSafeInteger(f) || !Object.hasOwn(indicadoresResiduos[fracao], f)) erro(pendencias, `residuos.frequencias.${fracao}`, `Frequência não suportada para ${nomeDaFracaoNoCalculo[fracao]}.`);
    indicadores[fracao] = indicadoresResiduos[fracao][f];
  }
  if (!indicadoresVidro.includes(vidroIndicador)) erro(pendencias, 'residuos.vidroIndicador', `Adote indicador de vidro de ${indicadoresVidro.join(' ou ')} L/pessoa; não é frequência de coleta.`);
  const volumesL = /** @type {Record<Fracao, number>} */ (Object.fromEntries(Object.entries(indicadores).map(([fracao, indicador]) => [fracao, p * indicador])));
  /** @type {GrupoCalculado[]} */
  const grupos = [{ id: 'residencial', volumesL, memorias: porFracao(f => f === 'vidro'
    ? memoria`${nomeDaFracaoNoCalculo[f]}: ${p} pessoas × ${indicadores[f]} L/pessoa = ${volumesL[f]} L de dimensionamento (indicador de vidro).`
    : memoria`${nomeDaFracaoNoCalculo[f]}: ${p} pessoas × ${indicadores[f]} L/pessoa = ${volumesL[f]} L de dimensionamento (${frequencias[f]} coletas/semana).`) }];
  if (comercial.ativo) {
    const tipo = tiposComerciais.find(t => t.id === comercial.tipo);
    const areaM2 = numero(comercial.areaM2, 'residuos.comercial.areaM2', pendencias);
    if (!tipo) erro(pendencias, 'residuos.comercial.tipo', 'Selecione um tipo comercial disponível.');
    else if (tipo.special || tipo.K1 == null || tipo.K2 == null || tipo.K3 == null) erro(pendencias, 'residuos.comercial.tipo', `${tipo.label}: dimensione por quartos/leitos pelo método residencial e adote explicitamente a população; não se aplica n×A×f×K.`);
    else {
      const vidro = numero(comercial.vidroL, 'residuos.comercial.vidroL', pendencias);
      const v = { vidro, seco: 0, rejeito: 0, organico: 0 };
      const memorias = /** @type {Record<Fracao, Memoria>} */ ({});
      const coeficientes = /** @type {const} */ ([['seco', tipo.K1], ['rejeito', tipo.K2], ['organico', tipo.K3]]);
      for (const [fracao, k] of coeficientes) {
        const f = comercial.frequencias[fracao];
        if (!Number.isSafeInteger(f) || !Object.hasOwn(fatoresComerciais, f)) erro(pendencias, `residuos.comercial.frequencias.${fracao}`, 'Frequência comercial não suportada.');
        v[fracao] = tipo.n * (areaM2 ?? 0) * fatoresComerciais[f] * k;
        memorias[fracao] = memoria`${nomeDaFracaoNoCalculo[fracao]}: n ${tipo.n} × ${areaM2} m² × f ${fatoresComerciais[f]} (${f} coletas/semana) × K ${k} = ${v[fracao]} L de dimensionamento.`;
      }
      memorias.vidro = memoria`Vidro comercial informado: ${v.vidro} L de dimensionamento.`;
      grupos.push({ id: 'comercial', volumesL: v, memorias });
    }
  }
  for (const g of grupos) for (const [f, v] of Object.entries(g.volumesL)) validarResultado(v, `residuos.${g.id}.${f}`, pendencias);
  validarResultado(populacaoUnidades, 'residuos.populacaoUnidades', pendencias);
  if (pendencias.length || testadaM === null) return retorno(pendencias, { populacao: null, populacaoUnidades, grupos: [], fluxos: [], combinado: false, totais: null, deposito: null });

  // Combinados, residencial e comercial dividem os contentores de cada fração; os grupos continuam explicando as parcelas.
  const combinado = comercial.ativo && comercial.combinar && grupos.length === 2;
  /** @type {GrupoCalculado[]} */
  const fontes = combinado ? [{ id: 'combinado', volumesL: porFracao(f => somar(grupos.map(g => g.volumesL[f] ?? 0))),
    memorias: porFracao(f => memoria`${nomeDaFracaoNoCalculo[f]}: ${grupos[0].volumesL[f]} L residencial + ${grupos[1].volumesL[f]} L comercial.`) }] : grupos;
  const fluxos = fontes.flatMap(g => FRACOES.map(fracao => {
    const volumeL = g.volumesL[fracao] ?? 0, chave = chaveDoFluxo(g.id, fracao);
    const permitidos = TAMANHOS_DA_FRACAO[fracao](volumeL, entrada), alternativas = alternativasContentores(volumeL, permitidos);
    /** @type {ContentorCalculado | null} */
    let adotado = alternativas.at(0) ?? null;
    const escolha = entrada.adotados[chave];
    if (escolha != null) {
      // As alternativas param em oito peças; a escolha do responsável vale para qualquer tamanho permitido à fração.
      const campo = `residuos.adotados.${chave}`;
      const tamanhoL = numero(escolha.tamanhoL, `${campo}.tamanhoL`, pendencias, { positivo: true });
      const quantidade = numero(escolha.quantidade, `${campo}.quantidade`, pendencias, { positivo: true, inteiro: true });
      if (tamanhoL === null || !permitidos.includes(tamanhoL)) erro(pendencias, campo, 'Contentor não permitido para esta fração, região e volume.');
      const totalL = validarResultado((tamanhoL ?? 0) * (quantidade ?? 0), campo, pendencias);
      const sobraL = (totalL ?? 0) - volumeL;
      adotado = { tamanhoL, quantidade, totalL, sobraL, dimensoes: tamanhoL === null ? undefined : contentores[tamanhoL] };
      if (sobraL < 0) erro(pendencias, campo, `Capacidade insuficiente: déficit de ${-sobraL} L.`);
    }
    return { chave, grupo: g.id, fracao, volumeL, alternativas, adotado, memoria: g.memorias[fracao] };
  }));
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
  if (!cabeNoCroqui) erro(pendencias, 'residuos.deposito', `Mais de ${milhar(MAXIMO_DE_CONTENTORES)} contentores: revisar capacidade e estudo de implantação antes de gerar croqui.`);
  const layout = cabeNoCroqui ? layoutDeposito(totais.porTamanho, comprimentoMinimoM) : null;
  const volumeDimensionamentoL = validarResultado(somar(fluxos.map(f => f.volumeL)), 'residuos.volumeDimensionamentoL', pendencias);
  /** @type {Deposito} */
  const deposito = { testadaM, comprimentoMinimoM, areaPisoM2: totais.areaPisoM2, recuoCaminhao: (volumeDimensionamentoL ?? 0) > criteriosDoDeposito.volumeComRecuoL, ...layout };
  if (!comprimentoMinimoM && totais.quantidade > 0) erro(pendencias, 'residuos.testadaM', 'Informe a testada para conferir o comprimento mínimo do depósito externo.');
  if (layout?.limitouProfundidade) erro(pendencias, 'residuos.deposito', `Arranjo excede o limite de profundidade de ${criteriosDoDeposito.profundidadeMaximaCm / 100} m da referência.`);
  return retorno(pendencias, { populacao: p, populacaoUnidades, grupos, fluxos, combinado, totais, deposito });
}

/** @param {EntradaResiduos} entrada */
export const calcularResiduos = entrada => residuosDe(completarResiduos(entrada));

// A origem selecionada só conta unidades quando a base da população já é uma das novas e há arquitetura em jogo.
/** @param {EstudoCompleto} estudo */
const origemContaUnidades = estudo => modoEscolhido(estudo) &&
  (estudo.populacao.modo === 'modelo' || Boolean(estudo.coleta.fonteSelecionadaId) || estudo.ambientes.length > 0);
// População adotada ou quantidades editadas pelo responsável prevalecem sobre a contagem da origem.
/** @param {EstudoCompleto} estudo */
const residuosUsamOrigem = estudo => origemContaUnidades(estudo) && estudo.residuos.populacao == null && estudo.residuos.unidadesEditadas !== true;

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
    const daOrigem = estudo.ambientes.filter(linha => linha.origem.fonteId === fonteId && linhaConta(linha));
    const repetidas = identidadesRepetidas(daOrigem).todas;
    for (const linha of daOrigem) {
      const a = linha.adotado;
      if (a.uso !== 'dormitorio') continue;
      if (repetidas.has(linha)) { erro(pendencias, `ambientes.${linha.id}.ifcGuid`, 'Resolva o GUID IFC duplicado antes de calcular as unidades de resíduos.'); continue; }
      if (!a.revisado) { erro(pendencias, `ambientes.${linha.id}.revisado`, 'Revise o ambiente antes de calcular as unidades de resíduos.'); continue; }
      const dormitorios = numero(a.dormitorios, `ambientes.${linha.id}.dormitorios`, pendencias, { inteiro: true });
      if (dormitorios === null) continue;
      if (dormitorios === 0) { residenciais++; continue; }
      const unidade = unidadeInformada(a);
      if (!unidade) { erro(pendencias, `ambientes.${linha.id}.unidadeId`, 'Identifique a unidade ou informe a população de resíduos manualmente.'); continue; }
      residenciais++;
      dormitoriosPorUnidade.set(unidade, (dormitoriosPorUnidade.get(unidade) || 0) + dormitorios);
    }
  }
  if (!residenciais) erro(pendencias, 'residuos.unidadesModelo', 'Unidades residenciais não determinadas. Complete os ambientes ou informe os dados de resíduos manualmente.');
  const contagem = contarUnidades(dormitoriosPorUnidade);
  for (const mensagem of contagem.foraDaFaixa) erro(pendencias, 'residuos.populacao', mensagem);
  return { fonteId: fonteId ?? null, pendencias, unidades: pendencias.length ? null : contagem.unidades };
}

// `unidades` são as quantidades que o cálculo usou, como estão guardadas ou como a origem as conta; null enquanto a
// revisão dos ambientes não as determina.
/** @param {EstudoCompleto} estudo */
function residuosDoEstudo(estudo) {
  if (!residuosUsamOrigem(estudo)) return { ...residuosDe(estudo.residuos), unidades: copiar(estudo.residuos.unidades), fonteModeloId: null };
  const origem = unidadesDaOrigem(estudo);
  if (!origem.unidades) return retorno(origem.pendencias, { populacao: null, populacaoUnidades: null, grupos: [], fluxos: [], combinado: false,
    totais: null, deposito: null, unidades: null, fonteModeloId: origem.fonteId });
  return { ...residuosDe({ ...estudo.residuos, unidades: origem.unidades }), unidades: origem.unidades, fonteModeloId: origem.fonteId };
}

/**
 * O que a origem selecionada dá às unidades de resíduos, para a tela. `adotada`: o cálculo usa essa contagem;
 * `unidades`: a contagem, ou null enquanto a origem não conta unidades ou os ambientes não a determinam.
 * @param {Estudo} documento
 */
export function unidadesPelaArquitetura(documento) {
  const estudo = completarEstudo(documento);
  if (!origemContaUnidades(estudo)) return { adotada: false, fonteId: null, unidades: null };
  const { fonteId, unidades } = unidadesDaOrigem(estudo);
  return { adotada: residuosUsamOrigem(estudo), fonteId, unidades };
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

// ---------- Estudo ----------

/** @param {Estudo} documento */
export function calcularEstudo(documento) {
  const estudo = completarEstudo(documento);
  const populacao = populacaoDoEstudo(estudo), consumo = consumoDoEstudo(estudo, populacao);
  const reservatorios = reservatoriosDe(estudo.reservatorios, consumo.adotadoLdia), residuos = residuosDoEstudo(estudo);
  const pendencias = [...populacao.pendencias, ...consumo.pendencias, ...reservatorios.pendencias, ...residuos.pendencias];
  // As populações registradas são informativas: não entram em conta nenhuma, mas precisam ser números.
  for (const campo of /** @type {const} */ (['adotadaAgua', 'adotadaResiduos']))
    if (estudo.populacao[campo] != null) numero(estudo.populacao[campo], `populacao.${campo}`, pendencias);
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
 * @param {import('./loja.mjs').Aba} qual
 */
export function recorteDoResultado(resultado, qual) {
  const pendencias = (resultado.pendencias ?? []).filter(p => [null, qual].includes(estudoDaPendencia(String(p.campo ?? ''))));
  const partes = qual === 'residuos' ? [resultado.residuos] : [resultado.populacao, resultado.consumo, resultado.reservatorios];
  return { pendencias, completo: !pendencias.length && partes.every(parte => parte?.ok === true) };
}
