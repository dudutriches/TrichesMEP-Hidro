// @ts-check
// Seção Resíduos sólidos: população e unidades residenciais, coleta, uso comercial e adoção manual de contentores.
import { indicadoresResiduos, indicadoresVidro, fatoresComerciais, tiposComerciais } from './catalogo.mjs';
import { modoEscolhido, FAIXAS_DE_UNIDADE } from './documento.mjs';
import { unidadesPelaArquitetura } from './calculos.mjs';
import { nomeDaFracao, nomeDoGrupoDeResiduos } from './rotulos.mjs';
import * as loja from './loja.mjs';
import { $, el, campo, confirmacao, caixa, botao } from './dom.mjs';
import { numero, numerico, textual, booleano, escolhido } from './campos.mjs';

const { estado } = loja;
const FRACOES_COM_COLETA = /** @type {(keyof typeof indicadoresResiduos)[]} */ (Object.keys(indicadoresResiduos));
/**
 * @param {Readonly<Record<number, number>>} tabela
 * @returns {[string, string][]}
 */
const frequencias = tabela => Object.keys(tabela).map(vezes => [vezes, vezes]);
const semContagem = () => Object.fromEntries(FAIXAS_DE_UNIDADE.map(faixa => [faixa, null]));

// As quatro quantidades de unidades vêm da origem selecionada enquanto ninguém as edita nem adota uma população.
// Digitar em uma delas copia as quatro para o estudo: o que não foi determinado continua vazio, nunca zero.
/** @param {HTMLElement} host */
function desenharUnidades(host) {
  const atual = estado.estudo, pelaOrigem = unidadesPelaArquitetura(atual);
  const contagemDaOrigem = pelaOrigem.unidades && loja.origemCarregada(pelaOrigem.fonteId) ? pelaOrigem.unidades : null;
  const derivadas = pelaOrigem.adotada, determinadas = !derivadas || contagemDaOrigem !== null;
  const mostradas = derivadas ? contagemDaOrigem ?? semContagem() : atual.residuos.unidades;
  FAIXAS_DE_UNIDADE.forEach((faixa, i) => {
    const nome = `Unidades de ${i + 1} dormitório${i ? 's' : ''}`;
    const entrada = campo(host, nome, numero(mostradas[faixa], nome, valor => loja.editar(['residuos', 'unidades'], ({ residuos }) => {
      if (derivadas) residuos.unidades = { ...mostradas };
      residuos.unidades[faixa] = valor;
      residuos.unidadesEditadas = true;
    })));
    if (!derivadas || !entrada.parentElement) return;
    entrada.parentElement.classList.add('contagem-calculada');
    entrada.parentElement.append(el('small', determinadas ? 'Calculado do modelo' : 'Não determinado', 'rotulo-calculado'));
    if (!determinadas) entrada.placeholder = 'Não determinado';
  });
  if (!determinadas) host.append(el('p', 'Contagem de unidades não determinada para a origem selecionada. Revise os ambientes ou preencha manualmente as quatro quantidades; dados ausentes não são zero.', 'aviso aviso-atencao'));

  // Voltar à contagem do modelo: a da origem selecionada ou, no estudo que ainda calcula pelas parcelas, a que a consolidação guardou.
  const daOrigem = modoEscolhido(atual), contagem = daOrigem ? contagemDaOrigem : atual.residuos.unidadesModelo;
  const usar = botao('Usar contagem do modelo', () => loja.editar(['residuos', 'unidades'], ({ residuos }) => {
    residuos.unidades = { ...contagem };
    residuos.unidadesEditadas = false;
  }));
  usar.disabled = !contagem;
  host.append(el('p', contagem ? `Contagem da ${daOrigem ? 'origem selecionada' : 'arquitetura preservada'}: 1 dormitório ${contagem.u1}; 2 dormitórios ${contagem.u2}; 3 dormitórios ${contagem.u3}; 4 dormitórios ${contagem.u4}.`
    : 'A contagem da origem selecionada ainda não está disponível para adoção.', 'ajuda'), usar);
}

/** @param {loja.Painel} painel */
function desenharResiduos(painel) {
  const host = $('campos-residuos');
  host.replaceChildren();
  numerico(painel, host, 'População resíduos a transferir (pessoas, opcional)', ['populacao', 'adotadaResiduos']);
  // Adotar ou limpar a população decide se as unidades voltam a vir da origem: o painel é refeito.
  const adotada = 'População residencial adotada para resíduos (pessoas)';
  campo(host, adotada, numero(estado.estudo.residuos.populacao, adotada, valor => loja.gravar(['residuos', 'populacao'], valor)));
  textual(painel, host, 'Justificativa da população adotada', ['residuos', 'justificativaPopulacao']);
  desenharUnidades(host);
  for (const fracao of FRACOES_COM_COLETA)
    escolhido(painel, host, `Coleta ${nomeDaFracao[fracao].toLowerCase()} (vezes/semana)`, ['residuos', 'frequencias', fracao], frequencias(indicadoresResiduos[fracao]),
      { nome: `Frequência ${fracao}`, ler: Number });
  escolhido(painel, host, 'Indicador de vidro (L/pessoa)', ['residuos', 'vidroIndicador'], indicadoresVidro.map(litros => [litros, `${litros} L/pessoa`]),
    { nome: 'Indicador de vidro', ler: Number });
  booleano(painel, host, 'Região Norte da ilha', ['residuos', 'regiaoNorte']);
  booleano(painel, host, 'Coleta seletiva de vidro disponível', ['residuos', 'coletaSeletivaVidro']);
  numerico(painel, host, 'Testada do depósito (m)', ['residuos', 'testadaM']);
  numerico(painel, host, 'Altura para sacos (m)', ['residuos', 'alturaSacosM']);
}

/** @param {loja.Painel} painel */
function desenharComercial(painel) {
  const host = $('campos-comercial'), comercial = ['residuos', 'comercial'];
  host.replaceChildren();
  booleano(painel, host, 'Incluir resíduos comerciais', [...comercial, 'ativo']);
  numerico(painel, host, 'Área comercial (m²)', [...comercial, 'areaM2']);
  escolhido(painel, host, 'Atividade comercial', [...comercial, 'tipo'], tiposComerciais.map(tipo => [tipo.id, tipo.label]), { ler: Number });
  booleano(painel, host, 'Combinar contentores residenciais e comerciais por fração', [...comercial, 'combinar']);
  for (const fracao of FRACOES_COM_COLETA)
    escolhido(painel, host, `Coleta comercial ${fracao} (vezes/semana)`, [...comercial, 'frequencias', fracao], frequencias(fatoresComerciais),
      { nome: `Frequência comercial ${fracao}`, ler: Number });
  numerico(painel, host, 'Vidro comercial informado (L)', [...comercial, 'vidroL']);
}

// Os fluxos são os do último cálculo, mesmo depois de editar o estudo: o painel não some e as adoções feitas seguem
// editáveis. O que se adota aqui é gravado em `residuos.adotados`, pela chave do fluxo. Adotar não muda os fluxos, e dá
// para adotar em várias frações antes de calcular de novo; outra edição os vence, e marcar espera novo cálculo.
/** @param {loja.Painel} painel */
function desenharContentores(painel) {
  const host = $('contentores-adotados'), fluxos = estado.calculo?.residuos.fluxos ?? [], { adotados } = estado.estudo.residuos;
  host.replaceChildren(el('h3', 'Contentores · sugestão e adoção manual'));
  if (!fluxos.length) {
    host.append(el('p', 'Calcule o estudo para conferir alternativas e escolher contentores por fração.', 'ajuda'));
    return;
  }
  if (!estado.fluxosAtuais) host.append(el('p', 'O estudo mudou desde o último cálculo: calcule de novo para adotar outros contentores.', 'ajuda'));
  for (const fluxo of fluxos) {
    const { chave } = fluxo, adotado = adotados[chave], caminho = ['residuos', 'adotados', chave], grupo = el('div', undefined, 'fonte');
    grupo.append(el('strong', `${nomeDoGrupoDeResiduos[fluxo.grupo] ?? fluxo.grupo} · ${nomeDaFracao[fluxo.fracao] ?? fluxo.fracao}`));
    // Marcar começa pelo que o cálculo sugeriu; desmarcar devolve a escolha ao cálculo e sempre pode. Fração sem volume
    // ou atendida por PEV não tem contentor com tamanho para adotar.
    const tamanhoL = fluxo.adotado?.tamanhoL ?? fluxo.alternativas.find(c => c.tamanhoL)?.tamanhoL;
    const marca = confirmacao(grupo, 'Adotar contentor manualmente', caixa(Boolean(adotado), `Adoção manual ${chave}`, marcado => loja.editar(['residuos', 'adotados'], ({ residuos }) => {
      if (marcado) residuos.adotados[chave] = { tamanhoL, quantidade: fluxo.adotado?.quantidade ?? 1 };
      else delete residuos.adotados[chave];
    })));
    marca.disabled = !adotado && (!estado.fluxosAtuais || tamanhoL == null);
    if (adotado) {
      const grade = el('div', undefined, 'grade-campos');
      const capacidades = [...fluxo.alternativas, adotado].map(c => c.tamanhoL);
      const volumes = [...new Set(capacidades.filter(v => v != null).filter(Number.isFinite))];
      escolhido(painel, grade, 'Capacidade por contentor (L)', [...caminho, 'tamanhoL'], volumes.map(v => [v, `${v} L`]), { nome: `Capacidade ${chave}`, ler: Number });
      numerico(painel, grade, 'Quantidade de contentores', [...caminho, 'quantidade']);
      grupo.append(grade);
    } else grupo.append(el('p', tamanhoL == null ? 'Sem contentor a adotar: fração sem volume ou atendida por PEV.'
      : 'Usando sugestão do cálculo. As alternativas aparecem no resumo.', 'ajuda'));
    host.append(grupo);
  }
}

export function iniciarResiduos() {
  const residuos = ['estudo', 'residuos'];
  // As unidades mostradas dependem da origem escolhida, da base da população e dos ambientes revisados.
  loja.observar([['fontes'], ['estudo', 'coleta', 'fonteSelecionadaId'], ['estudo', 'ambientes'], ['estudo', 'populacao', 'modo'], ['estudo', 'populacao', 'adotadaResiduos'],
    ...['populacao', 'justificativaPopulacao', 'unidades', 'unidadesModelo', 'unidadesEditadas', 'frequencias', 'vidroIndicador', 'regiaoNorte',
      'coletaSeletivaVidro', 'testadaM', 'alturaSacosM'].map(chave => [...residuos, chave])], desenharResiduos);
  loja.observar([[...residuos, 'comercial']], desenharComercial);
  loja.observar([['calculo'], [...residuos, 'adotados']], desenharContentores);
  $('btn-aplicar-populacao').addEventListener('click', loja.aplicarPopulacaoDeResiduos);
}
