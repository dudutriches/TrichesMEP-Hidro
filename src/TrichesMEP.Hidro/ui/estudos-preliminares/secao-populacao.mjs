// @ts-check
// Seção População: a base do cálculo (modelo, manual ou parcelas guardadas), o que ela dá e as parcelas.
import { formatarNumero } from '../comum/numeros.mjs';
import { ocupacoes, CRITERIO_PERSONALIZADO } from './catalogo.mjs';
import { parcelaImportada } from './documento.mjs';
import { avisoDeOrigemUnica } from './arquitetura.mjs';
import { calcularPopulacaoEstudo, estimarPopulacaoDoModelo } from './calculos.mjs';
import { renderizarCriterios } from './criterios-consumo.mjs';
import { CAMPOS, OPCOES_DE_CRITERIO } from './rotulos.mjs';
import * as loja from './loja.mjs';
import { $, el, campo, seletor, entradaDeTexto, tabela, celula, botao } from './dom.mjs';
import { numero, numerico, coeficientes } from './campos.mjs';

/** @import { Parcela } from './documento.mjs' */
const { estado } = loja;
// O rótulo do botão btn-usar-parcelas, como está no index.html, citado nas mensagens.
const USAR_PARCELAS = '“Calcular pelas parcelas preservadas”';
/** @type {import('./dom.mjs').Opcao[]} */
const BASES = [['', 'Escolher modo…', { desabilitada: true }], ['modelo', 'Calcular a partir do modelo'], ['manual', 'Informar população manualmente']];

/** @param {loja.Painel} painel */
function desenharBase(painel) {
  const { modo } = estado.estudo.populacao, host = $('modo-populacao'), manual = $('entrada-populacao-manual');
  // Trocar a base refaz este painel e os que dependem dela (consumo e resíduos).
  const lista = seletor(modo ?? '', BASES, 'Origem da população', valor => loja.gravar(['populacao', 'modo'], valor));
  lista.id = 'origem-populacao';
  host.replaceChildren();
  campo(host, 'Origem da população', lista);
  $('aviso-modo-populacao').textContent = modo === 'manual'
    ? 'Informe pessoas e consumo por pessoa. Dados do modelo e parcelas anteriores permanecem guardados.'
    : modo === 'modelo' ? 'A população reconhecida é uma prévia. Revise os dados antes de adotar o resultado.'
      : 'Cálculo pelas parcelas preservadas. Escolha modelo ou manual para alterar a base da população.';
  manual.replaceChildren();
  manual.hidden = modo !== 'manual';
  if (modo === 'manual') {
    for (const [chave, nome] of Object.entries(CAMPOS.populacaoManual)) numerico(painel, manual, nome, ['populacao', 'manual', chave]);
  }
}

// Mostra o que a base escolhida dá agora, sem aplicar prévia nem aprovar nada. Ausência nunca aparece como zero.
function desenharResumo() {
  const { estudo, previa } = estado, host = $('resultados-populacao'), pendentes = $('pendencias-populacao');
  const peloModelo = estudo.populacao.modo === 'modelo', fonteId = estudo.coleta.fonteSelecionadaId;
  const estimativa = peloModelo ? estimarPopulacaoDoModelo(estudo, previa) : null, usada = calcularPopulacaoEstudo(estudo);
  const indisponivel = peloModelo && fonteId && !loja.origemCarregada(fonteId), origemUnica = avisoDeOrigemUnica(estudo);
  /**
   * @param {string} rotulo
   * @param {number | null} valor
   */
  const calculado = (rotulo, valor) => {
    const grupo = el('div', undefined, 'campo-calculado'), saida = el('input');
    saida.readOnly = true;
    saida.setAttribute('aria-label', rotulo);
    saida.value = Number.isFinite(valor) ? formatarNumero(valor) : 'Não determinado';
    grupo.append(el('span', 'Calculado', 'rotulo-calculado'));
    campo(grupo, rotulo, saida);
    host.append(grupo);
  };
  host.replaceChildren();
  pendentes.replaceChildren();
  if (estimativa) calculado('População reconhecida no modelo (pessoas)', indisponivel ? null : estimativa.pessoasAgua);
  calculado('População usada no cálculo (pessoas)', indisponivel ? null : usada.pessoasAgua);
  if (indisponivel) pendentes.append(el('p', 'A origem selecionada está indisponível ou descarregada. Escolha uma origem carregada e releia o modelo. Os dados anteriores permanecem guardados.', 'aviso aviso-atencao'));
  if (origemUnica) pendentes.append(el('p', origemUnica, 'aviso aviso-atencao'));
  if (estimativa) pendentes.append(el('p', `${estimativa.reconhecidos} de ${estimativa.totalAmbientes} ambientes reconhecidos. ${estimativa.parcial ? 'Prévia parcial. ' : ''}${estimativa.revisaoPendente ? 'Revisão pendente.' : ''}`, 'ajuda'));
  const { pendencias } = estimativa ?? usada;
  if (!pendencias.length) return;
  const lista = el('ul', undefined, 'pendencias-populacao');
  for (const pendencia of pendencias.slice(0, 5)) lista.append(el('li', pendencia.mensagem));
  if (pendencias.length > 5) lista.append(el('li', `Mais ${pendencias.length - 5} pendências. Confira a revisão dos dados.`));
  pendentes.append(lista);
}

/** @param {loja.Painel} painel */
function desenharParcelas(painel) {
  const host = $('parcelas'), { parcelas } = estado.estudo.populacao;
  host.replaceChildren();
  if (!parcelas.length) {
    host.append(el('p', 'Nenhuma parcela de população. Adicione uma parcela ou consolide ambientes revisados.', 'vazio'));
    return;
  }
  const corpo = tabela(host, ['Descrição / origem', 'Critério', 'Quantidade', 'Repetições', 'Ação']);
  parcelas.forEach((parcela, indice) => {
    const caminho = ['populacao', 'parcelas', indice];
    /** @type {<K extends 'descricao' | 'quantidade' | 'repeticoes' | 'perBed' | 'perCap'>(chave: K) => (valor: Parcela[K]) => void} */
    const gravar = chave => valor => loja.gravar([...caminho, chave], valor, painel);
    const linha = el('tr'), descricao = entradaDeTexto(parcela.descricao, 'Descrição da parcela', gravar('descricao'));
    descricao.className = 'descricao';
    celula(linha, descricao, el('small', parcelaImportada(parcela) ? `${parcela.origemIds.length} ambiente(s) consolidado(s)` : 'Parcela manual'));
    // O critério decide os campos da linha (base, nota, coeficientes): mudá-lo refaz a tabela.
    const criterio = celula(linha, seletor(parcela.criterio, OPCOES_DE_CRITERIO, 'Critério da parcela', valor => loja.gravar([...caminho, 'criterio'], valor)));
    const regra = ocupacoes.find(o => o.id === parcela.criterio);
    criterio.append(el('small', `${regra?.baseLabel ?? ''} · ${regra?.fonte ?? ''}`));
    if (regra?.nota) criterio.append(el('small', regra.nota));
    if (parcela.criterio === CRITERIO_PERSONALIZADO) criterio.append(...coeficientes(parcela, gravar));
    celula(linha, numero(parcela.quantidade, CAMPOS.parcela.quantidade, gravar('quantidade')));
    celula(linha, numero(parcela.repeticoes, CAMPOS.parcela.repeticoes, gravar('repeticoes')));
    celula(linha, botao('Remover', () => loja.editar(['populacao', 'parcelas'], estudo => { estudo.populacao.parcelas.splice(indice, 1); })));
    corpo.append(linha);
  });
}

/** @param {loja.Painel} painel */
function desenharPopulacaoRegistrada(painel) {
  const host = $('campos-populacao');
  host.replaceChildren();
  numerico(painel, host, CAMPOS.populacaoRegistrada.adotadaAgua, ['populacao', 'adotadaAgua']);
  host.append(el('p', 'O consumo é calculado pelas parcelas e complementos. A população de água registrada acima não altera esses cálculos.', 'ajuda'));
}

/**
 * @param {string} [criterio]
 * @param {string} [descricao]
 */
function criarParcela(criterio, descricao) {
  loja.adicionarParcela(criterio, descricao);
  $('detalhes-populacao').open = true;
}

export function iniciarPopulacao() {
  const populacao = ['estudo', 'populacao'];
  loja.observar([[...populacao, 'modo'], [...populacao, 'manual']], desenharBase);
  loja.observar([['estudo'], ['previa'], ['fontes']], desenharResumo);
  loja.observar([[...populacao, 'parcelas']], desenharParcelas);
  loja.observar([[...populacao, 'adotadaAgua']], desenharPopulacaoRegistrada);
  $('btn-parcela').addEventListener('click', () => {
    criarParcela();
    loja.avisar(loja.parcelasEntramNoCalculo() ? 'Parcela adicionada ao cálculo. Preencha quantidade e repetições.'
      : `Parcela guardada. Preencha os dados e escolha ${USAR_PARCELAS} para usá-la no cálculo.`);
  });
  $('btn-usar-parcelas').addEventListener('click', loja.calcularPelasParcelasGuardadas);
  renderizarCriterios($('criterios-consumo'), regra => {
    criarParcela(regra.id, regra.label);
    loja.avisar(`Critério ${regra.label} guardado nas parcelas. Preencha quantidade e repetições.${loja.parcelasEntramNoCalculo() ? '' : ` Escolha ${USAR_PARCELAS} para usá-lo no cálculo.`}`);
    $('populacao').scrollIntoView({ block: 'start' });
  });
}
