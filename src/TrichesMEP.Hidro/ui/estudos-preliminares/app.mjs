// @ts-check
// Entrada da página de Estudos Preliminares: liga cada seção ao estado (loja.mjs) e, por último, avisa o C#.
import { redesenharTudo } from './loja.mjs';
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
  redesenharTudo();
  iniciarSessao();
}
