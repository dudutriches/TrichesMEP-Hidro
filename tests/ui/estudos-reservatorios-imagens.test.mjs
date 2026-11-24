import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { createHash } from 'node:crypto';
import { criarFiguraTanque } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/reservatorios-imagens.mjs';
import { imagensTanques } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/reservatorios-assets/mapa.mjs';
import { instalarDomFalso, encontrar, porTag, disparar } from './dom-falso.mjs';

instalarDomFalso();
const raiz = new URL('../../src/TrichesMEP.Hidro/ui/estudos-preliminares/reservatorios-assets/', import.meta.url);

test('fotos locais preservam bytes da referência e todas as correspondências possuem arquivo', () => {
  const origem = JSON.parse(readFileSync(new URL('proveniencia.json', raiz), 'utf8'));
  const registradas = new Map(origem.imagens.map(imagem => [imagem.arquivo, imagem]));
  for (const [arquivo, imagem] of registradas) {
    const bytes = readFileSync(new URL(arquivo, raiz));
    assert.equal(createHash('sha256').update(bytes).digest('hex'), imagem.sha256);
    assert.equal(bytes.subarray(0, 4).toString(), 'RIFF');
    assert.equal(bytes.subarray(8, 12).toString(), 'WEBP');
  }
  const arquivos = Object.values(imagensTanques).flatMap(Object.values);
  assert.equal(arquivos.length, 65);
  for (const arquivo of arquivos) assert.ok(registradas.has(arquivo), arquivo);
  assert.equal(origem.paresCatalogo, 71);
  assert.equal(origem.semImagem.length, 6);
});

test('imagem tem identificação acessível, legenda da seleção e aviso de foto da linha', () => {
  const figura = criarFiguraTanque('Fortlev', 15000);
  const imagem = encontrar(figura, porTag('img'));
  assert.match(imagem.getAttribute('src'), /reservatorios-assets\/fortlev-t10000\.webp$/);
  assert.match(imagem.getAttribute('alt'), /Fortlev.*15\.000 L/);
  assert.equal(encontrar(figura, porTag('figcaption')).textContent, 'Fortlev · 15.000 L');
  assert.match(figura.textContent, /Imagem da linha de catálogo/);
});

test('volume sem foto não recebe aproximação de outro volume ou material', () => {
  for (const [marca, volume] of [['Bakof Tec', 1250], ['Bakof Tec', 16000], ['Fortlev · Cisterna Estrutural', 5000], ['Inexistente', 1000]]) {
    const figura = criarFiguraTanque(marca, volume);
    assert.equal(encontrar(figura, porTag('img')), null);
    assert.match(figura.textContent, /Imagem indisponível/);
  }
});

test('seleção incompleta orienta preencher sem apresentar foto ou volume zero', () => {
  for (const volume of [null, undefined, '', 0, NaN, -1]) {
    const figura = criarFiguraTanque('Fortlev', volume);
    assert.equal(encontrar(figura, porTag('img')), null);
    assert.equal(figura.textContent, 'Selecione a marca e o volume para visualizar o reservatório.');
  }
});

test('falha de imagem apresenta mensagem e preserva identificação da seleção', () => {
  const figura = criarFiguraTanque('Acqualimp', 1000);
  disparar(encontrar(figura, porTag('img')), 'error');
  assert.equal(encontrar(figura, porTag('img')), null);
  assert.match(figura.textContent, /Não foi possível carregar/);
  assert.equal(encontrar(figura, porTag('figcaption')).textContent, 'Acqualimp · 1.000 L');
});
