import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import {
  atalhoBusca, capitulos, direcao, filtrarCapitulos, grupos, normalizarBusca, numero, registrar, retomar,
} from '../../src/TrichesMEP.Hidro/ui/tutorial/navegacao.mjs';

const pasta = new URL('../../src/TrichesMEP.Hidro/ui/tutorial/', import.meta.url);
const ler = nome => readFileSync(new URL(nome, pasta), 'utf8');
const arquivos = capitulos.map(c => String(c.n).padStart(2, '0') + '.html');
const textos = arquivos.map(nome => ler('capitulos/' + nome));

test('a busca combina número, grupo, título e subtítulo sem depender da leitura dos arquivos', () => {
  assert.equal(normalizarBusca('  INSpeÇão\t  HORIZONTAL\n'), 'inspecao horizontal');
  assert.equal(normalizarBusca(42), '42');
  assert.equal(filtrarCapitulos(' \n '), null);
  assert.deepEqual(filtrarCapitulos('2.2 estudos MEMORIAIS residuos'), [3]);
  assert.deepEqual(filtrarCapitulos('horizontal inexistente'), []);
});

test('a busca encontra termos do corpo dos capítulos e conserva a ordem do índice', () => {
  const corpos = new Map(textos.map((html, i) => [i + 1, html.replace(/<[^>]*>/g, '')]));
  assert.deepEqual(filtrarCapitulos('inspecao horizontal', corpos), [16]);
  assert.deepEqual(filtrarCapitulos('apagar sistema', corpos), [12]);
  assert.ok(filtrarCapitulos('RTI', corpos).includes(3));
  assert.deepEqual(filtrarCapitulos('RTI incendio', corpos), [3]);
  assert.deepEqual(filtrarCapitulos('estudos preliminares'), [2, 3]);
});

test('Ctrl+F e Meta+F selecionam a busca, e a barra continua digitável nos campos', () => {
  assert.equal(atalhoBusca({ key: 'f', ctrlKey: true }, true), true);
  assert.equal(atalhoBusca({ key: 'F', metaKey: true }, false), true);
  assert.equal(atalhoBusca({ key: '/' }, false), true);
  assert.equal(atalhoBusca({ key: '/' }, true), false);
  assert.equal(atalhoBusca({ key: 'f' }, false), false);
  for (const tecla of ['altKey', 'shiftKey']) {
    assert.equal(atalhoBusca({ key: 'f', ctrlKey: true, [tecla]: true }, false), false);
    assert.equal(atalhoBusca({ key: '/', [tecla]: true }, false), false);
  }
});

test('o índice leva aos capítulos certos e os links internos continuam válidos', () => {
  assert.deepEqual(readdirSync(new URL('capitulos/', pasta)).sort(), arquivos);
  const vistos = new Map();
  capitulos.forEach(({ n, grupo, titulo }, i) => {
    assert.equal(n, i + 1);
    vistos.set(grupo, (vistos.get(grupo) ?? 0) + 1);
    assert.equal(numero(n), (grupos.indexOf(grupo) + 1) + '.' + vistos.get(grupo));
    const html = textos[i];
    assert.ok(html.includes('data-capitulo="' + n + '"'), titulo);
    assert.ok(html.includes('<p class="kicker">' + numero(n) + '</p>'), titulo);
    assert.ok(html.includes('<h1>' + titulo + '</h1>'), titulo);
    for (const [link] of html.matchAll(/<a\b[^>]*>/g)) {
      const destino = Number(link.match(/data-ir="(\d+)"/)?.[1]);
      assert.ok(destino > 0 && destino <= capitulos.length && destino !== n, link);
    }
  });
});

test('todos os comandos visíveis na faixa têm orientação no tutorial', () => {
  const faixa = JSON.parse(ler('../../faixa.json'));
  const texto = textos.join(' ').replace(/<[^>]*>/g, '').replace(/\s+/g, ' ');
  for (const botao of faixa.botoes) {
    for (const { texto: rotulo } of [botao, ...(botao.itens ?? [])])
      assert.ok(texto.includes(rotulo.replace(/\s+/g, ' ')), rotulo);
  }
});

test('a consulta é local e os diagramas e tabelas têm identificação acessível', () => {
  const index = ler('index.html');
  assert.match(index, /default-src 'self'/);
  assert.doesNotMatch(index, /<script(?![^>]*src=)/);
  for (const html of textos) {
    assert.doesNotMatch(html, /<(?:script|iframe|object|embed|style)\b|(?:src|href)="(?!#)|\son\w+=/i);
    for (const [svg] of html.matchAll(/<svg\b[^>]*>/g)) {
      assert.match(svg, /role="img"/);
      assert.match(svg, /aria-label="[^"]+"/);
    }
    for (const [quadro] of html.matchAll(/<div class="tabela-rolagem"[^>]*>/g)) {
      assert.match(quadro, /tabindex="0"/);
      assert.match(quadro, /aria-label="[^"]+"/);
    }
  }
});

test('cada capítulo encontra os símbolos e preenchimentos do desenho sem depender dos demais', () => {
  const index = ler('index.html');
  textos.forEach((texto, i) => {
    const pagina = index + texto;
    const ids = new Set();
    for (const [, id] of pagina.matchAll(/\bid="([^"]+)"/g)) {
      assert.ok(!ids.has(id), `${arquivos[i]} repete #${id}`);
      ids.add(id);
    }
    for (const [, id] of pagina.matchAll(/(?:href="#|url\(#)([\w-]+)/g))
      assert.ok(ids.has(id), `${arquivos[i]} não encontrou #${id}`);
  });
});

test('reabrir um capítulo em outra janela preserva o avanço mais recente e as duas leituras', () => {
  const valores = new Map();
  const perfil = { getItem: chave => valores.get(chave), setItem: (chave, valor) => valores.set(chave, valor) };
  const primeira = retomar(perfil);
  assert.equal(primeira.atual, 1);
  registrar(perfil, 8, false);
  registrar(perfil, primeira.atual, true);
  assert.deepEqual(retomar(perfil), { atual: 8, visitados: new Set([1, 8]) });
  valores.set('hidro.tutorial.ultimo', '999');
  assert.equal(retomar(perfil).atual, 1);
  assert.equal(retomar(perfil).visitados.size, 2);
});

test('apenas setas horizontais sem modificadores mudam o capítulo', () => {
  assert.equal(direcao({ key: 'ArrowLeft' }), -1);
  assert.equal(direcao({ key: 'ArrowRight' }), 1);
  for (const tecla of ['altKey', 'ctrlKey', 'shiftKey', 'metaKey'])
    assert.equal(direcao({ key: 'ArrowRight', [tecla]: true }), 0);
  assert.equal(direcao({ key: 'ArrowDown' }), 0);
});
