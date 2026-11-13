// Ponte entre a página e o C#: postMessage para enviar, evento "message" do WebView2 para receber.
// Fora do WebView2 (navegador comum, testes sem a ponte), enviar só registra no console.

const manipuladores = new Map();
let ouvindo = false;

function webview() {
  return globalThis.chrome?.webview ?? null;
}

function ouvir() {
  if (ouvindo) return;
  const wv = webview();
  if (!wv) return;
  wv.addEventListener('message', (evento) => {
    const dados = typeof evento.data === 'string' ? JSON.parse(evento.data) : evento.data;
    despachar(dados);
  });
  ouvindo = true;
}

export function enviar(cmd, extras = {}) {
  const mensagem = { cmd, ...extras };
  const wv = webview();
  if (wv) wv.postMessage(mensagem);
  else console.log('[ponte]', JSON.stringify(mensagem));
  return mensagem;
}

export function aoReceber(tipo, fn) {
  if (!manipuladores.has(tipo)) manipuladores.set(tipo, []);
  manipuladores.get(tipo).push(fn);
  ouvir();
}

export function despachar(mensagem) {
  if (!mensagem || typeof mensagem.tipo !== 'string') return 0;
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
