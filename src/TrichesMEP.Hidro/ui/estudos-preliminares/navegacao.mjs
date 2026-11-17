// A navegação acompanha as seções visíveis da aba atual sem alterar o estudo.
export function iniciarNavegacao() {
  const links = [...document.querySelectorAll('nav[aria-label="Etapas do estudo"] a[href^="#"]')];
  const etapas = links.map(link => ({ link, secao: document.getElementById(link.hash.slice(1)) }))
    .filter(etapa => etapa.secao);
  let agendado = false;
  function atualizar() {
    agendado = false;
    const margem = document.querySelector('nav').getBoundingClientRect().height;
    const topo = matchMedia('(max-width: 850px)').matches ? margem + 24 : 72;
    const visiveis = etapas.filter(etapa => !etapa.link.closest('[hidden]') && !etapa.secao.closest('[hidden]'));
    let atual = visiveis[0];
    for (const etapa of visiveis) {
      if (etapa.secao.getBoundingClientRect().top <= topo) atual = etapa;
    }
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
  document.addEventListener('estudos:aba-alterada', agendar);
  for (const etapa of etapas) {
    if (etapa.secao.tagName === 'DETAILS') {
      etapa.secao.addEventListener('toggle', agendar);
      etapa.link.addEventListener('click', () => { etapa.secao.open = true; });
    }
  }
  atualizar();
}
