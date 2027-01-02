import { aoReceber, enviar } from '../comum/ponte.mjs';
import { atalhoBusca, capitulos, direcao, filtrarCapitulos, grupos, numero, registrar, retomar } from './navegacao.mjs';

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
const busca = /** @type {HTMLInputElement} */ (elemento('campo-busca'));
const parametros = new URLSearchParams(location.search);
const solicitado = Number(parametros.get('capitulo'));
/** @type {Map<number, string>} */
const textosIndice = new Map();
/** @type {Map<number, Promise<Element>>} */
const artigos = new Map();
/** @type {Promise<void> | undefined} */
let indexacao;
/** @type {number[] | null} */
let resultados = null;
let atual = 1;
let pedido = 0;
let falhou = false;
/** @type {Set<number>} */
let visitados = new Set();

/** @param {number} i @param {boolean} aberto */
function expandir(i, aberto) {
  elemento('secao-' + i).setAttribute('aria-expanded', String(aberto));
  elemento('grupo-' + i).hidden = !aberto;
}

/** @param {number} g */
function abrirGrupo(g) {
  grupos.forEach((_, i) => expandir(i, i === g));
}

function aplicarBusca() {
  resultados = filtrarCapitulos(busca.value, textosIndice);
  elemento('busca-vazia').hidden = resultados?.length !== 0;
  for (const { n } of capitulos)
    elemento('item-' + n).parentElement?.toggleAttribute('hidden', resultados !== null && !resultados.includes(n));
  grupos.forEach((_, i) => {
    const lista = elemento('grupo-' + i);
    const visivel = !!lista.querySelector('li:not([hidden])');
    lista.parentElement?.toggleAttribute('hidden', !visivel);
    if (resultados) expandir(i, visivel);
  });
  if (!resultados) {
    abrirGrupo(grupos.indexOf(capitulos[atual - 1].grupo));
    elemento('item-' + atual).scrollIntoView({ block: 'nearest' });
  }
}

function limparBusca() {
  busca.value = '';
  aplicarBusca();
}

/** @param {number} n */
async function lerArtigo(n) {
  const resposta = await fetch('capitulos/' + String(n).padStart(2, '0') + '.html', { cache: 'no-store' });
  if (!resposta.ok) throw new Error('HTTP ' + resposta.status);
  const doc = new DOMParser().parseFromString(await resposta.text(), 'text/html');
  const artigo = doc.querySelector('article.capitulo');
  if (!artigo?.querySelector('h1') || artigo.getAttribute('data-capitulo') !== String(n))
    throw new Error('Capítulo inválido.');
  textosIndice.set(n, artigo.textContent ?? '');
  return artigo;
}

/** @param {number} n */
function artigoDoCapitulo(n) {
  const existente = artigos.get(n);
  if (existente) return existente;
  const leitura = lerArtigo(n).catch(erro => {
    artigos.delete(n);
    throw erro;
  });
  artigos.set(n, leitura);
  return leitura;
}

function indexar() {
  // Mesmo se um arquivo falhar, os títulos e os demais capítulos continuam disponíveis.
  return indexacao ??= Promise.allSettled(capitulos.map(c => artigoDoCapitulo(c.n))).then(() => {
    if (busca.value) aplicarBusca();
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
    cabeca.onclick = () => resultados ? expandir(i, lista.hidden) : abrirGrupo(lista.hidden ? i : -1);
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
  if (!resultados) abrirGrupo(grupo);
  else if (resultados.includes(atual)) expandir(grupo, true);
  else limparBusca();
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

/** @param {unknown} n @returns {n is number} */
function capituloValido(n) {
  return typeof n === 'number' && Number.isInteger(n) && n >= 1 && n <= capitulos.length;
}

/** @param {number} n @param {boolean} [abertura] */
async function mostrar(n, abertura = false) {
  if (!capituloValido(n) || (n === atual && !abertura && !falhou)) return;
  atual = n;
  falhou = false;
  const vez = ++pedido;
  atualizarIndice();
  area.replaceChildren();
  area.setAttribute('aria-busy', 'true');
  if (!abertura) area.focus();
  try {
    const artigo = await artigoDoCapitulo(n);
    if (vez !== pedido) return;
    area.replaceChildren(artigo);
    visitados.add(n);
    try {
      registrar(localStorage, n, abertura && !capituloValido(solicitado));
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
}

/** @param {boolean} escuro */
function aplicarTema(escuro) {
  document.documentElement.dataset.tema = escuro ? 'escuro' : 'claro';
  const botao = elemento('btn-tema');
  botao.title = escuro ? 'Usar tema claro' : 'Usar tema escuro';
  botao.setAttribute('aria-label', botao.title);
}

Object.assign(window, { mensagemAoFechar: () => '' });
aplicarTema(parametros.get('tema') !== 'claro');
try {
  ({ atual, visitados } = retomar(localStorage));
} catch {
  avisar('Não foi possível recuperar a leitura anterior.');
}
montarIndice();
capitulos.forEach(c => marcarLeitura(c.n));
elemento('progresso-trilho').setAttribute('aria-valuemax', String(capitulos.length));
mostrar(capituloValido(solicitado) ? solicitado : atual, true);
busca.addEventListener('focus', indexar);
busca.addEventListener('input', () => {
  indexar();
  aplicarBusca();
  if (resultados) elemento('lista-capitulos').scrollTop = 0;
});
elemento('btn-anterior').onclick = () => mostrar(atual - 1);
elemento('btn-proximo').onclick = () => atual === capitulos.length ? enviar('fechar') : mostrar(atual + 1);
elemento('btn-maximizar').onclick = () => enviar('maximizar');
elemento('btn-fechar').onclick = () => enviar('fechar');
elemento('btn-tema').onclick = () => {
  const escuro = document.documentElement.dataset.tema !== 'escuro';
  aplicarTema(escuro);
  enviar('tema', { escuro });
};
document.addEventListener('keydown', async evento => {
  const alvo = evento.target;
  const editavel = alvo instanceof HTMLInputElement || alvo instanceof HTMLTextAreaElement ||
    (alvo instanceof HTMLElement && alvo.isContentEditable);
  if (atalhoBusca(evento, editavel)) {
    evento.preventDefault();
    busca.focus();
    busca.select();
    return;
  }
  if (editavel) {
    if (alvo === busca && evento.key === 'Escape' && busca.value) {
      evento.preventDefault();
      limparBusca();
    } else if (alvo === busca && evento.key === 'Enter' && resultados) {
      evento.preventDefault();
      const consulta = busca.value;
      await indexar();
      if (document.activeElement === busca && busca.value === consulta && resultados?.length) mostrar(resultados[0]);
    }
    return;
  }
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
  const { dados } = /** @type {{ tipo: string, dados: { versao: string, preferencias: { IsDarkTheme: boolean }, capitulo?: number } }} */ (mensagem);
  aplicarTema(dados.preferencias.IsDarkTheme);
  const versao = elemento('versao');
  versao.textContent = versao.title = dados.versao;
  if (capituloValido(dados.capitulo) && dados.capitulo !== atual) mostrar(dados.capitulo);
});
aoReceber('ir', mensagem => {
  if (!('capitulo' in mensagem) || !capituloValido(mensagem.capitulo)) return;
  limparBusca();
  mostrar(mensagem.capitulo);
});
aoReceber('resultado', mensagem => {
  if ('ok' in mensagem && !mensagem.ok)
    avisar('cmd' in mensagem && mensagem.cmd === 'tema'
      ? 'O tema mudou nesta janela, mas não foi possível salvar a preferência.'
      : 'Não foi possível concluir a ação na janela do tutorial.');
});
enviar('pronto');
