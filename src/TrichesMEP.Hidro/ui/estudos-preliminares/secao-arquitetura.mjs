// Seção Arquitetura e a revisão dos dados do modelo: escolha da origem, leitura, prévia, avisos e ambientes.
import { ocupacoes, CRITERIO_PERSONALIZADO, CRITERIO_RESIDENCIAL } from './catalogo.mjs';
import { mensagemDaPendencia } from './documento.mjs';
import { compararComPrevia, nomeDaLinha } from './arquitetura.mjs';
import { carregada, ESCOLHAS_DA_ORIGEM, ORIGEM_IFC, valorDaOpcao, rotuloDaOpcao } from './origens.mjs';
import { OPCOES_DE_CRITERIO } from './rotulos.mjs';
import * as loja from './loja.mjs';
import * as sessao from './sessao.mjs';
import { $, el, campo, confirmacao, seletor, caixa, entradaDeTexto, tabela, celula } from './dom.mjs';
import { numero, coeficientes } from './campos.mjs';

const { estado } = loja;
const USOS = [['', 'Classificar…'], ['dormitorio', 'Dormitório'], ['areaComum', 'Área comum'], ['loja', 'Loja complementar'], ['ocupacao', 'Outra ocupação'], ['ignorar', 'Ignorar']];
const CRITERIOS_DE_DORMITORIO = ocupacoes.filter(o => o.dorm).map(o => [o.id, o.label]);

function desenharSeletorDeOrigem(painel) {
  const atual = estado.estudo.coleta.fonteSelecionadaId ?? '';
  const opcoes = [['', 'Escolher projeto ou vínculo…'],
    ...estado.fontes.map(f => [f.id, `${f.nome}${carregada(f) ? '' : ' · Descarregado'}`, { desabilitada: !carregada(f) }])];
  // A origem escolhida antes pode ter saído do projeto: continua mostrada, mas não pode ser escolhida de novo.
  if (atual && !estado.fontes.some(f => f.id === atual)) opcoes.push([atual, 'Origem indisponível — selecione novamente', { desabilitada: true }]);
  const lista = seletor(atual, opcoes, 'Modelo de arquitetura', id => loja.escolherOrigem(id, painel));
  lista.id = 'origem-arquitetura';
  $('fontes').replaceChildren();
  campo($('fontes'), 'Modelo de arquitetura', lista);
}

function desenharOpcoesDaOrigem(painel) {
  const grade = $('opcoes-origem'), fonte = loja.origemSelecionada(), selecao = loja.selecaoAtual();
  /** @type {HTMLButtonElement} */ ($('btn-coletar')).disabled = !selecao;
  $('ajuda-leitura').textContent = selecao ? 'A leitura gera uma prévia para conferência.'
    : estado.fontes.some(carregada) ? 'Escolha o modelo de arquitetura para iniciar a leitura.'
    : 'Nenhum modelo de arquitetura está disponível para leitura.';
  grade.replaceChildren();
  if (selecao) {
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
      const opcoes = [['', 'Escolher…'], ...(fonte[lista] ?? []).map(opcao => [valorDaOpcao(opcao), rotuloDaOpcao(opcao)])];
      campo(grade, rotulo, seletor(selecao[chave], opcoes, `${rotulo} · ${fonte.nome}`, valor => loja.escolherNaOrigem(chave, valor, painel)));
    }
    if (selecao.faseDefinidaPor) grade.append(el('p', `Fase: ${selecao.faseDefinidaPor}. Confira essa seleção antes de usar a população.`, 'ajuda'));
    if (fonte.tipo === ORIGEM_IFC) grade.append(el('p', 'A fase de importação não confirma a fase real da arquitetura.', 'ajuda'));
  }
  const host = $('confirmacao-origens'), texto = 'Confirmo que estas origens representam ocorrências distintas, sem duplicar a mesma arquitetura no projeto atual e nos vínculos RVT/IFC.';
  host.replaceChildren();
  if (new Set((estado.previa?.fontes ?? estado.estudo.coleta.fontes).map(f => f.id)).size > 1)
    confirmacao(host, texto, caixa(estado.estudo.coleta.ocorrenciasDistintasConfirmadas, texto,
      valor => loja.confirmarNaColeta('ocorrenciasDistintasConfirmadas', valor, painel)));
}

function desenharPrevia() {
  const { previa } = estado;
  $('previa').hidden = !previa;
  /** @type {HTMLButtonElement} */ ($('btn-aplicar-previa')).disabled = !previa;
  if (!previa) { $('previa').textContent = ''; return; }
  const { novos, alterados, retirados } = compararComPrevia(estado.estudo, previa);
  $('previa').textContent = `Prévia: ${previa.ambientes?.length ?? 0} ambientes, ${previa.fontes?.length ?? 0} origens. ${novos} novos, ${alterados} alterados, ${retirados} retirados. Aplicar pode substituir os dados destas origens; os demais permanecem. ${(previa.pendencias ?? []).map(mensagemDaPendencia).join(' · ')}`;
}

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

function linhaDoAmbiente(painel, ambiente, indice) {
  const { adotado, lido, origem } = ambiente, nome = nomeDaLinha(ambiente), linha = el('tr');
  const revisado = caixa(adotado.revisado, `Revisado · ${nome}`, valor => loja.gravar(['ambientes', indice, 'adotado', 'revisado'], valor, painel));
  // Editar o adotado retira a confirmação da linha. Uso e critério decidem quais campos a linha tem: a tabela é refeita.
  const editar = chave => valor => { revisado.checked = false; loja.editarAdocao(indice, chave, valor, painel); };
  const reclassificar = chave => valor => loja.editarAdocao(indice, chave, valor);
  celula(linha, caixa(adotado.incluir, `Incluir ${nome}`, editar('incluir')));
  const identidade = celula(linha, el('strong', `${nome} ${lido.numero ?? ''}`),
    el('small', `${lido.nivel ?? 'Nível não informado'} · ${lido.unidade ?? 'Unidade não lida'}`),
    el('small', `Área lida: ${lido.area?.valorOriginal ?? 'não informada'} ${lido.area?.unidadeOriginal ?? ''} · ${lido.area?.natureza ?? 'natureza não definida'}`),
    el('small', `Propriedade: ${lido.area?.propriedade ?? 'não identificada'}`),
    el('small', `Origem ${origem.fonteId ?? ''} · elemento ${origem.elementoId ?? ''}`));
  if (ambiente.pendencias.length) identidade.append(el('small', ambiente.pendencias.map(mensagemDaPendencia).join(' · ')));
  const uso = celula(linha, seletor(adotado.uso, USOS, `Uso adotado · ${nome}`, reclassificar('uso')));
  if (adotado.uso === 'ocupacao' || adotado.uso === 'dormitorio')
    uso.append(seletor(adotado.criterio ?? CRITERIO_RESIDENCIAL, adotado.uso === 'dormitorio' ? CRITERIOS_DE_DORMITORIO : OPCOES_DE_CRITERIO, `Critério · ${nome}`, reclassificar('criterio')));
  if (adotado.uso === 'ocupacao') uso.append(numero(adotado.quantidade, `Quantidade · ${nome}`, editar('quantidade')));
  if (adotado.criterio === CRITERIO_PERSONALIZADO) uso.append(...coeficientes(adotado, editar, ` · ${nome}`));
  celula(linha, numero(adotado.areaM2, `Área adotada · ${nome}`, editar('areaM2')));
  celula(linha, numero(adotado.dormitorios, `Dormitórios · ${nome}`, editar('dormitorios')), entradaDeTexto(adotado.unidadeId, `Unidade · ${nome}`, editar('unidadeId')));
  celula(linha, revisado);
  return linha;
}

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
  if (!selecao) return loja.avisar('Selecione uma origem carregada para ler os ambientes.');
  if (!selecao.faseId || !selecao.opcaoId) {
    loja.avisar(`Escolha a fase e a opção de projeto de ${fonte.nome} na revisão dos dados antes da leitura.`);
    /** @type {HTMLDetailsElement} */ ($('detalhes-leitura-modelo')).open = true;
    return;
  }
  sessao.coletar(selecao);
}

export function iniciarArquitetura() {
  const coleta = ['estudo', 'coleta'], origem = [...coleta, 'fonteSelecionadaId'];
  loja.observar([['fontes'], origem], desenharSeletorDeOrigem);
  loja.observar([['fontes'], ['selecoes'], ['previa'], origem, [...coleta, 'fontes'], [...coleta, 'ocorrenciasDistintasConfirmadas']], desenharOpcoesDaOrigem);
  loja.observar([['previa'], ['estudo', 'ambientes']], desenharPrevia);
  loja.observar([[...coleta, 'avisos'], [...coleta, 'fontesDesatualizadas'], [...coleta, 'fontes'], [...coleta, 'justificativaLeitura'], [...coleta, 'leituraParcialConfirmada']], desenharAvisosDaLeitura);
  loja.observar([['estudo', 'ambientes']], desenharAmbientes);
  $('btn-coletar').addEventListener('click', lerModelo);
  $('btn-aplicar-previa').addEventListener('click', () => {
    const substituir = /** @type {HTMLInputElement} */ ($('substituir-correcoes'));
    return loja.aplicarPreviaAtual(substituir.checked);
  });
  $('btn-consolidar').addEventListener('click', loja.consolidar);
}
