// @ts-check
// A arquitetura lida do modelo dentro do estudo: como uma prévia entra, o que cada linha revisada contribui e o que
// a revisão ainda deve antes de o estudo fechar. Dados lidos e dados adotados permanecem separados; aplicar e
// consolidar são ações explícitas.
import { ocupacoes, CRITERIO_PERSONALIZADO, CRITERIO_RESIDENCIAL } from './catalogo.mjs';
import { completarEstudo, completarAmbiente, copiar, adocaoVazia, contagemZerada, parcelaImportada, calculaPelasParcelas,
  numeroNaoNegativo, textoOuObjeto, mensagemDaPendencia, FAIXAS_DE_UNIDADE } from './documento.mjs';
import { semAcentos } from './rotulos.mjs';

/** @import { Adocao, Ambiente, AmbienteLido, Aviso, Coeficientes, Estudo, EstudoCompleto, Leitura, Parcela, Pendencia, Previa } from './documento.mjs' */

// ---------- O que uma linha revisada significa ----------

const criteriosPorArea = new Set(ocupacoes.filter(regra => regra.baseLabel === 'm² de área').map(regra => regra.id));
const criteriosDeDormitorio = new Set(ocupacoes.filter(regra => regra.dorm).map(regra => regra.id));

/** @param {Ambiente} ambiente Nome e número lidos, sem repetir o número que já encerra o nome, como em "Dormitório 101". */
export function tituloDoAmbiente({ id, lido }) {
  // O C# não confere os campos do estudo aberto: o número pode não ser texto.
  const nome = String(lido.nome ?? '').trim(), numero = String(lido.numero ?? '').trim();
  if (!nome || !numero) return nome || numero || id;
  const encerra = nome.endsWith(numero) && !/[\p{L}\p{N}]$/u.test(nome.slice(0, -numero.length));
  return encerra ? nome : `${nome} ${numero}`;
}

/** @param {string[]} nomes */
function repetidosEm(nomes) {
  const ordenados = [...nomes].sort();
  return new Set(ordenados.filter((nome, i) => nome === ordenados[i - 1]));
}

/**
 * O ambiente como as mensagens o chamam. A pendência não leva à linha da tabela: quando nome e número se repetem no
 * estudo, o pavimento vai junto; se ele também se repete, vai o elemento.
 * @param {Ambiente[]} ambientes Todos os do estudo: a tabela mostra também os que não contam.
 */
export function nomesNasMensagens(ambientes) {
  const titulosRepetidos = repetidosEm(ambientes.map(tituloDoAmbiente));
  /** @param {Ambiente} linha */
  const pavimento = linha => titulosRepetidos.has(tituloDoAmbiente(linha)) ? String(linha.lido.nivel ?? '').trim() : '';
  /** @param {Ambiente} linha */
  const lugar = linha => `${tituloDoAmbiente(linha)}|${pavimento(linha)}`;
  const lugaresRepetidos = repetidosEm(ambientes.map(lugar));
  /** @param {Ambiente} linha */
  return linha => {
    const { elementoId } = linha.origem;
    const complementos = [pavimento(linha), elementoId && lugaresRepetidos.has(lugar(linha)) ? `elemento ${elementoId}` : ''].filter(Boolean);
    return `${tituloDoAmbiente(linha)}${complementos.length ? ` (${complementos.join(', ')})` : ''}`;
  };
}

/**
 * A pendência que sai da linha leva o ambiente na frente. Na tabela, o nome dele já está em cima.
 * @param {string} nome
 * @param {string | Pendencia} pendencia
 */
export const mensagemComAmbiente = (nome, pendencia) => `${nome}: ${mensagemDaPendencia(pendencia)}`;

/** @param {Ambiente} linha Só entram nas contas linhas incluídas e sem a classificação "ignorar". */
export const linhaConta = linha => Boolean(linha.adotado.incluir) && linha.adotado.uso !== 'ignorar';
/** @param {Adocao} adotado Sem critério, vale o residencial. O de outra ocupação, que o estudo salvo pode trazer, não vale: null pede a escolha. */
export const criterioDoDormitorio = ({ criterio }) => !criterio ? CRITERIO_RESIDENCIAL : criteriosDeDormitorio.has(criterio) ? criterio : null;
/** @param {EstudoCompleto} estudo @param {Adocao} adotado Só a população de água usa o critério, e a manual não olha os ambientes. */
const faltaCriterioDoDormitorio = (estudo, adotado) => estudo.populacao.modo !== 'manual' && criterioDoDormitorio(adotado) === null;
/** @param {Adocao} adotado @returns {adotado is Adocao & { dormitorios: number }} */
export const dormitoriosValidos = adotado => adotado.dormitorios !== null && Number.isSafeInteger(adotado.dormitorios) && adotado.dormitorios >= 0;
/** @param {Adocao} adotado */
export const unidadeInformada = adotado => String(adotado.unidadeId ?? '').trim();
/** @param {Adocao} adotado Em critérios por área, a quantidade não digitada é a área adotada. Sem critério escolhido, ela ainda pode ser. */
export const quantidadeDaOcupacao = adotado => adotado.quantidade ?? (!adotado.criterio || criteriosPorArea.has(adotado.criterio) ? adotado.areaM2 : null);
/** Complemento de consumo que recebe a área de cada uso. */
export const COMPLEMENTO_DO_USO = /** @type {const} */ ({ areaComum: 'areasComunsM2', loja: 'lojasM2' });
/** @param {Adocao['uso']} uso @returns {uso is keyof typeof COMPLEMENTO_DO_USO} */
export const usoComplementar = uso => uso != null && Object.hasOwn(COMPLEMENTO_DO_USO, uso);

/**
 * Linhas que repetem, na mesma origem, o GUID IFC de outra linha que conta.
 * A consolidação aproveita a primeira ocorrência e recusa as seguintes; a estimativa e o cálculo pela origem
 * selecionada não aproveitam nenhuma. As duas políticas são anteriores a este módulo e só diferem em estudo que já
 * tem a pendência do GUID; igualá-las muda os números desse estudo.
 * @template {AmbienteLido} T
 * @param {T[]} linhasQueContam
 */
export function identidadesRepetidas(linhasQueContam) {
  /** @type {Map<string, T>} */
  const primeira = new Map();
  /** @type {Set<T>} */
  const todas = new Set();
  /** @type {Set<T>} */
  const depoisDaPrimeira = new Set();
  for (const linha of linhasQueContam) {
    if (!linha.origem?.ifcGuid) continue;
    const identidade = `${linha.origem.fonteId}|${linha.origem.ifcGuid}`;
    const original = primeira.get(identidade);
    if (!original) { primeira.set(identidade, linha); continue; }
    todas.add(original).add(linha);
    depoisDaPrimeira.add(linha);
  }
  return { todas, depoisDaPrimeira };
}

/**
 * A estimativa e os cálculos pela origem descartam todas as representações repetidas,
 * inclusive quando só uma delas é do uso que está sendo calculado.
 * @param {Ambiente[]} ambientes
 * @param {string} fonteId
 */
export function ambientesDaOrigem(ambientes, fonteId) {
  const linhas = ambientes.filter(linha => linha.origem.fonteId === fonteId && linhaConta(linha));
  return { linhas, repetidas: identidadesRepetidas(linhas).todas, nomeDe: nomesNasMensagens(ambientes) };
}

/**
 * A conta pelo modelo é de uma origem por vez: diz qual é e quais das lidas ficam de fora.
 * @param {EstudoCompleto['coleta']} coleta
 * @param {string} conta
 * @param {string} foraDe
 */
export function origemUnica({ fontes, fonteSelecionadaId }, conta, foraDe) {
  if (!fonteSelecionadaId || fontes.length < 2) return null;
  const usada = fontes.find(f => f.id === fonteSelecionadaId)?.nome ?? 'a origem selecionada';
  const guardadas = fontes.filter(f => f.id !== fonteSelecionadaId).map(f => f.nome ?? f.id);
  return `${conta} usa só ${usada}. Ficam guardadas, fora ${foraDe}: ${guardadas.join(', ')}.`;
}

/** @param {EstudoCompleto} estudo Só com a base da população no modelo. */
export const avisoDeOrigemUnica = ({ populacao, coleta }) =>
  populacao.modo === 'modelo' ? origemUnica(coleta, 'O cálculo', 'da população, do consumo e dos resíduos') : null;

/**
 * Se o que é destas origens entra no cálculo. Sem origem escolhida, ou sem saber de quem é, entra.
 * @param {EstudoCompleto} estudo
 * @param {string[]} [origens]
 */
export function entraNoCalculo(estudo, origens) {
  const { fonteSelecionadaId } = estudo.coleta;
  return calculaPelasParcelas(estudo) || !fonteSelecionadaId || !origens?.length || origens.some(id => !id || id === fonteSelecionadaId);
}

/** @param {(string | Aviso)[]} itens As origens de todos. Se algum não diz as dele, vale o estudo inteiro. */
export function origensDe(itens) {
  const origens = itens.map(item => typeof item === 'string' ? undefined : item.origens);
  return origens.every(lista => Array.isArray(lista)) ? [...new Set(origens.flat())] : undefined;
}

/** @param {string} campo @param {string} mensagem @param {string[]} [origens] @returns {Pendencia} */
const pendenciaDe = (campo, mensagem, origens) => ({ campo, mensagem, ...(origens ? { origens } : {}) });

/** @param {Iterable<[string, number]>} dormitoriosPorUnidade Fora das faixas, a adoção é manual. */
export function contarUnidades(dormitoriosPorUnidade) {
  const unidades = contagemZerada(), foraDaFaixa = [];
  for (const [unidade, dormitorios] of dormitoriosPorUnidade) {
    const faixa = FAIXAS_DE_UNIDADE[dormitorios - 1];
    if (faixa) unidades[faixa]++;
    else foraDaFaixa.push(`A unidade ${unidade} tem ${dormitorios} dormitórios. Adote e justifique a população de resíduos.`);
  }
  return { unidades, foraDaFaixa };
}

// ---------- Prévia ----------

/** A prévia não pode entrar no estudo; a mensagem é para o usuário. */
export class PreviaRecusada extends Error {}

/** @param {Previa} previa */
function conferirPrevia(previa) {
  if (!previa || !Array.isArray(previa.ambientes) || !Array.isArray(previa.fontes))
    throw new PreviaRecusada('A prévia não contém ambientes e fontes válidos.');
  /** @type {Set<string>} */
  const ids = new Set();
  for (const linha of previa.ambientes) {
    if (!linha || typeof linha.id !== 'string' || !linha.id || ids.has(linha.id))
      throw new PreviaRecusada('A prévia contém identidade ausente ou duplicada.');
    ids.add(linha.id);
  }
}

/** Naturezas da área lida que se adotam sem confirmação: a líquida e a do Room (LeituraDaArquitetura, no C#). */
export const AREAS_CONFIAVEIS = ['liquida', 'ambiente_revit'];

// O nome tem de começar pelo do quarto: "Banho Suíte" e "Varanda Quarto 2" só o citam. Na frente cabe só o número, como em
// "1º Dormitório" e "01 - Quarto", ou "Master". O segundo "s" é o de "semissuíte".
// shortcut: "Suíte 1 - Closet" também passa; quem revisa a linha corrige, até a leitura trazer outro sinal do uso.
const NOME_DE_DORMITORIO = /^(?:\d+[ºª°oa]?[\s.–-]+)?(?:master\s+)?(?:(?:demi|semi)[\s-]*s?)?(?:dormitorio|dorm|quarto|suite)\b/;

// Da leitura só se adota sozinho o que é seguro: o nome sugere dormitório, e a área vale quando é líquida ou de Room.
/** @param {Leitura} lido @returns {Pick<Adocao, 'uso' | 'areaM2' | 'dormitorios' | 'unidadeId'>} */
function propostaDaLeitura(lido) {
  const dormitorio = NOME_DE_DORMITORIO.test(semAcentos(lido.nome).trim());
  const areaConfiavel = AREAS_CONFIAVEIS.includes(lido.area?.natureza ?? '');
  return { uso: dormitorio ? 'dormitorio' : null, areaM2: areaConfiavel ? lido.area?.valorM2 ?? null : null,
    dormitorios: dormitorio ? 1 : null, unidadeId: lido.unidade ?? null };
}

/** @param {AmbienteLido} lida */
function adotarLinhaLida(lida) {
  const linha = copiar(lida);
  linha.adotado = { ...adocaoVazia(), incluir: linha.adotado?.incluir !== false, ...propostaDaLeitura(linha.lido ?? {}) };
  return linha;
}

/**
 * A adoção de um ambiente que não mudou no modelo. O campo que ainda está como a leitura anterior o propôs recebe o que
 * a nova propõe de diferente; o que o projetista mudou fica, e nada lido antes se apaga.
 * @param {Ambiente} anterior
 * @param {Leitura} lido
 */
function conservarAdocao({ adotado: anterior, lido: lidoAntes }, lido) {
  const adotado = copiar(anterior), antes = propostaDaLeitura(lidoAntes), agora = propostaDaLeitura(lido);
  /** @param {keyof typeof agora} campo */
  const acompanha = campo => agora[campo] !== null && agora[campo] !== antes[campo] && adotado[campo] === antes[campo];
  if (acompanha('areaM2')) adotado.areaM2 = agora.areaM2;
  if (acompanha('unidadeId')) adotado.unidadeId = agora.unidadeId;
  // Área e unidade são dados do modelo; o uso pelo nome é só um palpite, e quem revisou a linha não o viu.
  if (acompanha('uso')) {
    adotado.uso = agora.uso;
    adotado.dormitorios ??= agora.dormitorios;
    adotado.revisado = false;
  }
  return adotado;
}

/**
 * A linha que não mudou no modelo conserva a adoção. Se só mudou a duplicidade, reavalie a inclusão e peça nova revisão
 * sem perder área, uso ou outras escolhas do projetista.
 * @param {EstudoCompleto} estudo
 * @param {Previa} previa
 */
export function linhasDaPrevia(estudo, previa) {
  conferirPrevia(previa);
  return adotarLinhas(previa, compararComPrevia(estudo, previa));
}

/** @param {Previa} previa @param {ReturnType<typeof compararComPrevia>} comparacao */
function adotarLinhas(previa, { porId, conflitosAlterados }) {
  return previa.ambientes.map(lida => {
    const linha = completarAmbiente(adotarLinhaLida(lida)), anterior = porId.get(linha.id);
    if (!anterior || !mesmoNoModelo(anterior, linha)) return linha;
    const adotado = conservarAdocao(anterior, linha.lido);
    if (conflitosAlterados.has(linha.id)) {
      adotado.incluir = linha.adotado.incluir && !adotado.exclusaoManual;
      adotado.revisado = false;
    }
    return { ...linha, adotado };
  });
}

// O ambiente mudou se mudou o que o modelo guarda dele. Nome, número, pavimento, área e unidade são deduzidos dos
// parâmetros e mudam também com a versão do plugin e com o parâmetro de unidade escolhido. Sem parâmetros, vale tudo o que foi lido.
/** @param {Leitura} [lido] */
const dadosDoModelo = lido => JSON.stringify(lido?.parametros ? [lido.parametros, lido.faseId, lido.opcaoId] : lido);
/** @param {Ambiente} a @param {AmbienteLido} b */
const mesmoNoModelo = (a, b) => dadosDoModelo(a.lido) === dadosDoModelo(b.lido);

/** @param {EstudoCompleto} estudo @param {Previa} previa */
export function compararComPrevia(estudo, previa) {
  const lidas = previa.ambientes ?? [], origens = new Set((previa.fontes ?? []).map(f => f.id));
  const anteriores = estudo.ambientes.filter(a => origens.has(a.origem.fonteId));
  const porId = new Map(anteriores.map(a => [a.id, a])), idsLidos = new Set(lidas.map(a => a.id));
  // O coletor exclui todas as ocorrências conflitantes sem mudar "lido". Compare inclusive as excluídas.
  const antes = identidadesRepetidas(anteriores).todas, agora = identidadesRepetidas(lidas).todas;
  const conflitosAlterados = new Set(lidas.filter(a => {
    const anterior = porId.get(a.id);
    return anterior && antes.has(anterior) !== agora.has(a);
  }).map(a => a.id));
  const novos = lidas.filter(a => !porId.has(a.id)).length;
  const alterados = lidas.filter(a => {
    const anterior = porId.get(a.id);
    return anterior && (conflitosAlterados.has(a.id) || !mesmoNoModelo(anterior, a));
  }).length;
  const retirados = anteriores.filter(a => !idsLidos.has(a.id)).length;
  const avisoDeConflito = conflitosAlterados.size
    ? 'A duplicidade de GUID IFC mudou. Confira a inclusão dos ambientes afetados e revise os que devem entrar no cálculo.'
    : '';
  return { origens, porId, novos, alterados, retirados, conflitosAlterados, avisoDeConflito };
}

/**
 * Alterações na leitura, mudanças de conflito de GUID e retiradas pedem autorização.
 * @param {Estudo} estudo
 * @param {Previa} previa
 */
export function aplicarPrevia(estudo, previa, substituirCorrecoes = false) {
  conferirPrevia(previa);
  const novo = completarEstudo(estudo);
  const comparacao = compararComPrevia(novo, previa);
  const { origens, alterados, retirados, avisoDeConflito } = comparacao;
  if (alterados + retirados > 0 && !substituirCorrecoes) {
    const motivo = avisoDeConflito ? `${avisoDeConflito} Confira os ambientes alterados (${alterados}) e os retirados (${retirados}).`
      : `A origem mudou: perdem as correções os ambientes alterados (${alterados}) e os retirados (${retirados}).`;
    throw new PreviaRecusada(`${motivo} Marque “Autorizar substituir correções adotadas” para aplicar.`);
  }

  // Quem marca as origens a reler é o C#, ao abrir o arquivo; aqui só sai da lista o que acabou de ser relido.
  const desatualizadas = novo.coleta.fontesDesatualizadas.filter(id => !origens.has(id));
  const importadas = adotarLinhas(previa, comparacao);
  // Cada aviso guarda as origens da leitura que o gerou e sai quando todas elas são relidas; o gravado antes desse
  // registro conta como de todas as origens que o estudo tinha.
  const todas = novo.coleta.fontes.map(f => f.id), lidas = [...origens].filter(id => typeof id === 'string');
  /** @param {string | Aviso} aviso */
  const relido = aviso => (typeof aviso !== 'string' && Array.isArray(aviso.origens) ? aviso.origens : todas).every(id => origens.has(id));
  /** @param {Pendencia} pendencia @returns {Pendencia[]} A que fica só com as origens que não foram relidas. */
  const semRelidas = pendencia => {
    const restantes = (pendencia.origens ?? todas).flatMap(id => id === undefined || origens.has(id) ? [] : id);
    return restantes.length ? [{ ...pendencia, origens: restantes }] : [];
  };
  /** @type {Aviso[]} */
  const avisos = copiar(previa.pendencias ?? []).filter(textoOuObjeto)
    .map(p => typeof p === 'string' ? { mensagem: p, origens: lidas } : { ...p, origens: lidas });
  const conservados = novo.coleta.avisos.filter(a => !relido(a));
  // A conferência manual é uma só: a origem que ficou com aviso também a perde.
  desfazerConsolidacao(novo, CAMPO_CONSOLIDAR, MENSAGEM_CONSOLIDAR, origensDe([{ mensagem: '', origens: lidas }, ...conservados]));
  novo.ambientes = [...novo.ambientes.filter(a => !origens.has(a.origem.fonteId)), ...importadas];
  novo.coleta = { ...novo.coleta,
    fontes: [...novo.coleta.fontes.filter(f => !origens.has(f.id)), ...copiar(previa.fontes)],
    coletadoUtc: previa.coletadoUtc ?? null,
    exigeRecoleta: desatualizadas.length > 0, fontesDesatualizadas: desatualizadas,
    leituraParcialConfirmada: false,
    pendencias: novo.coleta.pendencias.flatMap(p => p.campo === CAMPO_CONSOLIDAR ? p : semRelidas(p)),
    avisos: [...new Map([...conservados, ...avisos].map(p => [JSON.stringify(p), p])).values()],
  };
  novo.coleta.ocorrenciasDistintasConfirmadas = novo.coleta.fontes.length <= 1;
  return novo;
}

// ---------- Revisão e consolidação ----------

const CAMPO_CONSOLIDAR = 'coleta.revalidada', CAMPO_RECONSOLIDAR = 'ambientes.reconsolidar';
const MENSAGEM_CONSOLIDAR = 'Arquitetura por consolidar. Revise os ambientes e clique em “Consolidar dados revisados”.';
const MENSAGEM_RECOLETA = 'Recolha e confira a arquitetura vinculada para atualizar este estudo aberto.';

/**
 * A consolidação destas origens deixa de valer; sem elas, a de todas. O último pedido substitui o anterior e cobra também
 * as origens dele.
 * @param {EstudoCompleto} estudo
 * @param {string} campo
 * @param {string} mensagem
 * @param {string[]} [origens]
 */
function desfazerConsolidacao({ coleta }, campo, mensagem, origens) {
  const cobradas = origensDe([...coleta.pendencias.filter(p => p.campo === campo), { mensagem, origens }]);
  coleta.revalidada = false;
  coleta.pendencias = [...coleta.pendencias.filter(p => p.campo !== campo), pendenciaDe(campo, mensagem, cobradas)];
}

/** @param {EstudoCompleto} estudo @param {string} [mensagem] @param {string[]} [origens] Qualquer edição na revisão desfaz a consolidação anterior. */
export const exigirReconsolidacao = (estudo, mensagem = 'Revisão da arquitetura alterada. Confira e consolide os dados novamente.', origens) =>
  desfazerConsolidacao(estudo, CAMPO_RECONSOLIDAR, mensagem, origens);

/**
 * Editar o adotado de uma linha retira a confirmação dela e pede nova consolidação.
 * @template {keyof Adocao} K
 * @param {EstudoCompleto} estudo
 * @param {number} indice
 * @param {K} chave
 * @param {Adocao[K]} valor
 */
export function editarAdocao(estudo, indice, chave, valor) {
  const { adotado, origem } = estudo.ambientes[indice];
  adotado.revisado = false;
  exigirReconsolidacao(estudo, 'Ambientes editados. Revise e consolide os dados novamente.', origem.fonteId ? [origem.fonteId] : undefined);
  adotado[chave] = valor;
  if (chave === 'incluir') {
    if (adotado.incluir) delete adotado.exclusaoManual;
    else adotado.exclusaoManual = true;
  }
  // O dormitório só tem os critérios por dormitório: o que veio de outra ocupação não vale, e a tela não o mostraria.
  if (chave === 'uso' && valor === 'dormitorio' && criterioDoDormitorio(adotado) === null) delete adotado.criterio;
}

/** @param {EstudoCompleto} estudo @param {string} justificativa */
export function justificarLeitura(estudo, justificativa) {
  estudo.coleta.justificativaLeitura = justificativa;
  estudo.coleta.leituraParcialConfirmada = false;
  exigirReconsolidacao(estudo, undefined, origensDe(estudo.coleta.avisos));
}

/**
 * O que as linhas revisadas de todas as origens somam agora (parcelas de população, complementos de consumo e contagem
 * de unidades) e o que falta às que não entram.
 * @param {EstudoCompleto} estudo
 */
export function somarAmbientes(estudo) {
  /** @type {Pendencia[]} */
  const pendencias = [];
  /** @type {Parcela[]} */
  const ocupacoesDoModelo = [];
  /** @type {Map<string, Coeficientes & { criterio: string, quantidade: number, origemIds: string[] }>} */
  const gruposDeDormitorios = new Map();
  /** @type {Map<string, { nome: string, dormitorios: number, origens?: string[] }>} */
  const dormitoriosPorUnidade = new Map();
  const complementos = { areasComunsM2: 0, lojasM2: 0 };
  const residuosAdotados = numeroNaoNegativo(estudo.residuos.populacao) && String(estudo.residuos.justificativaPopulacao ?? '').trim().length > 0;
  const contam = estudo.ambientes.filter(linhaConta), repetidas = identidadesRepetidas(contam).depoisDaPrimeira, nomeDe = nomesNasMensagens(estudo.ambientes);
  for (const linha of contam) {
    const a = linha.adotado, nome = nomeDe(linha), fonteId = linha.origem.fonteId, origens = fonteId ? [fonteId] : undefined;
    /** @param {string} campo @param {string} mensagem */
    const falhar = (campo, mensagem) => pendencias.push(pendenciaDe(campo, mensagem, origens));
    if (repetidas.has(linha)) { falhar(`ambientes.${linha.id}.ifcGuid`, `GUID IFC de ${nome} duplicado na mesma instância. Exclua a representação equivalente ou resolva a identidade antes de consolidar.`); continue; }
    if (!a.revisado) { falhar(`ambientes.${linha.id}`, `Revise o ambiente ${nome} antes de aplicar.`); continue; }
    if (a.uso === 'dormitorio') {
      if (!dormitoriosValidos(a)) { falhar(`ambientes.${linha.id}.dormitorios`, `Informe a quantidade de dormitórios de ${nome}${Number.isInteger(a.dormitorios ?? 0) ? '' : ', em número inteiro'}.`); continue; }
      if (faltaCriterioDoDormitorio(estudo, a)) falhar(`ambientes.${linha.id}.criterio`, `Escolha o critério de ${nome}.`);
      const criterio = criterioDoDormitorio(a);
      if (criterio !== null) {
        // Uma parcela por origem e critério: é o que deixa o cálculo escolher uma única origem depois.
        const coeficientes = criterio === CRITERIO_PERSONALIZADO ? { perBed: a.perBed ?? null, perCap: a.perCap ?? null } : {};
        const chave = JSON.stringify([fonteId ?? '', criterio, ...Object.values(coeficientes)]);
        let grupo = gruposDeDormitorios.get(chave);
        if (!grupo) {
          grupo = { criterio, quantidade: 0, origemIds: [], ...coeficientes };
          gruposDeDormitorios.set(chave, grupo);
        }
        grupo.quantidade += a.dormitorios;
        grupo.origemIds.push(linha.id);
      }
      if (a.dormitorios > 0) {
        const idUnidade = unidadeInformada(a);
        if (!idUnidade) {
          if (!residuosAdotados) falhar(`ambientes.${linha.id}.unidadeId`, `Identifique a unidade de ${nome} ou adote uma população de resíduos justificada.`);
        } else {
          const unidade = `${fonteId ?? 'manual'}|${idUnidade}`, soma = dormitoriosPorUnidade.get(unidade) ?? { nome: idUnidade, dormitorios: 0, origens };
          soma.dormitorios += a.dormitorios;
          dormitoriosPorUnidade.set(unidade, soma);
        }
      }
    } else if (usoComplementar(a.uso)) {
      if (!numeroNaoNegativo(a.areaM2)) falhar(`ambientes.${linha.id}.areaM2`, `Informe a área adotada de ${nome}, em m².`);
      else complementos[COMPLEMENTO_DO_USO[a.uso]] += a.areaM2;
    } else if (a.uso === 'ocupacao') {
      const quantidade = quantidadeDaOcupacao(a);
      if (!numeroNaoNegativo(quantidade)) falhar(`ambientes.${linha.id}.quantidade`, `${a.criterio ? 'Informe' : 'Escolha o critério e'} a quantidade adotada de ${nome}.`);
      else if (!a.criterio) falhar(`ambientes.${linha.id}.criterio`, `Escolha o critério de ${nome}.`);
      else ocupacoesDoModelo.push({ id: `modelo-${linha.id}`, descricao: tituloDoAmbiente(linha), criterio: a.criterio, quantidade, repeticoes: 1, origemIds: [linha.id],
        ...(a.perBed != null ? { perBed: a.perBed } : {}), ...(a.perCap != null ? { perCap: a.perCap } : {}) });
    } else falhar(`ambientes.${linha.id}.uso`, `Classifique o uso de ${nome} ou exclua essa linha.`);
  }
  const dormitoriosDoModelo = [...gruposDeDormitorios].map(([chave, grupo]) =>
    ({ id: `modelo-dormitorios-${encodeURIComponent(chave)}`, descricao: 'Dormitórios do modelo', ...grupo, repeticoes: 1 }));
  const somas = [...dormitoriosPorUnidade.values()];
  if (!residuosAdotados) for (const { nome, dormitorios, origens } of somas)
    for (const mensagem of contarUnidades([[nome, dormitorios]]).foraDaFaixa) pendencias.push(pendenciaDe('residuos.populacao', mensagem, origens));
  const { unidades } = contarUnidades(somas.map(soma => [soma.nome, soma.dormitorios]));
  return { parcelas: [...ocupacoesDoModelo, ...dormitoriosDoModelo], complementos, unidades, pendencias };
}

/**
 * Guarda no estudo a soma das linhas revisadas e registra em coleta.pendencias o que impede a conclusão.
 * @param {Estudo} estudo
 */
export function consolidarAmbientes(estudo) {
  const novo = completarEstudo(estudo), { parcelas, complementos, unidades, pendencias } = somarAmbientes(novo);
  /** @param {string} campo @param {string} mensagem @param {string[]} [origens] */
  const falhar = (campo, mensagem, origens) => pendencias.push(pendenciaDe(campo, mensagem, origens));
  novo.populacao.parcelas = [...novo.populacao.parcelas.filter(p => !parcelaImportada(p)), ...parcelas];
  novo.consumo.complementosModelo = complementos;
  // A contagem adotada só acompanha o modelo enquanto ninguém a editou, e a janela marca quando editam. Sem a marca no
  // arquivo, diferir da contagem anterior do modelo é edição; faixa ausente não é: o estudo ainda não tinha contagem.
  const anterior = novo.residuos.unidadesModelo;
  const editada = novo.residuos.unidadesEditadas
    ?? FAIXAS_DE_UNIDADE.some(k => novo.residuos.unidades[k] !== undefined && novo.residuos.unidades[k] !== anterior[k]);
  novo.residuos.unidadesEditadas = editada;
  novo.residuos.unidadesModelo = unidades;
  if (!editada) novo.residuos.unidades = copiar(unidades);

  if (calculaPelasParcelas(novo) && novo.coleta.fontes.length > 1 && !novo.coleta.ocorrenciasDistintasConfirmadas)
    falhar('coleta.ocorrenciasDistintasConfirmadas', 'Confirme que as instâncias escolhidas representam partes distintas do empreendimento.');
  if (novo.coleta.exigeRecoleta) falhar('coleta.exigeRecoleta', MENSAGEM_RECOLETA, novo.coleta.fontesDesatualizadas);
  if (novo.coleta.avisos.length && (!novo.coleta.leituraParcialConfirmada || !String(novo.coleta.justificativaLeitura ?? '').trim()))
    falhar('coleta.leituraParcialConfirmada', 'A leitura registrou informações não obtidas ou a conferir. Complete os dados, descreva a conferência manual e confirme antes de consolidar.', origensDe(novo.coleta.avisos));
  novo.coleta.pendencias = pendencias;
  novo.coleta.revalidada = pendencias.length === 0;
  return novo;
}

const CAMPO_DA_UNIDADE = /^(residuos\.populacao|ambientes\..*\.unidadeId)$/;

/** @param {EstudoCompleto} estudo Quem tira uma origem de `fontesDesatualizadas` é a releitura dela. */
const faltaReler = estudo => estudo.coleta.exigeRecoleta && entraNoCalculo(estudo, estudo.coleta.fontesDesatualizadas);

/**
 * O que a última consolidação deixou por resolver nas origens do cálculo e se ela ainda vale para elas. A unidade só faz falta aos resíduos, e adotar a
 * população deles a dispensa fora da revisão dos ambientes: a cobrança dela sai do estudo de agora, e não da guardada.
 * @param {EstudoCompleto} estudo
 */
export function situacaoDaConsolidacao(estudo) {
  const { coleta } = estudo;
  const pendencias = [...coleta.pendencias.filter(p => !CAMPO_DA_UNIDADE.test(p.campo)), ...somarAmbientes(estudo).pendencias.filter(p => CAMPO_DA_UNIDADE.test(p.campo))]
    .filter(p => entraNoCalculo(estudo, p.origens));
  return { pendencias, revalidada: coleta.revalidada || (!faltaReler(estudo) && coleta.pendencias.length > 0 && !pendencias.length) };
}

/**
 * O que a arquitetura ainda deve para o estudo fechar. `temParcelaImportada` diz se o cálculo usou parcela vinda do
 * modelo. Um estudo que não usa a arquitetura em nenhum cálculo não chama esta função.
 * @param {EstudoCompleto} estudo
 * @param {boolean} temParcelaImportada
 */
export function pendenciasDaArquitetura(estudo, temParcelaImportada) {
  const { coleta, ambientes } = estudo, nomeDe = nomesNasMensagens(ambientes), consolidacao = situacaoDaConsolidacao(estudo);
  /** @type {Pendencia[]} */
  const pendencias = [];
  /** @param {string} campo @param {string} mensagem */
  const falhar = (campo, mensagem) => pendencias.push({ campo, mensagem });
  const temImportacao = temParcelaImportada || ambientes.length > 0;
  if (temImportacao && !coleta.fontes.length) falhar('coleta.fontes', 'Confirme a origem das parcelas importadas antes de concluir.');
  if ((temImportacao || coleta.fontes.length) && !consolidacao.revalidada) falhar(CAMPO_CONSOLIDAR, MENSAGEM_CONSOLIDAR);
  pendencias.push(...consolidacao.pendencias);
  if (faltaReler(estudo)) falhar('coleta.exigeRecoleta', MENSAGEM_RECOLETA);
  if (calculaPelasParcelas(estudo) && coleta.fontes.length > 1 && !coleta.ocorrenciasDistintasConfirmadas)
    falhar('coleta.ocorrenciasDistintasConfirmadas', 'Confirme quais origens representam ocorrências distintas.');
  for (const linha of ambientes) {
    if (!linhaConta(linha) || !entraNoCalculo(estudo, [linha.origem.fonteId ?? ''])) continue;
    const nome = nomeDe(linha);
    // O que a leitura apontou em cada linha fica na origem. Depois de revisar e consolidar, vale o que
    // coleta.pendencias registra, derivado dos valores adotados.
    if (!linha.adotado.revisado || !consolidacao.revalidada)
      linha.pendencias.forEach((p, i) => falhar(typeof p === 'string' ? `ambientes.${linha.id || ''}.diagnostico.${i}` : p.campo, mensagemComAmbiente(nome, p)));
    // É o pedido da consolidação: o estudo salvo antes dele existir está consolidado sem a escolha.
    if (linha.adotado.uso === 'dormitorio' && faltaCriterioDoDormitorio(estudo, linha.adotado)) falhar(`ambientes.${linha.id}.criterio`, `Escolha o critério de ${nome}.`);
    if (!linha.adotado.revisado) falhar(`ambientes.${linha.id || ''}.revisado`, `Revise o ambiente ${nome} antes de concluir.`);
  }
  return pendencias;
}
