// @ts-check
// Os nomes que a tela, o memorial, as memórias de cálculo e as pendências dão às coisas do estudo: frações e grupos de
// resíduos, reservatórios, critérios de ocupação e campos.
import { ocupacoes } from './catalogo.mjs';

/** @type {[string, string][]} Os critérios de ocupação como opções de seletor [id, nome]. */
export const OPCOES_DE_CRITERIO = ocupacoes.map(o => [o.id, o.label]);

/** Ordem em que os fluxos de resíduos aparecem. */
export const FRACOES = /** @type {const} */ (['rejeito', 'seco', 'vidro', 'organico']);
export const nomeDaFracao = { seco: 'Recicláveis secos', rejeito: 'Rejeito', organico: 'Orgânicos', vidro: 'Vidro' };
// O motor escreve a fração orgânica no singular nas memórias e na pendência da frequência; está assim nos memoriais já emitidos.
export const nomeDaFracaoNoCalculo = { ...nomeDaFracao, organico: 'Orgânico' };
export const nomeDoGrupoDeResiduos = { residencial: 'Residencial', comercial: 'Comercial', combinado: 'Combinado' };
/** @param {{ fracao: keyof typeof nomeDaFracao, grupo: keyof typeof nomeDoGrupoDeResiduos }} fluxo */
export const nomeDoFluxo = ({ fracao, grupo }) => `${nomeDaFracao[fracao]} · ${nomeDoGrupoDeResiduos[grupo]}`;
export const nomeDoReservatorio = { inf: 'Inferior', sup: 'Superior', unico: 'Único' };
export const nomeDoComplemento = { areasComuns: 'Áreas comuns', lojas: 'Lojas complementares', zeladoria: 'Zeladoria', lavanderia: 'Lavanderia' };
/** @type {Record<string, string>} A natureza da área lida, pelos valores que o C# grava (LeituraDaArquitetura). A área ausente não tem natureza. */
export const nomeDaNatureza = { liquida: 'líquida', ambiente_revit: 'Room do Revit', bruta: 'bruta', nao_identificada: 'natureza não identificada' };
/**
 * O botão que adota um tanque na aba Reservatórios, citado também na ajuda e na pendência que mandam usá-lo.
 * @param {keyof typeof nomeDoReservatorio} grupo
 */
export const botaoAdicionarTanque = grupo => `Adicionar tanque ${nomeDoReservatorio[grupo].toLowerCase()}`;

// O que "Aplicar população resíduos" grava quando usa as unidades. O cálculo a reconhece no estudo salvo: mudar o texto pede reconhecer também o antigo.
export const JUSTIFICATIVA_PELAS_UNIDADES = 'Critério residencial por unidades de 1/2/3/4 dormitórios da referência.';

// Tanque ou contentor que ninguém escolheu: o cálculo sugere um, e nenhum lugar o chama de adotado.
export const SUGESTAO = 'Sugestão do cálculo, ainda não adotada pelo responsável';
/** Para totais e resumos em que alguma parte é sugestão. */
export const COM_SUGESTAO = 'Inclui sugestão do cálculo, ainda não adotada pelo responsável';
/** Nas abas em que se escolhe o tanque ou o contentor. */
export const USANDO_SUGESTAO = 'Usando sugestão do cálculo. As alternativas aparecem no resumo.';

/** Os campos de número do estudo, com o rótulo da tela. A pendência de cada um o chama pelo mesmo nome. */
export const CAMPOS = {
  populacaoManual: { pessoas: 'População informada (pessoas)', perCap: 'Consumo por pessoa (L/pessoa·dia)' },
  populacaoRegistrada: { adotadaAgua: 'População de água registrada (pessoas, informativo)', adotadaResiduos: 'População resíduos a transferir (pessoas, opcional)' },
  parcela: { quantidade: 'Quantidade da parcela', repeticoes: 'Repetições da parcela', perBed: 'Pessoas por unidade', perCap: 'Consumo por pessoa (L/dia)' },
  complementos: {
    areasComunsM2: 'Áreas comuns manuais (m²)', lojasM2: 'Lojas complementares manuais (m²)',
    lojasDivisor: 'Área por pessoa nas lojas (m²/pessoa)', zeladores: 'Zeladoria (pessoas)',
    zeladoriaLdiaPorPessoa: 'Consumo zeladoria (L/pessoa·dia, opcional)', lavanderiaMaquinas: 'Lavanderia (máquinas)',
    lavanderiaLmaquina: 'Lavanderia (L/máquina·dia)',
  },
  consumoAdotado: 'Consumo adotado (L/dia)',
  reservatorios: { dias: 'Autonomia (dias)', inferiorPercentual: 'Parcela inferior (%)', rtiL: 'RTI informada (L)' },
  tanque: { quantidade: 'Quantidade', utilL: 'Volume útil por tanque (L, opcional)' },
  residuos: { populacao: 'População residencial adotada para resíduos (pessoas)', testadaM: 'Testada do depósito (m)', alturaSacosM: 'Altura para sacos (m)' },
  comercial: { areaM2: 'Área comercial (m²)', vidroL: 'Vidro comercial informado (L)' },
  contentor: { tamanhoL: 'Capacidade por contentor (L)', quantidade: 'Quantidade de contentores' },
};
/** @param {number} dormitorios */
export const rotuloDasUnidades = dormitorios => `Unidades de ${dormitorios} dormitório${dormitorios > 1 ? 's' : ''}`;
/**
 * O campo de um item de lista leva o item na frente: "Tanque superior 1: quantidade".
 * @param {string} item @param {string} rotulo
 */
export const campoDoItem = (item, rotulo) => `${item}: ${rotulo[0].toLowerCase()}${rotulo.slice(1)}`;

/** @param {string | null | undefined} texto Nome digitado ou lido do modelo. */
export const semAcentos = texto => String(texto ?? '').normalize('NFD').replace(/[̀-ͯ]/g, '').toLowerCase();
