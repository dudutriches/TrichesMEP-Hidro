import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { iniciarImpressao } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/impressao.mjs';

const pasta = new URL('../../src/TrichesMEP.Hidro/ui/estudos-preliminares/', import.meta.url);

test('memorial.css importa a folha de impressão só em print, antes de qualquer regra', () => {
  // É essa folha que esconde a janela no PDF; sem ela o cabeçalho, o menu e os formulários saem antes do memorial.
  const css = readFileSync(new URL('memorial.css', pasta), 'utf8').replace(/\/\*[\s\S]*?\*\//g, '').trim();
  assert.match(css, /^@import url\('\.\/estudos-impressao\.css'\) print;/);
});

test('a janela pede a Hanken Grotesk na abertura, antes de qualquer impressão', () => {
  // A tela não usa a Hanken: pedida só na impressão, com disco lento ela chegava tarde e o PDF saía sem o texto do memorial.
  const pedidas = [], documento = globalThis.document;
  globalThis.document = { fonts: { load: fonte => { pedidas.push(fonte); return Promise.resolve([]); } } };
  try { iniciarImpressao(); } finally { globalThis.document = documento; }
  assert.ok(pedidas.some(fonte => fonte.includes('"Hanken Grotesk"')), `fontes pedidas: ${pedidas.join(', ') || 'nenhuma'}`);
});
