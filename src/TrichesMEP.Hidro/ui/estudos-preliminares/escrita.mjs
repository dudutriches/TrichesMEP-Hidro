// @ts-check
// Como o painel de resultado e o memorial escrevem em HTML o que têm em comum: números, tabelas, pendências,
// tanques e contentores. Aqui tudo o que vem de fora passa por escapar(); os fragmentos devolvidos já são HTML.
import { mensagemDaPendencia } from './documento.mjs';

/** @import { ContentorCalculado, TanqueCalculado, Deposito, ResultadoEstudo } from './calculos.mjs' */
/** @import { Pendencia } from './documento.mjs' */
/** @typedef {Partial<Deposito>} DadosDeposito Os campos ficam em branco até o cálculo do depósito. */

/** @type {Record<string, string>} */
const ENTIDADES = { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' };
/** @param {unknown} valor */
export const escapar = valor => String(valor ?? '').replace(/[&<>"']/g, c => ENTIDADES[c]);
const e = escapar;

/** @param {number | null | undefined} valor Medida em português, com até duas casas decimais. */
export const n = valor => valor != null && Number.isFinite(valor)
  ? valor.toLocaleString('pt-BR', { maximumFractionDigits: 2 }) : 'Não informado';
/**
 * A medida com a unidade. Sem valor, a unidade também sai e fica só `falta`, que concorda com o nome da grandeza.
 * @param {number | null | undefined} valor
 * @param {string} unidade
 * @param {string} [falta]
 */
export const comUnidade = (valor, unidade, falta = 'não informada') => Number.isFinite(valor) ? `${n(valor)} ${unidade}` : falta;

/**
 * As células entram como HTML e quem chama escapa o texto externo.
 * @param {string[] | null} cabecalhos
 * @param {string[][]} linhas
 */
export function tabela(cabecalhos, linhas, classe = '') {
  const head = cabecalhos ? `<thead><tr>${cabecalhos.map(v => `<th scope="col">${e(v)}</th>`).join('')}</tr></thead>` : '';
  const body = linhas.map(linha => `<tr>${linha.map(v => `<td>${v}</td>`).join('')}</tr>`).join('');
  return `<div class="tabela-rolagem${classe ? ` ${e(classe)}` : ''}"><table>${head}<tbody>${body}</tbody></table></div>`;
}

/** @param {(Pendencia | string)[]} lista */
export function quadroDePendencias(lista) {
  if (!lista?.length) return '';
  return `<div class="pendencias"><strong>Pendências — resultado preliminar</strong>
    <ul>${lista.map(p => `<li>${e(mensagemDaPendencia(p))}</li>`).join('')}</ul></div>`;
}

/** @param {ResultadoEstudo['populacao']['parcelas'][number]} parcela A população vai com o termo do critério: habitantes, refeições, veículos. */
export const descreverPopulacao = ({ populacao, criterioAdotado }) => `${n(populacao)}${populacao === null ? '' : ` ${e(criterioAdotado.termo)}`}`;

/**
 * A frase de quem adotou menos que o estimado; nos outros casos, vazia. O estimado sai como o cálculo o compara e o botão o
 * adota: arredondado ao litro.
 * @param {Partial<ResultadoEstudo['consumo']>} [consumo]
 */
export const avisoDoConsumo = ({ adotadoAbaixoDoEstimado, adotadoLdia, estimadoLdia } = {}) => adotadoAbaixoDoEstimado
  ? `Consumo adotado (${n(adotadoLdia)} L/dia) abaixo do estimado (${n(Math.round(estimadoLdia ?? 0))} L/dia)` : '';

/** @param {Partial<ResultadoEstudo['residuos']>} [residuos] A frase de quem adotou outra população que não a das unidades, quando o cálculo a aponta; nos outros casos, vazia. */
export const avisoDaPopulacaoDeResiduos = ({ foraDasUnidades, populacao, populacaoUnidades } = {}) => foraDasUnidades
  ? `População de resíduos adotada (${n(populacao)} pessoas) ${foraDasUnidades} da calculada pelas unidades (${n(populacaoUnidades)} pessoas)` : '';

const MEDIDAS_DO_TANQUE = /** @type {const} */ ([
  ['a', 'altura'], ['db', 'Ø base'], ['dt', 'Ø topo'], ['dh', 'Ø corpo'], ['c', 'comprimento'],
]);

/** @param {TanqueCalculado} tanque Tanque de catálogo ou adotado. */
export function descreverTanque(tanque) {
  const dim = tanque.dimensoes;
  const medidas = dim ? MEDIDAS_DO_TANQUE.filter(([chave]) => Number.isFinite(dim[chave]))
    .map(([chave, nome]) => `${nome} ${n(dim[chave])} m`).join('; ') : '';
  // Sem marca (tanque inválido ou sem marca no arquivo), a tela e o memorial sempre escreveram "Contentor".
  return `${e(tanque.marca ?? 'Contentor')} · ${n(tanque.quantidade)} × ${comUnidade(tanque.tamanhoL, 'L', 'volume não informado')}
    ${tanque.utilL !== undefined ? ` · útil ${comUnidade(tanque.utilL, 'L/un.', 'não informado')}` : ''}${tanque.limiteExcedido ? ` · passa do limite de ${tanque.limiteExcedido} células` : ''}${medidas ? `<br>${medidas}` : ''}`;
}

/** @param {ContentorCalculado | null} adotado Contentores, PEV de vidro ou nenhuma adoção. */
export function descreverContentores(adotado) {
  if (!adotado) return 'Não adotado';
  if (adotado.pev) return 'PEV de vidro';
  return `Contentor · ${n(adotado.quantidade)} × ${comUnidade(adotado.tamanhoL, 'L', 'capacidade não informada')}
    `;
}

/** @typedef {(TanqueCalculado | ContentorCalculado | null)[]} Adotados Os tanques do reservatório, ou o contentor da fração numa lista. */

/**
 * Falta o volume, a quantidade ou o total de algum. O cálculo soma zero no lugar dele, e o total e a sobra não valem.
 * @param {Adotados} adotados
 */
export const semDado = adotados => adotados.some(a => a?.tamanhoL == null || a.quantidade == null || a.totalL === null);

/** @param {Adotados} adotados @param {number | null | undefined} valorL O total ou a sobra que o cálculo deu a eles. */
export const totalDe = (adotados, valorL) => semDado(adotados) ? null : valorL;

/**
 * Por que o reservatório ou a fração não atende: ninguém adotou, o adotado não basta, ou ainda tem pendência, como a do dado que falta.
 * @param {Adotados} adotados
 * @param {number | undefined} sobraL
 */
export const porQueNaoAtende = (adotados, sobraL = 0) => !adotados[0] ? 'Não adotado'
  : sobraL < 0 && !semDado(adotados) ? 'Capacidade insuficiente' : 'Configuração com pendência';

/** @param {DadosDeposito} deposito O recuo para caminhão só existe depois do cálculo. */
export const escreverRecuo = deposito => typeof deposito.recuoCaminhao === 'boolean' ? (deposito.recuoCaminhao ? 'Sim' : 'Não') : 'Não informado';

/** @param {DadosDeposito} deposito */
export const quadroDoDeposito = deposito => tabela(['Testada (m)', 'Comprimento mínimo (m)', 'Largura (m)', 'Profundidade (m)', 'Área (m²)', 'Área de piso (m²)'], [[
  n(deposito.testadaM), n(deposito.comprimentoMinimoM), n(deposito.larguraM), n(deposito.profundidadeM), n(deposito.areaM2), n(deposito.areaPisoM2),
]]);
