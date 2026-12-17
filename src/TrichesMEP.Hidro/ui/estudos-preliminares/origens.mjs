// @ts-check
// As origens de arquitetura que o C# oferece (projeto atual e vínculos) e o que se escolhe em cada uma antes de ler.

/**
 * @typedef {object} Selecao
 * @property {string} fonteId
 * @property {string | null} faseId
 * @property {string | null} opcaoId
 * @property {string | null} parametroUnidade
 * @property {string} [faseDefinidaPor]
 * @property {string} [opcaoDefinidaPor]
 */

/**
 * @typedef {{ id: string, nome: string }} Opcao
 * @typedef {object} Origem
 * @property {string} id
 * @property {string} nome
 * @property {string} [tipo]
 * @property {boolean} [carregado]
 * @property {Opcao[]} [fases]
 * @property {Opcao[]} [opcoes]
 * @property {string[] | null} [parametrosUnidade] null: a lista só vem sob pedido (sessao.descrever).
 * @property {Partial<Selecao>} [selecaoSugerida]
 */

/** @param {Origem} fonte Vínculo descarregado aparece na lista, mas não pode ser lido. */
export const carregada = fonte => fonte.carregado !== false;

/** `tipo` da origem que o C# reconhece como IFC importado (LeituraDaArquitetura.OrigemIfc). */
export const ORIGEM_IFC = 'IFC';

/**
 * As três escolhas de uma leitura. `chave` é o nome que o C# espera na seleção; `lista`, onde a origem traz as opções;
 * `definidaPor` guarda quem escolheu (a sugestão do C# ou o usuário) e volta com a prévia para a tela poder dizer.
 */
export const ESCOLHAS_DA_ORIGEM = /** @type {const} */ ([
  { chave: 'faseId', rotulo: 'Fase', lista: 'fases', definidaPor: 'faseDefinidaPor' },
  { chave: 'opcaoId', rotulo: 'Opção de projeto', lista: 'opcoes', definidaPor: 'opcaoDefinidaPor' },
  { chave: 'parametroUnidade', rotulo: 'Parâmetro de unidade', lista: 'parametrosUnidade', definidaPor: undefined },
]);

// Fases e opções vêm como { id, nome }; parâmetros de unidade, como texto.
/** @param {Opcao | string} opcao */
export const valorDaOpcao = opcao => typeof opcao === 'string' ? opcao : opcao.id ?? opcao.nome;
/** @param {Opcao | string} opcao */
export const rotuloDaOpcao = opcao => typeof opcao === 'string' ? opcao : opcao.nome ?? opcao.id;

/**
 * Seleção de uma origem a partir de uma proposta: a sugestão do C# (fase da vista, modelo principal) ou a seleção de
 * uma leitura anterior. Só vale o que ainda existe na origem; o resto fica por escolher.
 * @param {Origem} fonte
 * @param {Partial<Selecao>} [proposta]
 * @returns {Selecao}
 */
export function selecaoDaOrigem(fonte, proposta = fonte.selecaoSugerida ?? {}) {
  /** @type {Selecao} */
  const selecao = { fonteId: fonte.id, faseId: null, opcaoId: null, parametroUnidade: null };
  for (const { chave, lista, definidaPor } of ESCOLHAS_DA_ORIGEM) {
    const valor = proposta[chave];
    if (valor == null || !fonte[lista]?.some(opcao => valorDaOpcao(opcao) === valor)) continue;
    selecao[chave] = valor;
    if (definidaPor && valor && proposta[definidaPor]) selecao[definidaPor] = proposta[definidaPor];
  }
  return selecao;
}
