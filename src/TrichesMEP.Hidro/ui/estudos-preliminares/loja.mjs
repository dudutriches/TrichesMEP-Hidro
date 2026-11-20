// Estado da página e tudo o que o muda. Só este módulo escreve em `estado`; os painéis leem e declaram o que mostram
// em observar(), e são redesenhados quando aquilo muda. O resultado calculado mora aqui, ao lado do estudo, e deixa
// de valer a qualquer mudança no estudo.
import { CRITERIO_RESIDENCIAL } from './catalogo.mjs';
import { novoEstudo, completarEstudo, copiar, novaParcela, calculaPelasParcelas } from './documento.mjs';
import * as arquitetura from './arquitetura.mjs';
import { calcularEstudo, calcularConsumo, populacaoDeResiduosPelasUnidades } from './calculos.mjs';
import { carregada, selecaoDaOrigem, ESCOLHAS_DA_ORIGEM } from './origens.mjs';

export const ABAS = ['agua', 'residuos'];

export const estado = {
  estudo: novoEstudo(),
  previa: null,          // leitura do modelo ainda não aplicada
  fontes: [],            // origens que o C# oferece nesta janela
  selecoes: new Map(),   // fase, opção e parâmetro escolhidos em cada origem
  calculo: null,         // resultado do último "Calcular estudo"
  calculoAtual: false,   // o estudo não mudou desde esse cálculo
  alterado: false,       // há alteração que ainda não foi gravada
  aba: ABAS[0],
  escuro: true,
  versao: '',
  mensagem: '',
};

// ---------- Painéis ----------

const paineis = [];
const prefixo = (curto, longo) => curto.every((parte, i) => longo[i] === parte);

/**
 * Registra um painel. `mostra` lista os caminhos do estado de que o desenho depende, por exemplo
 * ['estudo', 'populacao', 'modo'] ou ['previa']; `desenhar(painel)` roda quando muda qualquer coisa nesses caminhos.
 * O painel recebido identifica, nas edições, de onde elas vieram.
 */
export function observar(mostra, desenhar) {
  paineis.push({ mostra, desenhar });
}

// `de` é o painel cujo controle fez a mudança: ele já mostra o valor novo e não é redesenhado, para o foco não se perder.
function mudou(caminho, de = null) {
  for (const painel of paineis)
    if (painel !== de && painel.mostra.some(m => prefixo(m, caminho) || prefixo(caminho, m))) painel.desenhar(painel);
}

export const redesenharTudo = () => mudou([]);

function estudoMudou(caminho, de) {
  estado.alterado = true;
  const valia = estado.calculoAtual;
  estado.calculoAtual = false;
  mudou(caminho, de);
  if (valia) mudou(['calculo', 'atual'], de);
}

// ---------- Leitura ----------

export const ler = caminho => caminho.reduce((valor, chave) => valor[chave], estado.estudo);
/** O estudo como segue para o C#. */
export const obterEstudo = () => JSON.parse(JSON.stringify(estado.estudo));
export const origemCarregada = id => estado.fontes.find(f => f.id === id && carregada(f));
export const origemSelecionada = () => origemCarregada(estado.estudo.coleta.fonteSelecionadaId);
export const selecaoAtual = () => estado.selecoes.get(origemSelecionada()?.id);

// ---------- O que chega do C# ----------

// As seleções de leituras anteriores voltam dentro das origens do estudo e da prévia.
function restaurarSelecoes() {
  estado.selecoes = new Map();
  for (const lida of [...estado.estudo.coleta.fontes, ...(estado.previa?.fontes ?? [])]) {
    const fonte = origemCarregada(lida.id);
    if (fonte && lida.selecao?.fonteId === fonte.id) estado.selecoes.set(fonte.id, selecaoDaOrigem(fonte, lida.selecao));
  }
  const selecionada = origemSelecionada();
  if (selecionada && !estado.selecoes.has(selecionada.id)) estado.selecoes.set(selecionada.id, selecaoDaOrigem(selecionada));
}

function receberEstudo(documento, alteracoesPendentes) {
  estado.estudo = documento ? completarEstudo(documento) : novoEstudo();
  estado.alterado = alteracoesPendentes === true;
  estado.calculo = null;
  estado.calculoAtual = false;
  estado.mensagem = '';
  restaurarSelecoes();
}

/** Carga da janela: o estudo em andamento (null na primeira abertura), as origens do modelo e a prévia de uma leitura. */
export function receberCarga(dados) {
  estado.previa = dados.previa ? copiar(dados.previa) : null;
  estado.fontes = copiar(dados.fontes ?? []);
  if (ABAS.includes(dados.aba)) estado.aba = dados.aba;
  if (typeof dados.preferencias?.IsDarkTheme === 'boolean') estado.escuro = dados.preferencias.IsDarkTheme;
  estado.versao = dados.versao ?? '';
  receberEstudo(dados.estudo, dados.alteracoesPendentes);
  redesenharTudo();
}

/** Estudo aberto de um arquivo: substitui o da página e descarta a prévia, que era de outro estudo. */
export function receberEstudoAberto(documento, alteracoesPendentes) {
  estado.previa = null;
  receberEstudo(documento, alteracoesPendentes);
  redesenharTudo();
}

/** O C# gravou o estudo como estava na página: nada muda na tela além de não haver mais o que gravar. */
export function estudoGravado(alteracoesPendentes) {
  estado.alterado = alteracoesPendentes === true;
}

// ---------- Mensagem, aba e tema ----------

export function avisar(texto = '') {
  estado.mensagem = texto;
  mudou(['mensagem']);
}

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

/** Aplica `fn` ao estudo. `caminho` é a parte do estudo que `fn` altera; `de`, o painel do controle que pediu. */
export function editar(caminho, fn, de = null) {
  fn(estado.estudo);
  estudoMudou(['estudo', ...caminho], de);
}

export function gravar(caminho, valor, de = null) {
  editar(caminho, () => { ler(caminho.slice(0, -1))[caminho.at(-1)] = valor; }, de);
}

export function escolherOrigem(id, de) {
  estado.estudo.coleta.fonteSelecionadaId = id || null;
  const fonte = origemCarregada(id);
  if (fonte && !estado.selecoes.has(id)) estado.selecoes.set(id, selecaoDaOrigem(fonte));
  estudoMudou(['estudo', 'coleta', 'fonteSelecionadaId'], de);
}

// A seleção só segue com o pedido de leitura, mas mudá-la conta como alteração do estudo, como sempre contou.
export function escolherNaOrigem(chave, valor, de) {
  const selecao = selecaoAtual(), { definidaPor } = ESCOLHAS_DA_ORIGEM.find(escolha => escolha.chave === chave);
  selecao[chave] = valor || null;
  if (definidaPor) selecao[definidaPor] = 'manual';
  estudoMudou(['selecoes'], de);
}

export const editarAdocao = (indice, chave, valor, de) =>
  editar(['ambientes', indice], estudo => arquitetura.editarAdocao(estudo, indice, chave, valor), de);

/** Confirmações da coleta (origens distintas, leitura parcial conferida): mudá-las pede nova consolidação. */
export const confirmarNaColeta = (chave, valor, de) => editar(['coleta', chave], estudo => {
  estudo.coleta[chave] = valor;
  arquitetura.exigirReconsolidacao(estudo);
}, de);

export const justificarLeitura = justificativa =>
  editar(['coleta', 'justificativaLeitura'], estudo => arquitetura.justificarLeitura(estudo, justificativa));

export function adicionarParcela(criterio = CRITERIO_RESIDENCIAL, descricao = 'Nova parcela') {
  editar(['populacao', 'parcelas'], estudo => {
    estudo.populacao.parcelas.push(novaParcela(`manual-${Date.now()}-${estudo.populacao.parcelas.length}`, criterio, descricao));
  });
}

/** Volta ao cálculo dos estudos antigos: a população é a das parcelas guardadas. */
export function calcularPelasParcelasGuardadas() {
  editar(['populacao', 'modo'], estudo => { delete estudo.populacao.modo; });
  avisar('Cálculo pelas parcelas preservadas ativado. Dados manuais e do modelo continuam guardados.');
}

// ---------- Ações que trocam o estudo ou adotam um valor calculado ----------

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
  estado.calculoAtual = true;
  mudou(['calculo']);
  avisar(estado.calculo.completo ? 'Cálculo atualizado. Confira os valores e critérios antes de emitir.'
    : 'Cálculo preliminar: resolva as pendências listadas no resumo.');
  return estado.calculo;
}

/** Adota o consumo estimado, arredondado ao litro. Só por pedido do usuário: calcular nunca adota. */
export function aplicarConsumoEstimado() {
  const { estimadoLdia } = calcularConsumo(estado.estudo);
  if (!Number.isFinite(estimadoLdia)) return avisar('Complete as parcelas de consumo antes de aplicar o estimado.');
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
      : 'Critério residencial por unidades de 1/2/3/4 dormitórios da referência.';
  });
  avisar('População de resíduos aplicada. Confira a justificativa e o critério.');
}

/** Se a parcela recém-criada entra no cálculo ou fica só guardada, para a mensagem de quem a criou. */
export const parcelasEntramNoCalculo = () => calculaPelasParcelas(estado.estudo);
