// Como o painel de resultado e o memorial escrevem em HTML o que têm em comum: números, tabelas, pendências,
// tanques e contentores. Aqui tudo o que vem de fora passa por escapar(); os fragmentos devolvidos já são HTML.
import { mensagemDaPendencia } from './documento.mjs';

const ENTIDADES = { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' };
export const escapar = valor => String(valor ?? '').replace(/[&<>"']/g, c => ENTIDADES[c]);
const e = escapar;

/** Número para leitura: português, até duas casas; o que não é número aparece como não informado. */
export const n = valor => Number.isFinite(valor)
  ? valor.toLocaleString('pt-BR', { maximumFractionDigits: 2 }) : 'Não informado';

// As células entram como HTML: quem chama escapa o texto externo. Sem cabeçalhos, a tabela sai sem <thead>.
export function tabela(cabecalhos, linhas, classe = '') {
  const head = cabecalhos ? `<thead><tr>${cabecalhos.map(v => `<th scope="col">${e(v)}</th>`).join('')}</tr></thead>` : '';
  const body = linhas.map(linha => `<tr>${linha.map(v => `<td>${v}</td>`).join('')}</tr>`).join('');
  return `<div class="tabela-rolagem${classe ? ` ${e(classe)}` : ''}"><table>${head}<tbody>${body}</tbody></table></div>`;
}

export function quadroDePendencias(lista) {
  if (!lista?.length) return '';
  return `<div class="pendencias"><strong>Pendências — resultado preliminar</strong>
    <ul>${lista.map(p => `<li>${e(mensagemDaPendencia(p))}</li>`).join('')}</ul></div>`;
}

const MEDIDAS_DO_TANQUE = { a: 'altura', db: 'Ø base', dt: 'Ø topo', dh: 'Ø corpo', c: 'comprimento' };

/** Um tanque de catálogo ou adotado: marca, quantidade, capacidade e, quando o catálogo as tem, as medidas. */
export function descreverTanque(tanque) {
  const dim = tanque.dimensoes;
  const medidas = dim ? Object.keys(MEDIDAS_DO_TANQUE).filter(k => Number.isFinite(dim[k]))
    .map(k => `${MEDIDAS_DO_TANQUE[k]} ${n(dim[k])} m`).join('; ') : '';
  // Sem marca (tanque inválido ou sem marca no arquivo), a tela e o memorial sempre escreveram "Contentor".
  return `${e(tanque.marca ?? 'Contentor')} · ${n(tanque.quantidade)} × ${n(tanque.tamanhoL)} L
    ${tanque.utilL !== undefined ? ` · útil ${n(tanque.utilL)} L/un.` : ''}${medidas ? `<br>${medidas}` : ''}`;
}

/** O que foi adotado para um fluxo de resíduos: contentores, o PEV de vidro ou nada. */
export function descreverContentores(adotado) {
  if (!adotado) return 'Não adotado';
  if (adotado.pev) return 'PEV de vidro';
  return `Contentor · ${n(adotado.quantidade)} × ${n(adotado.tamanhoL)} L
    `;
}

/** Recuo para caminhão do depósito, que só existe depois de calculado. */
export const escreverRecuo = deposito => typeof deposito.recuoCaminhao === 'boolean' ? (deposito.recuoCaminhao ? 'Sim' : 'Não') : 'Não informado';
