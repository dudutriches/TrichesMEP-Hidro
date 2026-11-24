// As origens de arquitetura que o C# oferece (projeto atual e vínculos) e o que se escolhe em cada uma antes de ler.

/** Vínculo descarregado aparece na lista, mas não pode ser lido. */
export const carregada = fonte => fonte.carregado !== false;

/** `tipo` da origem que o C# reconhece como IFC importado (LeituraDaArquitetura.OrigemIfc). */
export const ORIGEM_IFC = 'IFC';

/**
 * As três escolhas de uma leitura. `chave` é o nome que o C# espera na seleção; `lista`, onde a origem traz as opções;
 * `definidaPor` guarda quem escolheu (a sugestão do C# ou o usuário) e volta com a prévia para a tela poder dizer.
 */
export const ESCOLHAS_DA_ORIGEM = [
  { chave: 'faseId', rotulo: 'Fase', lista: 'fases', definidaPor: 'faseDefinidaPor' },
  { chave: 'opcaoId', rotulo: 'Opção de projeto', lista: 'opcoes', definidaPor: 'opcaoDefinidaPor' },
  { chave: 'parametroUnidade', rotulo: 'Parâmetro de unidade', lista: 'parametrosUnidade' },
];

// Fases e opções vêm como { id, nome }; parâmetros de unidade, como texto.
export const valorDaOpcao = opcao => typeof opcao === 'string' ? opcao : opcao.id ?? opcao.nome;
export const rotuloDaOpcao = opcao => typeof opcao === 'string' ? opcao : opcao.nome ?? opcao.id;

/**
 * Seleção de uma origem a partir de uma proposta: a sugestão do C# (fase da vista, modelo principal) ou a seleção de
 * uma leitura anterior. Só vale o que ainda existe na origem; o resto fica por escolher.
 */
export function selecaoDaOrigem(fonte, proposta = fonte.selecaoSugerida ?? {}) {
  const selecao = { fonteId: fonte.id };
  for (const { chave, lista, definidaPor } of ESCOLHAS_DA_ORIGEM) {
    selecao[chave] = (fonte[lista] ?? []).map(valorDaOpcao).includes(proposta[chave]) ? proposta[chave] : null;
    if (definidaPor && selecao[chave] && proposta[definidaPor]) selecao[definidaPor] = proposta[definidaPor];
  }
  return selecao;
}
