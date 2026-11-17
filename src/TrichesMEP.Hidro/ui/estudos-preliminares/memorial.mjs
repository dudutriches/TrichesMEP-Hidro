import { calcularEstudo } from './calculos.mjs';
import { ocupacoes, referencia } from './catalogo.mjs';

const ENTIDADES = { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' };
export const escapar = valor => String(valor ?? '').replace(/[&<>"']/g, c => ENTIDADES[c]);
const e = escapar;
const n = valor => Number.isFinite(valor)
  ? valor.toLocaleString('pt-BR', { maximumFractionDigits: 2 }) : 'Não informado';
const FRACOES = { seco: 'Recicláveis secos', rejeito: 'Rejeito', organico: 'Orgânicos', vidro: 'Vidro' };
const GRUPOS = { inf: 'Inferior', sup: 'Superior', unico: 'Único', residencial: 'Residencial', comercial: 'Comercial', combinado: 'Combinado' };

// Somente fragmentos deste módulo entram nas células. Texto externo passa por escapar().
function tabela(cabecalhos, linhas, classe = '') {
  const head = cabecalhos.map(v => `<th scope="col">${e(v)}</th>`).join('');
  const body = linhas.map(linha => `<tr>${linha.map(v => `<td>${v}</td>`).join('')}</tr>`).join('');
  return `<div class="tabela-rolagem${classe ? ` ${e(classe)}` : ''}"><table><thead><tr>${head}</tr></thead><tbody>${body}</tbody></table></div>`;
}

function memorias(valor) {
  if (valor === null || valor === undefined) return '';
  if (Array.isArray(valor)) return valor.map(memorias).join('');
  if (typeof valor === 'object') return Object.values(valor).map(memorias).join('');
  return `<p class="memorias">${e(valor)}</p>`;
}

function pendencias(lista) {
  if (!lista?.length) return '';
  return `<div class="pendencias"><strong>Pendências — resultado preliminar</strong>
    <ul>${lista.map(p => `<li>${e(p.mensagem ?? p)}</li>`).join('')}</ul></div>`;
}

function resumo(rotulo, valor, unidade) {
  return `<div class="resumo-valor"><span>${e(rotulo)}</span><strong>${n(valor)} <small>${e(unidade)}</small></strong></div>`;
}

function config(adocao) {
  if (!adocao) return 'Não adotado';
  if (Array.isArray(adocao)) return adocao.map(config).join('<br>');
  if (adocao.pev) return 'PEV de vidro';
  const dim = adocao.dimensoes;
  const nomes = { a: 'altura', db: 'Ø base', dt: 'Ø topo', dh: 'Ø corpo', c: 'comprimento' };
  const medidas = dim ? Object.keys(nomes).filter(k => Number.isFinite(dim[k]))
    .map(k => `${nomes[k]} ${n(dim[k])} m`).join('; ') : '';
  return `${e(adocao.marca ?? 'Contentor')} · ${n(adocao.quantidade)} × ${n(adocao.tamanhoL)} L
    ${adocao.utilL !== undefined ? ` · útil ${n(adocao.utilL)} L/un.` : ''}${medidas ? `<br>${medidas}` : ''}`;
}

function reserva(resultado) {
  const grupos = resultado.grupos ?? [];
  const linhas = grupos.map(g => [
    e(GRUPOS[g.id] ?? g.id), n(g.necessarioL), n(g.adotadoL), n(g.sobraL),
    g.atende ? 'Capacidade suficiente' : 'Insuficiente / não adotado', config(g.adotados),
  ]);
  const alternativas = grupos.map(g => {
    const configuracoes = (g.configuracoes ?? []).map(c =>
      `<p>${config(c)}${c.totalL !== undefined ? ` · total ${n(c.totalL)} L` : ''}</p>`).join('');
    return `<details><summary>${e(GRUPOS[g.id] ?? g.id)} · memória e alternativas de catálogo</summary>
      ${memorias(g.memoria)}${configuracoes}</details>`;
  }).join('');
  return `<h3>Reservatórios · volumes necessários e adotados</h3>
    ${tabela(['Grupo', 'Necessário (L)', 'Adotado (L)', 'Sobra / déficit (L)', 'Situação', 'Configuração adotada'], linhas)}
    ${alternativas}`;
}

function residuos(resultado) {
  const deposito = resultado.deposito ?? {};
  const fluxos = resultado.fluxos ?? [];
  const linhas = fluxos.map(f => [
    e(GRUPOS[f.grupo] ?? f.grupo), e(FRACOES[f.fracao] ?? f.fracao), n(f.volumeL),
    config(f.adotado), (f.alternativas ?? []).map(config).join('<br>'),
  ]);
  const croqui = deposito.layout?.fileiras?.length ? deposito.layout.fileiras.map((fileira, i) =>
    `<div>Fileira ${i + 1}: ${fileira.map(c =>
      `<span>${n(c.tamanhoL)} L · ${n(c.larguraCm)} × ${n(c.profundidadeCm)} cm</span>`).join('')}</div>`).join('')
    : 'Defina população, contentores e testada para organizar o depósito.';
  const recuo = typeof deposito.recuoCaminhao === 'boolean'
    ? (deposito.recuoCaminhao ? 'Sim' : 'Não') : deposito.recuoCaminhao ?? 'Não informado';
  return `<h3>Resíduos sólidos · volumes de dimensionamento</h3>
    ${tabela(['Grupo', 'Fração', 'Volume (L)', 'Contentores adotados', 'Alternativas'], linhas)}
    ${fluxos.map(f => memorias(f.memoria)).join('')}
    <h3>Depósito · organização preliminar</h3>
    ${tabela(['Testada (m)', 'Comprimento mínimo (m)', 'Largura (m)', 'Profundidade (m)', 'Área (m²)', 'Área de piso (m²)'], [[
      n(deposito.testadaM), n(deposito.comprimentoMinimoM), n(deposito.larguraM),
      n(deposito.profundidadeM), n(deposito.areaM2), n(deposito.areaPisoM2),
    ]])}
    <p class="ajuda">Manobra: ${n(deposito.manobraM)} m. Recuo para caminhão: ${e(recuo)}. Croqui esquemático, sem escala.</p>
    <div class="croqui">${croqui}</div>${memorias(resultado.grupos?.map(g => g.memorias))}`;
}

export function renderizarResultado(resultado, { somenteResiduos = false, somenteAgua = false } = {}) {
  const porSecao = somenteResiduos || somenteAgua;
  const pendenciasAtuais = (resultado.pendencias ?? []).filter(p => {
    if (!porSecao) return true;
    const campo = String(p.campo ?? '');
    const deResiduos = campo.startsWith('residuos.') || campo === 'populacao.adotadaResiduos';
    const deAgua = !deResiduos && /^(populacao|consumo|reservatorios)\./.test(campo);
    return somenteResiduos ? !deAgua : !deResiduos;
  });
  const completos = somenteResiduos ? [resultado.residuos] : [resultado.populacao, resultado.consumo, resultado.reservatorios];
  const completo = porSecao ? !pendenciasAtuais.length && completos.every(r => r?.ok === true) : resultado.completo;
  const linhas = (resultado.populacao?.parcelas ?? []).map(p => [
    e(p.descricao ?? ocupacoes.find(o => o.id === p.criterio)?.label ?? p.criterio),
    n(p.pessoasAgua), n(p.consumoLdia), memorias(p.memoria),
  ]);
  const agua = somenteResiduos ? '' : `
    ${resumo('População de água', resultado.consumo?.pessoasAgua, 'pessoas')}
    ${resumo('Consumo estimado', resultado.consumo?.estimadoLdia, 'L/dia')}
    ${resumo('Consumo adotado', resultado.consumo?.adotadoLdia, 'L/dia')}`;
  const detalhesAgua = somenteResiduos ? '' : `
    <h3>População e consumo por parcela</h3>
    ${tabela(['Parcela', 'População água (pessoas)', 'Consumo (L/dia)', 'Memória'], linhas)}
    ${memorias(resultado.consumo?.memorias)}${reserva(resultado.reservatorios ?? {})}`;
  return `<p class="situacao${completo ? ' ok' : ''}">
      ${completo ? (porSecao && !resultado.completo ? 'Seção calculada; estudo integrado PRELIMINAR — confira as outras abas.'
        : 'Cálculo atualizado — confira critérios e premissas') : 'PRELIMINAR — existem pendências ou capacidade insuficiente'}</p>
    <div class="resumos">${agua}${somenteAgua ? '' : resumo('População de resíduos', resultado.residuos?.populacao, 'pessoas')}</div>
    ${pendencias(pendenciasAtuais)}${detalhesAgua}${somenteAgua ? '' : residuos(resultado.residuos ?? {})}`;
}

function proveniencia(estudo, resultado) {
  const coleta = estudo.coleta ?? {};
  const modo = estudo.populacao?.modo;
  const fonteAtiva = modo === 'modelo' ? coleta.fonteSelecionadaId : resultado.residuos?.fonteModeloId;
  const linhasFontes = fontes => fontes.map(f => [e(f.nome), e(f.tipo), e(f.id)]);
  const fontes = linhasFontes(coleta.fontes ?? []);
  const ambientes = (estudo.ambientes ?? []).filter(a => modo == null || a.origem?.fonteId === fonteAtiva);
  const incluidos = ambientes.filter(a => a.adotado?.incluir).length;
  const revisados = ambientes.filter(a => a.adotado?.incluir && a.adotado?.revisado).length;
  const temImportacao = ambientes.length > 0 || (estudo.populacao?.parcelas ?? []).some(p => p.origemIds?.length);
  let origem = fontes.length ? tabela(['Origem', 'Formato', 'Identificação da instância'], fontes)
    : `<p>${!temImportacao && !coleta.coletadoUtc ? 'Estudo preenchido manualmente, sem coleta de arquitetura vinculada.'
      : 'Nenhuma origem de arquitetura vinculada registrada; confira as pendências do estudo.'}</p>`;
  if (modo != null) {
    const ativas = (coleta.fontes ?? []).filter(f => f.id === fonteAtiva);
    const historico = (coleta.fontes ?? []).filter(f => f.id !== fonteAtiva);
    origem = modo === 'manual' ? '<p>População de água informada manualmente. A base de resíduos é apresentada separadamente.</p>'
      : modo === 'modelo' ? '<p>População de água: cálculo a partir da arquitetura selecionada, sujeito às pendências de revisão apresentadas.</p>'
        : '<p>Modo da população de água não reconhecido; confira as pendências.</p>';
    if (fonteAtiva) origem += `<h3>Origem ativa</h3><p>${modo === 'manual' ? 'Base das unidades residenciais de resíduos.' : 'Arquitetura selecionada para o cálculo.'}</p>`
      + (ativas.length ? tabela(['Origem', 'Formato', 'Identificação da instância'], linhasFontes(ativas))
        : `<p>Origem ${e(fonteAtiva)} não registrada; confira as pendências.</p>`);
    else if (modo === 'modelo') origem += '<p>Origem de arquitetura não selecionada.</p>';
    if (historico.length) origem += '<h3>Histórico guardado</h3><p>Origens preservadas para consulta, fora da seleção atual.</p>'
      + tabela(['Origem', 'Formato', 'Identificação da instância'], linhasFontes(historico));
  }
  const avisos = (coleta.avisos ?? []).map(p => `<li>${e(p.mensagem ?? p)}</li>`).join('');
  return `<p>Coleta UTC: ${e(coleta.coletadoUtc ?? 'Não realizada')}. Arquitetura revalidada: ${coleta.revalidada ? 'Sim' : 'Não'}.
      Origens distintas confirmadas: ${coleta.ocorrenciasDistintasConfirmadas ? 'Sim' : 'Não'}.</p>
    ${origem}${ambientes.length ? `<p>Revisão: ${n(incluidos)} registros incluídos; ${n(revisados)} incluídos e revisados; ${n(ambientes.length - incluidos)} excluídos.</p>` : ''}
    ${avisos ? `<h3>Informações completadas manualmente</h3><ul>${avisos}</ul>
      <p>${e(coleta.justificativaLeitura)}. Conferência manual: ${coleta.leituraParcialConfirmada ? 'Confirmada' : 'Não confirmada'}.</p>` : ''}`;
}

function premissas(estudo, somenteResiduos) {
  const r = estudo.residuos ?? {};
  const reservaEntrada = estudo.reservatorios ?? {};
  const unidades = r.unidades ?? {};
  return `${somenteResiduos ? '' : `<p>Reserva de consumo = consumo adotado × ${n(reservaEntrada.dias)} dias.
      Inferior = reserva × ${n(reservaEntrada.inferiorPercentual)}%. Superior = reserva restante + RTI ${n(reservaEntrada.rtiL)} L.
      Único = reserva de consumo + RTI.</p>`}
    <p>Frequências residenciais de coleta (vezes/semana): secos ${n(r.frequencias?.seco)}, rejeito ${n(r.frequencias?.rejeito)},
      orgânicos ${n(r.frequencias?.organico)}. Indicador de vidro: ${n(r.vidroIndicador)} L/pessoa.
      Região Norte: ${r.regiaoNorte ? 'Sim' : 'Não'}. Coleta seletiva de vidro: ${r.coletaSeletivaVidro === false ? 'Não' : 'Sim'}.</p>
    <p>Unidades residenciais adotadas: 1 dormitório ${n(unidades.u1)}; 2 dormitórios ${n(unidades.u2)};
      3 dormitórios ${n(unidades.u3)}; 4 dormitórios ${n(unidades.u4)}.
      Justificativa da população adotada: ${e(r.justificativaPopulacao || 'Critério residencial da referência, quando aplicável')}.</p>
    <p>Comercial: ${r.comercial?.ativo ? 'Incluído' : 'Não incluído'}; área ${n(r.comercial?.areaM2)} m²;
      frequências secos/rejeito/orgânicos ${n(r.comercial?.frequencias?.seco)}/${n(r.comercial?.frequencias?.rejeito)}/${n(r.comercial?.frequencias?.organico)} vezes/semana;
      dimensionamento ${r.comercial?.combinar ? 'combinado' : 'separado'}.</p>`;
}

function capitulo(numero, titulo, conteudo, classe = '') {
  return `<section class="mem-secao${classe ? ` ${classe}` : ''}"><h2 class="mem-capitulo"><span>${numero}</span>${e(titulo)}</h2>${conteudo}</section>`;
}

function subsecao(numero, titulo, conteudo) {
  return `<div class="mem-bloco"><h3><span class="mem-subnumero">${numero}</span>${e(titulo)}</h3>${conteudo}</div>`;
}

// Fórmulas são fragmentos locais; valores, legendas e memórias externas são sempre escapados.
function formula(equacao, variaveis, calculo) {
  return `<div class="mem-formula"><p class="mem-equacao">${equacao}</p>
    <dl class="mem-variaveis">${variaveis.map(([simbolo, descricao]) => `<div><dt>${simbolo}</dt><dd>${e(descricao)}</dd></div>`).join('')}</dl>
    <div class="mem-calculo">${calculo}</div></div>`;
}

function conta(texto) {
  return `<div class="mem-calculo"><p>${e(memoriaDocumento(texto) || 'Cálculo pendente: confira os dados e as premissas.')}</p></div>`;
}

// Aplicado somente às memórias recalculadas pelo motor, nunca a identificações ou fontes externas.
function memoriaDocumento(texto) {
  return String(texto ?? '').replace(/\bceil\(/g, 'arredondar para cima (')
    .replace(/^(inf|sup|unico):/, id => `${GRUPOS[id.slice(0, -1)]}:`)
    .replace(/(?<![\p{L}\p{N}_./-])(-?\d+(?:\.\d+)?)(?![\p{L}\p{N}_./-])/gu,
      valor => /^0\d/.test(valor) ? valor : Number(valor).toLocaleString('pt-BR', { maximumFractionDigits: 12 }));
}

function capa(estudo, somenteResiduos, emissao) {
  const id = estudo.identificacao ?? {};
  const data = new Date(emissao);
  const mes = Number.isFinite(data.valueOf())
    ? data.toLocaleDateString('pt-BR', { month: 'long', year: 'numeric', timeZone: 'UTC' }) : 'Data não informada';
  const campo = (rotulo, valor, classe = '') => valor ? `<div class="mem-capa-campo"><div class="mem-capa-rotulo">${e(rotulo)}</div><div class="mem-capa-valor${classe ? ` ${classe}` : ''}">${e(valor)}</div></div>` : '';
  return `<div class="mem-capa">
    <svg class="mem-capa-fundo" viewBox="0 0 210 297" preserveAspectRatio="none" xmlns="http://www.w3.org/2000/svg" aria-hidden="true"><polygon points="0,0 210,0 210,50 0,78" fill="#353B6E"/><polygon points="0,78 210,50 210,297 0,297" fill="#EBEDF1"/></svg>
    <img class="mem-capa-logo" src="./memorial-assets/triches-capa.png" alt="Triches Engenharia">
    <div class="mem-capa-titulo"><p>Memorial de cálculo</p><h1>${somenteResiduos
      ? 'Gerenciamento de<br><span>Resíduos Sólidos</span>' : 'Estudos Preliminares<br><span>Hidrossanitários</span>'}</h1></div>
    <div class="mem-capa-dados">${campo('Empreendimento', id.obra || estudo.nome || 'Estudo sem nome', 'mem-capa-empreendimento')}
      ${campo('Localização', id.endereco)}${campo('Cliente', id.cliente)}${campo('Responsável técnico', id.responsavel)}
      ${campo('Registro profissional', id.registro)}${campo('Data', mes)}${campo('Revisão', id.revisao || 'Não informada')}</div>
    </div>`;
}

function populacaoDocumento(resultado, numero) {
  const parcelas = resultado.populacao.parcelas ?? [];
  const linhas = parcelas.map(p => [e(p.descricao || 'Parcela sem descrição'),
    `${e(ocupacoes.find(o => o.id === p.criterio)?.label ?? p.criterio)}<br>${n(p.quantidade)} × ${n(p.repeticoes)} repetições × ${n(p.perBed)}`,
    `${n(p.pessoasAgua)} pessoas`, `${n(p.consumoLdia)} L/dia`]);
  return subsecao(`${numero}.1`, 'Parcelas e critérios de ocupação',
    formula('P<sub>i</sub> = q<sub>i</sub> × r<sub>i</sub> × k<sub>i</sub>', [
      ['P<sub>i</sub>', 'população de água da parcela, em pessoas'], ['q<sub>i</sub>', 'quantidade informada na base do critério escolhido'],
      ['r<sub>i</sub>', 'número de repetições da parcela'], ['k<sub>i</sub>', 'pessoas por unidade da base do critério'],
    ], `<p>População das parcelas = <strong>${n(resultado.populacao.pessoasAgua)} pessoas</strong>.</p>`)
    + tabela(['Parcela', 'Critério / quantidade', 'População', 'Consumo'], linhas)
    + parcelas.map(p => `<p class="mem-parcela">${e(p.descricao || 'Parcela sem descrição')}</p>${conta(p.memoria)}`).join(''));
}

function consumoDocumento(resultado, numero) {
  const consumo = resultado.consumo;
  const complementos = (consumo.parcelas ?? []).slice(resultado.populacao.parcelas.length);
  const nomes = { areasComuns: 'Áreas comuns', lojas: 'Lojas complementares', zeladoria: 'Zeladoria', lavanderia: 'Lavanderia' };
  return subsecao(`${numero}.1`, 'Estimativa de consumo diário',
    formula('C<sub>d</sub> = Σ C<sub>i</sub>', [['C<sub>d</sub>', 'consumo diário estimado do empreendimento, em L/dia'],
      ['C<sub>i</sub>', 'consumo de cada parcela e complemento, em L/dia']],
    `<p>Consumo estimado = <strong>${n(consumo.estimadoLdia)} L/dia</strong>.</p><p>População de água, incluindo complementos = <strong>${n(consumo.pessoasAgua)} pessoas</strong>.</p>`))
    + subsecao(`${numero}.2`, 'Complementos de consumo',
      complementos.map(p => `<p class="mem-parcela">${e(nomes[p.id] ?? p.id)}</p>${conta(p.memoria)}`).join(''))
    + subsecao(`${numero}.3`, 'Consumo adotado para os reservatórios',
      `<div class="mem-calculo"><p>C<sub>adotado</sub> = <strong>${n(consumo.adotadoLdia)} L/dia</strong>.</p></div>
      <p>O consumo adotado é informado ou aplicado explicitamente pelo responsável. A estimativa não substitui esse valor automaticamente.</p>`);
}

function reservatoriosDocumento(resultado, numero) {
  const r = resultado.reservatorios;
  const card = (g, c, titulo, adotada = false) => `<article class="mem-reservatorio-card${adotada ? ' mem-adotada' : ''}">
    <h4>${e(titulo)} · ${e(GRUPOS[g.id] ?? g.id)}</h4><p class="mem-valor">${config(c)}</p>
    <p>Volume útil desta configuração: <strong>${n(c.totalL)} L</strong>${adotada ? '.' : ` · Sobra / déficit: <strong>${n(c.sobraL)} L</strong>.`}</p></article>`;
  const adotadas = (r.grupos ?? []).map(g => `<div class="mem-adocao-grupo"><h4>${e(GRUPOS[g.id] ?? g.id)} — necessário ${n(g.necessarioL)} L</h4>
    <div class="mem-card-grid">${g.adotados.map(c => card(g, c, 'Configuração adotada', true)).join('')}</div>
    <div class="mem-calculo"><p>Conjunto ${e((GRUPOS[g.id] ?? g.id).toLowerCase())}: necessário ${n(g.necessarioL)} L;
    adotado <strong>${n(g.adotadoL)} L úteis</strong>; sobra / déficit <strong>${n(g.sobraL)} L</strong>.
    ${g.atende ? 'Capacidade suficiente para o volume calculado' : 'Insuficiente / não adotado'}.</p></div></div>`).join('') || '<p>Dados de reservação pendentes.</p>';
  const alternativas = (r.grupos ?? []).map(g => {
    const todas = g.configuracoes ?? [], marcas = [...new Set(todas.map(c => c.marca))];
    const primeiras = marcas.map(marca => todas.find(c => c.marca === marca));
    const exibidas = [...new Set([...primeiras, ...todas])].slice(0, 3);
    return `<div class="mem-alternativas-grupo"><h4>${e(GRUPOS[g.id] ?? g.id)}</h4><p class="mem-nota">${n(exibidas.length)} de ${n(todas.length)} alternativas de catálogo.
      Uma por marca primeiro, na ordem do catálogo; seleção de apresentação, sem alterar a adoção.
      ${todas.length > exibidas.length ? 'Demais opções disponíveis na tela e nos dados do estudo.' : 'Todas as opções disponíveis estão apresentadas.'}</p>
      <div class="mem-card-grid">${exibidas.map((c, i) => `${i ? '<p class="mem-alternativa-ou">OU</p>' : ''}${card(g, c, `Alternativa ${i + 1}`)}`).join('')}</div></div>`;
  }).join('') || '<p>Não há alternativas calculadas.</p>';
  return subsecao(`${numero}.1`, 'Reserva de consumo',
    formula('V<sub>c</sub> = C<sub>adotado</sub> × d', [['V<sub>c</sub>', 'reserva de consumo, em L'],
      ['C<sub>adotado</sub>', 'consumo diário adotado, em L/dia'], ['d', 'autonomia informada, em dias']],
    `<p>V<sub>c</sub> = ${n(resultado.consumo.adotadoLdia)} L/dia × ${n(r.dias)} dias = <strong>${n(r.consumoL)} L</strong>.</p>`))
    + subsecao(`${numero}.2`, 'Divisão inferior / superior e reserva técnica informada',
      formula('V<sub>inf</sub> = V<sub>c</sub> × p / 100<br>V<sub>sup</sub> = V<sub>c</sub> × (1 − p / 100) + RTI<br>V<sub>único</sub> = V<sub>c</sub> + RTI',
      [['p', 'percentual adotado para a reserva inferior'], ['RTI', 'volume de reserva técnica informado, em L']],
      `<p>Inferior = ${n(r.inferiorPercentual)}% × ${n(r.consumoL)} = <strong>${n(r.inferiorL)} L</strong>.</p>
      <p>Superior = ${n(100 - r.inferiorPercentual)}% × ${n(r.consumoL)} + ${n(r.rtiL)} = <strong>${n(r.superiorL)} L</strong>.</p>
      <p>Reservatório único = ${n(r.consumoL)} + ${n(r.rtiL)} = <strong>${n(r.unicoL)} L</strong>.</p>`)
      + '<p>O volume de RTI é uma premissa informada neste estudo; seu dimensionamento não é realizado por este memorial.</p>')
    + subsecao(`${numero}.3`, 'Volumes necessários e configuração adotada',
      adotadas)
    + subsecao(`${numero}.4`, 'Alternativas de catálogo', alternativas);
}

function croquiDocumento(deposito) {
  const fileiras = deposito.layout?.fileiras ?? [];
  if (!fileiras.length || !(deposito.larguraM > 0) || !(deposito.profundidadeM > 0))
    return '<p>Defina população, contentores e testada para organizar o depósito.</p>';
  const largura = deposito.larguraM * 100, profundidade = deposito.profundidadeM * 100;
  const profFileiras = deposito.profundidadeFileirasM * 100, manobra = deposito.manobraM * 100;
  const k = Math.min(300 / largura, 190 / profundidade), x0 = 86, y0 = 36;
  const W = largura * k, H = profundidade * k, Hc = profFileiras * k;
  const usados = [...new Map(fileiras.flat().map(c => [c.tamanhoL, c])).values()];
  const cw = Math.max(x0 + W + 18, 430), ch = y0 + H + 28 + Math.max(70, usados.length * 14);
  const v = valor => Number(valor.toFixed(3));
  const linha = (x1, y1, x2, y2, extra = '') => `<line x1="${v(x1)}" y1="${v(y1)}" x2="${v(x2)}" y2="${v(y2)}" stroke="#189048" stroke-width="0.8" ${extra}/>`;
  const texto = (x, y, valor, extra = '') => `<text x="${v(x)}" y="${v(y)}" fill="#5F7A90" ${extra}>${e(valor)}</text>`;
  const seta = (x, y, dx, dy) => `<path d="M ${v(x)} ${v(y)} l ${v(dx * 6 - dy * 3)} ${v(dy * 6 + dx * 3)} l ${v(dy * 6)} ${v(-dx * 6)} Z" fill="#189048"/>`;
  const contentor = (x, y, w, h, classe = '') => {
    const m = Math.min(w, h), p = m * 0.14;
    return `<g${classe ? ` class="${classe}"` : ''}><rect x="${v(x)}" y="${v(y)}" width="${v(w)}" height="${v(h)}" rx="${v(m * 0.1)}" fill="#EAF6EE" stroke="#189048" stroke-width="1.2"/>
      <rect x="${v(x + p)}" y="${v(y + p)}" width="${v(w - 2 * p)}" height="${v(h - 2 * p)}" rx="${v(m * 0.07)}" fill="none" stroke="#189048" stroke-width="0.6"/>
      ${linha(x + p, y + p, x + w / 2, y + h * 0.6)}${linha(x + w - p, y + p, x + w / 2, y + h * 0.6)}
      ${linha(x + w * 0.35, y + h * 0.6, x + w * 0.65, y + h * 0.6)}</g>`;
  };
  let svg = `<svg class="mem-croqui-svg" viewBox="0 0 ${v(cw)} ${v(ch)}" xmlns="http://www.w3.org/2000/svg" role="img" aria-label="Planta esquemática dimensionada do depósito" font-family="Hanken Grotesk,sans-serif" font-size="10" text-anchor="middle" data-largura-cm="${largura}" data-profundidade-cm="${profundidade}">
    <title>Depósito calculado — planta esquemática, medidas em centímetros</title>
    <rect x="${x0}" y="${y0}" width="${v(W)}" height="${v(H)}" fill="#fff" stroke="#5F7A90" stroke-width="1.5"/>
    ${linha(x0, y0 + Hc, x0 + W, y0 + Hc, 'stroke-dasharray="5 4"')}
    ${texto(x0 + W / 2, y0 + Hc + manobra * k / 2 + 3, 'ESPAÇO DE MANOBRA', 'font-size="9" font-weight="700"')}`;
  let y = y0;
  for (const fileira of fileiras) {
    let x = x0;
    for (const c of fileira) {
      const w = c.larguraCm * k, h = c.profundidadeCm * k;
      svg += contentor(x, y, w, h, 'mem-croqui-contentor');
      if (w > 30 && h > 22) svg += texto(x + w / 2, y + h * 0.32, n(c.tamanhoL), 'font-size="8"');
      x += (c.larguraCm + 10) * k;
    }
    y += (Math.max(...fileira.map(c => c.profundidadeCm)) + 15) * k;
  }
  svg += linha(x0, 18, x0 + W, 18) + seta(x0, 18, 1, 0) + seta(x0 + W, 18, -1, 0)
    + linha(x0, 12, x0, y0 - 3) + linha(x0 + W, 12, x0 + W, y0 - 3)
    + texto(x0 + W / 2, 11, `${n(largura)} cm`, 'font-weight="700"');
  const cota = (x, ya, yb, valor) => linha(x, ya, x, yb) + seta(x, ya, 0, 1) + seta(x, yb, 0, -1)
    + texto(x - 6, (ya + yb) / 2, `${n(valor)} cm`, `font-weight="700" transform="rotate(-90 ${v(x - 6)} ${v((ya + yb) / 2)})"`);
  svg += cota(x0 - 20, y0, y0 + Hc, profFileiras) + cota(x0 - 20, y0 + Hc, y0 + H, manobra)
    + cota(x0 - 48, y0, y0 + H, profundidade);
  for (const yc of [y0, y0 + Hc, y0 + H]) svg += linha(x0 - 53, yc, x0 + 2, yc, 'opacity="0.4"');
  usados.forEach((c, i) => {
    const quantidade = fileiras.flat().filter(item => item.tamanhoL === c.tamanhoL).length;
    svg += texto(x0, y0 + H + 24 + i * 14, `${n(c.tamanhoL)} L × ${n(quantidade)} un.`, 'text-anchor="start" font-size="9" font-weight="700"');
  });
  const kd = Math.min(0.45, (cw - x0 - 168 - 26 * (usados.length - 1)) / usados.reduce((s, c) => s + c.larguraCm, 0));
  let dx = x0 + 160;
  for (const c of usados) {
    const w = c.larguraCm * kd, h = c.profundidadeCm * kd, dy = y0 + H + 24;
    svg += contentor(dx, dy, w, h) + texto(dx + w / 2, dy - 5, `${n(c.larguraCm)} cm`, 'font-size="8"')
      + texto(dx + w / 2, dy + h + 13, `${n(c.tamanhoL)} L`, 'font-size="8"')
      + texto(dx - 5, dy + h / 2, `${n(c.profundidadeCm)} cm`, `font-size="8" transform="rotate(-90 ${v(dx - 5)} ${v(dy + h / 2)})"`);
    dx += w + 26;
  }
  return `${svg}${texto(cw / 2, ch - 3, 'PLANTA ESQUEMÁTICA DO DEPÓSITO · medidas em centímetros', 'font-size="8"')}</svg>`;
}

function residuosDocumento(resultado, estudo, numero) {
  const r = resultado.residuos, unidades = estudo.residuos?.unidades ?? {};
  const fluxos = r.fluxos ?? [], deposito = r.deposito ?? {};
  const cores = { rejeito: '#9aa3ab', seco: '#5b9bd5', vidro: '#4caf72', organico: '#a9744f' };
  const mesmaConfiguracao = (a, b) => a?.pev === b?.pev && a?.tamanhoL === b?.tamanhoL && a?.quantidade === b?.quantidade;
  const rotulosMemoria = { rejeito: 'Rejeito', seco: 'Recicláveis secos', vidro: 'Vidro', organico: 'Orgânico' };
  const memoriaGrupo = (g, fracao) => g.memorias?.find(m => m.startsWith(rotulosMemoria[fracao]));
  const cards = fluxos.map(f => {
    const adotado = f.adotado, alternativas = (f.alternativas ?? []).filter(c => !mesmaConfiguracao(c, adotado));
    const memorias = f.grupo === 'combinado' ? [...(r.grupos ?? []).flatMap(g => {
      const memoria = memoriaGrupo(g, f.fracao);
      return memoria ? [memoria] : [];
    }), f.memoria] : [f.memoria || memoriaGrupo((r.grupos ?? []).find(g => g.id === f.grupo) ?? {}, f.fracao)];
    return `<article class="mem-fracao-card${adotado?.pev ? ' mem-pev' : ''}" data-fracao="${e(f.fracao)}">
      <h4><span class="mem-fracao-marcador" style="background:${cores[f.fracao] ?? '#189048'}"></span>${e(FRACOES[f.fracao] ?? f.fracao)} · ${e(GRUPOS[f.grupo] ?? f.grupo)}</h4>
      <p class="mem-valor">${n(f.volumeL)} <small>L</small></p>
      <div class="mem-fracao-memoria">${[...new Set(memorias.filter(Boolean))].map(m => `<p>${e(memoriaDocumento(m))}</p>`).join('')}</div>
      ${adotado?.pev ? '<p><strong>PEV — Ponto de Entrega Voluntária</strong>. Fluxo de vidro sem contentor no depósito.</p>'
        : adotado ? `<p>Adotar <strong>${config(adotado)}</strong> = <strong>${n(adotado.totalL)} L</strong>.
          Sobra / déficit: <strong>${n(adotado.sobraL)} L</strong>.</p>`
          : `<p>${f.volumeL === 0 ? 'Volume nulo: nenhum contentor necessário.' : 'Contentores não adotados; conferir pendências.'}</p>`}
      ${alternativas.length ? `<div class="mem-fracao-alternativas">Alternativas: ${alternativas.map(c => `${config(c)} · total ${n(c.totalL)} L · sobra ${n(c.sobraL)} L`).join('<br>')}</div>` : ''}
      ${adotado?.dimensoes ? `<p class="mem-nota">Dimensões L × P × A: ${n(adotado.dimensoes.larguraCm)} × ${n(adotado.dimensoes.profundidadeCm)} × ${n(adotado.dimensoes.alturaCm)} cm.</p>` : ''}</article>`;
  }).join('');
  const recuo = typeof deposito.recuoCaminhao === 'boolean' ? (deposito.recuoCaminhao ? 'Sim' : 'Não') : deposito.recuoCaminhao ?? 'Não informado';
  const tamanhos = Object.entries(r.totais?.porTamanho ?? {}).filter(([, q]) => q > 0).map(([t, q]) => `${n(q)} × ${n(Number(t))} L`).join(' · ');
  return subsecao(`${numero}.1`, 'População residencial e critério de geração',
    formula('P<sub>unidades</sub> = 2U<sub>1</sub> + 3U<sub>2</sub> + 4U<sub>3</sub> + 5U<sub>4</sub>',
      [['U<sub>1</sub> … U<sub>4</sub>', 'unidades residenciais adotadas de 1, 2, 3 e 4 dormitórios'], ['P<sub>unidades</sub>', 'população obtida pelo critério residencial da referência']],
      `<p>P<sub>unidades</sub> = 2 × ${n(unidades.u1)} + 3 × ${n(unidades.u2)} + 4 × ${n(unidades.u3)} + 5 × ${n(unidades.u4)} = <strong>${n(r.populacaoUnidades)} pessoas</strong>.</p>
      <p>População de resíduos adotada = <strong>${n(r.populacao)} pessoas</strong>.</p>`))
    + subsecao(`${numero}.2`, 'Volumes de dimensionamento e contentores adotados',
      formula('V<sub>f</sub> = P × i<sub>f</sub>', [['V<sub>f</sub>', 'volume residencial de dimensionamento da fração, em L'],
        ['P', 'população residencial adotada para resíduos, em pessoas'], ['i<sub>f</sub>', 'indicador da fração e frequência adotadas, em L/pessoa']],
      '<p>Substituição dos valores e dimensionamento apresentados uma vez por fração nos quadros abaixo.</p>')
      + ((r.grupos ?? []).some(g => g.id === 'comercial') ? formula('V<sub>comercial</sub> = n × A × f × K',
        [['n', 'coeficiente da atividade comercial'], ['A', 'área comercial adotada, em m²'], ['f', 'fator da frequência de coleta'], ['K', 'indicador da fração comercial']],
        '<p>Parcelas comerciais e eventual soma com a geração residencial nos respectivos quadros de fração.</p>') : '')
      + `<div class="mem-card-grid">${cards || '<p>Dados de resíduos pendentes; confira as premissas.</p>'}</div>
        <div class="mem-total-fracao"><p><strong>Total de contentores: ${n(r.totais?.quantidade)} unidades · ${n(r.totais?.capacidadeL)} L úteis.</strong>${tamanhos ? `<br>${tamanhos}.` : ''}</p>
        <p>Área de piso (base dos contentores): ${n(r.totais?.areaPisoM2)} m².${r.totais?.pev ? `<br>PEV de vidro: ${n(r.totais.pev)} fluxo${r.totais.pev === 1 ? '' : 's'}, contabilizado separadamente; sem área de piso no depósito.` : ''}</p></div>`)
    + subsecao(`${numero}.3`, 'Depósito e área de armazenamento',
      tabela(['Testada (m)', 'Comprimento mínimo (m)', 'Largura (m)', 'Profundidade (m)', 'Área (m²)', 'Área de piso (m²)'], [[
        n(deposito.testadaM), n(deposito.comprimentoMinimoM), n(deposito.larguraM), n(deposito.profundidadeM), n(deposito.areaM2), n(deposito.areaPisoM2),
      ]])
      + `<p>Manobra: ${n(deposito.manobraM)} m. Recuo para caminhão: ${e(recuo)}. Área de piso corresponde à base dos contentores; a área do depósito inclui a organização calculada.</p>
      <div class="mem-croqui">${croquiDocumento(deposito)}</div><p class="mem-nota">Croqui em escala esquemática, com cotas do arranjo calculado; conferir a implantação arquitetônica.</p>`);
}

function resumoDocumento(resultado, somenteResiduos) {
  const r = resultado.residuos, d = r.deposito ?? {};
  const situacao = `<p class="mem-situacao${resultado.completo ? ' mem-situacao-ok' : ''}">${resultado.completo
    ? 'Cálculo atualizado — confira critérios e premissas' : 'PRELIMINAR — existem pendências ou capacidade insuficiente'}</p>`;
  if (somenteResiduos) {
    const linhas = [
      ['População de resíduos', `${n(r.populacao)} pessoas`, 'População residencial adotada no estudo', Number.isFinite(r.populacao) ? 'Valor de cálculo' : 'Dados pendentes'],
      ...(r.fluxos ?? []).map(f => [`${FRACOES[f.fracao]} · ${GRUPOS[f.grupo] ?? f.grupo}`, `${n(f.volumeL)} L`,
        f.adotado?.pev ? 'Encaminhamento a PEV de vidro' : `${config(f.adotado).replace(/<br>/g, ' ')}${f.adotado ? `; capacidade ${n(f.adotado.totalL)} L` : ''}`,
        f.adotado?.pev ? 'Destinação a confirmar' : f.volumeL === 0 ? 'Sem geração nesta parcela'
          : f.adotado?.totalL >= f.volumeL ? 'Capacidade suficiente para o volume calculado' : 'Insuficiente / não adotado']),
      ['Contentores', `${n(r.totais?.quantidade)} unidades · ${n(r.totais?.capacidadeL)} L`, 'Soma das adoções; PEV contabilizado separadamente', r.ok ? 'Totais calculados' : 'Existem pendências de resíduos'],
      ['Área de piso', `${n(r.totais?.areaPisoM2)} m²`, 'Soma das bases dos contentores', 'Não inclui circulação'],
      ['Área do depósito', `${n(d.areaM2)} m²`, `${n(d.larguraM)} m × ${n(d.profundidadeM)} m; fileiras + manobra`,
        d.limitouProfundidade ? 'Profundidade excede 5 m da referência' : 'Conferência de implantação pendente'],
      ['Recuo para caminhão', typeof d.recuoCaminhao === 'boolean' ? (d.recuoCaminhao ? 'Sim' : 'Não') : 'Não informado',
        'Limiar de referência: volume de dimensionamento acima de 2.400 L', 'Conferir acesso e implantação'],
    ];
    // A configuração já foi escapada por config(); os demais valores são texto local.
    return situacao + tabela(['Grandeza', 'Valor', 'Critério', 'Situação'], linhas.map(([rotulo, valor, criterio, estado], i) =>
      [e(rotulo), `<strong>${e(valor)}</strong>`, i > 0 && i <= (r.fluxos ?? []).length ? criterio : e(criterio), e(estado)]), 'mem-resumo-tabela');
  }
  const linhas = [
    ['População de água', `${n(resultado.consumo.pessoasAgua)} pessoas`, 'Parcelas e complementos do estudo'],
    ['Consumo estimado', `${n(resultado.consumo.estimadoLdia)} L/dia`, 'Estimativa pelos critérios adotados'],
    ['Consumo adotado', `${n(resultado.consumo.adotadoLdia)} L/dia`, 'Valor aplicado explicitamente pelo responsável'],
    ...(resultado.reservatorios.grupos ?? []).map(g => [`Reservatório ${GRUPOS[g.id].toLowerCase()}`, `${n(g.adotadoL)} L úteis`,
      `Necessário ${n(g.necessarioL)} L; ${g.atende ? 'capacidade suficiente para o volume calculado' : 'insuficiente / não adotado'}`]),
    ['População de resíduos', `${n(r.populacao)} pessoas`, 'Critério residencial adotado'],
    ['Contentores', `${n(r.totais?.quantidade)} unidades · ${n(r.totais?.capacidadeL)} L`, `${n(r.totais?.pev)} fluxos de vidro em PEV, separados`],
    ['Área do depósito', `${n(d.areaM2)} m²`, 'Arranjo calculado; conferir implantação arquitetônica'],
  ];
  return `${situacao}<div class="tabela-rolagem mem-resumo-tabela"><table><tbody>${linhas.map(([rotulo, valor, contexto]) =>
    `<tr><td>${e(rotulo)}</td><td><strong>${e(valor)}</strong></td><td>${e(contexto)}</td></tr>`).join('')}</tbody></table></div>`;
}

function identificacaoDocumento(estudo, emissao) {
  const id = estudo.identificacao ?? {};
  const quadro = (titulo, campos) => `<div class="mem-identificacao-quadro"><h3>${e(titulo)}</h3><dl>${campos.map(([rotulo, valor]) =>
    `<dt>${e(rotulo)}</dt><dd>${e(valor || 'Não informado')}</dd>`).join('')}</dl></div>`;
  return `<div class="mem-identificacao">${quadro('Obra', [['Estudo', estudo.nome || 'Estudo sem nome'], ['Empreendimento', id.obra],
    ['Endereço', id.endereco], ['Revisão', id.revisao], ['Emissão UTC', emissao]])}
    ${quadro('Cliente', [['Nome', id.cliente]])}
    ${quadro('Responsável técnico', [['Nome', id.responsavel], ['Registro profissional', id.registro], ['ART', id.art]])}</div>`;
}

function assinaturasDocumento(id, emissao) {
  const data = new Date(emissao), local = id.local || id.cidade;
  const dataExtenso = Number.isFinite(data.valueOf())
    ? data.toLocaleDateString('pt-BR', { day: 'numeric', month: 'long', year: 'numeric', timeZone: 'UTC' }) : 'Data não informada';
  return `<div class="mem-local-data">${local ? `${e(local)}, ` : ''}${e(dataExtenso)}.</div>
    <div class="mem-assinaturas"><div class="mem-assinatura-col"><p class="mem-assinatura-funcao">Responsável técnico:</p>
      <div class="mem-assinatura-linha"></div><p>${e(id.responsavel || 'Nome não informado')}</p><span>${e(id.registro || 'Registro profissional não informado')}</span>${id.art ? `<span>ART: ${e(id.art)}</span>` : ''}</div>
      <div class="mem-assinatura-col"><p class="mem-assinatura-funcao">Cliente:</p><div class="mem-assinatura-linha"></div><p>${e(id.cliente || 'Nome não informado')}</p><span>Ciência das premissas adotadas</span></div></div>`;
}

export function gerarMemorial({ estudo, memorial = 'integrado', emitidoUtc } = {}) {
  if (!estudo || typeof estudo !== 'object') throw new Error('Estudo não informado para emissão.');
  const resultado = calcularEstudo(estudo), id = estudo.identificacao ?? {};
  const somenteResiduos = memorial === 'residuos', emissao = emitidoUtc ?? new Date().toISOString();
  const titulo = somenteResiduos ? 'Memorial de Resíduos sólidos' : 'Memorial integrado hidrossanitário';
  const criterios = [...new Map((resultado.populacao?.parcelas ?? []).map(p => {
    const o = ocupacoes.find(o => o.id === p.criterio), manual = estudo.populacao?.modo === 'manual';
    const linha = [e(o?.label ?? p.criterio), e(manual ? 'pessoas' : o?.baseLabel), n(p.perCap),
      e(manual ? 'L/pessoa·dia' : o?.capUnit), e(manual ? 'Informado pelo responsável' : o?.fonte)];
    return [JSON.stringify(linha), linha];
  })).values()];
  const entradaResiduos = resultado.residuos.entradaEfetiva ?? estudo.residuos;
  const estudoEfetivo = { ...estudo, residuos: { ...entradaResiduos,
    ...(resultado.residuos.populacaoUnidades == null ? { unidades: { u1: null, u2: null, u3: null, u4: null } } : {}) } };
  let numero = 0;
  const adicionar = (tituloSecao, conteudo, classe) => capitulo(++numero, tituloSecao, conteudo(numero), classe);
  const dados = identificacaoDocumento(estudo, emissao);
  const conteudo = adicionar('Dados do estudo', () => `<p class="mem-titulo-documento">${titulo}</p>${dados}
      ${resultado.completo ? '' : '<p class="preliminar">PRELIMINAR — dados pendentes, não revisados ou capacidade insuficiente.</p>'}${pendencias(resultado.pendencias)}`)
    + adicionar('Origem e revisão', () => proveniencia(estudo, resultado))
    + adicionar('Premissas e critérios adotados', () => premissas(estudoEfetivo, somenteResiduos))
    + (somenteResiduos ? '' : adicionar('Estimativa populacional', nSecao => populacaoDocumento(resultado, nSecao))
      + adicionar('Consumo diário', nSecao => consumoDocumento(resultado, nSecao))
      + adicionar('Reservatórios', nSecao => reservatoriosDocumento(resultado, nSecao)))
    + adicionar('Resíduos sólidos', nSecao => residuosDocumento(resultado, estudoEfetivo, nSecao), 'mem-residuos')
    + adicionar('Proveniência dos critérios', () => `<p>${e(referencia.arquivo)} · ${e(referencia.tabelasVersao)}<br>SHA-256: <span class="mem-hash">${e(referencia.sha256)}</span></p>
      ${somenteResiduos ? '' : tabela(['Critério', 'Base', 'Coeficiente', 'Unidade', 'Fonte'], criterios)}
      <p>Critérios reproduzidos do Recalque Potável 49, com premissas e ajustes descritos neste estudo. Não constituem declaração de conformidade normativa.</p>`)
    + adicionar('Resumo', () => resumoDocumento(resultado, somenteResiduos), 'mem-resumo-final')
    + assinaturasDocumento(id, emissao);
  return `<article class="memorial${somenteResiduos ? ' memorial-residuos' : ''}" data-memorial="${somenteResiduos ? 'residuos' : 'integrado'}">
    ${capa(estudo, somenteResiduos, emissao)}<div class="mem-corpo"><table class="mem-documento">
    <thead class="mem-cabecalho"><tr><td><div><img src="./memorial-assets/triches-cabecalho.png" alt="Triches Engenharia"></div></td></tr></thead>
    <tfoot class="mem-rodape"><tr><td><div><img src="./memorial-assets/triches-rodape.png" alt="Triches Engenharia — contato"><span class="mem-codigo">${somenteResiduos ? 'TR-EP-RES' : 'TR-EP-HID'}</span></div></td></tr></tfoot>
    <tbody><tr><td class="mem-conteudo">${conteudo}</td></tr></tbody></table></div></article>`;
}
