// @ts-check
// As duas abas da janela (Reservatórios e Resíduos sólidos): o painel visível, as etapas do menu e a cor da página.
// O index.html já nasce com a aba de água marcada, para a página não piscar antes de o script rodar.
import * as loja from './loja.mjs';
import { $, el } from './dom.mjs';

const { estado, ABAS } = loja;
// Etapas do menu (links nav-<id>) que só existem em uma das abas. Arquitetura vem antes e Resumo depois, nas duas.
export const ETAPAS = { agua: ['populacao', 'consumo', 'reservatorios'], residuos: ['residuos'] };
const TITULO = { agua: 'População e reservatórios', residuos: 'Resíduos sólidos' };
const IMAGEM = { agua: './estudos-preliminares.png', residuos: './residuos-preliminares.png' };

function desenharAbas() {
  const { aba } = estado;
  // As cores de estudos.css mudam com data-estudo.
  document.documentElement.setAttribute('data-estudo', aba);
  $('imagem-estudo').setAttribute('src', IMAGEM[aba]);
  for (const nome of ABAS) {
    const ativa = nome === aba, botao = $(`aba-${nome}`);
    botao.setAttribute('aria-selected', String(ativa));
    botao.setAttribute('tabindex', ativa ? '0' : '-1');
    $(`painel-${nome}`).hidden = !ativa;
    for (const etapa of ETAPAS[nome]) $(`nav-${etapa}`).hidden = !ativa;
  }
  // O resumo é a última etapa: 01 é Arquitetura e as da aba vêm entre as duas.
  const numeroDoResumo = String(ETAPAS[aba].length + 2).padStart(2, '0');
  $('numero-nav-resumo').textContent = numeroDoResumo;
  $('titulo-resumo').replaceChildren(el('span', numeroDoResumo), document.createTextNode(` Resumo · ${TITULO[aba]}`));
  $('btn-pdf-residuos').hidden = aba !== 'residuos';
}

export function iniciarAbas() {
  loja.observar([['aba']], desenharAbas);
  for (const nome of ABAS) {
    const botao = $(`aba-${nome}`), outra = ABAS.find(aba => aba !== nome);
    // Teclado de lista de abas: setas alternam, Home e End vão à primeira e à última, e o foco acompanha.
    const teclas = new Map([['Home', ABAS[0]], ['End', ABAS.at(-1)], ['ArrowLeft', outra], ['ArrowRight', outra]]);
    botao.addEventListener('click', () => loja.escolherAba(nome));
    botao.addEventListener('keydown', evento => {
      const destino = teclas.get(evento.key);
      if (!destino) return;
      evento.preventDefault();
      loja.escolherAba(destino);
      $(`aba-${destino}`).focus();
    });
  }
}
