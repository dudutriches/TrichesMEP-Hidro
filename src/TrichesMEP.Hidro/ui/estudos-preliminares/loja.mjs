// @ts-check
// Estado da página e tudo o que o muda. Só este módulo escreve em `estado`; os painéis leem e declaram o que mostram
// em observar(), e são redesenhados quando aquilo muda. O resultado calculado mora aqui, ao lado do estudo, e deixa
// de valer a qualquer mudança no estudo.
import { CRITERIO_RESIDENCIAL } from './catalogo.mjs';
import { novoEstudo, completarEstudo, copiar, novaParcela, calculaPelasParcelas, SECOES_DO_ESTUDO as ABAS } from './documento.mjs';
import * as arquitetura from './arquitetura.mjs';
import { calcularEstudo, calcularConsumo, populacaoDeResiduosPelasUnidades } from './calculos.mjs';
import { carregada, selecaoDaOrigem, ESCOLHAS_DA_ORIGEM } from './origens.mjs';
import { JUSTIFICATIVA_PELAS_UNIDADES } from './rotulos.mjs';

/** @import { Adocao, Estudo, EstudoCompleto, Previa } from './documento.mjs' */
/** @import { Origem, Selecao } from './origens.mjs' */

export { ABAS };
/** @typedef {(typeof ABAS)[number]} Aba */

export const estado = {
  estudo: novoEstudo(),
  previa: /** @type {Carga['previa']} */ (null),
  fontes: /** @type {Origem[]} */ ([]),
  selecoes: /** @type {Map<string, Selecao>} */ (new Map()),
  calculo: /** @type {ReturnType<typeof calcularEstudo> | null} */ (null),
  calculoAtual: false,   // o estudo não mudou desde esse cálculo
  fluxosAtuais: false,   // desde esse cálculo só mudaram contentores adotados: os fluxos de resíduos ainda valem
  alterado: false,       // há alteração que ainda não foi gravada
  aba: /** @type {Aba} */ (ABAS[0]),
  escuro: true,
  versao: '',
  mensagem: '',
};

// ---------- Painéis ----------

/**
 * @typedef {readonly (string | number)[]} Caminho
 * @typedef {{ mostra: readonly Caminho[], desenhar: (painel: Painel) => void }} Painel
 */
/** @type {Painel[]} */
const paineis = [];
// O campo grava com o mouse já apertado no controle seguinte. Redesenhar ali tiraria esse controle do lugar, ou o trocaria
// por outro, e o clique se perderia: os painéis esperam o mouse ser solto. O prazo é para quando a página não fica sabendo
// disso; ele conta da primeira edição e cobre um clique lento.
const PRAZO_DA_ESPERA_MS = 1500;
/** @type {Set<Painel> | null} Nulo com o mouse solto. */
let aEspera = null;
let prazo = 0;
/** @param {Caminho} curto @param {Caminho} longo */
const prefixo = (curto, longo) => curto.every((parte, i) => longo[i] === parte);

/**
 * Registra um painel. `mostra` lista os caminhos do estado de que o desenho depende, por exemplo
 * ['estudo', 'populacao', 'modo'] ou ['previa']; `desenhar(painel)` roda quando muda qualquer coisa nesses caminhos.
 * O painel recebido identifica, nas edições, de onde elas vieram.
 * @param {Painel['mostra']} mostra
 * @param {Painel['desenhar']} desenhar
 */
export function observar(mostra, desenhar) {
  paineis.push({ mostra, desenhar });
}

// `de` é o painel cujo controle fez a mudança: ele já mostra o valor novo e não é redesenhado, para o foco não se perder.
/** @param {Caminho} caminho @param {Painel | null} [de] */
function mudou(caminho, de = null) {
  for (const painel of paineis) {
    if (painel === de || !painel.mostra.some(m => prefixo(m, caminho) || prefixo(caminho, m))) continue;
    if (aEspera) {
      aEspera.add(painel);
      prazo ||= setTimeout(mouseSolto, PRAZO_DA_ESPERA_MS);
    } else painel.desenhar(painel);
  }
}

// A loja não conhece a página: quem ouve o mouse é app.mjs.
export function mouseApertado() {
  aEspera ??= new Set();
}

export function mouseSolto() {
  const fila = aEspera;
  aEspera = null;
  clearTimeout(prazo);
  prazo = 0;
  // Na ordem do registro, como sem espera: a situação de cada reservatório escreve no que o painel dos tanques criou.
  for (const painel of paineis) if (fila?.has(painel)) painel.desenhar(painel);
}

export const redesenharTudo = () => mudou([]);

/** @param {Caminho} caminho @param {Painel | null} [de] */
function estudoMudou(caminho, de) {
  estado.alterado = true;
  const valia = estado.calculoAtual, fluxosValiam = estado.fluxosAtuais;
  estado.calculoAtual = false;
  // Adotar contentor não muda os fluxos de resíduos: dá para adotar em várias frações antes de calcular de novo.
  if (!prefixo(['estudo', 'residuos', 'adotados'], caminho)) estado.fluxosAtuais = false;
  mudou(caminho, de);
  if (valia || fluxosValiam !== estado.fluxosAtuais) mudou(['calculo', 'atual'], de);
}

// ---------- Leitura ----------

/**
 * Os campos da tela percorrem objetos e listas com o mesmo caminho. Só o controle
 * que pediu a leitura sabe se o valor final é número, texto ou marcação.
 * @param {Caminho} caminho
 * @returns {unknown}
 */
export function ler(caminho) {
  /** @type {unknown} */
  let valor = estado.estudo;
  for (const chave of caminho) valor = /** @type {Record<string, unknown>} */ (valor)[chave];
  return valor;
}
/** @returns {EstudoCompleto} O estudo como segue para o C#. */
export const obterEstudo = () => JSON.parse(JSON.stringify(estado.estudo));
/** @param {string | null | undefined} id */
export const origemCarregada = id => estado.fontes.find(f => f.id === id && carregada(f));
export const origemSelecionada = () => origemCarregada(estado.estudo.coleta.fonteSelecionadaId);
export function selecaoAtual() {
  const origem = origemSelecionada();
  return origem && estado.selecoes.get(origem.id);
}

// ---------- O que chega do C# ----------

// As seleções de leituras anteriores voltam dentro das origens do estudo e da prévia. As que a página tinha ao fechar
// (leitura que não terminou ou lista de parâmetros pedida) vêm na carga e valem sobre essas: são a última escolha.
// Quando a leitura termina, o C# as troca pela prévia.
/** @param {Selecao[]} [pedidas] */
function restaurarSelecoes(pedidas = []) {
  estado.selecoes = new Map();
  for (const lida of [...estado.estudo.coleta.fontes, ...(estado.previa?.fontes ?? []), ...pedidas.map(selecao => ({ id: selecao.fonteId, selecao }))]) {
    const fonte = origemCarregada(lida.id);
    if (fonte && lida.selecao?.fonteId === fonte.id) estado.selecoes.set(fonte.id, selecaoDaOrigem(fonte, lida.selecao));
  }
  const selecionada = origemSelecionada();
  if (selecionada && !estado.selecoes.has(selecionada.id)) estado.selecoes.set(selecionada.id, selecaoDaOrigem(selecionada));
}

/** @param {Estudo | null} documento @param {boolean} alteracoesPendentes @param {Selecao[]} [pedidas] */
function receberEstudo(documento, alteracoesPendentes, pedidas) {
  estado.estudo = documento ? completarEstudo(documento) : novoEstudo();
  estado.alterado = alteracoesPendentes === true;
  estado.calculo = null;
  estado.calculoAtual = estado.fluxosAtuais = false;
  estado.mensagem = '';
  restaurarSelecoes(pedidas);
}

/**
 * @typedef {object} Carga
 * @property {Estudo | null} estudo Nulo na primeira abertura.
 * @property {Origem[]} fontes
 * @property {Previa | null} previa
 * @property {boolean} alteracoesPendentes
 * @property {Aba | null} aba
 * @property {{ IsDarkTheme: boolean }} preferencias
 * @property {string} versao
 * @property {Selecao[] | null} [selecoes] As que a página tinha ao fechar, até uma prévia nova valer por elas.
 */

/** @param {Carga} dados */
export function receberCarga(dados) {
  estado.previa = dados.previa ? copiar(dados.previa) : null;
  estado.fontes = copiar(dados.fontes ?? []);
  if (dados.aba != null && ABAS.includes(dados.aba)) estado.aba = dados.aba;
  if (typeof dados.preferencias?.IsDarkTheme === 'boolean') estado.escuro = dados.preferencias.IsDarkTheme;
  estado.versao = dados.versao ?? '';
  receberEstudo(dados.estudo, dados.alteracoesPendentes, dados.selecoes ?? []);
  redesenharTudo();
}

/**
 * Estudo aberto de um arquivo: substitui o da página e descarta a prévia, que era de outro estudo.
 * @param {Estudo} documento
 * @param {boolean} alteracoesPendentes
 */
export function receberEstudoAberto(documento, alteracoesPendentes) {
  estado.previa = null;
  receberEstudo(documento, alteracoesPendentes);
  redesenharTudo();
}

/** @param {boolean} alteracoesPendentes O C# gravou o estudo como estava na página. */
export function estudoGravado(alteracoesPendentes) {
  estado.alterado = alteracoesPendentes === true;
}

// ---------- Mensagem, aba e tema ----------

export function avisar(texto = '') {
  estado.mensagem = texto;
  mudou(['mensagem']);
}

/** @param {Aba} aba */
export function escolherAba(aba) {
  estado.aba = ABAS.includes(aba) ? aba : ABAS[0];
  mudou(['aba']);
}

export function alternarTema() {
  estado.escuro = !estado.escuro;
  mudou(['tema']);
  return estado.escuro;
}

// ---------- Edição do estudo ----------

/**
 * @param {Caminho} caminho Parte do estudo alterada.
 * @param {(estudo: EstudoCompleto) => void} fn
 * @param {Painel | null} [de] Painel do controle que pediu a edição.
 */
export function editar(caminho, fn, de = null) {
  fn(estado.estudo);
  estudoMudou(['estudo', ...caminho], de);
}

/**
 * @param {Caminho} caminho
 * @param {string | boolean | number | null | undefined} valor
 * @param {Painel | null} [de]
 */
export function gravar(caminho, valor, de = null) {
  editar(caminho, () => {
    const objeto = /** @type {Record<string, unknown>} */ (ler(caminho.slice(0, -1)));
    objeto[caminho[caminho.length - 1]] = valor;
  }, de);
}

/** @param {string} id @param {Painel} [de] */
export function escolherOrigem(id, de) {
  estado.estudo.coleta.fonteSelecionadaId = id || null;
  const fonte = origemCarregada(id);
  if (fonte && !estado.selecoes.has(id)) estado.selecoes.set(id, selecaoDaOrigem(fonte));
  estudoMudou(['estudo', 'coleta', 'fonteSelecionadaId'], de);
}

// A seleção só segue com o pedido de leitura, mas mudá-la conta como alteração do estudo, como sempre contou.
/**
 * @param {(typeof ESCOLHAS_DA_ORIGEM)[number]['chave']} chave
 * @param {string} valor
 * @param {Painel} [de]
 */
export function escolherNaOrigem(chave, valor, de) {
  const selecao = selecaoAtual();
  if (!selecao) return;
  const definidaPor = ESCOLHAS_DA_ORIGEM.find(escolha => escolha.chave === chave)?.definidaPor;
  selecao[chave] = valor || null;
  if (definidaPor) selecao[definidaPor] = 'manual';
  estudoMudou(['selecoes'], de);
}

/**
 * @template {keyof Adocao} K
 * @param {number} indice
 * @param {K} chave
 * @param {Adocao[K]} valor
 * @param {Painel} [de]
 */
export const editarAdocao = (indice, chave, valor, de) =>
  editar(['ambientes', indice], estudo => arquitetura.editarAdocao(estudo, indice, chave, valor), de);

/**
 * Mudar uma confirmação pede nova consolidação.
 * @param {'ocorrenciasDistintasConfirmadas' | 'leituraParcialConfirmada'} chave
 * @param {boolean} valor
 * @param {Painel} [de]
 */
export const confirmarNaColeta = (chave, valor, de) => editar(['coleta', chave], estudo => {
  estudo.coleta[chave] = valor;
  arquitetura.exigirReconsolidacao(estudo, undefined, chave === 'leituraParcialConfirmada' ? arquitetura.origensDe(estudo.coleta.avisos) : undefined);
}, de);

/** @param {string} justificativa */
export const justificarLeitura = justificativa =>
  editar(['coleta', 'justificativaLeitura'], estudo => arquitetura.justificarLeitura(estudo, justificativa));

export function adicionarParcela(criterio = CRITERIO_RESIDENCIAL, descricao = 'Nova parcela') {
  editar(['populacao', 'parcelas'], estudo => {
    estudo.populacao.parcelas.push(novaParcela(`manual-${Date.now()}-${estudo.populacao.parcelas.length}`, criterio, descricao));
  });
}

/** Volta ao cálculo dos estudos antigos: a população é a das parcelas guardadas. */
export function calcularPelasParcelasGuardadas() {
  editar(['populacao', 'modo'], ({ populacao, residuos }) => {
    delete populacao.modo;
    // As parcelas guardadas são de todas as origens; a contagem que veio do modelo volta a ser a delas.
    if (residuos.unidadesEditadas === false) residuos.unidades = { ...residuos.unidadesModelo };
  });
  avisar('Cálculo pelas parcelas preservadas ativado. Dados manuais e do modelo continuam guardados.');
}

// ---------- Ações que trocam o estudo ou adotam um valor calculado ----------

/** @param {EstudoCompleto} estudo @param {string} mensagem */
function trocarEstudo(estudo, mensagem) {
  estado.estudo = estudo;
  estado.mensagem = mensagem;
  estudoMudou([]);
}

export function aplicarPreviaAtual(substituirCorrecoes = false) {
  if (!estado.previa) return;
  let estudo;
  try {
    estudo = arquitetura.aplicarPrevia(estado.estudo, estado.previa, substituirCorrecoes);
  } catch (recusa) {
    if (!(recusa instanceof arquitetura.PreviaRecusada)) throw recusa;
    avisar(recusa.message);
    return;
  }
  estado.previa = null;
  trocarEstudo(estudo, 'Prévia aplicada. Revise os valores adotados e confirme cada linha antes de consolidar.');
}

export function consolidar() {
  trocarEstudo(arquitetura.consolidarAmbientes(estado.estudo), 'Dados revisados consolidados. Confira parcelas e unidades de resíduos.');
}

export function recalcular() {
  estado.calculo = calcularEstudo(estado.estudo);
  estado.calculoAtual = estado.fluxosAtuais = true;
  mudou(['calculo']);
  avisar(estado.calculo.completo ? 'Cálculo atualizado. Confira os valores e critérios antes de emitir.'
    : 'Cálculo preliminar: resolva as pendências listadas no resumo.');
  return estado.calculo;
}

/** Adota o consumo estimado, arredondado ao litro. Só por pedido do usuário: calcular nunca adota. */
export function aplicarConsumoEstimado() {
  const { estimadoLdia } = calcularConsumo(estado.estudo);
  if (estimadoLdia == null || !Number.isFinite(estimadoLdia)) return avisar('Complete as parcelas de consumo antes de aplicar o estimado.');
  gravar(['consumo', 'adotadoLdia'], Math.round(estimadoLdia));
  avisar('Consumo estimado aplicado ao consumo adotado.');
}

/** Adota a população de resíduos: a registrada pelo responsável ou, sem ela, a das unidades residenciais. */
export function aplicarPopulacaoDeResiduos() {
  const registrada = estado.estudo.populacao.adotadaResiduos, populacao = registrada ?? populacaoDeResiduosPelasUnidades(estado.estudo);
  if (!Number.isFinite(populacao)) return avisar('Informe população ou unidades residenciais válidas antes de aplicar.');
  editar(['residuos'], estudo => {
    estudo.residuos.populacao = populacao;
    estudo.residuos.justificativaPopulacao = registrada != null ? 'População adotada explicitamente pelo responsável.'
      : JUSTIFICATIVA_PELAS_UNIDADES;
  });
  avisar('População de resíduos aplicada. Confira a justificativa e o critério.');
}

/** Se a parcela recém-criada entra no cálculo ou fica só guardada, para a mensagem de quem a criou. */
export const parcelasEntramNoCalculo = () => calculaPelasParcelas(estado.estudo);
