// Menu de etapas: marca a etapa da seção que está na tela. Não altera o estudo; a etapa oculta é a que abas.mjs escondeu.
import { observar } from './loja.mjs';

export function iniciarNavegacao() {
  const menu = document.querySelector('nav[aria-label="Etapas do estudo"]');
  const links = /** @type {NodeListOf<HTMLAnchorElement>} */ (menu.querySelectorAll('a[href^="#"]'));
  const etapas = [...links]
    .map(link => ({ link, secao: document.getElementById(link.hash.slice(1)) })).filter(etapa => etapa.secao);
  let agendado = false;
  function atualizar() {
    agendado = false;
    // Até 850 px o menu vira faixa fixa no topo (estudos.css) e as seções começam abaixo dele, com a folga de 24 px.
    const topo = matchMedia('(max-width: 850px)').matches ? menu.getBoundingClientRect().height + 24 : 72;
    const visiveis = etapas.filter(etapa => !etapa.link.hidden);
    let atual = visiveis[0];
    for (const etapa of visiveis) {
      if (etapa.secao.getBoundingClientRect().top <= topo) atual = etapa;
    }
    // No fim da página a última seção pode não alcançar o topo: vale a última etapa.
    if (window.scrollY > 0 && window.innerHeight + window.scrollY >= document.documentElement.scrollHeight - 2) atual = visiveis.at(-1);
    for (const etapa of etapas) {
      if (etapa === atual) etapa.link.setAttribute('aria-current', 'location');
      else etapa.link.removeAttribute('aria-current');
    }
  }
  function agendar() {
    if (!agendado) { agendado = true; requestAnimationFrame(atualizar); }
  }
  window.addEventListener('scroll', agendar, { passive: true });
  window.addEventListener('resize', agendar);
  observar([['aba']], agendar);
  for (const etapa of etapas) {
    // A identificação é um <details> recolhido: o atalho do menu a abre.
    if (etapa.secao.tagName === 'DETAILS') {
      const detalhes = /** @type {HTMLDetailsElement} */ (etapa.secao);
      detalhes.addEventListener('toggle', agendar);
      etapa.link.addEventListener('click', () => { detalhes.open = true; });
    }
  }
  atualizar();
}
