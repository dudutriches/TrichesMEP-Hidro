// @ts-check
// Entrada da página de Estudos Preliminares: liga cada seção ao estado (loja.mjs) e, por último, avisa o C#.
import { redesenharTudo, mouseApertado, mouseSolto } from './loja.mjs';
import { iniciarAbas } from './abas.mjs';
import { iniciarArquitetura } from './secao-arquitetura.mjs';
import { iniciarPopulacao } from './secao-populacao.mjs';
import { iniciarAgua } from './secao-agua.mjs';
import { iniciarResiduos } from './secao-residuos.mjs';
import { iniciarEstudo } from './secao-estudo.mjs';
import { iniciarImpressao } from './impressao.mjs';
import { iniciarSessao } from './sessao.mjs';

export function iniciar() {
  iniciarArquitetura();
  iniciarPopulacao();
  iniciarAgua();
  iniciarResiduos();
  iniciarEstudo();
  iniciarAbas();
  iniciarImpressao();
  // No toque, o campo grava e o clique sai entre o mousedown e o mouseup, depois do pointerup. Um controle desabilitado só
  // recebe o pointerup, e o arrasto acaba em pointercancel. O clique vem na mesma tarefa; a página se redesenha na seguinte.
  document.addEventListener('mousedown', mouseApertado, true);
  for (const fim of ['pointerup', 'mouseup', 'pointercancel']) document.addEventListener(fim, () => setTimeout(mouseSolto, 0), true);
  redesenharTudo();
  iniciarSessao();
}
