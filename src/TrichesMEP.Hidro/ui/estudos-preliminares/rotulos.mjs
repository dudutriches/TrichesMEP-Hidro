// @ts-check
// Os nomes que a tela, o memorial e as memórias de cálculo dão às coisas do estudo: frações e grupos de resíduos,
// reservatórios e critérios de ocupação.
import { ocupacoes } from './catalogo.mjs';

/** @type {[string, string][]} Os critérios de ocupação como opções de seletor [id, nome]. */
export const OPCOES_DE_CRITERIO = ocupacoes.map(o => [o.id, o.label]);

/** Ordem em que os fluxos de resíduos aparecem. */
export const FRACOES = /** @type {const} */ (['rejeito', 'seco', 'vidro', 'organico']);
export const nomeDaFracao = { seco: 'Recicláveis secos', rejeito: 'Rejeito', organico: 'Orgânicos', vidro: 'Vidro' };
// O motor escreve a fração orgânica no singular nas memórias e nas pendências; está assim nos memoriais já emitidos.
export const nomeDaFracaoNoCalculo = { ...nomeDaFracao, organico: 'Orgânico' };
export const nomeDoGrupoDeResiduos = { residencial: 'Residencial', comercial: 'Comercial', combinado: 'Combinado' };
export const nomeDoReservatorio = { inf: 'Inferior', sup: 'Superior', unico: 'Único' };
/**
 * O botão que adota um tanque na aba Reservatórios, citado também na ajuda e na pendência que mandam usá-lo.
 * @param {keyof typeof nomeDoReservatorio} grupo
 */
export const botaoAdicionarTanque = grupo => `Adicionar tanque ${nomeDoReservatorio[grupo].toLowerCase()}`;

// Tanque ou contentor que ninguém escolheu: o cálculo sugere um, e nenhum lugar o chama de adotado.
export const SUGESTAO = 'Sugestão do cálculo, ainda não adotada pelo responsável';
/** Para totais e resumos em que alguma parte é sugestão. */
export const COM_SUGESTAO = 'Inclui sugestão do cálculo, ainda não adotada pelo responsável';
/** Nas abas em que se escolhe o tanque ou o contentor. */
export const USANDO_SUGESTAO = 'Usando sugestão do cálculo. As alternativas aparecem no resumo.';

/** @param {string | null | undefined} texto Nome digitado ou lido do modelo. */
export const semAcentos = texto => String(texto ?? '').normalize('NFD').replace(/[̀-ͯ]/g, '').toLowerCase();
