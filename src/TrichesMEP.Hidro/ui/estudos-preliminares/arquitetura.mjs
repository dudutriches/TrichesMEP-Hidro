// A arquitetura lida do modelo dentro do estudo: como uma prévia entra, o que cada linha revisada contribui e o que
// a revisão ainda deve antes de o estudo fechar. Dados lidos e dados adotados permanecem separados; aplicar e
// consolidar são ações explícitas.
import { ocupacoes, CRITERIO_PERSONALIZADO, CRITERIO_RESIDENCIAL } from './catalogo.mjs';
import { completarEstudo, completarAmbiente, copiar, adocaoVazia, contagemZerada, parcelaImportada, numeroNaoNegativo } from './documento.mjs';
import { semAcentos } from './rotulos.mjs';

// ---------- O que uma linha revisada significa ----------

const criteriosPorArea = new Set(ocupacoes.filter(regra => regra.baseLabel === 'm² de área').map(regra => regra.id));

/** Como a tela e as pendências chamam a linha: pelo nome lido ou, sem nome, pela identidade. */
export const nomeDaLinha = linha => linha.lido.nome || linha.id;
/** A linha entra nas contas quando está marcada para incluir e não foi classificada como "ignorar". */
export const linhaConta = linha => Boolean(linha.adotado.incluir) && linha.adotado.uso !== 'ignorar';
export const criterioDoDormitorio = adotado => adotado.criterio || CRITERIO_RESIDENCIAL;
export const dormitoriosValidos = adotado => Number.isSafeInteger(adotado.dormitorios) && adotado.dormitorios >= 0;
export const unidadeInformada = adotado => String(adotado.unidadeId ?? '').trim();
/** Em critérios por área, a quantidade não digitada é a área adotada. */
export const quantidadeDaOcupacao = adotado => adotado.quantidade ?? (criteriosPorArea.has(adotado.criterio) ? adotado.areaM2 : null);
/** Complemento de consumo que recebe a área de cada uso. */
export const COMPLEMENTO_DO_USO = { areaComum: 'areasComunsM2', loja: 'lojasM2' };

/**
 * Linhas que repetem, na mesma origem, o GUID IFC de outra linha que conta.
 * A consolidação aproveita a primeira ocorrência e recusa as seguintes; a estimativa e o cálculo pela origem
 * selecionada não aproveitam nenhuma. As duas políticas são anteriores a este módulo e só diferem em estudo que já
 * tem a pendência do GUID; igualá-las muda os números desse estudo.
 */
export function identidadesRepetidas(linhasQueContam) {
  const primeira = new Map(), todas = new Set(), depoisDaPrimeira = new Set();
  for (const linha of linhasQueContam) {
    if (!linha.origem.ifcGuid) continue;
    const identidade = `${linha.origem.fonteId}|${linha.origem.ifcGuid}`;
    if (!primeira.has(identidade)) { primeira.set(identidade, linha); continue; }
    todas.add(primeira.get(identidade)).add(linha);
    depoisDaPrimeira.add(linha);
  }
  return { todas, depoisDaPrimeira };
}

/** Conta unidades de 1 a 4 dormitórios a partir de pares [unidade, dormitórios]; as demais pedem adoção manual. */
export function contarUnidades(dormitoriosPorUnidade) {
  const unidades = contagemZerada(), foraDaFaixa = [];
  for (const [unidade, dormitorios] of dormitoriosPorUnidade) {
    if (dormitorios >= 1 && dormitorios <= 4) unidades[`u${dormitorios}`]++;
    else foraDaFaixa.push(`A unidade ${unidade} tem ${dormitorios} dormitórios. Adote e justifique a população de resíduos.`);
  }
  return { unidades, foraDaFaixa };
}

// ---------- Prévia ----------

/** A prévia não pode entrar no estudo; a mensagem é para o usuário. */
export class PreviaRecusada extends Error {}

function conferirPrevia(previa) {
  if (!previa || !Array.isArray(previa.ambientes) || !Array.isArray(previa.fontes))
    throw new PreviaRecusada('A prévia não contém ambientes e fontes válidos.');
  const ids = new Set();
  for (const linha of previa.ambientes) {
    if (!linha || typeof linha.id !== 'string' || !linha.id || ids.has(linha.id))
      throw new PreviaRecusada('A prévia contém identidade ausente ou duplicada.');
    ids.add(linha.id);
  }
}

/** Naturezas da área lida que se adotam sem confirmação: a líquida e a do Room (LeituraDaArquitetura, no C#). */
export const AREAS_CONFIAVEIS = ['liquida', 'ambiente_revit'];

// Da leitura só se adota sozinho o que é seguro: o nome sugere dormitório, e a área vale quando é líquida ou de Room.
function adotarLinhaLida(lida) {
  const linha = copiar(lida), lido = linha.lido ?? {};
  const dormitorio = /\b(dormitorio|quarto|suite)\b/.test(semAcentos(lido.nome));
  const areaConfiavel = AREAS_CONFIAVEIS.includes(lido.area?.natureza);
  linha.adotado = { ...adocaoVazia(), incluir: linha.adotado?.incluir !== false, uso: dormitorio ? 'dormitorio' : null,
    areaM2: areaConfiavel ? lido.area?.valorM2 ?? null : null, dormitorios: dormitorio ? 1 : null, unidadeId: lido.unidade ?? null };
  return linha;
}

/** As linhas que a prévia traria para um estudo sem correções, já com a adoção inicial. */
export function linhasDaPrevia(previa) {
  conferirPrevia(previa);
  return previa.ambientes.map(lida => completarAmbiente(adotarLinhaLida(lida)));
}

// Qualquer diferença no que foi lido conta como origem alterada, inclusive de formato: a comparação é do registro inteiro.
const mesmoLido = (a, b) => JSON.stringify(a.lido) === JSON.stringify(b.lido);

/** O que a prévia muda nas origens que ela relê. */
export function compararComPrevia(estudo, previa) {
  const lidas = previa.ambientes ?? [], origens = new Set((previa.fontes ?? []).map(f => f.id));
  const anteriores = estudo.ambientes.filter(a => origens.has(a.origem.fonteId));
  const porId = new Map(anteriores.map(a => [a.id, a])), idsLidos = new Set(lidas.map(a => a.id));
  const novos = lidas.filter(a => !porId.has(a.id)).length;
  const alterados = lidas.filter(a => porId.has(a.id) && !mesmoLido(porId.get(a.id), a)).length;
  const retirados = anteriores.filter(a => !idsLidos.has(a.id)).length;
  return { origens, anteriores, porId, novos, alterados, retirados, iguais: novos + alterados + retirados === 0 };
}

/** Substitui no estudo as linhas das origens relidas. Releitura igual preserva as correções; diferente, só com autorização. */
export function aplicarPrevia(estudo, previa, substituirCorrecoes = false) {
  conferirPrevia(previa);
  const novo = completarEstudo(estudo);
  const { origens, anteriores, porId, iguais } = compararComPrevia(novo, previa);
  if (!iguais && anteriores.length && !substituirCorrecoes)
    throw new PreviaRecusada('A origem mudou. Confirme a substituição dos dados importados e das correções antes de aplicar.');

  // Quem marca as origens a reler é o C#, ao abrir o arquivo; aqui só sai da lista o que acabou de ser relido.
  const desatualizadas = novo.coleta.fontesDesatualizadas.filter(id => !origens.has(id));
  const importadas = linhasDaPrevia(previa).map(linha => {
    const anterior = porId.get(linha.id);
    return iguais && anterior ? { ...linha, adotado: copiar(anterior.adotado) } : linha;
  });
  novo.ambientes = [...novo.ambientes.filter(a => !origens.has(a.origem.fonteId)), ...importadas];
  novo.coleta = { ...novo.coleta,
    fontes: [...novo.coleta.fontes.filter(f => !origens.has(f.id)), ...copiar(previa.fontes)],
    coletadoUtc: previa.coletadoUtc ?? null, revalidada: false,
    exigeRecoleta: desatualizadas.length > 0, fontesDesatualizadas: desatualizadas,
    leituraParcialConfirmada: false,
    pendencias: [], avisos: [...new Map([...novo.coleta.avisos, ...copiar(previa.pendencias ?? [])].map(p => [JSON.stringify(p), p])).values()],
  };
  novo.coleta.ocorrenciasDistintasConfirmadas = novo.coleta.fontes.length <= 1;
  return novo;
}

// ---------- Revisão e consolidação ----------

const CAMPO_RECONSOLIDAR = 'ambientes.reconsolidar';
const MENSAGEM_RECOLETA = 'Recolha e confira a arquitetura vinculada para atualizar este estudo aberto.';

/** Qualquer edição na revisão desfaz a consolidação anterior; a pendência fica até consolidar de novo. */
export function exigirReconsolidacao(estudo, mensagem = 'Revisão da arquitetura alterada. Confira e consolide os dados novamente.') {
  estudo.coleta.revalidada = false;
  estudo.coleta.pendencias = estudo.coleta.pendencias.filter(p => p.campo !== CAMPO_RECONSOLIDAR);
  estudo.coleta.pendencias.push({ campo: CAMPO_RECONSOLIDAR, mensagem });
}

/** Editar o adotado de uma linha retira a confirmação dela e pede nova consolidação. */
export function editarAdocao(estudo, indice, chave, valor) {
  const adotado = estudo.ambientes[indice].adotado;
  adotado.revisado = false;
  exigirReconsolidacao(estudo, 'Ambientes editados. Revise e consolide os dados novamente.');
  adotado[chave] = valor;
}

/** Mudar a justificativa da leitura parcial retira a conferência já dada. */
export function justificarLeitura(estudo, justificativa) {
  estudo.coleta.justificativaLeitura = justificativa;
  estudo.coleta.leituraParcialConfirmada = false;
  estudo.coleta.revalidada = false;
}

/**
 * Transforma as linhas revisadas de todas as origens em parcelas de população, complementos de consumo e contagem
 * de unidades guardados no estudo, e registra em coleta.pendencias o que impede a conclusão.
 */
export function consolidarAmbientes(estudo) {
  const novo = completarEstudo(estudo), pendencias = [], ocupacoesDoModelo = [], gruposDeDormitorios = new Map(), dormitoriosPorUnidade = new Map();
  const complementos = { areasComunsM2: 0, lojasM2: 0 };
  const residuosAdotados = numeroNaoNegativo(novo.residuos.populacao) && String(novo.residuos.justificativaPopulacao ?? '').trim().length > 0;
  const falhar = (campo, mensagem) => pendencias.push({ campo, mensagem });
  const contam = novo.ambientes.filter(linhaConta), repetidas = identidadesRepetidas(contam).depoisDaPrimeira;
  for (const linha of contam) {
    const a = linha.adotado, nome = nomeDaLinha(linha), fonteId = linha.origem.fonteId;
    if (repetidas.has(linha)) { falhar(`ambientes.${linha.id}.ifcGuid`, 'GUID IFC duplicado na mesma instância. Exclua a representação equivalente ou resolva a identidade antes de consolidar.'); continue; }
    if (!a.revisado) { falhar(`ambientes.${linha.id}`, `Revise o ambiente ${nome} antes de aplicar.`); continue; }
    if (a.uso === 'dormitorio') {
      if (!dormitoriosValidos(a)) { falhar(`ambientes.${linha.id}.dormitorios`, `Informe a quantidade de dormitórios de ${nome}.`); continue; }
      // Uma parcela por origem e critério: é o que deixa o cálculo escolher uma única origem depois.
      const criterio = criterioDoDormitorio(a);
      const coeficientes = criterio === CRITERIO_PERSONALIZADO ? { perBed: a.perBed ?? null, perCap: a.perCap ?? null } : {};
      const chave = JSON.stringify([fonteId ?? '', criterio, ...Object.values(coeficientes)]);
      if (!gruposDeDormitorios.has(chave)) gruposDeDormitorios.set(chave, { criterio, quantidade: 0, origemIds: [], ...coeficientes });
      gruposDeDormitorios.get(chave).quantidade += a.dormitorios;
      gruposDeDormitorios.get(chave).origemIds.push(linha.id);
      if (a.dormitorios > 0) {
        if (!unidadeInformada(a)) {
          if (!residuosAdotados) falhar(`ambientes.${linha.id}.unidadeId`, `Identifique a unidade de ${nome} ou adote uma população de resíduos justificada.`);
        } else {
          const unidade = `${fonteId ?? 'manual'}|${a.unidadeId}`, soma = dormitoriosPorUnidade.get(unidade) ?? { nome: String(a.unidadeId), dormitorios: 0 };
          soma.dormitorios += a.dormitorios;
          dormitoriosPorUnidade.set(unidade, soma);
        }
      }
    } else if (Object.hasOwn(COMPLEMENTO_DO_USO, a.uso)) {
      if (!numeroNaoNegativo(a.areaM2)) falhar(`ambientes.${linha.id}.areaM2`, `Informe a área adotada de ${nome}, em m².`);
      else complementos[COMPLEMENTO_DO_USO[a.uso]] += a.areaM2;
    } else if (a.uso === 'ocupacao') {
      const quantidade = quantidadeDaOcupacao(a);
      if (!a.criterio || !numeroNaoNegativo(quantidade)) falhar(`ambientes.${linha.id}.quantidade`, `Escolha o critério e a quantidade adotada de ${nome}.`);
      else ocupacoesDoModelo.push({ id: `modelo-${linha.id}`, descricao: nome, criterio: a.criterio, quantidade, repeticoes: 1, origemIds: [linha.id],
        ...(a.perBed != null ? { perBed: a.perBed } : {}), ...(a.perCap != null ? { perCap: a.perCap } : {}) });
    } else falhar(`ambientes.${linha.id}.uso`, `Classifique o uso de ${nome} ou exclua essa linha.`);
  }
  const dormitoriosDoModelo = [...gruposDeDormitorios].map(([chave, grupo]) =>
    ({ id: `modelo-dormitorios-${encodeURIComponent(chave)}`, descricao: 'Dormitórios do modelo', ...grupo, repeticoes: 1 }));
  const contagem = contarUnidades([...dormitoriosPorUnidade.values()].map(soma => [soma.nome, soma.dormitorios]));
  if (!residuosAdotados) for (const mensagem of contagem.foraDaFaixa) falhar('residuos.populacao', mensagem);

  novo.populacao.parcelas = [...novo.populacao.parcelas.filter(p => !parcelaImportada(p)), ...ocupacoesDoModelo, ...dormitoriosDoModelo];
  novo.consumo.complementosModelo = complementos;
  // A contagem adotada só acompanha o modelo enquanto ninguém a editou: diferir da contagem anterior do modelo já é edição.
  const anterior = novo.residuos.unidadesModelo;
  const editada = novo.residuos.unidadesEditadas === true || Object.keys(contagem.unidades).some(k => novo.residuos.unidades[k] !== anterior[k]);
  novo.residuos.unidadesEditadas = editada;
  novo.residuos.unidadesModelo = contagem.unidades;
  if (!editada) novo.residuos.unidades = copiar(contagem.unidades);

  if (novo.coleta.fontes.length > 1 && !novo.coleta.ocorrenciasDistintasConfirmadas)
    falhar('coleta.ocorrenciasDistintasConfirmadas', 'Confirme que as instâncias escolhidas representam partes distintas do empreendimento.');
  if (novo.coleta.exigeRecoleta) falhar('coleta.exigeRecoleta', MENSAGEM_RECOLETA);
  if (novo.coleta.avisos.length && (!novo.coleta.leituraParcialConfirmada || !String(novo.coleta.justificativaLeitura ?? '').trim()))
    falhar('coleta.leituraParcialConfirmada', 'A leitura registrou informações não obtidas ou a conferir. Complete os dados, descreva a conferência manual e confirme antes de consolidar.');
  novo.coleta.pendencias = pendencias;
  novo.coleta.revalidada = pendencias.length === 0;
  return novo;
}

/**
 * O que a arquitetura ainda deve para o estudo fechar. `temParcelaImportada` diz se o cálculo usou parcela vinda do
 * modelo. Um estudo que não usa a arquitetura em nenhum cálculo não chama esta função.
 */
export function pendenciasDaArquitetura(estudo, temParcelaImportada) {
  const { coleta, ambientes } = estudo, pendencias = [];
  const falhar = (campo, mensagem) => pendencias.push({ campo, mensagem });
  const temImportacao = temParcelaImportada || ambientes.length > 0;
  if (temImportacao && !coleta.fontes.length) falhar('coleta.fontes', 'Confirme a origem das parcelas importadas antes de concluir.');
  if (temImportacao && !coleta.revalidada) falhar('coleta.revalidada', 'Revalide os dados da arquitetura vinculada.');
  pendencias.push(...coleta.pendencias);
  if (coleta.exigeRecoleta) falhar('coleta.exigeRecoleta', MENSAGEM_RECOLETA);
  if (coleta.fontes.length) {
    if (!coleta.revalidada) falhar('coleta.revalidada', 'Revalide os dados da arquitetura vinculada.');
    if (coleta.fontes.length > 1 && !coleta.ocorrenciasDistintasConfirmadas)
      falhar('coleta.ocorrenciasDistintasConfirmadas', 'Confirme quais origens representam ocorrências distintas.');
  }
  for (const linha of ambientes) if (linha.adotado.incluir) {
    // O que a leitura apontou em cada linha fica na origem. Depois de revisar e consolidar, vale o que
    // coleta.pendencias registra, derivado dos valores adotados.
    if (!linha.adotado.revisado || !coleta.revalidada)
      pendencias.push(...linha.pendencias.map((p, i) => typeof p === 'string'
        ? { campo: `ambientes.${linha.id || ''}.diagnostico.${i}`, mensagem: p } : p));
    if (!linha.adotado.revisado) falhar(`ambientes.${linha.id || ''}.revisado`, 'Revise a ocorrência da arquitetura antes de concluir.');
  }
  return pendencias;
}
