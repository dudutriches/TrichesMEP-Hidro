// @ts-check
// Ponte entre a página e o C#: postMessage para enviar, evento "message" do WebView2 para receber.
// Fora do WebView2 (navegador comum, testes sem a ponte), enviar só registra no console.

/**
 * @typedef {{ tipo: string }} Mensagem
 * @typedef {(mensagem: Mensagem) => void} Manipulador
 * @typedef {{
 *   postMessage: (pedido: { cmd: string }) => void,
 *   addEventListener: (tipo: 'message', receber: (evento: MessageEvent<unknown>) => void) => void
 * }} WebView
 */
/** @type {Map<string, Manipulador[]>} */
const manipuladores = new Map();
let ouvindo = false;

function webview() {
  const ambiente = /** @type {typeof globalThis & { chrome?: { webview?: WebView } }} */ (globalThis);
  return ambiente.chrome?.webview ?? null;
}

function ouvir() {
  if (ouvindo) return;
  const wv = webview();
  if (!wv) return;
  wv.addEventListener('message', (evento) => {
    /** @type {unknown} */
    const dados = typeof evento.data === 'string' ? JSON.parse(evento.data) : evento.data;
    despachar(dados);
  });
  ouvindo = true;
}

/** @param {string} cmd @param {object} [extras] */
export function enviar(cmd, extras = {}) {
  const mensagem = { cmd, ...extras };
  const wv = webview();
  if (wv) wv.postMessage(mensagem);
  else console.log('[ponte]', JSON.stringify(mensagem));
  return mensagem;
}

/** @param {string} tipo @param {Manipulador} fn */
export function aoReceber(tipo, fn) {
  const lista = manipuladores.get(tipo) ?? [];
  lista.push(fn);
  manipuladores.set(tipo, lista);
  ouvir();
}

/** @param {unknown} mensagem @returns {mensagem is Mensagem} */
function temTipo(mensagem) {
  return mensagem !== null && typeof mensagem === 'object' && 'tipo' in mensagem && typeof mensagem.tipo === 'string';
}

/** @param {unknown} mensagem */
export function despachar(mensagem) {
  if (!temTipo(mensagem)) return 0;
  const lista = manipuladores.get(mensagem.tipo) ?? [];
  for (const fn of lista) {
    try {
      fn(mensagem);
    } catch (erro) {
      console.error('[ponte] manipulador de', mensagem.tipo, 'falhou:', erro);
    }
  }
  return lista.length;
}
