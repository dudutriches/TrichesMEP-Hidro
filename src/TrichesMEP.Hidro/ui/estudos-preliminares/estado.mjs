// Dados do modelo e dados adotados permanecem separados. Aplicar e consolidar são ações explícitas.
import { calcularPopulacao } from './calculos.mjs';
const copiar = valor => structuredClone(valor);
const hash = 'FA254900C768E06D7499E555F09B2BAA9099F22BF726DF0206A97B0BA5297BA1';
const valido = n => typeof n === 'number' && Number.isFinite(n) && n >= 0;
const areaPorCriterio = new Set(['reuniaoSent', 'reuniaoPe', 'comercial', 'automotivo', 'mercado', 'deposito', 'areasAdmin']);
const contagens = () => ({ u1: 0, u2: 0, u3: 0, u4: 0 });

export function novoEstudo() {
  return {
    tipo: 'TrichesMEP.EstudosPreliminares', schema: 1, nome: '',
    identificacao: { obra: '', cliente: '', responsavel: '', registro: '', art: '', endereco: '', revisao: '' },
    referencia: { arquivo: 'recalque-potavel_49.html', sha256: hash, tabelasVersao: 'recalque-49' },
    coleta: { fontes: [], coletadoUtc: null, revalidada: false, exigeRecoleta: false, fontesDesatualizadas: [],
      ocorrenciasDistintasConfirmadas: false, leituraParcialConfirmada: false, justificativaLeitura: '', pendencias: [], avisos: [] },
    ambientes: [], populacao: { modo: 'modelo', manual: { pessoas: null, perCap: null }, parcelas: [], adotadaAgua: null, adotadaResiduos: null },
    consumo: {
      complementos: { areasComunsM2: 0, lojasM2: 0, lojasDivisor: 7.5, zeladores: 0, lavanderiaMaquinas: 0, lavanderiaLmaquina: 3000 },
      complementosModelo: { areasComunsM2: 0, lojasM2: 0 }, adotadoLdia: null,
    },
    reservatorios: { dias: 2, inferiorPercentual: 60, rtiL: 0, configuracao: 'dividido', adotados: { inf: null, sup: null, unico: null } },
    residuos: {
      populacao: null, justificativaPopulacao: '', unidades: contagens(), unidadesModelo: contagens(), unidadesEditadas: false,
      frequencias: { seco: 1, rejeito: 3, organico: 2 }, vidroIndicador: 4,
      regiaoNorte: false, coletaSeletivaVidro: true,
      comercial: { ativo: false, areaM2: 0, tipo: 1, frequencias: { seco: 1, rejeito: 6, organico: 2 }, vidroL: 0, combinar: false },
      testadaM: 0, alturaSacosM: 1.2,
    }, resultado: null,
  };
}

// Estimativa para a tela: não aplica a prévia, não confirma revisão nem grava resultados.
export function resumoPopulacaoModelo(estudo, previa = null) {
  const fonteId = estudo?.coleta?.fonteSelecionadaId;
  const pendencias = [], parcelas = [];
  const avisar = (campo, mensagem) => pendencias.push({ campo, mensagem });
  const resumo = { pessoasAgua: null, pendencias, parcial: false, totalAmbientes: 0, reconhecidos: 0, revisaoPendente: false };
  if (!fonteId) {
    avisar('coleta.fonteSelecionadaId', 'Escolha a arquitetura que será analisada.');
    return resumo;
  }
  let linhas = estudo.ambientes ?? [];
  if (previa?.fontes?.some(f => f.id === fonteId)) {
    try { linhas = aplicarPrevia(novoEstudo(), previa).ambientes; }
    catch (e) { avisar('coleta.previa', e.message); return { ...resumo, parcial: true }; }
    for (const p of previa.pendencias ?? [])
      avisar('coleta.previa', typeof p === 'string' ? p : p.mensagem ?? 'Leitura incompleta.');
  }
  linhas = linhas.filter(a => a.origem?.fonteId === fonteId && a.adotado?.incluir !== false && a.adotado?.uso !== 'ignorar');
  resumo.totalAmbientes = linhas.length;
  const guids = new Map();
  for (const a of linhas) if (a.origem?.ifcGuid) guids.set(a.origem.ifcGuid, (guids.get(a.origem.ifcGuid) ?? 0) + 1);
  for (const row of linhas) {
    const a = row.adotado ?? {}, nome = row.lido?.nome ?? row.id;
    resumo.revisaoPendente ||= !a.revisado;
    if (guids.get(row.origem?.ifcGuid) > 1) {
      avisar(`ambientes.${row.id}.ifcGuid`, `Identidade IFC repetida em ${nome}; não incluída na estimativa.`);
      continue;
    }
    for (const p of row.pendencias ?? [])
      avisar(`ambientes.${row.id}`, typeof p === 'string' ? p : p.mensagem ?? 'Dados a conferir.');
    if (a.uso === 'areaComum' || a.uso === 'loja') continue; // Complementos de consumo têm quadro próprio.
    let quantidade, criterio;
    if (a.uso === 'dormitorio') {
      quantidade = a.dormitorios; criterio = a.criterio || 'multifam';
      if (!Number.isSafeInteger(quantidade) || quantidade < 0) quantidade = null;
    } else if (a.uso === 'ocupacao') {
      quantidade = a.quantidade ?? (areaPorCriterio.has(a.criterio) ? a.areaM2 : null);
      criterio = a.criterio;
    } else {
      avisar(`ambientes.${row.id}.uso`, `Classifique ${nome} para completar a população.`);
      continue;
    }
    const parcela = { id: row.id, criterio, quantidade, repeticoes: 1, perBed: a.perBed, perCap: a.perCap };
    const r = calcularPopulacao([parcela]);
    if (r.ok) { parcelas.push(parcela); resumo.reconhecidos++; }
    else for (const p of r.pendencias) avisar(`ambientes.${row.id}`, `${nome}: ${p.mensagem}`);
  }
  if (parcelas.length) resumo.pessoasAgua = calcularPopulacao(parcelas).pessoasAgua;
  else avisar('populacao.modelo', 'População não determinada. Complete a leitura ou informe a população manualmente.');
  resumo.parcial = pendencias.length > 0;
  return resumo;
}

export function aplicarPrevia(estudo, previa, substituirCorrecoes = false) {
  if (!previa || !Array.isArray(previa.ambientes) || !Array.isArray(previa.fontes))
    throw new Error('A prévia não contém ambientes e fontes válidos.');
  const ids = new Set();
  for (const row of previa.ambientes) {
    if (!row || typeof row.id !== 'string' || !row.id || ids.has(row.id))
      throw new Error('A prévia contém identidade ausente ou duplicada.');
    ids.add(row.id);
  }
  const fontesNovas = new Set(previa.fontes.map(f => f.id));
  const antigas = estudo.ambientes.filter(a => fontesNovas.has(a.origem?.fonteId));
  const porId = new Map(antigas.map(a => [a.id, a]));
  const iguais = antigas.length === previa.ambientes.length && previa.ambientes.every(a =>
    porId.has(a.id) && JSON.stringify(porId.get(a.id).lido) === JSON.stringify(a.lido));
  if (!iguais && antigas.length && !substituirCorrecoes)
    throw new Error('A origem mudou. Confirme a substituição dos dados importados e das correções antes de aplicar.');

  const novo = copiar(estudo);
  const desatualizadas = new Set(novo.coleta.fontesDesatualizadas?.length ? novo.coleta.fontesDesatualizadas
    : novo.coleta.exigeRecoleta ? [...(novo.coleta.fontes ?? []).map(f => f.id), ...novo.ambientes.map(a => a.origem?.fonteId).filter(Boolean)] : []);
  for (const id of fontesNovas) desatualizadas.delete(id);
  const importados = previa.ambientes.map(entrada => {
    const row = copiar(entrada), antigo = porId.get(row.id);
    if (iguais && antigo) row.adotado = copiar(antigo.adotado);
    else {
      const nome = String(row.lido?.nome ?? '').normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase();
      const quarto = /\b(dormitorio|quarto|suite)\b/.test(nome);
      const areaConfiavel = ['liquida', 'ambiente_revit'].includes(row.lido?.area?.natureza);
      row.adotado = { incluir: row.adotado?.incluir !== false, uso: quarto ? 'dormitorio' : null,
        areaM2: areaConfiavel ? row.lido?.area?.valorM2 ?? null : null, dormitorios: quarto ? 1 : null,
        unidadeId: row.lido?.unidade ?? null, revisado: false };
    }
    return row;
  });
  novo.ambientes = [...novo.ambientes.filter(a => !fontesNovas.has(a.origem?.fonteId)), ...importados];
  novo.coleta = { ...novo.coleta,
    fontes: [...(novo.coleta.fontes ?? []).filter(f => !fontesNovas.has(f.id)), ...copiar(previa.fontes)],
    coletadoUtc: previa.coletadoUtc ?? null, revalidada: false,
    exigeRecoleta: desatualizadas.size > 0, fontesDesatualizadas: [...desatualizadas],
    leituraParcialConfirmada: false,
    pendencias: [], avisos: [...new Map([...(novo.coleta.avisos ?? []), ...copiar(previa.pendencias ?? [])].map(p => [JSON.stringify(p), p])).values()],
  };
  novo.coleta.ocorrenciasDistintasConfirmadas = novo.coleta.fontes.length <= 1;
  novo.resultado = null;
  return novo;
}

export function consolidarAmbientes(estudo) {
  const novo = copiar(estudo), pendencias = [], parcelas = [], unidades = new Map(), dormitorios = new Map();
  const auxiliares = { areasComunsM2: 0, lojasM2: 0 }, guids = new Set();
  const manualLixo = valido(novo.residuos.populacao) && String(novo.residuos.justificativaPopulacao ?? '').trim().length > 0;
  const falhar = (campo, mensagem) => pendencias.push({ campo, mensagem });
  for (const row of novo.ambientes) {
    const a = row.adotado ?? {}, nome = row.lido?.nome || row.id;
    if (!a.incluir || a.uso === 'ignorar') continue;
    if (row.origem?.ifcGuid) {
      const guid = `${row.origem.fonteId}|${row.origem.ifcGuid}`;
      if (guids.has(guid)) { falhar(`ambientes.${row.id}.ifcGuid`, 'GUID IFC duplicado na mesma instância. Exclua a representação equivalente ou resolva a identidade antes de consolidar.'); continue; }
      guids.add(guid);
    }
    if (!a.revisado) { falhar(`ambientes.${row.id}`, `Revise o ambiente ${nome} antes de aplicar.`); continue; }
    if (a.uso === 'dormitorio') {
      if (!Number.isSafeInteger(a.dormitorios) || a.dormitorios < 0) {
        falhar(`ambientes.${row.id}.dormitorios`, `Informe a quantidade de dormitórios de ${nome}.`); continue;
      }
      const criterio = a.criterio || 'multifam';
      const chaveGrupo = JSON.stringify([row.origem?.fonteId ?? '', criterio,
        ...(criterio === 'custom' ? [a.perBed ?? null, a.perCap ?? null] : [])]);
      if (!dormitorios.has(chaveGrupo)) dormitorios.set(chaveGrupo, { criterio, quantidade: 0, origemIds: [],
        ...(criterio === 'custom' ? { perBed: a.perBed ?? null, perCap: a.perCap ?? null } : {}) });
      dormitorios.get(chaveGrupo).quantidade += a.dormitorios;
      dormitorios.get(chaveGrupo).origemIds.push(row.id);
      if (a.dormitorios > 0) {
        if (!String(a.unidadeId ?? '').trim()) {
          if (!manualLixo) falhar(`ambientes.${row.id}.unidadeId`, `Identifique a unidade de ${nome} ou adote uma população de resíduos justificada.`);
        } else {
          const chave = `${row.origem?.fonteId ?? 'manual'}|${a.unidadeId}`;
          unidades.set(chave, (unidades.get(chave) ?? 0) + a.dormitorios);
        }
      }
    } else if (a.uso === 'areaComum' || a.uso === 'loja') {
      if (!valido(a.areaM2)) falhar(`ambientes.${row.id}.areaM2`, `Informe a área adotada de ${nome}, em m².`);
      else auxiliares[a.uso === 'loja' ? 'lojasM2' : 'areasComunsM2'] += a.areaM2;
    } else if (a.uso === 'ocupacao') {
      const quantidade = a.quantidade ?? (areaPorCriterio.has(a.criterio) ? a.areaM2 : null);
      if (!a.criterio || !valido(quantidade)) falhar(`ambientes.${row.id}.quantidade`, `Escolha o critério e a quantidade adotada de ${nome}.`);
      else parcelas.push({ id: `modelo-${row.id}`, descricao: nome, criterio: a.criterio, quantidade, repeticoes: 1, origemIds: [row.id],
        ...(a.perBed != null ? { perBed: a.perBed } : {}), ...(a.perCap != null ? { perCap: a.perCap } : {}) });
    } else falhar(`ambientes.${row.id}.uso`, `Classifique o uso de ${nome} ou exclua essa linha.`);
  }
  for (const [chave, dados] of dormitorios)
    parcelas.push({ id: `modelo-dormitorios-${encodeURIComponent(chave)}`, descricao: 'Dormitórios do modelo',
      ...dados, repeticoes: 1 });
  const counts = contagens();
  for (const [id, quantidade] of unidades) {
    if (quantidade >= 1 && quantidade <= 4) counts[`u${quantidade}`]++;
    else if (!manualLixo) falhar('residuos.populacao', `A unidade ${id.split('|').at(-1)} tem ${quantidade} dormitórios. Adote e justifique a população de resíduos.`);
  }
  novo.populacao.parcelas = [...novo.populacao.parcelas.filter(p => !Array.isArray(p.origemIds) || !p.origemIds.length), ...parcelas];
  novo.consumo.complementosModelo = auxiliares;
  const anteriores = novo.residuos.unidadesModelo ?? contagens();
  const contagemEditada = novo.residuos.unidadesEditadas === true || Object.keys(counts).some(k => novo.residuos.unidades?.[k] !== anteriores[k]);
  novo.residuos.unidadesEditadas = contagemEditada;
  novo.residuos.unidadesModelo = counts;
  if (!contagemEditada) novo.residuos.unidades = copiar(counts);
  if ((novo.coleta.fontes ?? []).length > 1 && !novo.coleta.ocorrenciasDistintasConfirmadas)
    falhar('coleta.ocorrenciasDistintasConfirmadas', 'Confirme que as instâncias escolhidas representam partes distintas do empreendimento.');
  if (novo.coleta.exigeRecoleta) falhar('coleta.exigeRecoleta', 'Recolha e confira a arquitetura vinculada para atualizar este estudo aberto.');
  if (novo.coleta.avisos?.length && (!novo.coleta.leituraParcialConfirmada || !String(novo.coleta.justificativaLeitura ?? '').trim()))
    falhar('coleta.leituraParcialConfirmada', 'A leitura registrou informações não obtidas ou a conferir. Complete os dados, descreva a conferência manual e confirme antes de consolidar.');
  novo.coleta.pendencias = pendencias;
  novo.coleta.revalidada = pendencias.length === 0;
  novo.resultado = null;
  return novo;
}
