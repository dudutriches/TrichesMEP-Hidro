// @ts-check
// Dono do formato do estudo: o documento "TrichesMEP.EstudosPreliminares", schema 1, que o C# confere, grava e devolve.
// O motor, as telas e o memorial leem sempre um estudo completo: completarEstudo() decide o valor de cada chave
// ausente do formato. Ficam ausentes as que têm significado próprio (valoresDaAusencia) e as dos itens que o
// responsável cria; nessas, quem lê decide (tanque adotado sem `utilL` usa a capacidade nominal, em calculos.mjs).
// A página calcula e não guarda o resultado aqui: `resultado` é reservada pelo formato e o C# a grava sempre como null.
import { referencia, indicadoresResiduos } from './catalogo.mjs';

/** @import { Selecao } from './origens.mjs' */

const formato = /** @type {const} */ ({ tipo: 'TrichesMEP.EstudosPreliminares', schema: 1 });

/**
 * O C# confere a estrutura do arquivo. Versões antigas guardavam um tanque por grupo
 * e podiam omitir frequências, dados comerciais e parâmetros que a tela hoje completa.
 * @typedef {Partial<Omit<Reservatorios, 'adotados'>> & {
 *   adotados?: Partial<Record<GrupoReservatorio, Tanque | (Tanque | null)[] | null>>
 * }} EntradaReservatorios
 * @typedef {Partial<Omit<Residuos, 'comercial' | 'frequencias' | 'unidadesModelo'>> & {
 *   frequencias?: Partial<Frequencias>, unidadesModelo?: Unidades,
 *   comercial?: Partial<Omit<Residuos['comercial'], 'frequencias'>> & { frequencias?: Partial<Frequencias> }
 * }} EntradaResiduos
 * @typedef {typeof formato & {
 *   nome?: string,
 *   referencia: typeof referencia,
 *   identificacao: Partial<Identificacao>,
 *   coleta: Partial<Omit<Coleta, 'fontes'>> & { fontes: unknown[] },
 *   ambientes: AmbienteLido[],
 *   populacao: Partial<Omit<Populacao, 'manual' | 'parcelas'>> & { manual?: Partial<Manual>, parcelas: unknown[] },
 *   consumo: { complementos: Partial<Consumo['complementos']>, complementosModelo?: Partial<Areas>, adotadoLdia?: number | null },
 *   reservatorios: EntradaReservatorios,
 *   residuos: EntradaResiduos,
 *   resultado: null
 * }} Estudo
 */

/**
 * A prévia ainda não tem as escolhas do projetista. Os dados da leitura permanecem
 * separados da adoção, inclusive ao reabrir estudos com informações parciais.
 * @typedef {{ campo: string, mensagem: string, origens?: string[] }} Pendencia `origens`: as que a devem. Sem elas, vale para o estudo inteiro.
 * @typedef {{ mensagem: string, campo?: string, origens?: string[] }} Aviso `origens`: as da leitura que o gerou.
 * @typedef {{ id?: string, nome?: string, tipo?: string, selecao?: Partial<Selecao> }} FonteLida
 * @typedef {{ natureza?: string, valorM2?: number | null, valorOriginal?: number | string | null,
 *   unidadeOriginal?: string, propriedade?: string }} AreaLida
 * @typedef {{ nome?: string, numero?: string, nivel?: string, unidade?: string | null,
 *   faseId?: string, opcaoId?: string, area?: AreaLida | null,
 *   parametros?: unknown[] }} Leitura `parametros`: os do elemento, como o modelo os guarda; o resto é deduzido deles.
 * @typedef {{ projetoId?: string, fonteId?: string, ifcGuid?: string | null,
 *   elementoId?: string, elementoUniqueId?: string }} OrigemAmbiente
 * @typedef {{ perBed?: number | null, perCap?: number | null }} Coeficientes
 * @typedef {Coeficientes & {
 *   incluir: boolean, revisado: boolean, uso: 'dormitorio' | 'areaComum' | 'loja' | 'ocupacao' | 'ignorar' | '' | null,
 *   areaM2: number | null, dormitorios: number | null, unidadeId: string | null,
 *   criterio?: string, quantidade?: number | null, exclusaoManual?: boolean
 * }} Adocao
 * @typedef {{ id: string, origem: OrigemAmbiente, lido: Leitura, adotado: Adocao,
 *   pendencias: (string | Pendencia)[] }} Ambiente
 * @typedef {Pick<Ambiente, 'id'> & Partial<Pick<Ambiente, 'origem' | 'lido' | 'pendencias'>> &
 *   { adotado?: Partial<Adocao> }} AmbienteLido
 * @typedef {{ ambientes: AmbienteLido[], fontes: FonteLida[], coletadoUtc?: string,
 *   pendencias?: (string | Pendencia)[] }} Previa
 * @typedef {{
 *   fontes: FonteLida[], fonteSelecionadaId: string | null, coletadoUtc: string | null,
 *   revalidada: boolean, exigeRecoleta: boolean, fontesDesatualizadas: string[],
 *   ocorrenciasDistintasConfirmadas: boolean, leituraParcialConfirmada: boolean,
 *   justificativaLeitura: string, pendencias: Pendencia[], avisos: (string | Aviso)[]
 * }} Coleta
 */

/**
 * @typedef {{ pessoas: number | null, perCap: number | null }} Manual
 * @typedef {Coeficientes & {
 *   id?: string, descricao?: string, criterio?: string, quantidade?: number | null,
 *   repeticoes: number | null, origemIds: string[]
 * }} Parcela
 * @typedef {{ modo?: 'modelo' | 'manual' | null, manual: Manual, parcelas: Parcela[],
 *   adotadaAgua: number | null, adotadaResiduos: number | null }} Populacao
 * @typedef {{ areasComunsM2: number | null, lojasM2: number | null }} Areas
 * @typedef {{ complementos: Areas & {
 *   lojasDivisor: number | null, zeladores: number | null, zeladoriaLdiaPorPessoa?: number | null,
 *   lavanderiaMaquinas: number | null, lavanderiaLmaquina: number | null
 * }, complementosModelo: Areas, adotadoLdia: number | null }} Consumo
 * @typedef {{ marca: string, tamanhoL: number | null, quantidade: number | null, utilL?: number | null }} Tanque
 * @typedef {(typeof GRUPOS_DA_CONFIGURACAO)[keyof typeof GRUPOS_DA_CONFIGURACAO][number]} GrupoReservatorio
 * @typedef {{ dias: number | null, inferiorPercentual: number | null, rtiL: number | null,
 *   configuracao: keyof typeof GRUPOS_DA_CONFIGURACAO,
 *   adotados: Record<GrupoReservatorio, (Tanque | null)[] | null> }} Reservatorios
 */

/**
 * @typedef {(typeof FAIXAS_DE_UNIDADE)[number]} Faixa
 * @typedef {Partial<Record<Faixa, number | null>>} Unidades
 * @typedef {'residencial' | 'comercial' | 'combinado'} GrupoResiduos
 * @typedef {(typeof import('./rotulos.mjs').FRACOES)[number]} Fracao
 * @typedef {Record<Exclude<Fracao, 'vidro'>, number>} Frequencias
 * @typedef {{ tamanhoL?: number | null, quantidade: number | null }} Contentor
 * @typedef {{
 *   populacao: number | null, justificativaPopulacao: string,
 *   unidades: Unidades, unidadesModelo: Record<Faixa, number>, unidadesEditadas?: boolean,
 *   frequencias: Frequencias, vidroIndicador: number, regiaoNorte: boolean, coletaSeletivaVidro: boolean,
 *   comercial: { ativo: boolean, areaM2: number | null, tipo: number, frequencias: Frequencias,
 *     vidroL: number | null, combinar: boolean },
 *   testadaM: number | null, alturaSacosM: number | null, adotados: Record<string, Contentor | undefined>
 * }} Residuos
 * @typedef {{ obra: string, cliente: string, responsavel: string, registro: string,
 *   art: string, endereco: string, revisao: string, local?: string, cidade?: string }} Identificacao
 * @typedef {typeof formato & {
 *   nome: string, referencia: typeof referencia, identificacao: Identificacao, coleta: Coleta,
 *   ambientes: Ambiente[], populacao: Populacao, consumo: Consumo,
 *   reservatorios: Reservatorios, residuos: Residuos, resultado: null
 * }} EstudoCompleto
 */

/**
 * @template T
 * @param {T} valor
 * @returns {T}
 */
export const copiar = valor => structuredClone(valor);
/** @param {unknown} valor @returns {valor is Record<string, unknown>} */
export const ehObjeto = valor => valor !== null && typeof valor === 'object' && !Array.isArray(valor);
/** @param {unknown} valor Item aceito numa lista de pendências ou avisos: texto do C# ou objeto. @returns {boolean} */
export const textoOuObjeto = valor => typeof valor === 'string' || ehObjeto(valor);
/** @param {unknown} n @returns {n is number} */
export const numeroNaoNegativo = n => typeof n === 'number' && Number.isFinite(n) && n >= 0;

export const SECOES_DO_ESTUDO = /** @type {const} */ (['agua', 'residuos']);
/** @typedef {(typeof SECOES_DO_ESTUDO)[number]} SecaoDoEstudo */

export const FRACOES_COM_COLETA = /** @type {(keyof typeof indicadoresResiduos)[]} */ (Object.keys(indicadoresResiduos));

/** Unidades residenciais de um a quatro dormitórios, na ordem em que o estudo as guarda. */
export const FAIXAS_DE_UNIDADE = /** @type {const} */ (['u1', 'u2', 'u3', 'u4']);
export const contagemZerada = () => ({ u1: 0, u2: 0, u3: 0, u4: 0 });

/** @param {EstudoCompleto} estudo Sem modo, o estudo calcula pelas parcelas guardadas. */
export const calculaPelasParcelas = estudo => estudo.populacao.modo == null;
/** @param {EstudoCompleto} estudo */
export const modoEscolhido = estudo => estudo.populacao.modo === 'modelo' || estudo.populacao.modo === 'manual';

/** Grupos de reservatórios de cada configuração; a chave é a mesma de `reservatorios.adotados`. */
export const GRUPOS_DA_CONFIGURACAO = /** @type {const} */ ({ dividido: ['inf', 'sup'], unico: ['unico'] });

/** @param {{ origemIds?: string[] }} parcela Importada quando aponta os ambientes de origem. */
export const parcelaImportada = parcela => Array.isArray(parcela?.origemIds) && parcela.origemIds.length > 0;

/** @returns {Adocao} Os coeficientes só existem depois de adotados. */
export const adocaoVazia = () => ({ incluir: false, uso: null, areaM2: null, dormitorios: null, unidadeId: null, revisado: false });

const parcelaSemRepeticao = () => ({ repeticoes: 1, origemIds: [] });
/**
 * Parcela digitada na tela sem quantidade, porque ausência não é zero.
 * @param {string} id
 * @param {string} criterio
 * @param {string} descricao
 * @returns {Parcela}
 */
export const novaParcela = (id, criterio, descricao) => ({ id, descricao, criterio, quantidade: null, ...parcelaSemRepeticao() });

/** @returns {EstudoCompleto} */
export function novoEstudo() {
  return {
    ...formato, nome: '',
    identificacao: { obra: '', cliente: '', responsavel: '', registro: '', art: '', endereco: '', revisao: '' },
    referencia: { ...referencia },
    coleta: { fontes: [], coletadoUtc: null, revalidada: false, exigeRecoleta: false, fontesDesatualizadas: [],
      ocorrenciasDistintasConfirmadas: false, leituraParcialConfirmada: false, justificativaLeitura: '', pendencias: [], avisos: [],
      fonteSelecionadaId: null },
    ambientes: [], populacao: { modo: 'modelo', manual: { pessoas: null, perCap: null }, parcelas: [], adotadaAgua: null, adotadaResiduos: null },
    consumo: {
      complementos: { areasComunsM2: 0, lojasM2: 0, lojasDivisor: 7.5, zeladores: 0, lavanderiaMaquinas: 0, lavanderiaLmaquina: 3000 },
      complementosModelo: { areasComunsM2: 0, lojasM2: 0 }, adotadoLdia: null,
    },
    reservatorios: { dias: 2, inferiorPercentual: 60, rtiL: 0, configuracao: 'dividido', adotados: { inf: null, sup: null, unico: null } },
    residuos: {
      populacao: null, justificativaPopulacao: '', unidades: contagemZerada(), unidadesModelo: contagemZerada(), unidadesEditadas: false,
      frequencias: { seco: 1, rejeito: 3, organico: 2 }, vidroIndicador: 4,
      regiaoNorte: false, coletaSeletivaVidro: true,
      comercial: { ativo: false, areaM2: 0, tipo: 1, frequencias: { seco: 1, rejeito: 6, organico: 2 }, vidroL: 0, combinar: false },
      testadaM: 0, alturaSacosM: 1.2, adotados: {},
    }, resultado: null,
  };
}

// O que cada chave vale quando falta no arquivo: o mesmo que no estudo novo, menos quatro ausências que têm significado
// próprio e por isso continuam ausentes.
//   populacao.modo: estudo anterior à escolha da base da população (ver calculaPelasParcelas);
//   residuos.unidades.u1…u4: sem nenhuma das quatro, a população de resíduos não foi informada, o que não é zero;
//   residuos.unidadesEditadas: o arquivo não diz se a contagem é do modelo ou do responsável (ver consolidarAmbientes);
//   consumo.complementos.zeladoriaLdiaPorPessoa: ausente, acompanha o consumo per capita residencial do estudo.
// `tipo`, `schema` e `referencia` não são completados: sem eles o C# recusa o arquivo.
function valoresDaAusencia() {
  const { tipo, schema, referencia, ...padrao } = novoEstudo();
  delete padrao.populacao.modo;
  padrao.residuos.unidades = {};
  delete padrao.residuos.unidadesEditadas;
  return padrao;
}

/**
 * Percorre apenas as chaves do padrão. O tipo de cada seção é definido na saída da normalização.
 * @param {unknown} valor
 * @param {unknown} padrao
 * @returns {unknown}
 */
function completar(valor, padrao) {
  if (Array.isArray(padrao)) return Array.isArray(valor) ? valor : [];
  if (!ehObjeto(padrao)) return valor === undefined ? padrao : valor;
  /** @type {Record<string, unknown>} */
  const objeto = ehObjeto(valor) ? valor : {};
  for (const [chave, padraoDaChave] of Object.entries(padrao)) objeto[chave] = completar(objeto[chave], padraoDaChave);
  return objeto;
}

/**
 * Cópia completa de qualquer estudo schema 1 aceito pelo C#, sem alterar o que ele significa.
 * @param {Estudo} documento
 * @returns {EstudoCompleto}
 */
export function completarEstudo(documento) {
  const estudo = /** @type {EstudoCompleto} */ (completar(copiar(ehObjeto(documento) ? documento : {}), valoresDaAusencia()));
  // Uma origem que não é objeto vira uma origem vazia: quem a lê encontra só chaves ausentes, como já encontrava num
  // número, e ela continua contando como origem registrada.
  estudo.coleta.fontes = estudo.coleta.fontes.map(fonte => ehObjeto(fonte) ? fonte : {});
  // Pendência ou aviso que não é texto nem objeto (null, número) derrubava a tela no meio da troca de estudo.
  estudo.coleta.pendencias = estudo.coleta.pendencias.filter(textoOuObjeto);
  estudo.coleta.avisos = estudo.coleta.avisos.filter(textoOuObjeto);
  listarTanquesAdotados(estudo.reservatorios);
  estudo.ambientes = estudo.ambientes.map(completarAmbiente);
  estudo.populacao.parcelas = completarParcelas(estudo.populacao.parcelas);
  return estudo;
}

/** @param {AmbienteLido} linha Completa no lugar a leitura, a origem, a adoção e as pendências. */
export const completarAmbiente = linha => {
  const ambiente = /** @type {Ambiente} */ (completar(linha, { origem: {}, lido: {}, adotado: adocaoVazia(), pendencias: [] }));
  ambiente.pendencias = ambiente.pendencias.filter(textoOuObjeto);
  return ambiente;
};

/**
 * Só uma lista de parcelas de população. O que nela não é objeto vira uma parcela vazia, como o cálculo sempre o leu:
 * sem critério e sem quantidade, o que ele aponta como pendência.
 * @param {unknown[]} parcelas
 */
export const completarParcelas = parcelas => copiar(parcelas).map(parcela =>
  /** @type {Parcela} */ (completar(ehObjeto(parcela) ? parcela : {}, parcelaSemRepeticao())));

/**
 * Chave de `residuos.adotados` para o contentor adotado à mão em um fluxo.
 * @param {GrupoResiduos} grupo
 * @param {Fracao} fracao
 */
export const chaveDoFluxo = (grupo, fracao) => `${grupo}:${fracao}`;

/** @param {EntradaReservatorios} entrada Seção avulsa, inclusive com tanque único no formato antigo. */
export function completarReservatorios(entrada) {
  const completos = completar(copiar(ehObjeto(entrada) ? entrada : {}), valoresDaAusencia().reservatorios);
  return listarTanquesAdotados(/** @type {Reservatorios} */ (completos));
}

/** @param {EntradaResiduos} entrada Seção avulsa, inclusive de estudos com contagem parcial. */
export function completarResiduos(entrada) {
  return /** @type {Residuos} */ (completar(copiar(ehObjeto(entrada) ? entrada : {}), valoresDaAusencia().residuos));
}

// Em `reservatorios.adotados`, null pede a sugestão automática e uma lista (mesmo vazia) é a adoção do responsável.
// Arquivos antigos guardavam um único tanque fora de lista. Item que não é tanque fica: o cálculo o aponta como
// "Configuração de tanque inválida." e a tela oferece removê-lo.
/** @param {Reservatorios} reservatorios */
function listarTanquesAdotados(reservatorios) {
  /** @type {Record<string, Tanque | (Tanque | null)[] | null>} */
  const adotados = reservatorios.adotados;
  for (const [grupo, adocao] of Object.entries(adotados))
    if (adocao != null && !Array.isArray(adocao)) adotados[grupo] = [adocao];
  return reservatorios;
}

/** @param {string | Pendencia | Aviso} pendencia Texto do C# ou pendência identificada pela página. */
export const mensagemDaPendencia = pendencia => typeof pendencia === 'string' ? pendencia : pendencia.mensagem;

/** @param {Identificacao} identificacao Local e cidade entram por arquivo e saem na assinatura. */
export const localDaAssinatura = identificacao => identificacao.local || identificacao.cidade;
