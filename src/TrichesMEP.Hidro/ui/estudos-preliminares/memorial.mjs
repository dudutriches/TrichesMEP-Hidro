// @ts-check
// Memorial em papel (A4, impresso em PDF pelo C#): escreve em HTML um estudo e o resultado calculado para ele.
// Não calcula nada. O estilo é o de memorial.css; as classes mem-* e os atributos data-* fazem parte do documento.
import { avisoDeOrigemUnica, entraNoCalculo, linhaConta, origensDe, situacaoDaConsolidacao } from './arquitetura.mjs';
import { avisoDeOrigemDosResiduos, recorteDoResultado } from './calculos.mjs';
import { referencia, pessoasPorUnidade, criteriosDoDeposito } from './catalogo.mjs';
import { calculaPelasParcelas, parcelaImportada, mensagemDaPendencia, localDaAssinatura, FAIXAS_DE_UNIDADE } from './documento.mjs';
import { escapar as e, n, comUnidade, tabela, quadroDePendencias, avisoDoConsumo, avisoDaPopulacaoDeResiduos, descreverPopulacao, descreverTanque, descreverContentores, semDado, totalDe, porQueNaoAtende, escreverRecuo, quadroDoDeposito } from './escrita.mjs';
import { escreverMemoria, escreverNumero } from './memoria.mjs';
import { nomeDoFluxo, nomeDoComplemento, nomeDoReservatorio, SUGESTAO, COM_SUGESTAO } from './rotulos.mjs';

/** @import { EstudoCompleto, FonteLida, Identificacao, Unidades } from './documento.mjs' */
/** @import { ResultadoEstudo, TanqueCalculado, ContentorCalculado } from './calculos.mjs' */
/** @import { DadosDeposito } from './escrita.mjs' */
/** @import { Memoria } from './memoria.mjs' */
/** @typedef {ResultadoEstudo['reservatorios']['grupos'][number]} GrupoCalculado */

/** @param {number | null | undefined} valor Coeficiente do critério: com duas casas, 0,1333 sairia 0,13. */
const coeficiente = valor => valor == null ? n(valor) : escreverNumero(valor);
/** Os dois memoriais que se emitem: o integrado (água e resíduos) e o só de resíduos. O C# os aceita pelos mesmos nomes. */
export const MEMORIAL_INTEGRADO = 'integrado', MEMORIAL_DE_RESIDUOS = 'residuos';
/** @typedef {typeof MEMORIAL_INTEGRADO | typeof MEMORIAL_DE_RESIDUOS} Memorial */
/** Quantas alternativas de catálogo cada grupo de reservatórios mostra. */
const ALTERNATIVAS_POR_GRUPO = 3;
const SEM_DATA = 'Data não informada', CALCULO_PENDENTE = 'Cálculo pendente: confira os dados e as premissas.';
/**
 * @param {string | undefined} emissao
 * @param {Intl.DateTimeFormatOptions} partes
 */
const dataPorExtenso = (emissao, partes) => {
  if (emissao === undefined) return SEM_DATA;
  const data = new Date(emissao);
  return Number.isFinite(data.valueOf()) ? data.toLocaleDateString('pt-BR', { ...partes, timeZone: 'UTC' }) : SEM_DATA;
};
/** @param {EstudoCompleto} estudo */
const nomeDoEstudo = estudo => estudo.nome || 'Estudo sem nome';

/**
 * @param {EstudoCompleto} estudo
 * @param {ResultadoEstudo} resultado
 */
function proveniencia(estudo, resultado) {
  const { coleta } = estudo, modo = estudo.populacao.modo, porParcelas = calculaPelasParcelas(estudo);
  const fonteAtiva = modo === 'modelo' ? coleta.fonteSelecionadaId : resultado.residuos?.fonteModeloId;
  /** @param {FonteLida[]} fontes */
  const quadroDeOrigens = fontes => tabela(['Origem', 'Formato', 'Identificação da instância'], fontes.map(f => [e(f.nome), e(f.tipo), e(f.id)]));
  const ambientes = estudo.ambientes.filter(a => porParcelas || a.origem.fonteId === fonteAtiva);
  const incluidos = ambientes.filter(linhaConta), revisados = incluidos.filter(a => a.adotado.revisado);
  const temImportacao = ambientes.length > 0 || estudo.populacao.parcelas.some(parcelaImportada);
  let origem = coleta.fontes.length ? quadroDeOrigens(coleta.fontes)
    : `<p>${!temImportacao && !coleta.coletadoUtc ? 'Estudo preenchido manualmente, sem coleta de arquitetura vinculada.'
      : 'Nenhuma origem de arquitetura vinculada registrada; confira as pendências do estudo.'}</p>`;
  if (!porParcelas) {
    const ativas = coleta.fontes.filter(f => f.id === fonteAtiva);
    const historico = coleta.fontes.filter(f => f.id !== fonteAtiva);
    origem = modo === 'manual' ? '<p>População de água informada manualmente. A base de resíduos é apresentada separadamente.</p>'
      : modo === 'modelo' ? '<p>População de água: cálculo a partir da arquitetura selecionada, sujeito às pendências de revisão apresentadas.</p>'
        : '<p>Modo da população de água não reconhecido; confira as pendências.</p>';
    if (fonteAtiva) origem += `<h3>Origem ativa</h3><p>${modo === 'manual' ? 'Base das unidades residenciais de resíduos.' : 'Arquitetura selecionada para o cálculo.'}</p>`
      + (ativas.length ? quadroDeOrigens(ativas)
        : `<p>Origem ${e(fonteAtiva)} não registrada; confira as pendências.</p>`);
    else if (modo === 'modelo') origem += '<p>Origem de arquitetura não selecionada.</p>';
    if (historico.length) origem += '<h3>Histórico guardado</h3><p>Origens preservadas para consulta, fora da seleção atual.</p>'
      + quadroDeOrigens(historico);
  }
  const avisos = coleta.avisos.filter(p => entraNoCalculo(estudo, origensDe([p]))).map(p => `<li>${e(mensagemDaPendencia(p))}</li>`).join('');
  return `<p>Coleta UTC: ${e(coleta.coletadoUtc ?? 'Não realizada')}. Arquitetura revalidada: ${situacaoDaConsolidacao(estudo).revalidada ? 'Sim' : 'Não'}.${porParcelas ? `
      Origens distintas confirmadas: ${coleta.ocorrenciasDistintasConfirmadas ? 'Sim' : 'Não'}.` : ''}</p>
    ${origem}${ambientes.length ? `<p>Revisão: ${n(incluidos.length)} registros incluídos; ${n(revisados.length)} incluídos e revisados; ${n(ambientes.length - incluidos.length)} excluídos.</p>` : ''}
    ${avisos ? `<h3>Informações completadas manualmente</h3><ul>${avisos}</ul>
      <p>${e(coleta.justificativaLeitura)}. Conferência manual: ${coleta.leituraParcialConfirmada ? 'Confirmada' : 'Não confirmada'}.</p>` : ''}`;
}

/**
 * @param {EstudoCompleto} estudo
 * @param {Unidades} unidades Contagem usada no cálculo, que pode vir da origem selecionada.
 * @param {boolean} somenteResiduos
 */
function premissas(estudo, unidades, somenteResiduos) {
  const r = estudo.residuos, reserva = estudo.reservatorios;
  return `${somenteResiduos ? '' : `<p>Reserva de consumo = consumo adotado × ${comUnidade(reserva.dias, 'dias', 'autonomia não informada')}.
      Inferior = reserva × ${Number.isFinite(reserva.inferiorPercentual) ? `${n(reserva.inferiorPercentual)}%` : 'parcela não informada'}. Superior = reserva restante + RTI ${comUnidade(reserva.rtiL, 'L')}.
      Único = reserva de consumo + RTI.</p>`}
    <p>Frequências residenciais de coleta (vezes/semana): secos ${n(r.frequencias.seco)}, rejeito ${n(r.frequencias.rejeito)},
      orgânicos ${n(r.frequencias.organico)}. Indicador de vidro: ${comUnidade(r.vidroIndicador, 'L/pessoa', 'não informado')}.
      Região Norte: ${r.regiaoNorte ? 'Sim' : 'Não'}. Coleta seletiva de vidro: ${r.coletaSeletivaVidro === false ? 'Não' : 'Sim'}.</p>
    <p>Unidades residenciais adotadas: 1 dormitório ${n(unidades.u1)}; 2 dormitórios ${n(unidades.u2)};
      3 dormitórios ${n(unidades.u3)}; 4 dormitórios ${n(unidades.u4)}.
      Justificativa da população adotada: ${e(r.justificativaPopulacao || 'Critério residencial da referência, quando aplicável')}.</p>
    <p>Comercial: ${r.comercial.ativo ? 'Incluído' : 'Não incluído'}; área ${comUnidade(r.comercial.areaM2, 'm²')};
      frequências secos/rejeito/orgânicos ${n(r.comercial.frequencias.seco)}/${n(r.comercial.frequencias.rejeito)}/${n(r.comercial.frequencias.organico)} vezes/semana;
      dimensionamento ${r.comercial.combinar ? 'combinado' : 'separado'}.</p>`;
}

/**
 * @param {number} numero
 * @param {string} titulo
 * @param {string} conteudo
 */
function capitulo(numero, titulo, conteudo, classe = '') {
  return `<section class="mem-secao${classe ? ` ${classe}` : ''}"><h2 class="mem-capitulo"><span>${numero}</span>${e(titulo)}</h2>${conteudo}</section>`;
}

/**
 * @param {string} numero
 * @param {string} titulo
 * @param {string} conteudo
 */
function subsecao(numero, titulo, conteudo) {
  return `<div class="mem-bloco"><h3><span class="mem-subnumero">${numero}</span>${e(titulo)}</h3>${conteudo}</div>`;
}

/**
 * A equação, os símbolos e o cálculo são fragmentos escritos aqui. Só as legendas são escapadas.
 * @param {string} equacao
 * @param {[string, string][]} variaveis
 * @param {string} calculo
 */
function formula(equacao, variaveis, calculo) {
  return `<div class="mem-formula"><p class="mem-equacao">${equacao}</p>
    <dl class="mem-variaveis">${variaveis.map(([simbolo, descricao]) => `<div><dt>${simbolo}</dt><dd>${e(descricao)}</dd></div>`).join('')}</dl>
    <div class="mem-calculo">${calculo}</div></div>`;
}

/** @param {Memoria | null} frase */
function conta(frase) {
  return `<div class="mem-calculo"><p>${e(escreverMemoria(frase) || CALCULO_PENDENTE)}</p></div>`;
}

/**
 * @param {EstudoCompleto} estudo
 * @param {boolean} somenteResiduos
 * @param {string | undefined} emissao
 */
function capa(estudo, somenteResiduos, emissao) {
  const id = estudo.identificacao;
  /** @type {(rotulo: string, valor: string, classe?: string) => string} */
  const campo = (rotulo, valor, classe = '') => valor ? `<div class="mem-capa-campo"><div class="mem-capa-rotulo">${e(rotulo)}</div><div class="mem-capa-valor${classe ? ` ${classe}` : ''}">${e(valor)}</div></div>` : '';
  return `<div class="mem-capa">
    <svg class="mem-capa-fundo" viewBox="0 0 210 297" preserveAspectRatio="none" xmlns="http://www.w3.org/2000/svg" aria-hidden="true"><polygon points="0,0 210,0 210,50 0,78" fill="#353B6E"/><polygon points="0,78 210,50 210,297 0,297" fill="#EBEDF1"/></svg>
    <img class="mem-capa-logo" src="./memorial-assets/triches-capa.png" alt="Triches Engenharia">
    <div class="mem-capa-titulo"><p>Memorial de cálculo</p><h1>${somenteResiduos
      ? 'Gerenciamento de<br><span>Resíduos Sólidos</span>' : 'Estudos Preliminares<br><span>Hidrossanitários</span>'}</h1></div>
    <div class="mem-capa-dados">${campo('Empreendimento', id.obra || nomeDoEstudo(estudo), 'mem-capa-empreendimento')}
      ${campo('Localização', id.endereco)}${campo('Cliente', id.cliente)}${campo('Responsável técnico', id.responsavel)}
      ${campo('Registro profissional', id.registro)}${campo('Data', dataPorExtenso(emissao, { month: 'long', year: 'numeric' }))}${campo('Revisão', id.revisao || 'Não informada')}</div>
    </div>`;
}

/**
 * @param {EstudoCompleto} estudo
 * @param {ResultadoEstudo} resultado
 * @param {number} numero
 */
function populacaoDocumento(estudo, resultado, numero) {
  const parcelas = resultado.populacao.parcelas ?? [], origemUnica = avisoDeOrigemUnica(estudo);
  const linhas = parcelas.map(p => [e(p.descricao || 'Parcela sem descrição'),
    `${e(p.criterioAdotado.nome)}<br>${n(p.quantidade)} × ${n(p.repeticoes)} repetições × ${coeficiente(p.perBed)}`,
    descreverPopulacao(p), comUnidade(p.consumoLdia, 'L/dia', 'Não informado')]);
  return subsecao(`${numero}.1`, 'Parcelas e critérios de ocupação',
    (origemUnica ? `<p>${e(origemUnica)}</p>` : '') + formula('P<sub>i</sub> = q<sub>i</sub> × r<sub>i</sub> × k<sub>i</sub>', [
      ['P<sub>i</sub>', 'população da parcela, em pessoas ou no que o critério conta, como refeições e veículos'], ['q<sub>i</sub>', 'quantidade informada na base do critério escolhido'],
      ['r<sub>i</sub>', 'número de repetições da parcela'], ['k<sub>i</sub>', 'população por unidade da base do critério'],
    ], `<p>População das parcelas = <strong>${comUnidade(resultado.populacao.pessoasAgua, 'pessoas')}</strong>.</p>`)
    + tabela(['Parcela', 'Critério / quantidade', 'População', 'Consumo'], linhas)
    + parcelas.map(p => `<p class="mem-parcela">${e(p.descricao || 'Parcela sem descrição')}</p>${conta(p.memoria)}`).join(''));
}

/**
 * @param {ResultadoEstudo} resultado
 * @param {number} numero
 */
function consumoDocumento(resultado, numero) {
  const consumo = resultado.consumo, aviso = avisoDoConsumo(consumo);
  return subsecao(`${numero}.1`, 'Estimativa de consumo diário',
    formula('C<sub>d</sub> = Σ C<sub>i</sub>', [['C<sub>d</sub>', 'consumo diário estimado do empreendimento, em L/dia'],
      ['C<sub>i</sub>', 'consumo de cada parcela e complemento, em L/dia']],
    `<p>Consumo estimado = <strong>${comUnidade(consumo.estimadoLdia, 'L/dia', 'não informado')}</strong>.</p><p>População de água, incluindo complementos = <strong>${comUnidade(consumo.pessoasAgua, 'pessoas')}</strong>.</p>`))
    + subsecao(`${numero}.2`, 'Complementos de consumo',
      consumo.complementos.map(p => `<p class="mem-parcela">${e(nomeDoComplemento[p.id] ?? p.id)}</p>${conta(p.memoria)}`).join(''))
    + subsecao(`${numero}.3`, 'Consumo adotado para os reservatórios',
      `<div class="mem-calculo"><p>C<sub>adotado</sub> = <strong>${comUnidade(consumo.adotadoLdia, 'L/dia', 'não informado')}</strong>.</p>${aviso ? `<p><strong>${e(aviso)}.</strong></p>` : ''}</div>
      <p>O consumo adotado é informado ou aplicado explicitamente pelo responsável. A estimativa não substitui esse valor automaticamente.</p>`);
}

/**
 * @param {ResultadoEstudo} resultado
 * @param {number} numero
 */
function reservatoriosDocumento(resultado, numero) {
  const r = resultado.reservatorios;
  /** @param {string} linhas As contas da reserva, que só existem com todos os dados dela. */
  const contas = linhas => r.consumoL === null ? `<p>${CALCULO_PENDENTE}</p>` : linhas;
  /** @param {GrupoCalculado} g */
  const nomeDe = g => nomeDoReservatorio[g.id] ?? g.id;
  /** @type {(g: GrupoCalculado, c: TanqueCalculado, titulo: string, adotada?: boolean) => string} */
  const card = (g, c, titulo, adotada = false) => `<article class="mem-reservatorio-card${adotada ? ' mem-adotada' : ''}">
    <h4>${e(titulo)} · ${e(nomeDe(g))}</h4><p class="mem-valor">${descreverTanque(c)}</p>
    <p>Volume útil desta configuração: <strong>${comUnidade(totalDe([c], c.totalL), 'L', 'não informado')}</strong>${adotada ? '.' : ` · Sobra / déficit: <strong>${n(c.sobraL)} L</strong>.`}</p></article>`;
  const adotadas = r.grupos.map(g => `<div class="mem-adocao-grupo"><h4>${e(nomeDe(g))} — necessário ${n(g.necessarioL)} L</h4>
    <div class="mem-card-grid">${g.adotados.map(c => card(g, c, g.sugerido ? SUGESTAO : 'Configuração adotada', true)).join('')}</div>
    <div class="mem-calculo"><p>Conjunto ${e(nomeDe(g).toLowerCase())}: necessário ${n(g.necessarioL)} L;
    ${g.sugerido ? 'sugerido' : 'adotado'} <strong>${comUnidade(totalDe(g.adotados, g.adotadoL), 'L úteis', 'não informado')}</strong>; sobra / déficit <strong>${comUnidade(totalDe(g.adotados, g.sobraL), 'L')}</strong>.
    ${g.atende ? 'Capacidade suficiente para o volume calculado' : porQueNaoAtende(g.adotados, g.sobraL)}.</p></div></div>`).join('') || '<p>Dados de reservação pendentes.</p>';
  const alternativas = r.grupos.map(g => {
    const todas = g.configuracoes, marcas = [...new Set(todas.map(c => c.marca))];
    const primeiras = marcas.map(marca => todas.find(c => c.marca === marca)).filter(c => c !== undefined);
    const exibidas = [...new Set([...primeiras, ...todas])].slice(0, ALTERNATIVAS_POR_GRUPO);
    return `<div class="mem-alternativas-grupo"><h4>${e(nomeDe(g))}</h4><p class="mem-nota">${n(exibidas.length)} de ${n(todas.length)} alternativas de catálogo.
      Uma por marca primeiro, na ordem do catálogo; seleção de apresentação, sem alterar a ${g.sugerido ? 'sugestão' : 'adoção'}.
      ${todas.length > exibidas.length ? 'Demais opções disponíveis na tela e nos dados do estudo.' : 'Todas as opções disponíveis estão apresentadas.'}</p>
      <div class="mem-card-grid">${exibidas.map((c, i) => `${i ? '<p class="mem-alternativa-ou">OU</p>' : ''}${card(g, c, `Alternativa ${i + 1}`)}`).join('')}</div></div>`;
  }).join('') || '<p>Não há alternativas calculadas.</p>';
  return subsecao(`${numero}.1`, 'Reserva de consumo',
    formula('V<sub>c</sub> = C<sub>adotado</sub> × d', [['V<sub>c</sub>', 'reserva de consumo, em L'],
      ['C<sub>adotado</sub>', 'consumo diário adotado, em L/dia'], ['d', 'autonomia informada, em dias']],
    contas(`<p>V<sub>c</sub> = ${n(resultado.consumo.adotadoLdia)} L/dia × ${n(r.dias)} dias = <strong>${n(r.consumoL)} L</strong>.</p>`)))
    + subsecao(`${numero}.2`, 'Divisão inferior / superior e reserva técnica informada',
      formula('V<sub>inf</sub> = V<sub>c</sub> × p / 100<br>V<sub>sup</sub> = V<sub>c</sub> × (1 − p / 100) + RTI<br>V<sub>único</sub> = V<sub>c</sub> + RTI',
      [['p', 'percentual adotado para a reserva inferior'], ['RTI', 'volume de reserva técnica informado, em L']],
      contas(`<p>Inferior = ${n(r.inferiorPercentual)}% × ${n(r.consumoL)} = <strong>${n(r.inferiorL)} L</strong>.</p>
      <p>Superior = ${n(r.superiorPercentual)}% × ${n(r.consumoL)} + ${n(r.rtiL)} = <strong>${n(r.superiorL)} L</strong>.</p>
      <p>Reservatório único = ${n(r.consumoL)} + ${n(r.rtiL)} = <strong>${n(r.unicoL)} L</strong>.</p>`))
      + '<p>O volume de RTI é uma premissa informada neste estudo; seu dimensionamento não é realizado por este memorial.</p>')
    + subsecao(`${numero}.3`, `Volumes necessários e configuração${r.grupos.some(g => g.sugerido) ? '' : ' adotada'}`,
      adotadas)
    + subsecao(`${numero}.4`, 'Alternativas de catálogo', alternativas);
}

/** @param {DadosDeposito} deposito */
function croquiDocumento(deposito) {
  const fileiras = deposito.layout?.fileiras ?? [], { folgaLateralCm, folgaEntreFileirasCm } = criteriosDoDeposito;
  const { larguraM = 0, profundidadeM = 0, profundidadeFileirasM, manobraM } = deposito;
  if (!fileiras.length || !(larguraM > 0) || !(profundidadeM > 0) || profundidadeFileirasM == null || manobraM == null)
    return '<p>Defina população, contentores e testada para organizar o depósito.</p>';
  const largura = larguraM * 100, profundidade = profundidadeM * 100;
  const profFileiras = profundidadeFileirasM * 100, manobra = manobraM * 100;
  const k = Math.min(300 / largura, 190 / profundidade), x0 = 86;
  const W = largura * k, H = profundidade * k, Hc = profFileiras * k;
  /** @param {number} valor */
  const rotulo = valor => `${n(valor)} cm`;
  // Rótulo que não cabe no trecho sai para fora, no prolongamento da linha de cota (NBR 10126); 6 por caractere cobre o negrito 10 com folga.
  /** @type {(trecho: number, valor: number) => number} */
  const avanco = (trecho, valor) => trecho >= rotulo(valor).length * 6 + 4 ? 0 : (trecho < 14 ? 8 : 3) + rotulo(valor).length * 6;
  const y0 = Math.max(36, 2 + avanco(Hc, profFileiras));
  // O nome da faixa de manobra (corpo 9, com o Ç) pede 13 de faixa. Na faixa fina, ele sai para baixo do depósito, com linha de chamada
  // terminada em ponto dentro da faixa (NBR 10126), e a legenda e os detalhes dos contentores descem uma linha para lhe dar lugar.
  const Hm = manobra * k, nomeCabe = Hm >= 13, yAbaixo = y0 + H + (nomeCabe ? 0 : 14);
  const usados = [...new Map(fileiras.flat().map(c => [c.tamanhoL, c])).values()];
  const cw = Math.max(x0 + W + 18, 430), ch = yAbaixo + 28 + Math.max(70, usados.length * 14);
  /** @param {number} valor */
  const v = valor => Number(valor.toFixed(3));
  /** @type {(x1: number, y1: number, x2: number, y2: number, extra?: string) => string} */
  const linha = (x1, y1, x2, y2, extra = '') => `<line x1="${v(x1)}" y1="${v(y1)}" x2="${v(x2)}" y2="${v(y2)}" stroke="#189048" stroke-width="0.8" ${extra}/>`;
  /** @type {(x: number, y: number, valor: string, extra?: string) => string} */
  const texto = (x, y, valor, extra = '') => `<text x="${v(x)}" y="${v(y)}" fill="#5F7A90" ${extra}>${e(valor)}</text>`;
  /** @type {(x: number, y: number, dx: number, dy: number) => string} */
  const seta = (x, y, dx, dy) => `<path d="M ${v(x)} ${v(y)} l ${v(dx * 6 - dy * 3)} ${v(dy * 6 + dx * 3)} l ${v(dy * 6)} ${v(-dx * 6)} Z" fill="#189048"/>`;
  /** @type {(x: number, y: number, w: number, h: number, classe?: string) => string} */
  const contentor = (x, y, w, h, classe = '') => {
    const m = Math.min(w, h), p = m * 0.14;
    return `<g${classe ? ` class="${classe}"` : ''}><rect x="${v(x)}" y="${v(y)}" width="${v(w)}" height="${v(h)}" rx="${v(m * 0.1)}" fill="#EAF6EE" stroke="#189048" stroke-width="1.2"/>
      <rect x="${v(x + p)}" y="${v(y + p)}" width="${v(w - 2 * p)}" height="${v(h - 2 * p)}" rx="${v(m * 0.07)}" fill="none" stroke="#189048" stroke-width="0.6"/>
      ${linha(x + p, y + p, x + w / 2, y + h * 0.6)}${linha(x + w - p, y + p, x + w / 2, y + h * 0.6)}
      ${linha(x + w * 0.35, y + h * 0.6, x + w * 0.65, y + h * 0.6)}</g>`;
  };
  // shortcut: com a faixa abaixo de 5 no desenho (mais de ~45 a ~64 m de largura, conforme a manobra), o ponto não cabe e a chamada fica sem ele.
  const yFaixa = y0 + Hc + Hm / 2, xNome = x0 + W / 2;
  const nomeDaFaixa = texto(xNome, nomeCabe ? yFaixa + 3 : y0 + H + 12, 'ESPAÇO DE MANOBRA', 'font-size="9" font-weight="700"')
    + (nomeCabe ? '' : linha(xNome, yFaixa, xNome, y0 + H + 4) + (Hm >= 5 ? `<circle cx="${v(xNome)}" cy="${v(yFaixa)}" r="1.5" fill="#189048"/>` : ''));
  let svg = `<svg class="mem-croqui-svg" viewBox="0 0 ${v(cw)} ${v(ch)}" xmlns="http://www.w3.org/2000/svg" role="img" aria-label="Planta esquemática dimensionada do depósito" font-family="Hanken Grotesk,sans-serif" font-size="10" text-anchor="middle" data-largura-cm="${largura}" data-profundidade-cm="${profundidade}">
    <title>Depósito calculado — planta esquemática, medidas em centímetros</title>
    <rect x="${x0}" y="${y0}" width="${v(W)}" height="${v(H)}" fill="#fff" stroke="#5F7A90" stroke-width="1.5"/>
    ${linha(x0, y0 + Hc, x0 + W, y0 + Hc, 'stroke-dasharray="5 4"')}
    ${nomeDaFaixa}`;
  let y = y0;
  for (const fileira of fileiras) {
    let x = x0;
    for (const c of fileira) {
      const w = c.larguraCm * k, h = c.profundidadeCm * k;
      svg += contentor(x, y, w, h, 'mem-croqui-contentor');
      if (w > 30 && h > 22) svg += texto(x + w / 2, y + h * 0.32, n(c.tamanhoL), 'font-size="8"');
      x += (c.larguraCm + folgaLateralCm) * k;
    }
    y += (Math.max(...fileira.map(c => c.profundidadeCm)) + folgaEntreFileirasCm) * k;
  }
  svg += linha(x0, 18, x0 + W, 18) + seta(x0, 18, 1, 0) + seta(x0 + W, 18, -1, 0)
    + linha(x0, 12, x0, y0 - 3) + linha(x0 + W, 12, x0 + W, y0 - 3)
    + texto(x0 + W / 2, 11, `${n(largura)} cm`, 'font-weight="700"');
  /** @type {(x: number, ya: number, yb: number, valor: number, lado: number, setas?: [boolean, boolean]) => string} */
  const cota = (x, ya, yb, valor, lado, [setaA, setaB] = [true, true]) => {
    const curta = yb - ya < 14, fora = avanco(yb - ya, valor), meio = rotulo(valor).length * 3;
    const yt = !fora ? (ya + yb) / 2 : lado < 0 ? ya - fora + meio : yb + fora - meio;
    return linha(x, ya - Math.max(curta ? 6 : 0, lado < 0 ? fora : 0), x, yb + Math.max(curta ? 6 : 0, lado > 0 ? fora : 0))
      + (setaA ? seta(x, ya, 0, curta ? -1 : 1) : '') + (setaB ? seta(x, yb, 0, curta ? 1 : -1) : '')
      + texto(x - 6, yt, rotulo(valor), `font-weight="700" transform="rotate(-90 ${v(x - 6)} ${v(yt)})"`);
  };
  // Dois trechos curtos em cadeia: a emenda leva ponto no lugar das setas (NBR 10126), que de fora entrariam no trecho vizinho.
  // shortcut: com a manobra abaixo de 1,5 no desenho (mais de ~150 m de largura), o ponto encosta nas setas; nessa escala o desenho já não se lê.
  const emenda = Hc < 14 && H - Hc < 14;
  svg += cota(x0 - 20, y0, y0 + Hc, profFileiras, -1, [true, !emenda]) + cota(x0 - 20, y0 + Hc, y0 + H, manobra, 1, [!emenda, true])
    + (emenda ? `<circle cx="${v(x0 - 20)}" cy="${v(y0 + Hc)}" r="1.5" fill="#189048"/>` : '')
    + cota(x0 - 48, y0, y0 + H, profundidade, 1);
  for (const yc of [y0, y0 + Hc, y0 + H]) svg += linha(x0 - 53, yc, x0 + 2, yc, 'opacity="0.4"');
  usados.forEach((c, i) => {
    const quantidade = fileiras.flat().filter(item => item.tamanhoL === c.tamanhoL).length;
    svg += texto(x0, yAbaixo + 24 + i * 14, `${n(c.tamanhoL)} L × ${n(quantidade)} un.`, 'text-anchor="start" font-size="9" font-weight="700"');
  });
  const kd = Math.min(0.45, (cw - x0 - 168 - 26 * (usados.length - 1)) / usados.reduce((s, c) => s + c.larguraCm, 0));
  let dx = x0 + 160;
  for (const c of usados) {
    const w = c.larguraCm * kd, h = c.profundidadeCm * kd, dy = yAbaixo + 24;
    svg += contentor(dx, dy, w, h) + texto(dx + w / 2, dy - 5, `${n(c.larguraCm)} cm`, 'font-size="8"')
      + texto(dx + w / 2, dy + h + 13, `${n(c.tamanhoL)} L`, 'font-size="8"')
      + texto(dx - 5, dy + h / 2, `${n(c.profundidadeCm)} cm`, `font-size="8" transform="rotate(-90 ${v(dx - 5)} ${v(dy + h / 2)})"`);
    dx += w + 26;
  }
  return `${svg}${texto(cw / 2, ch - 3, 'PLANTA ESQUEMÁTICA DO DEPÓSITO · medidas em centímetros', 'font-size="8"')}</svg>`;
}

/**
 * @param {EstudoCompleto} estudo
 * @param {ResultadoEstudo} resultado
 * @param {Unidades} unidades
 * @param {number} numero
 */
function residuosDocumento(estudo, resultado, unidades, numero) {
  const r = resultado.residuos, fluxos = r.fluxos ?? [], comSugestao = fluxos.some(f => f.sugerido), origemUnica = avisoDeOrigemDosResiduos(estudo), aviso = avisoDaPopulacaoDeResiduos(r);
  /** @type {DadosDeposito} */
  const deposito = r.deposito ?? {};
  const cores = { rejeito: '#9aa3ab', seco: '#5b9bd5', vidro: '#4caf72', organico: '#a9744f' };
  /** @type {(a: ContentorCalculado, b: ContentorCalculado | null) => boolean} */
  const mesmaConfiguracao = (a, b) => a?.pev === b?.pev && a?.tamanhoL === b?.tamanhoL && a?.quantidade === b?.quantidade;
  const cards = fluxos.map(f => {
    const adotado = f.adotado, alternativas = f.alternativas.filter(c => !mesmaConfiguracao(c, adotado));
    // No fluxo combinado, as parcelas residencial e comercial vêm antes da soma.
    const memorias = [...(r.combinado ? r.grupos.map(g => g.memorias[f.fracao]) : []), f.memoria].filter(Boolean).map(escreverMemoria);
    return `<article class="mem-fracao-card${adotado?.pev ? ' mem-pev' : ''}" data-fracao="${e(f.fracao)}">
      <h4><span class="mem-fracao-marcador" style="background:${cores[f.fracao] ?? '#189048'}"></span>${e(nomeDoFluxo(f))}</h4>
      <p class="mem-valor">${n(f.volumeL)} <small>L</small></p>
      <div class="mem-fracao-memoria">${[...new Set(memorias)].map(m => `<p>${e(m)}</p>`).join('')}</div>
      ${adotado?.pev ? '<p><strong>PEV — Ponto de Entrega Voluntária</strong>. Fluxo de vidro sem contentor no depósito.</p>'
        : adotado ? `<p>${f.sugerido ? `${SUGESTAO}:` : 'Adotar'} <strong>${descreverContentores(adotado)}</strong> = <strong>${comUnidade(totalDe([adotado], adotado.totalL), 'L', 'não informado')}</strong>.
          Sobra / déficit: <strong>${comUnidade(totalDe([adotado], adotado.sobraL), 'L')}</strong>.</p>`
          : `<p>${f.volumeL === 0 ? 'Volume nulo: nenhum contentor necessário.' : 'Contentores não adotados; conferir pendências.'}</p>`}
      ${alternativas.length ? `<div class="mem-fracao-alternativas">Alternativas: ${alternativas.map(c => `${descreverContentores(c)} · total ${n(c.totalL)} L · sobra ${n(c.sobraL)} L`).join('<br>')}</div>` : ''}
      ${adotado?.dimensoes ? `<p class="mem-nota">Dimensões L × P × A: ${n(adotado.dimensoes.larguraCm)} × ${n(adotado.dimensoes.profundidadeCm)} × ${n(adotado.dimensoes.alturaCm)} cm.</p>` : ''}</article>`;
  }).join('');
  const tamanhos = Object.entries(r.totais?.porTamanho ?? {}).filter(([, q]) => q > 0).map(([t, q]) => `${n(q)} × ${n(Number(t))} L`).join(' · ');
  const dormitorios = FAIXAS_DE_UNIDADE.map((_, i) => i + 1);
  return subsecao(`${numero}.1`, 'População residencial e critério de geração',
    (origemUnica ? `<p>${e(origemUnica)}</p>` : '') + formula(`P<sub>unidades</sub> = ${dormitorios.map(d => `${pessoasPorUnidade(d)}U<sub>${d}</sub>`).join(' + ')}`,
      [['U<sub>1</sub> … U<sub>4</sub>', 'unidades residenciais adotadas de 1, 2, 3 e 4 dormitórios'], ['P<sub>unidades</sub>', 'população obtida pelo critério residencial da referência']],
      `<p>P<sub>unidades</sub> = ${FAIXAS_DE_UNIDADE.map((faixa, i) => `${pessoasPorUnidade(i + 1)} × ${n(unidades[faixa])}`).join(' + ')} = <strong>${comUnidade(r.populacaoUnidades, 'pessoas')}</strong>.</p>
      <p>População de resíduos adotada = <strong>${comUnidade(r.populacao, 'pessoas')}</strong>.</p>${aviso ? `<p><strong>${e(aviso)}.</strong></p>` : ''}`))
    + subsecao(`${numero}.2`, `Volumes de dimensionamento e contentores${comSugestao ? '' : ' adotados'}`,
      formula('V<sub>f</sub> = P × i<sub>f</sub>', [['V<sub>f</sub>', 'volume residencial de dimensionamento da fração, em L'],
        ['P', 'população residencial adotada para resíduos, em pessoas'], ['i<sub>f</sub>', 'indicador da fração e frequência adotadas, em L/pessoa']],
      '<p>Substituição dos valores e dimensionamento apresentados uma vez por fração nos quadros abaixo.</p>')
      + ((r.grupos ?? []).some(g => g.id === 'comercial') ? formula('V<sub>comercial</sub> = n × A × f × K',
        [['n', 'coeficiente da atividade comercial'], ['A', 'área comercial adotada, em m²'], ['f', 'fator da frequência de coleta'], ['K', 'indicador da fração comercial']],
        '<p>Parcelas comerciais e eventual soma com a geração residencial nos respectivos quadros de fração.</p>') : '')
      + `<div class="mem-card-grid">${cards || '<p>Dados de resíduos pendentes; confira as premissas.</p>'}</div>
        <div class="mem-total-fracao"><p><strong>Total de contentores: ${r.totais ? `${n(r.totais.quantidade)} unidades · ${n(r.totais.capacidadeL)} L úteis` : 'não informado'}.</strong>${tamanhos ? `<br>${tamanhos}.` : ''}${comSugestao ? `<br>${COM_SUGESTAO}.` : ''}</p>
        <p>Área de piso (base dos contentores): ${comUnidade(r.totais?.areaPisoM2, 'm²')}.${r.totais?.pev ? `<br>PEV de vidro: ${n(r.totais.pev)} fluxo${r.totais.pev === 1 ? '' : 's'}, contabilizado separadamente; sem área de piso no depósito.` : ''}</p></div>`)
    + subsecao(`${numero}.3`, 'Depósito e área de armazenamento',
      quadroDoDeposito(deposito)
      + `<p>Manobra: ${comUnidade(deposito.manobraM, 'm')}. Recuo para caminhão: ${e(escreverRecuo(deposito))}. Área de piso corresponde à base dos contentores; a área do depósito inclui a organização calculada.</p>
      <div class="mem-croqui">${croquiDocumento(deposito)}</div><p class="mem-nota">Croqui em escala esquemática, com cotas do arranjo calculado; conferir a implantação arquitetônica.</p>`);
}

/**
 * @param {ResultadoEstudo} resultado
 * @param {boolean} somenteResiduos
 * @param {boolean} completo Situação do próprio memorial: no de resíduos, só a dos resíduos.
 */
function resumoDocumento(resultado, somenteResiduos, completo) {
  const r = resultado.residuos, comSugestao = (r.fluxos ?? []).some(f => f.sugerido);
  /** @type {DadosDeposito} */
  const d = r.deposito ?? {};
  const contentores = r.totais ? `${n(r.totais.quantidade)} unidades · ${n(r.totais.capacidadeL)} L` : 'Não informado';
  const situacao = `<p class="mem-situacao${completo ? ' mem-situacao-ok' : ''}">${completo
    ? 'Cálculo atualizado — confira critérios e premissas' : 'PRELIMINAR — existem pendências ou capacidade insuficiente'}</p>`;
  if (somenteResiduos) {
    // Rótulo curto: a frase inteira, que está nos quadros por fração, aumentaria a tabela e jogaria as assinaturas para outra página.
    // A coluna "Critério" dos fluxos já é HTML (a descrição dos contentores); as demais células são texto.
    /** @type {(rotulo: string, valor: string, criterio: string, estado: string) => string[]} */
    const texto = (rotulo, valor, criterio, estado) => [e(rotulo), `<strong>${e(valor)}</strong>`, e(criterio), e(estado)];
    const linhas = [
      texto('População de resíduos', comUnidade(r.populacao, 'pessoas', 'Não informada'), 'População residencial adotada no estudo', r.foraDasUnidades ? `${r.foraDasUnidades === 'acima' ? 'Acima' : 'Abaixo'} da calculada pelas unidades` : Number.isFinite(r.populacao) ? 'Valor de cálculo' : 'Dados pendentes'),
      ...(r.fluxos ?? []).map(f => [e(nomeDoFluxo(f)), `<strong>${e(`${n(f.volumeL)} L`)}</strong>`,
        f.adotado?.pev ? 'Encaminhamento a PEV de vidro' : `${f.sugerido ? 'Sugerido: ' : ''}${descreverContentores(f.adotado).replace(/<br>/g, ' ')}${semDado([f.adotado]) ? '' : `; capacidade ${n(f.adotado?.totalL)} L`}`,
        e(f.adotado?.pev ? 'Destinação a confirmar' : f.volumeL === 0 ? 'Sem geração nesta parcela'
          : f.adotado?.totalL != null && f.adotado.totalL >= f.volumeL ? 'Capacidade suficiente para o volume calculado' : porQueNaoAtende([f.adotado], f.adotado?.sobraL))]),
      texto('Contentores', contentores, `${comSugestao ? 'Inclui sugestão do cálculo' : 'Soma das adoções'}; PEV contabilizado separadamente`, r.ok ? 'Totais calculados' : 'Existem pendências de resíduos'),
      texto('Área de piso', comUnidade(r.totais?.areaPisoM2, 'm²', 'Não informada'), 'Soma das bases dos contentores', 'Não inclui circulação'),
      texto('Área do depósito', comUnidade(d.areaM2, 'm²', 'Não informada'), d.larguraM == null ? 'Fileiras + manobra' : `${n(d.larguraM)} m × ${n(d.profundidadeM)} m; fileiras + manobra`,
        d.limitouProfundidade ? `Profundidade excede ${n(criteriosDoDeposito.profundidadeMaximaCm / 100)} m da referência` : 'Conferência de implantação pendente'),
      texto('Recuo para caminhão', escreverRecuo(d),
        `Limiar de referência: volume de dimensionamento acima de ${n(criteriosDoDeposito.volumeComRecuoL)} L`, 'Conferir acesso e implantação'),
    ];
    return situacao + tabela(['Grandeza', 'Valor', 'Critério', 'Situação'], linhas, 'mem-resumo-tabela');
  }
  const aviso = avisoDoConsumo(resultado.consumo), avisoDosResiduos = avisoDaPopulacaoDeResiduos(r);
  const linhas = [
    ['População de água', comUnidade(resultado.consumo.pessoasAgua, 'pessoas', 'Não informada'), 'Parcelas e complementos do estudo'],
    ['Consumo estimado', comUnidade(resultado.consumo.estimadoLdia, 'L/dia', 'Não informado'), 'Estimativa pelos critérios adotados'],
    ['Consumo adotado', comUnidade(resultado.consumo.adotadoLdia, 'L/dia', 'Não informado'), `Valor aplicado explicitamente pelo responsável${aviso ? `. ${aviso}` : ''}`],
    ...resultado.reservatorios.grupos.map(g => [`Reservatório ${nomeDoReservatorio[g.id].toLowerCase()}`, comUnidade(totalDe(g.adotados, g.adotadoL), 'L úteis', 'Não informado'),
      `Necessário ${n(g.necessarioL)} L; ${g.atende ? 'capacidade suficiente para o volume calculado' : porQueNaoAtende(g.adotados, g.sobraL).toLowerCase()}${g.sugerido ? `. ${SUGESTAO}` : ''}`]),
    ['População de resíduos', comUnidade(r.populacao, 'pessoas', 'Não informada'), `Critério residencial adotado${avisoDosResiduos ? `. ${avisoDosResiduos}` : ''}`],
    ['Contentores', contentores, `${comUnidade(r.totais?.pev, 'fluxos de vidro em PEV, separados', 'Fluxos de vidro em PEV, separados')}${comSugestao ? `. ${COM_SUGESTAO}` : ''}`],
    ['Área do depósito', comUnidade(d.areaM2, 'm²', 'Não informada'), 'Arranjo calculado; conferir implantação arquitetônica'],
  ];
  return situacao + tabela(null, linhas.map(([rotulo, valor, contexto]) => [e(rotulo), `<strong>${e(valor)}</strong>`, e(contexto)]), 'mem-resumo-tabela');
}

/**
 * @param {EstudoCompleto} estudo
 * @param {string | undefined} emissao
 */
function identificacaoDocumento(estudo, emissao) {
  const id = estudo.identificacao;
  /** @type {(titulo: string, campos: [string, string | undefined][]) => string} */
  const quadro = (titulo, campos) => `<div class="mem-identificacao-quadro"><h3>${e(titulo)}</h3><dl>${campos.map(([rotulo, valor]) =>
    `<dt>${e(rotulo)}</dt><dd>${e(valor || 'Não informado')}</dd>`).join('')}</dl></div>`;
  return `<div class="mem-identificacao">${quadro('Obra', [['Estudo', nomeDoEstudo(estudo)], ['Empreendimento', id.obra],
    ['Endereço', id.endereco], ['Revisão', id.revisao], ['Emissão UTC', emissao]])}
    ${quadro('Cliente', [['Nome', id.cliente]])}
    ${quadro('Responsável técnico', [['Nome', id.responsavel], ['Registro profissional', id.registro], ['ART', id.art]])}</div>`;
}

/**
 * @param {Identificacao} id
 * @param {string | undefined} emissao
 */
function assinaturasDocumento(id, emissao) {
  const local = localDaAssinatura(id);
  return `<div class="mem-local-data">${local ? `${e(local)}, ` : ''}${e(dataPorExtenso(emissao, { day: 'numeric', month: 'long', year: 'numeric' }))}.</div>
    <div class="mem-assinaturas"><div class="mem-assinatura-col"><p class="mem-assinatura-funcao">Responsável técnico:</p>
      <div class="mem-assinatura-linha"></div><p>${e(id.responsavel || 'Nome não informado')}</p><span>${e(id.registro || 'Registro profissional não informado')}</span>${id.art ? `<span>ART: ${e(id.art)}</span>` : ''}</div>
      <div class="mem-assinatura-col"><p class="mem-assinatura-funcao">Cliente:</p><div class="mem-assinatura-linha"></div><p>${e(id.cliente || 'Nome não informado')}</p><span>Ciência das premissas adotadas</span></div></div>`;
}

/**
 * HTML do memorial `memorial` (MEMORIAL_INTEGRADO ou MEMORIAL_DE_RESIDUOS) de um estudo completo e do resultado
 * calculado para ele. `emitidoUtc` é a data de emissão que o C# carimbou.
 * @param {{ estudo: EstudoCompleto, resultado: ResultadoEstudo, memorial?: Memorial, emitidoUtc?: string }} dados
 */
export function escreverMemorial({ estudo, resultado, memorial, emitidoUtc }) {
  const id = estudo.identificacao, somenteResiduos = memorial === MEMORIAL_DE_RESIDUOS;
  // O memorial de resíduos responde só pelas pendências dos resíduos e pelas comuns (coleta e ambientes).
  const { completo, pendencias } = somenteResiduos ? recorteDoResultado(resultado, 'residuos') : resultado;
  const titulo = somenteResiduos ? 'Memorial de Resíduos sólidos' : 'Memorial integrado hidrossanitário';
  const criterios = [...new Map((resultado.populacao.parcelas ?? []).map(p => {
    const c = p.criterioAdotado, linha = [e(c.nome), e(c.base), coeficiente(p.perCap), e(c.unidadeDoConsumo), e(c.fonte)];
    return [JSON.stringify(linha), linha];
  })).values()];
  const unidades = resultado.residuos.unidades ?? {};
  let numero = 0;
  /** @type {(titulo: string, conteudo: (numero: number) => string, classe?: string) => string} */
  const adicionar = (tituloSecao, conteudo, classe) => capitulo(++numero, tituloSecao, conteudo(numero), classe);
  const dados = identificacaoDocumento(estudo, emitidoUtc);
  const conteudo = adicionar('Dados do estudo', () => `<p class="mem-titulo-documento">${titulo}</p>${dados}
      ${completo ? '' : '<p class="preliminar">PRELIMINAR — dados pendentes, não revisados ou capacidade insuficiente.</p>'}${quadroDePendencias(pendencias)}`)
    + adicionar('Origem e revisão', () => proveniencia(estudo, resultado))
    + adicionar('Premissas e critérios adotados', () => premissas(estudo, unidades, somenteResiduos))
    + (somenteResiduos ? '' : adicionar('Estimativa populacional', nSecao => populacaoDocumento(estudo, resultado, nSecao))
      + adicionar('Consumo diário', nSecao => consumoDocumento(resultado, nSecao))
      + adicionar('Reservatórios', nSecao => reservatoriosDocumento(resultado, nSecao)))
    + adicionar('Resíduos sólidos', nSecao => residuosDocumento(estudo, resultado, unidades, nSecao), 'mem-residuos')
    + adicionar('Proveniência dos critérios', () => `<p>${e(referencia.arquivo)} · ${e(referencia.tabelasVersao)}<br>SHA-256: <span class="mem-hash">${e(referencia.sha256)}</span></p>
      ${somenteResiduos ? '' : tabela(['Critério', 'Base', 'Coeficiente', 'Unidade', 'Fonte'], criterios)}
      <p>Critérios reproduzidos do Recalque Potável 49, com premissas e ajustes descritos neste estudo. Não constituem declaração de conformidade normativa.</p>`)
    + adicionar('Resumo', () => resumoDocumento(resultado, somenteResiduos, completo), 'mem-resumo-final')
    + assinaturasDocumento(id, emitidoUtc);
  return `<article class="memorial${somenteResiduos ? ' memorial-residuos' : ''}" data-memorial="${somenteResiduos ? MEMORIAL_DE_RESIDUOS : MEMORIAL_INTEGRADO}">
    ${capa(estudo, somenteResiduos, emitidoUtc)}<div class="mem-corpo"><table class="mem-documento">
    <thead class="mem-cabecalho"><tr><td><div><img src="./memorial-assets/triches-cabecalho.png" alt="Triches Engenharia"></div></td></tr></thead>
    <tfoot class="mem-rodape"><tr><td><div><img src="./memorial-assets/triches-rodape.png" alt="Triches Engenharia — contato"><span class="mem-codigo">${somenteResiduos ? 'TR-EP-RES' : 'TR-EP-HID'}</span></div></td></tr></tfoot>
    <tbody><tr><td class="mem-conteudo">${conteudo}</td></tr></tbody></table></div></article>`;
}
