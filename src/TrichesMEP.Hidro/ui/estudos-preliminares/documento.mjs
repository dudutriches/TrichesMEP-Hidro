// Dono do formato do estudo: o documento "TrichesMEP.EstudosPreliminares", schema 1, que o C# confere, grava e devolve.
// O motor, as telas e o memorial leem sempre um estudo completo: completarEstudo() decide o valor de cada chave
// ausente do formato. Ficam ausentes as que têm significado próprio (valoresDaAusencia) e as dos itens que o
// responsável cria; nessas, quem lê decide (tanque adotado sem `utilL` usa a capacidade nominal, em calculos.mjs).
// A página calcula e não guarda o resultado aqui: `resultado` é reservada pelo formato e o C# a grava sempre como null.
import { referencia } from './catalogo.mjs';

export const copiar = valor => structuredClone(valor);
export const ehObjeto = valor => valor !== null && typeof valor === 'object' && !Array.isArray(valor);
/** O que um campo numérico do estudo aceita: número finito, sem negativos. */
export const numeroNaoNegativo = n => typeof n === 'number' && Number.isFinite(n) && n >= 0;

/** Unidades residenciais de um a quatro dormitórios, na ordem em que o estudo as guarda. */
export const FAIXAS_DE_UNIDADE = ['u1', 'u2', 'u3', 'u4'];
export const contagemZerada = () => ({ u1: 0, u2: 0, u3: 0, u4: 0 });

/** Base da população de água. Sem `populacao.modo`, o estudo é anterior à escolha e calcula pelas parcelas guardadas. */
const MODOS_DA_POPULACAO = ['modelo', 'manual'];
export const calculaPelasParcelas = estudo => estudo.populacao.modo == null;
export const modoEscolhido = estudo => MODOS_DA_POPULACAO.includes(estudo.populacao.modo);

/** Grupos de reservatórios de cada configuração; a chave é a mesma de `reservatorios.adotados`. */
export const GRUPOS_DA_CONFIGURACAO = { dividido: ['inf', 'sup'], unico: ['unico'] };

/** Uma parcela de população veio da arquitetura quando aponta os ambientes de origem; as demais são digitadas. */
export const parcelaImportada = parcela => Array.isArray(parcela?.origemIds) && parcela.origemIds.length > 0;

/** As chaves de `ambiente.adotado` com o valor de quem ainda não adotou nada. `criterio`, `quantidade`, `perBed` e `perCap` só existem depois de adotados. */
export const adocaoVazia = () => ({ incluir: false, uso: null, areaM2: null, dormitorios: null, unidadeId: null, revisado: false });

const parcelaSemRepeticao = () => ({ repeticoes: 1, origemIds: [] });
/** Parcela digitada na tela: sem quantidade, porque ausência não é zero. */
export const novaParcela = (id, criterio, descricao) => ({ id, descricao, criterio, quantidade: null, ...parcelaSemRepeticao() });

export function novoEstudo() {
  return {
    tipo: 'TrichesMEP.EstudosPreliminares', schema: 1, nome: '',
    identificacao: { obra: '', cliente: '', responsavel: '', registro: '', art: '', endereco: '', revisao: '' },
    referencia: { ...referencia },
    coleta: { fontes: [], coletadoUtc: null, revalidada: false, exigeRecoleta: false, fontesDesatualizadas: [],
      ocorrenciasDistintasConfirmadas: false, leituraParcialConfirmada: false, justificativaLeitura: '', pendencias: [], avisos: [],
      fonteSelecionadaId: null },
    ambientes: [], populacao: { modo: 'modelo', manual: { pessoas: null, perCap: null }, parcelas: [], adotadaAgua: null, adotadaResiduos: null },
    consumo: {
      complementos: { areasComunsM2: 0, lojasM2: 0, lojasDivisor: 7.5, zeladores: 0, lavanderiaMaquinas: 0, lavanderiaLmaquina: 3000 },
      complementosModelo: { areasComunsM2: 0, lojasM2: 0 }, adotadoLdia: null,
    },
    reservatorios: { dias: 2, inferiorPercentual: 60, rtiL: 0, configuracao: 'dividido', adotados: { inf: null, sup: null, unico: null } },
    residuos: {
      populacao: null, justificativaPopulacao: '', unidades: contagemZerada(), unidadesModelo: contagemZerada(), unidadesEditadas: false,
      frequencias: { seco: 1, rejeito: 3, organico: 2 }, vidroIndicador: 4,
      regiaoNorte: false, coletaSeletivaVidro: true,
      comercial: { ativo: false, areaM2: 0, tipo: 1, frequencias: { seco: 1, rejeito: 6, organico: 2 }, vidroL: 0, combinar: false },
      testadaM: 0, alturaSacosM: 1.2, adotados: {},
    }, resultado: null,
  };
}

// O que cada chave vale quando falta no arquivo: o mesmo que no estudo novo, menos três ausências que têm significado
// próprio e por isso continuam ausentes.
//   populacao.modo: estudo anterior à escolha da base da população (ver calculaPelasParcelas);
//   residuos.unidades.u1…u4: sem nenhuma das quatro, a população de resíduos não foi informada, o que não é zero;
//   consumo.complementos.zeladoriaLdiaPorPessoa: ausente, acompanha o consumo per capita residencial do estudo.
// `tipo`, `schema` e `referencia` não são completados: sem eles o C# recusa o arquivo.
function valoresDaAusencia() {
  const padrao = novoEstudo();
  for (const chave of ['tipo', 'schema', 'referencia']) delete padrao[chave];
  delete padrao.populacao.modo;
  /** @type {{ unidades: Partial<ReturnType<typeof contagemZerada>> }} */
  const residuos = padrao.residuos;
  residuos.unidades = {};
  return padrao;
}

function completar(valor, padrao) {
  if (Array.isArray(padrao)) return Array.isArray(valor) ? valor : [];
  if (!ehObjeto(padrao)) return valor === undefined ? padrao : valor;
  const objeto = ehObjeto(valor) ? valor : {};
  for (const [chave, padraoDaChave] of Object.entries(padrao)) objeto[chave] = completar(objeto[chave], padraoDaChave);
  return objeto;
}

/** Cópia completa de qualquer estudo schema 1 aceito pelo C#, sem alterar o que ele significa. */
export function completarEstudo(documento) {
  const estudo = completar(copiar(ehObjeto(documento) ? documento : {}), valoresDaAusencia());
  // Uma origem que não é objeto vira uma origem vazia: quem a lê encontra só chaves ausentes, como já encontrava num
  // número, e ela continua contando como origem registrada.
  estudo.coleta.fontes = estudo.coleta.fontes.map(fonte => ehObjeto(fonte) ? fonte : {});
  listarTanquesAdotados(estudo.reservatorios);
  estudo.ambientes = estudo.ambientes.map(completarAmbiente);
  estudo.populacao.parcelas = completarParcelas(estudo.populacao.parcelas);
  return estudo;
}

/** Completa, no lugar, uma linha de ambiente: o que foi lido, de onde veio, o que foi adotado e o que a leitura apontou. */
export const completarAmbiente = linha => completar(linha, { origem: {}, lido: {}, adotado: adocaoVazia(), pendencias: [] });

/**
 * Só uma lista de parcelas de população. O que nela não é objeto vira uma parcela vazia, como o cálculo sempre o leu:
 * sem critério e sem quantidade, o que ele aponta como pendência.
 */
export const completarParcelas = parcelas => copiar(parcelas).map(parcela => completar(ehObjeto(parcela) ? parcela : {}, parcelaSemRepeticao()));

/** Chave de `residuos.adotados` para o contentor adotado à mão em um fluxo. */
export const chaveDoFluxo = (grupo, fracao) => `${grupo}:${fracao}`;

/** Só a seção de reservatórios, para quem calcula a reserva sem um estudo inteiro. */
export function completarReservatorios(entrada) {
  return listarTanquesAdotados(completar(copiar(ehObjeto(entrada) ? entrada : {}), valoresDaAusencia().reservatorios));
}

/** Só a seção de resíduos. */
export function completarResiduos(entrada) {
  return completar(copiar(ehObjeto(entrada) ? entrada : {}), valoresDaAusencia().residuos);
}

// Em `reservatorios.adotados`, null pede a sugestão automática e uma lista (mesmo vazia) é a adoção do responsável.
// Arquivos antigos guardavam um único tanque fora de lista. Item que não é tanque fica: o cálculo o aponta como
// "Configuração de tanque inválida." e a tela oferece removê-lo.
function listarTanquesAdotados(reservatorios) {
  for (const [grupo, adocao] of Object.entries(reservatorios.adotados))
    if (adocao != null && !Array.isArray(adocao)) reservatorios.adotados[grupo] = [adocao];
  return reservatorios;
}

/** Pendências e avisos vêm do C# como texto e da página como { campo, mensagem }. */
export const mensagemDaPendencia = pendencia => typeof pendencia === 'string' ? pendencia : pendencia.mensagem;

/** `identificacao.local` (ou `cidade`) não tem campo na tela: só entra por arquivo editado e sai na linha da assinatura. */
export const localDaAssinatura = identificacao => identificacao.local || identificacao.cidade;
