// @ts-check
// Seção Arquitetura e a revisão dos dados do modelo: escolha da origem, leitura, prévia, avisos e ambientes.
import { ocupacoes, CRITERIO_PERSONALIZADO } from './catalogo.mjs';
import { mensagemDaPendencia } from './documento.mjs';
import { n } from './escrita.mjs';
import { compararComPrevia, criterioDoDormitorio, tituloDoAmbiente } from './arquitetura.mjs';
import { carregada, ESCOLHAS_DA_ORIGEM, ORIGEM_IFC, valorDaOpcao, rotuloDaOpcao } from './origens.mjs';
import { OPCOES_DE_CRITERIO, nomeDaNatureza } from './rotulos.mjs';
import * as loja from './loja.mjs';
import * as sessao from './sessao.mjs';
import { $, el, campo, confirmacao, seletor, caixa, entradaDeTexto, tabela, celula } from './dom.mjs';
import { numero, coeficientes } from './campos.mjs';

/** @import { Adocao, Ambiente } from './documento.mjs' */
/** @import { Opcao } from './dom.mjs' */

const { estado } = loja;
/** @type {[NonNullable<Adocao['uso']>, string][]} */
const USOS = [['', 'Classificar…'], ['dormitorio', 'Dormitório'], ['areaComum', 'Área comum'], ['loja', 'Loja complementar'], ['ocupacao', 'Outra ocupação'], ['ignorar', 'Ignorar']];
/** @type {Opcao} */
const ESCOLHER = ['', 'Escolher…'];
/** @type {Opcao[]} */
const CRITERIOS_DE_DORMITORIO = ocupacoes.filter(o => o.dorm).map(o => [o.id, o.label]);
/** @type {Opcao[]} */
const CRITERIOS_DE_OCUPACAO = [ESCOLHER, ...OPCOES_DE_CRITERIO];

/** @param {loja.Painel} painel */
function desenharSeletorDeOrigem(painel) {
  const atual = estado.estudo.coleta.fonteSelecionadaId ?? '';
  /** @type {Opcao[]} */
  const opcoes = [['', 'Escolher projeto ou vínculo…']];
  for (const fonte of estado.fontes) {
    const disponivel = carregada(fonte);
    opcoes.push([fonte.id, `${fonte.nome}${disponivel ? '' : ' · Descarregado'}`, { desabilitada: !disponivel }]);
  }
  // A origem escolhida antes pode ter saído do projeto: continua mostrada, mas não pode ser escolhida de novo.
  if (atual && !estado.fontes.some(f => f.id === atual)) opcoes.push([atual, 'Origem indisponível — selecione novamente', { desabilitada: true }]);
  const lista = seletor(atual, opcoes, 'Modelo de arquitetura', id => loja.escolherOrigem(id, painel));
  lista.id = 'origem-arquitetura';
  $('fontes').replaceChildren();
  campo($('fontes'), 'Modelo de arquitetura', lista);
}

/** @param {loja.Painel} painel */
function desenharOpcoesDaOrigem(painel) {
  const grade = $('opcoes-origem'), fonte = loja.origemSelecionada(), selecao = loja.selecaoAtual();
  $('btn-coletar').disabled = !selecao;
  $('ajuda-leitura').textContent = selecao ? 'A leitura gera uma prévia para conferência.'
    : estado.fontes.some(carregada) ? 'Escolha o modelo de arquitetura para iniciar a leitura.'
    : 'Nenhum modelo de arquitetura está disponível para leitura.';
  grade.replaceChildren();
  if (selecao && fonte) {
    for (const { chave, rotulo, lista } of ESCOLHAS_DA_ORIGEM) {
      // null: o C# não montou a lista ao abrir, porque ela percorre a origem inteira; só sob pedido.
      if (lista === 'parametrosUnidade' && fonte[lista] === null) {
        const listar = el('button', 'Listar parâmetros de unidade', 'botao');
        listar.type = 'button';
        listar.setAttribute('aria-label', `Listar parâmetros de unidade · ${fonte.nome}`);
        listar.addEventListener('click', () => sessao.descrever(fonte.id));
        campo(grade, rotulo, listar);
        grade.append(el('p', 'Opcional. A lista percorre todos os elementos da origem; num vínculo IFC grande pode levar alguns segundos, com a janela fechada.', 'ajuda'));
        continue;
      }
      /** @type {Opcao[]} */
      const opcoes = [['', 'Escolher…']];
      for (const opcao of fonte[lista] ?? []) opcoes.push([valorDaOpcao(opcao), rotuloDaOpcao(opcao)]);
      campo(grade, rotulo, seletor(selecao[chave], opcoes, `${rotulo} · ${fonte.nome}`, valor => loja.escolherNaOrigem(chave, valor, painel)));
    }
    if (selecao.faseDefinidaPor) grade.append(el('p', `Fase: ${selecao.faseDefinidaPor}. Confira essa seleção antes de usar a população.`, 'ajuda'));
    if (fonte.tipo === ORIGEM_IFC) grade.append(el('p', 'A fase de importação não confirma a fase real da arquitetura.', 'ajuda'));
  }
  const host = $('confirmacao-origens'), texto = 'Confirmo que estas origens representam ocorrências distintas, sem duplicar a mesma arquitetura no projeto atual e nos vínculos RVT/IFC.';
  host.replaceChildren();
  // Só a conta pelas parcelas guardadas soma as origens; com a base escolhida, ela usa uma por vez.
  if (loja.parcelasEntramNoCalculo() && new Set((estado.previa?.fontes ?? estado.estudo.coleta.fontes).map(f => f.id)).size > 1)
    confirmacao(host, texto, caixa(estado.estudo.coleta.ocorrenciasDistintasConfirmadas, texto,
      valor => loja.confirmarNaColeta('ocorrenciasDistintasConfirmadas', valor, painel)));
}

function desenharPrevia() {
  const { previa } = estado;
  $('previa').hidden = !previa;
  $('btn-aplicar-previa').disabled = !previa;
  if (!previa) { $('previa').textContent = ''; return; }
  const { novos, alterados, retirados, avisoDeConflito } = compararComPrevia(estado.estudo, previa);
  const aviso = avisoDeConflito || 'Aplicar troca as correções só dos ambientes alterados; os retirados saem, e os demais conservam as correções.';
  $('previa').textContent = `Prévia: ${previa.ambientes?.length ?? 0} ambientes, ${previa.fontes?.length ?? 0} origens. ${novos} novos, ${alterados} alterados, ${retirados} retirados. ${aviso} ${(previa.pendencias ?? []).map(mensagemDaPendencia).join(' · ')}`;
}

/** @param {loja.Painel} painel */
function desenharAvisosDaLeitura(painel) {
  const host = $('avisos-leitura'), { coleta } = estado.estudo;
  host.replaceChildren();
  if (coleta.fontesDesatualizadas.length)
    host.append(el('p', `Releia as origens ainda não atualizadas: ${coleta.fontesDesatualizadas.map(id => coleta.fontes.find(f => f.id === id)?.nome ?? id).join(', ')}.`, 'aviso aviso-atencao'));
  if (!coleta.avisos.length) return;
  const bloco = el('div', undefined, 'pendencias'), lista = el('ul');
  for (const aviso of coleta.avisos) lista.append(el('li', mensagemDaPendencia(aviso)));
  bloco.append(el('strong', 'Informações não obtidas na leitura'), lista);
  // Mudar a justificativa desfaz a conferência: o painel é redesenhado para a caixa voltar desmarcada.
  campo(bloco, 'Como os dados ausentes foram completados',
    entradaDeTexto(coleta.justificativaLeitura, 'Como os dados ausentes foram completados', loja.justificarLeitura, 'textarea'));
  const conferi = 'Completei e conferi manualmente as informações não obtidas';
  confirmacao(bloco, conferi, caixa(coleta.leituraParcialConfirmada, conferi, valor => loja.confirmarNaColeta('leituraParcialConfirmada', valor, painel)));
  bloco.append(el('p', 'Depois de completar e conferir, consolide os dados revisados novamente.', 'ajuda'));
  host.append(bloco);
}

// Sem m², só o texto que a leitura não converteu ajuda quem vai informar a área à mão; o número está em pés do Revit.
/** @param {Ambiente['lido']['area']} area */
const areaLida = area => area?.valorM2 != null ? `${n(area.valorM2)} m²`
  : typeof area?.valorOriginal === 'string' ? area.valorOriginal : 'não informada';

/**
 * @param {loja.Painel} painel
 * @param {Ambiente} ambiente
 * @param {number} indice
 */
function linhaDoAmbiente(painel, ambiente, indice) {
  const { adotado, lido, origem } = ambiente, nome = tituloDoAmbiente(ambiente), linha = el('tr');
  const revisado = caixa(adotado.revisado, `Revisado · ${nome}`, valor => loja.gravar(['ambientes', indice, 'adotado', 'revisado'], valor, painel));
  // Editar o adotado retira a confirmação da linha. Uso e critério decidem quais campos a linha tem: a tabela é refeita.
  /** @type {<K extends keyof Adocao>(chave: K) => (valor: Adocao[K]) => void} */
  const editar = chave => valor => { revisado.checked = false; loja.editarAdocao(indice, chave, valor, painel); };
  celula(linha, caixa(adotado.incluir, `Incluir ${nome}`, editar('incluir')));
  const identidade = celula(linha, el('strong', nome),
    el('small', `${lido.nivel ?? 'Nível não informado'} · ${lido.unidade ?? 'Unidade não lida'}`),
    el('small', `Área lida: ${areaLida(lido.area)} · ${nomeDaNatureza[lido.area?.natureza ?? ''] ?? 'natureza não definida'}`),
    el('small', `Propriedade: ${lido.area?.propriedade ?? 'não identificada'}`),
    el('small', `Origem ${origem.fonteId ?? ''} · elemento ${origem.elementoId ?? ''}`));
  if (ambiente.pendencias.length) identidade.append(el('small', ambiente.pendencias.map(mensagemDaPendencia).join(' · ')));
  const uso = celula(linha, seletor(adotado.uso, USOS, `Uso adotado · ${nome}`, valor => {
    const escolhido = USOS.find(([id]) => id === valor);
    if (escolhido) loja.editarAdocao(indice, 'uso', escolhido[0]);
  }));
  /** @type {(criterio: string | undefined, opcoes: Opcao[]) => HTMLSelectElement} */
  const seletorDeCriterio = (criterio, opcoes) => seletor(criterio, opcoes, `Critério · ${nome}`, valor => loja.editarAdocao(indice, 'criterio', valor || undefined));
  // Sem escolha, o dormitório mostra o critério que a conta usa. A ocupação não tem padrão, e o critério dela não serve ao
  // dormitório: nos dois, a consolidação espera a escolha.
  if (adotado.uso === 'dormitorio') {
    const criterio = criterioDoDormitorio(adotado);
    uso.append(seletorDeCriterio(criterio ?? '', criterio ? CRITERIOS_DE_DORMITORIO : [ESCOLHER, ...CRITERIOS_DE_DORMITORIO]));
  }
  if (adotado.uso === 'ocupacao') uso.append(seletorDeCriterio(adotado.criterio, CRITERIOS_DE_OCUPACAO), numero(adotado.quantidade, `Quantidade · ${nome}`, editar('quantidade')));
  if (adotado.criterio === CRITERIO_PERSONALIZADO) uso.append(...coeficientes(adotado, editar, ` · ${nome}`));
  celula(linha, numero(adotado.areaM2, `Área adotada · ${nome}`, editar('areaM2')));
  celula(linha, numero(adotado.dormitorios, `Dormitórios · ${nome}`, editar('dormitorios')), entradaDeTexto(adotado.unidadeId, `Unidade · ${nome}`, editar('unidadeId')));
  celula(linha, revisado);
  return linha;
}

/** @param {loja.Painel} painel */
function desenharAmbientes(painel) {
  const host = $('ambientes'), { ambientes } = estado.estudo;
  host.replaceChildren();
  if (!ambientes.length) {
    host.append(el('p', 'Nenhum ambiente aplicado. Leia o projeto atual e os vínculos ou preencha as parcelas manualmente.', 'vazio'));
    return;
  }
  const corpo = tabela(host, ['Incluir', 'Dado lido / origem', 'Uso adotado', 'Área adotada (m²)', 'Dormitórios / unidade', 'Confirmar revisão']);
  ambientes.forEach((ambiente, indice) => corpo.append(linhaDoAmbiente(painel, ambiente, indice)));
}

function lerModelo() {
  const fonte = loja.origemSelecionada(), selecao = loja.selecaoAtual();
  if (!selecao || !fonte) return loja.avisar('Selecione uma origem carregada para ler os ambientes.');
  if (!selecao.faseId || !selecao.opcaoId) {
    loja.avisar(`Escolha a fase e a opção de projeto de ${fonte.nome} na revisão dos dados antes da leitura.`);
    $('detalhes-leitura-modelo').open = true;
    return;
  }
  sessao.coletar(selecao);
}

export function iniciarArquitetura() {
  const coleta = ['estudo', 'coleta'], origem = [...coleta, 'fonteSelecionadaId'];
  loja.observar([['fontes'], origem], desenharSeletorDeOrigem);
  loja.observar([['fontes'], ['selecoes'], ['previa'], origem, [...coleta, 'fontes'], [...coleta, 'ocorrenciasDistintasConfirmadas'],
    ['estudo', 'populacao', 'modo']], desenharOpcoesDaOrigem);
  loja.observar([['previa'], ['estudo', 'ambientes']], desenharPrevia);
  // Quem autorizou olhava esta prévia desta origem: a próxima pede de novo.
  loja.observar([['previa'], origem], () => { $('substituir-correcoes').checked = false; });
  loja.observar([[...coleta, 'avisos'], [...coleta, 'fontesDesatualizadas'], [...coleta, 'fontes'], [...coleta, 'justificativaLeitura'], [...coleta, 'leituraParcialConfirmada']], desenharAvisosDaLeitura);
  loja.observar([['estudo', 'ambientes']], desenharAmbientes);
  $('btn-coletar').addEventListener('click', lerModelo);
  $('btn-aplicar-previa').addEventListener('click', () => loja.aplicarPreviaAtual($('substituir-correcoes').checked));
  $('btn-consolidar').addEventListener('click', loja.consolidar);
}
