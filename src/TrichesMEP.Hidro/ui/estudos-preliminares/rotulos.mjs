// Os nomes que a tela, o memorial e as memórias de cálculo dão às coisas do estudo: frações e grupos de resíduos,
// reservatórios e critérios de ocupação.
import { ocupacoes } from './catalogo.mjs';

/** Os critérios de ocupação como opções de seletor: [id, nome]. */
export const OPCOES_DE_CRITERIO = ocupacoes.map(o => [o.id, o.label]);

/** Ordem em que os fluxos de resíduos aparecem. */
export const FRACOES = ['rejeito', 'seco', 'vidro', 'organico'];
export const nomeDaFracao = { seco: 'Recicláveis secos', rejeito: 'Rejeito', organico: 'Orgânicos', vidro: 'Vidro' };
// O motor escreve a fração orgânica no singular nas memórias e nas pendências; está assim nos memoriais já emitidos.
export const nomeDaFracaoNoCalculo = { ...nomeDaFracao, organico: 'Orgânico' };
export const nomeDoGrupoDeResiduos = { residencial: 'Residencial', comercial: 'Comercial', combinado: 'Combinado' };
export const nomeDoReservatorio = { inf: 'Inferior', sup: 'Superior', unico: 'Único' };

/** Texto sem acentos e em minúsculas, para comparar nomes digitados ou lidos do modelo. */
export const semAcentos = texto => String(texto ?? '').normalize('NFD').replace(/[̀-ͯ]/g, '').toLowerCase();
