// DOM mínimo para testar os módulos da interface no Node, sem pacotes npm.
// Cobre só o que a interface usa: criar elementos, atributos, classes, texto, filhos,
// propriedades de formulário, dataset e style (objetos simples), eventos (sem propagação),
// getElementById e querySelectorAll por uma classe.

class ListaClasses {
  constructor(elemento) { this.elemento = elemento; }
  get itens() { return (this.elemento.getAttribute('class') ?? '').split(/\s+/).filter(Boolean); }
  gravar(itens) { this.elemento.setAttribute('class', itens.join(' ')); }
  add(...nomes) { this.gravar([...new Set([...this.itens, ...nomes])]); }
  remove(...nomes) { this.gravar(this.itens.filter((c) => !nomes.includes(c))); }
  contains(nome) { return this.itens.includes(nome); }
  toggle(nome, forcar) {
    const ligar = forcar === undefined ? !this.contains(nome) : Boolean(forcar);
    if (ligar) this.add(nome); else this.remove(nome);
    return ligar;
  }
}

export class NoTexto {
  constructor(texto) { this.nodeType = 3; this.parentNode = null; this.dados = String(texto); }
  get textContent() { return this.dados; }
  set textContent(v) { this.dados = String(v); }
  remove() { if (this.parentNode) this.parentNode.removeChild(this); }
}

export class ElementoFalso {
  constructor(tag, namespaceURI = null) {
    this.nodeType = 1;
    this.tagName = String(tag).toUpperCase();
    this.namespaceURI = namespaceURI;
    this.childNodes = [];
    this.parentNode = null;
    this.atributos = new Map();
    this.ouvintes = new Map();
    this.classList = new ListaClasses(this);
    this.value = '';
    this.checked = false;
    this.disabled = false;
    this.hidden = false;
    this.dataset = {};
    this.style = {};
  }
  get parentElement() { return this.parentNode?.nodeType === 1 ? this.parentNode : null; }
  get id() { return this.getAttribute('id') ?? ''; }
  set id(v) { this.setAttribute('id', v); }
  get className() { return this.getAttribute('class') ?? ''; }
  set className(v) { this.setAttribute('class', v); }
  get children() { return this.childNodes.filter((n) => n.nodeType === 1); }
  get textContent() { return this.childNodes.map((n) => n.textContent).join(''); }
  set textContent(v) { this.replaceChildren(); if (v !== '' && v !== null && v !== undefined) this.appendChild(new NoTexto(v)); }
  setAttribute(nome, valor) { this.atributos.set(nome, String(valor)); }
  getAttribute(nome) { return this.atributos.has(nome) ? this.atributos.get(nome) : null; }
  hasAttribute(nome) { return this.atributos.has(nome); }
  removeAttribute(nome) { this.atributos.delete(nome); }
  appendChild(no) {
    if (no.parentNode) no.parentNode.removeChild(no);
    no.parentNode = this;
    this.childNodes.push(no);
    return no;
  }
  append(...nos) { for (const no of nos) this.appendChild(typeof no === 'string' ? new NoTexto(no) : no); }
  removeChild(no) { this.childNodes = this.childNodes.filter((n) => n !== no); no.parentNode = null; return no; }
  replaceChildren(...nos) { for (const n of [...this.childNodes]) this.removeChild(n); this.append(...nos); }
  remove() { if (this.parentNode) this.parentNode.removeChild(this); }
  contains(no) { for (let n = no; n; n = n.parentNode) if (n === this) return true; return false; }
  addEventListener(tipo, fn) {
    if (!this.ouvintes.has(tipo)) this.ouvintes.set(tipo, []);
    this.ouvintes.get(tipo).push(fn);
  }
  removeEventListener(tipo, fn) { this.ouvintes.set(tipo, (this.ouvintes.get(tipo) ?? []).filter((f) => f !== fn)); }
  dispatchEvent(evento) {
    for (const fn of [...(this.ouvintes.get(evento.type) ?? [])]) fn(evento);
    const propriedade = this[`on${evento.type}`];
    if (typeof propriedade === 'function') propriedade(evento);
    return !evento.defaultPrevented;
  }
  focus() {}
  blur() {}
  select() {}
}

export class DocumentoFalso extends ElementoFalso {
  constructor() {
    super('#document');
    this.documentElement = new ElementoFalso('html');
    this.body = new ElementoFalso('body');
    this.documentElement.appendChild(this.body);
  }
  createElement(tag) { return new ElementoFalso(tag); }
  createElementNS(ns, tag) { return new ElementoFalso(tag, ns); }
  createTextNode(texto) { return new NoTexto(texto); }
  getElementById(id) { return encontrar(this.documentElement, (n) => n.getAttribute('id') === id); }
  // Só o seletor de uma classe (".nome"), o único que as páginas usam.
  querySelectorAll(seletor) {
    if (!/^\.[\w-]+$/.test(seletor)) throw new Error(`seletor não suportado no DOM falso: ${seletor}`);
    return encontrarTodos(this.documentElement, porClasse(seletor.slice(1)));
  }
}

export function instalarDomFalso() {
  const documento = new DocumentoFalso();
  globalThis.document = documento;
  return documento;
}

export function disparar(alvo, tipo, extras = {}) {
  const evento = {
    type: tipo,
    target: alvo,
    currentTarget: alvo,
    defaultPrevented: false,
    preventDefault() { this.defaultPrevented = true; },
    stopPropagation() {},
    ...extras,
  };
  alvo.dispatchEvent(evento);
  return evento;
}

export function encontrarTodos(raiz, predicado) {
  const achados = [];
  const visitar = (no) => {
    if (no.nodeType !== 1) return;
    if (predicado(no)) achados.push(no);
    for (const filho of no.childNodes) visitar(filho);
  };
  visitar(raiz);
  return achados;
}

export function encontrar(raiz, predicado) {
  return encontrarTodos(raiz, predicado)[0] ?? null;
}

export const porClasse = (nome) => (n) => n.classList.contains(nome);
export const porTag = (tag) => (n) => n.tagName === tag.toUpperCase();
export const porTexto = (texto) => (n) => n.textContent === texto;

// Monta no corpo do documento um elemento para cada id="..." encontrado no HTML,
// com a mesma tag e o atributo hidden quando presente.
export function montarIdsDoHtml(documento, html) {
  const padrao = /<([a-zA-Z][a-zA-Z0-9]*)\b([^>]*?)\sid="([^"]+)"([^>]*)>/g;
  const ids = [];
  for (const m of html.matchAll(padrao)) {
    const elemento = documento.createElement(m[1]);
    elemento.setAttribute('id', m[3]);
    elemento.hidden = /\shidden(\s|$|=)/.test(` ${m[2]} ${m[4]} `);
    documento.body.appendChild(elemento);
    ids.push(m[3]);
  }
  return ids;
}
