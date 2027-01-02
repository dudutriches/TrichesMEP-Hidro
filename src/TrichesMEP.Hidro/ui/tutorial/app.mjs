import { aoReceber, enviar } from '../comum/ponte.mjs';
import { capitulos, grupos, numero, retomar, registrar, direcao } from './navegacao.mjs';

/** @param {string} id */
function elemento(id) {
  const item = document.getElementById(id);
  if (!item) throw new Error('Controle ausente no tutorial ' + id);
  return item;
}

/** @param {string} tag @param {string} classe @param {string} [texto] */
function criar(tag, classe, texto = '') {
  const item = document.createElement(tag);
  item.className = classe;
  item.textContent = texto;
  return item;
}

/** @param {string} texto */
function avisar(texto) {
  const aviso = elemento('aviso');
  aviso.textContent = texto;
  aviso.hidden = false;
}

const area = elemento('conteudo');
let atual = 1;
let pedido = 0;
let falhou = false;
/** @type {Set<number>} */
let visitados = new Set();

/** @param {number} g */
function abrirGrupo(g) {
  grupos.forEach((_, i) => {
    elemento('secao-' + i).setAttribute('aria-expanded', String(i === g));
    elemento('grupo-' + i).hidden = i !== g;
  });
}

function montarIndice() {
  grupos.forEach((grupo, i) => {
    const bloco = criar('li', 'grupo');
    const cabeca = criar('button', 'grupo-botao');
    cabeca.id = 'secao-' + i;
    const lista = criar('ol', 'lista-capitulos');
    lista.id = 'grupo-' + i;
    cabeca.setAttribute('aria-controls', lista.id);
    cabeca.append(criar('span', 'numero', String(i + 1)), criar('span', 'titulo', grupo), criar('span', 'seta'));
    cabeca.onclick = () => abrirGrupo(lista.hidden ? i : -1);
    for (const { n, titulo } of capitulos.filter(c => c.grupo === grupo)) {
      const item = criar('li', '');
      const botao = criar('button', 'item-capitulo');
      botao.id = 'item-' + n;
      const marca = criar('span', 'marca');
      marca.id = 'marca-' + n;
      marca.setAttribute('aria-hidden', 'true');
      botao.append(criar('span', 'numero', numero(n)), criar('span', 'titulo', titulo), marca);
      botao.onclick = () => mostrar(n);
      item.append(botao);
      lista.append(item);
    }
    bloco.append(cabeca, lista);
    elemento('lista-capitulos').append(bloco);
  });
}

/** @param {number} n */
function marcarLeitura(n) {
  const lido = visitados.has(n);
  const item = elemento('item-' + n);
  item.classList.toggle('visitado', lido);
  item.setAttribute('aria-label', numero(n) + ' ' + capitulos[n - 1].titulo + (lido ? ', lido' : ''));
  elemento('marca-' + n).textContent = lido ? '✓' : '';
}

function atualizarIndice() {
  const capitulo = capitulos[atual - 1];
  const grupo = grupos.indexOf(capitulo.grupo);
  abrirGrupo(grupo);
  grupos.forEach((_, i) => elemento('secao-' + i).classList.toggle('atual', i === grupo));
  for (const { n } of capitulos) {
    const item = elemento('item-' + n);
    item.classList.toggle('atual', n === atual);
    if (n === atual) item.setAttribute('aria-current', 'step');
    else item.removeAttribute('aria-current');
  }
  elemento('item-' + atual).scrollIntoView({ block: 'nearest' });
  elemento('subtitulo').textContent = capitulo.subtitulo;
  elemento('anuncio').textContent = 'Capítulo ' + numero(atual) + ' · ' + capitulo.titulo;
  elemento('progresso-texto').textContent = numero(atual) + ' · ' + atual + ' de ' + capitulos.length;
  elemento('progresso-trilho').setAttribute('aria-valuenow', String(atual));
  elemento('progresso-barra').style.width = atual * 100 / capitulos.length + '%';
  elemento('btn-anterior').toggleAttribute('disabled', atual === 1);
  elemento('btn-proximo').textContent = atual === capitulos.length ? 'Fim' : 'Próximo →';
}

/** @param {number} n @param {boolean} [abertura] */
async function mostrar(n, abertura = false) {
  if (!Number.isInteger(n) || n < 1 || n > capitulos.length || (n === atual && !abertura && !falhou)) return;
  atual = n;
  falhou = false;
  const vez = ++pedido;
  atualizarIndice();
  area.replaceChildren();
  area.setAttribute('aria-busy', 'true');
  try {
    const resposta = await fetch('capitulos/' + String(n).padStart(2, '0') + '.html', { cache: 'no-store' });
    if (!resposta.ok) throw new Error('HTTP ' + resposta.status);
    const doc = new DOMParser().parseFromString(await resposta.text(), 'text/html');
    if (vez !== pedido) return;
    const artigo = doc.querySelector('article.capitulo');
    if (!artigo?.querySelector('h1') || artigo.getAttribute('data-capitulo') !== String(n))
      throw new Error('Capítulo inválido.');
    area.replaceChildren(artigo);
    visitados.add(n);
    try {
      registrar(localStorage, n, abertura);
    } catch {
      avisar('Não foi possível salvar a leitura. Você pode continuar consultando os capítulos.');
    }
    marcarLeitura(n);
  } catch (erro) {
    if (vez !== pedido) return;
    falhou = true;
    console.error(erro);
    const tentar = criar('button', 'botao', 'Tentar novamente');
    tentar.onclick = () => mostrar(n);
    area.replaceChildren(criar('p', 'nota erro', 'Não foi possível abrir o capítulo ' + numero(n) + '.'), tentar);
  }
  area.removeAttribute('aria-busy');
  area.scrollTop = 0;
  if (!abertura) area.focus();
}

/** @param {boolean} escuro */
function aplicarTema(escuro) {
  document.documentElement.dataset.tema = escuro ? 'escuro' : 'claro';
  const botao = elemento('btn-tema');
  botao.title = escuro ? 'Usar tema claro' : 'Usar tema escuro';
  botao.setAttribute('aria-label', botao.title);
}

Object.assign(window, { mensagemAoFechar: () => '' });
aplicarTema(new URLSearchParams(location.search).get('tema') !== 'claro');
try {
  ({ atual, visitados } = retomar(localStorage));
} catch {
  avisar('Não foi possível recuperar a leitura anterior.');
}
montarIndice();
capitulos.forEach(c => marcarLeitura(c.n));
elemento('progresso-trilho').setAttribute('aria-valuemax', String(capitulos.length));
mostrar(atual, true);
elemento('btn-anterior').onclick = () => mostrar(atual - 1);
elemento('btn-proximo').onclick = () => atual === capitulos.length ? enviar('fechar') : mostrar(atual + 1);
elemento('btn-maximizar').onclick = () => enviar('maximizar');
elemento('btn-fechar').onclick = () => enviar('fechar');
elemento('btn-tema').onclick = () => {
  const escuro = document.documentElement.dataset.tema !== 'escuro';
  aplicarTema(escuro);
  enviar('tema', { escuro });
};
document.addEventListener('keydown', evento => {
  const delta = direcao(evento);
  if (!delta || (evento.target instanceof Element && evento.target.closest('.tabela-rolagem'))) return;
  evento.preventDefault();
  mostrar(atual + delta);
});
area.addEventListener('click', evento => {
  const link = evento.target instanceof Element && evento.target.closest('[data-ir]');
  if (!link) return;
  evento.preventDefault();
  mostrar(Number(link.getAttribute('data-ir')));
});
aoReceber('carregar', mensagem => {
  const { dados } = /** @type {{ tipo: string, dados: { versao: string, preferencias: { IsDarkTheme: boolean } } }} */ (mensagem);
  aplicarTema(dados.preferencias.IsDarkTheme);
  const versao = elemento('versao');
  versao.textContent = versao.title = dados.versao;
});
aoReceber('resultado', mensagem => {
  if ('ok' in mensagem && !mensagem.ok)
    avisar('cmd' in mensagem && mensagem.cmd === 'tema'
      ? 'O tema mudou nesta janela, mas não foi possível salvar a preferência.'
      : 'Não foi possível concluir a ação na janela do tutorial.');
});
enviar('pronto');
