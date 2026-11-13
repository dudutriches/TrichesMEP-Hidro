import { ocupacoes } from './catalogo.mjs';
import { formatarNumero } from '../comum/numeros.mjs';

const normalizar = texto => String(texto ?? '').normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase().trim();
const criterios = ocupacoes.filter(regra => regra.id !== 'custom');

// Consulta o catálogo existente; só o botão de cada linha solicita uma nova parcela.
export function renderizarCriterios(host, adicionarParcela) {
  const criar = (tag, texto, classe) => {
    const no = document.createElement(tag);
    if (texto !== undefined) no.textContent = texto;
    if (classe) no.className = classe;
    return no;
  };
  const campo = criar('label', undefined, 'entrada');
  const busca = criar('input');
  busca.type = 'search';
  busca.setAttribute('aria-label', 'Buscar critérios de consumo');
  busca.placeholder = 'Ocupação, fonte, unidade ou observação';
  campo.append(criar('span', 'Buscar critérios'), busca);
  const contagem = criar('p', undefined, 'ajuda');
  contagem.setAttribute('role', 'status');
  contagem.setAttribute('aria-live', 'polite');
  const rolagem = criar('div', undefined, 'tabela-rolagem criterios-consumo-tabela');
  const tabela = criar('table');
  tabela.setAttribute('aria-label', 'Critérios de consumo cadastrados');
  const cabecalho = criar('thead'), linhaCabecalho = criar('tr'), corpo = criar('tbody');
  for (const titulo of ['Ocupação', 'Consumo', 'Unidade', 'Base populacional e observações', 'Fonte', 'Ação']) {
    const th = criar('th', titulo);
    th.setAttribute('scope', 'col');
    linhaCabecalho.append(th);
  }
  cabecalho.append(linhaCabecalho);
  tabela.append(cabecalho, corpo);
  rolagem.append(tabela);
  const vazio = criar('p', 'Nenhum critério encontrado. Tente outra ocupação, fonte ou unidade.', 'vazio');
  host.replaceChildren(campo, contagem, rolagem, vazio);

  function atualizar() {
    const termo = normalizar(busca.value);
    const visiveis = criterios.filter(regra => normalizar([
      regra.label, regra.fonte, regra.capUnit, regra.popLabel, regra.baseLabel, regra.popTermo, regra.nota,
    ].join(' ')).includes(termo));
    corpo.replaceChildren();
    for (const regra of visiveis) {
      const linha = criar('tr');
      linha.setAttribute('data-criterio', regra.id);
      const base = criar('td', `${formatarNumero(regra.perBed)} ${regra.popLabel}`);
      if (regra.nota) base.append(criar('small', regra.nota));
      const acao = criar('td'), botao = criar('button', 'Usar critério', 'botao');
      botao.type = 'button';
      botao.setAttribute('aria-label', `Usar critério: ${regra.label} · ${regra.fonte}`);
      botao.addEventListener('click', () => adicionarParcela(regra.id));
      acao.append(botao);
      linha.append(criar('td', regra.label), criar('td', formatarNumero(regra.perCap)),
        criar('td', regra.capUnit), base, criar('td', regra.fonte), acao);
      corpo.append(linha);
    }
    contagem.textContent = `${visiveis.length} de ${criterios.length} critérios cadastrados`;
    rolagem.hidden = visiveis.length === 0;
    vazio.hidden = visiveis.length !== 0;
  }
  busca.addEventListener('input', atualizar);
  atualizar();
}
