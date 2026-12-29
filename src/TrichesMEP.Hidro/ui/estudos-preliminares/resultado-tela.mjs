// @ts-check
// Painel de resultado da janela: o resumo de um dos dois estudos (água ou resíduos) depois de "Calcular estudo".
import { recorteDoResultado } from './calculos.mjs';
import { escapar as e, n, tabela, quadroDePendencias, avisoDoConsumo, descreverPopulacao, descreverTanque, descreverContentores, porQueNaoAtende, escreverRecuo, quadroDoDeposito } from './escrita.mjs';
import { escreverMemoria } from './memoria.mjs';
import { nomeDaFracao, nomeDoGrupoDeResiduos, nomeDoReservatorio, SUGESTAO } from './rotulos.mjs';

/** @import { ResultadoEstudo } from './calculos.mjs' */
/** @import { Memoria } from './memoria.mjs' */
/** @import { DadosDeposito } from './escrita.mjs' */
/** @import { SecaoDoEstudo } from './documento.mjs' */

/** @param {Memoria | null} frase */
const paragrafo = frase => `<p class="memorias">${e(escreverMemoria(frase))}</p>`;

/**
 * @param {string} rotulo
 * @param {number | null} valor
 * @param {string} unidade
 */
function resumo(rotulo, valor, unidade) {
  return `<div class="resumo-valor"><span>${e(rotulo)}</span><strong>${n(valor)} <small>${e(unidade)}</small></strong></div>`;
}

/** @param {ResultadoEstudo} resultado */
function agua(resultado) {
  const parcelas = resultado.populacao?.parcelas ?? [], grupos = resultado.reservatorios?.grupos ?? [];
  // Com alguma sugestão na tabela, os títulos ficam neutros, e a linha dela diz o que é.
  const comSugestao = grupos.some(g => g.sugerido);
  const linhasDaPopulacao = parcelas.map(p => [e(p.descricao ?? p.criterioAdotado.nome), descreverPopulacao(p), n(p.consumoLdia), paragrafo(p.memoria)]);
  const linhasDaReserva = grupos.map(g => [
    e(nomeDoReservatorio[g.id] ?? g.id), n(g.necessarioL), n(g.adotadoL), n(g.sobraL),
    g.atende ? 'Capacidade suficiente' : porQueNaoAtende(g.adotados[0], g.sobraL), `${g.sugerido ? `${SUGESTAO}:<br>` : ''}${g.adotados.map(descreverTanque).join('<br>')}`,
  ]);
  const alternativas = grupos.map(g => {
    const configuracoes = g.configuracoes.map(c => `<p>${descreverTanque(c)} · total ${n(c.totalL)} L</p>`).join('');
    return `<details><summary>${e(nomeDoReservatorio[g.id] ?? g.id)} · memória e alternativas de catálogo</summary>
      ${paragrafo(g.memoria)}${configuracoes}</details>`;
  }).join('');
  return `
    <h3>População e consumo por parcela</h3>
    ${tabela(['Parcela', 'População água', 'Consumo (L/dia)', 'Memória'], linhasDaPopulacao)}
    ${(resultado.consumo?.complementos ?? []).map(p => paragrafo(p.memoria)).join('')}<h3>Reservatórios · volumes necessários e ${comSugestao ? 'configuração' : 'adotados'}</h3>
    ${tabela(['Grupo', 'Necessário (L)', comSugestao ? 'Capacidade (L)' : 'Adotado (L)', 'Sobra / déficit (L)', 'Situação', `Configuração${comSugestao ? '' : ' adotada'}`], linhasDaReserva)}
    ${alternativas}`;
}

/** @param {ResultadoEstudo['residuos']} resultado */
function residuos(resultado) {
  /** @type {DadosDeposito} */
  const deposito = resultado.deposito ?? {};
  const fluxos = resultado.fluxos ?? [];
  const linhas = fluxos.map(f => [
    e(nomeDoGrupoDeResiduos[f.grupo] ?? f.grupo), e(nomeDaFracao[f.fracao] ?? f.fracao), n(f.volumeL),
    `${f.sugerido ? `${SUGESTAO}:<br>` : ''}${descreverContentores(f.adotado)}`, f.alternativas.map(descreverContentores).join('<br>'),
  ]);
  const croqui = deposito.layout?.fileiras?.length ? deposito.layout.fileiras.map((fileira, i) =>
    `<div>Fileira ${i + 1}: ${fileira.map(c =>
      `<span>${n(c.tamanhoL)} L · ${n(c.larguraCm)} × ${n(c.profundidadeCm)} cm</span>`).join('')}</div>`).join('')
    : 'Defina população, contentores e testada para organizar o depósito.';
  // Cada fluxo traz a sua memória. Só nos fluxos combinados falta dizer de onde vem cada parcela da soma.
  const parcelasDaSoma = resultado.combinado ? resultado.grupos.flatMap(g => Object.values(g.memorias)) : [];
  return `<h3>Resíduos sólidos · volumes de dimensionamento</h3>
    ${tabela(['Grupo', 'Fração', 'Volume (L)', `Contentores${fluxos.some(f => f.sugerido) ? '' : ' adotados'}`, 'Alternativas'], linhas)}
    ${fluxos.map(f => paragrafo(f.memoria)).join('')}
    <h3>Depósito · organização preliminar</h3>
    ${quadroDoDeposito(deposito)}
    <p class="ajuda">Manobra: ${n(deposito.manobraM)} m. Recuo para caminhão: ${e(escreverRecuo(deposito))}. Croqui esquemático, sem escala.</p>
    <div class="croqui">${croqui}</div>${parcelasDaSoma.map(paragrafo).join('')}`;
}

/**
 * A outra aba só aparece no aviso de que ainda tem pendências.
 * @param {ResultadoEstudo} resultado
 * @param {SecaoDoEstudo} qual
 */
export function renderizarResultado(resultado, qual) {
  const { pendencias, completo } = recorteDoResultado(resultado, qual), aviso = qual === 'agua' && avisoDoConsumo(resultado.consumo);
  const resumos = qual === 'residuos' ? resumo('População de resíduos', resultado.residuos?.populacao, 'pessoas') : `
    ${resumo('População de água', resultado.consumo?.pessoasAgua, 'pessoas')}
    ${resumo('Consumo estimado', resultado.consumo?.estimadoLdia, 'L/dia')}
    ${resumo('Consumo adotado', resultado.consumo?.adotadoLdia, 'L/dia')}`;
  return `<p class="situacao${completo ? ' ok' : ''}">
      ${completo ? (resultado.completo ? 'Cálculo atualizado — confira critérios e premissas'
        : 'Seção calculada; estudo integrado PRELIMINAR — confira as outras abas.') : 'PRELIMINAR — existem pendências ou capacidade insuficiente'}</p>
    <div class="resumos">${resumos}</div>${aviso ? `<p class="aviso aviso-atencao">${e(aviso)}.</p>` : ''}
    ${quadroDePendencias(pendencias)}${qual === 'residuos' ? residuos(resultado.residuos ?? {}) : agua(resultado)}`;
}
