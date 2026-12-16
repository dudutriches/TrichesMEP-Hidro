// @ts-check
import { ocupacoes, CRITERIO_PERSONALIZADO } from './catalogo.mjs';
import { formatarNumero } from '../comum/numeros.mjs';
import { el } from './dom.mjs';
import { semAcentos } from './rotulos.mjs';

// O critério personalizado não tem coeficientes para consultar: fica só no formulário das parcelas.
const criterios = ocupacoes.filter(regra => regra.id !== CRITERIO_PERSONALIZADO);

/**
 * Tabela de consulta dos critérios da referência. Consultar ou filtrar não altera nada; só "Usar critério" chama `usar(regra)`.
 * @param {HTMLElement} host
 * @param {(regra: import('./catalogo.mjs').Ocupacao) => void} usar
 */
export function renderizarCriterios(host, usar) {
  const campo = el('label', undefined, 'entrada');
  const busca = el('input');
  busca.type = 'search';
  busca.setAttribute('aria-label', 'Buscar critérios de consumo');
  busca.placeholder = 'Ocupação, fonte, unidade ou observação';
  campo.append(el('span', 'Buscar critérios'), busca);
  const contagem = el('p', undefined, 'ajuda');
  contagem.setAttribute('role', 'status');
  contagem.setAttribute('aria-live', 'polite');
  const rolagem = el('div', undefined, 'tabela-rolagem');
  const tabela = el('table');
  tabela.setAttribute('aria-label', 'Critérios de consumo cadastrados');
  const cabecalho = el('thead'), linhaCabecalho = el('tr'), corpo = el('tbody');
  for (const titulo of ['Ocupação', 'Consumo', 'Unidade', 'Base populacional e observações', 'Fonte', 'Ação']) {
    const th = el('th', titulo);
    th.setAttribute('scope', 'col');
    linhaCabecalho.append(th);
  }
  cabecalho.append(linhaCabecalho);
  tabela.append(cabecalho, corpo);
  rolagem.append(tabela);
  const vazio = el('p', 'Nenhum critério encontrado. Tente outra ocupação, fonte ou unidade.', 'vazio');
  host.replaceChildren(campo, contagem, rolagem, vazio);

  function atualizar() {
    const termo = semAcentos(busca.value).trim();
    const visiveis = criterios.filter(regra => semAcentos([
      regra.label, regra.fonte, regra.capUnit, regra.popLabel, regra.baseLabel, regra.popTermo, regra.nota,
    ].join(' ')).includes(termo));
    corpo.replaceChildren();
    for (const regra of visiveis) {
      const linha = el('tr');
      linha.setAttribute('data-criterio', regra.id);
      const base = el('td', `${formatarNumero(regra.perBed)} ${regra.popLabel}`);
      if (regra.nota) base.append(el('small', regra.nota));
      const acao = el('td'), botao = el('button', 'Usar critério', 'botao');
      botao.type = 'button';
      botao.setAttribute('aria-label', `Usar critério: ${regra.label} · ${regra.fonte}`);
      botao.addEventListener('click', () => usar(regra));
      acao.append(botao);
      linha.append(el('td', regra.label), el('td', formatarNumero(regra.perCap)),
        el('td', regra.capUnit), base, el('td', regra.fonte), acao);
      corpo.append(linha);
    }
    contagem.textContent = `${visiveis.length} de ${criterios.length} critérios cadastrados`;
    rolagem.hidden = visiveis.length === 0;
    vazio.hidden = visiveis.length !== 0;
  }
  busca.addEventListener('input', atualizar);
  atualizar();
}
