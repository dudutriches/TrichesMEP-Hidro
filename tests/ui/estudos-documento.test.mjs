// O documento do estudo e o contrato com o C#. Os valores que os dois lados precisam conhecer são declarados uma vez
// de cada lado (a página não tem como importar o C#); este teste lê o C# e confere que coincidem.
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { novoEstudo, completarEstudo } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/documento.mjs';
import { referencia } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/catalogo.mjs';
import { MEMORIAL_INTEGRADO, MEMORIAL_DE_RESIDUOS } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/memorial.mjs';
import { ORIGEM_IFC } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/origens.mjs';
import { AREAS_CONFIAVEIS } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/arquitetura.mjs';
import { nomeDaNatureza } from '../../src/TrichesMEP.Hidro/ui/estudos-preliminares/rotulos.mjs';

const fonte = caminho => readFileSync(new URL(`../../src/${caminho}`, import.meta.url), 'utf8');
const servico = fonte('TrichesMEP.Hidro.Core/EstudosPreliminares/ServicoEstudosPreliminares.cs');
const leitura = fonte('TrichesMEP.Hidro.Core/EstudosPreliminares/LeituraDaArquitetura.cs');
const coletor = fonte('TrichesMEP.Hidro/Revit/ColetorEstudosPreliminares.cs');
const preferencias = fonte('TrichesMEP.Hidro.Core/Config/RepositorioPreferencias.cs');
const comando = fonte('TrichesMEP.Hidro/Comandos/EstudosPreliminares.cs');
const janela = fonte('TrichesMEP.Hidro/Janelas/JanelaWeb.cs');
const sessao = fonte('TrichesMEP.Hidro/ui/estudos-preliminares/sessao.mjs');
const loja = fonte('TrichesMEP.Hidro/ui/estudos-preliminares/loja.mjs');

/** Valor de uma constante C# (texto ou inteiro) declarada uma única vez no arquivo. */
function constante(codigo, nome) {
  const achadas = [...codigo.matchAll(new RegExp(`\\b${nome}\\s*=\\s*(?:"([^"]*)"|(\\d+))\\s*[,;]`, 'g'))];
  assert.equal(achadas.length, 1, `${nome} deveria ser declarada uma vez`);
  return achadas[0][1] ?? Number(achadas[0][2]);
}
const textosEntreAspas = trecho => [...trecho.matchAll(/"([^"]*)"/g)].map(m => m[1]);

// O coletor só roda dentro do Revit: aqui se confere o que ele escreve em cada linha.
test('o coletor não cobra unidade de todo ambiente e entrega desmarcado o Room que não está no desenho', () => {
  assert.doesNotMatch(coletor, /Unidade\/apartamento não identificado/);
  assert.match(coletor, /\["incluir"\] = room != null \? room\.Location != null : ifc\.Valido,/);
});

test('o envelope do estudo novo é o que o C# aceita', () => {
  const estudo = novoEstudo();
  assert.equal(estudo.tipo, constante(servico, 'Tipo'));
  assert.equal(estudo.schema, constante(servico, 'Schema'));
  assert.deepEqual(estudo.referencia, {
    arquivo: constante(servico, 'ArquivoDaReferencia'),
    sha256: constante(servico, 'Sha256DaReferencia'),
    tabelasVersao: constante(servico, 'TabelasDaReferencia'),
  });
  assert.deepEqual(referencia, estudo.referencia);
});

test('todo comando que a página envia tem quem o atenda no C#', () => {
  const enviados = new Set([...sessao.matchAll(/enviar\(\s*'(\w+)'/g)].map(m => m[1]));
  const doServico = textosEntreAspas(servico.match(/\bComandos\s*=\s*new[^{;]*\{([^}]*)\}/)[1]);
  const doComando = [...comando.matchAll(/Registrar(?:Async)?\(\s*"(\w+)"/g)].map(m => m[1]);
  // "pronto" é da JanelaWeb: ela responde com a carga inicial.
  assert.match(janela, /\bcmd\b[^;\n]*==\s*"pronto"/);
  assert.deepEqual([...enviados].sort(), [...doServico, ...doComando, 'pronto'].sort());
});

test('a página é servida num host .localhost: o .local atrasa cada abertura da janela', () => {
  assert.match(constante(janela, 'Host'), /\.localhost$/);
});

test('memoriais, tipo de origem, natureza da área e tema têm os mesmos nomes nos dois lados', () => {
  assert.equal(MEMORIAL_INTEGRADO, constante(servico, 'MemorialIntegrado'));
  assert.equal(MEMORIAL_DE_RESIDUOS, constante(servico, 'MemorialDeResiduos'));
  assert.equal(ORIGEM_IFC, constante(leitura, 'OrigemIfc'));
  assert.deepEqual(AREAS_CONFIAVEIS, [constante(leitura, 'AreaLiquida'), constante(leitura, 'AreaDoAmbienteRevit')]);
  assert.deepEqual(Object.keys(nomeDaNatureza), ['AreaLiquida', 'AreaDoAmbienteRevit', 'AreaBruta', 'AreaSemNatureza'].map(nome => constante(leitura, nome)));
  const tema = constante(preferencias, 'ChaveDoTemaEscuro');
  assert.match(comando, /\["preferencias"\]\s*=\s*new\s+JObject\s*\{\s*\[RepositorioPreferencias\.ChaveDoTemaEscuro\]/);
  assert.ok(loja.includes(`preferencias?.${tema}`), 'a página lê o tema da carga pela mesma chave');
});

test('completar o estudo novo não muda nada', () => {
  assert.deepEqual(completarEstudo(novoEstudo()), novoEstudo());
});

test('completar preserva as ausências que têm significado e não inventa o envelope', () => {
  const estudo = completarEstudo({ populacao: {}, residuos: {}, consumo: { complementos: {} } });
  assert.equal('modo' in estudo.populacao, false, 'sem modo, o estudo calcula pelas parcelas guardadas');
  assert.deepEqual(estudo.residuos.unidades, {}, 'unidades ausentes não são zero');
  assert.equal('zeladoriaLdiaPorPessoa' in estudo.consumo.complementos, false);
  for (const chave of ['tipo', 'schema', 'referencia']) assert.equal(chave in estudo, false, chave);
  // O resto vem do estudo novo.
  assert.equal(estudo.reservatorios.dias, novoEstudo().reservatorios.dias);
  assert.deepEqual(estudo.residuos.frequencias, novoEstudo().residuos.frequencias);
  assert.equal(estudo.coleta.fonteSelecionadaId, null);
  assert.deepEqual(estudo.residuos.adotados, {});
});

test('completar não altera o documento recebido e repetir não muda o resultado', () => {
  const recebido = { ...novoEstudo(), ambientes: [{ id: 'a', origem: { fonteId: 'host' } }], populacao: { parcelas: [{ id: 'p', quantidade: 3 }] },
    reservatorios: { adotados: { inf: { marca: 'Fortlev', volumeL: 1000 } } } };
  const antes = JSON.stringify(recebido);
  const uma = completarEstudo(recebido);
  assert.equal(JSON.stringify(recebido), antes);
  assert.deepEqual(completarEstudo(uma), uma);
  // Arquivos antigos guardavam um tanque adotado fora de lista; null continua pedindo a sugestão automática.
  assert.deepEqual(uma.reservatorios.adotados, { inf: [{ marca: 'Fortlev', volumeL: 1000 }], sup: null, unico: null });
  assert.deepEqual(uma.ambientes[0].adotado, { incluir: false, uso: null, areaM2: null, dormitorios: null, unidadeId: null, revisado: false });
  assert.deepEqual(uma.ambientes[0].pendencias, []);
  assert.deepEqual(uma.populacao.parcelas, [{ id: 'p', quantidade: 3, repeticoes: 1, origemIds: [] }]);
});

test('item de lista que não é objeto: origem e parcela viram vazias, tanque fica para o cálculo apontar', () => {
  // É como o código de antes da refatoração lia esses itens, e assim cálculo e memorial não mudam.
  const tanque = { marca: 'Fortlev', tamanhoL: 1000, quantidade: 1 }, parcelaVazia = { repeticoes: 1, origemIds: [] };
  const estudo = completarEstudo({
    coleta: { fontes: [null, 5, 'x', { id: 'host', nome: 'Projeto atual' }] },
    populacao: { parcelas: [null, 3, { id: 'p', quantidade: 2 }] },
    reservatorios: { adotados: { inf: [null, tanque], sup: 5 } },
  });
  assert.deepEqual(estudo.coleta.fontes, [{}, {}, {}, { id: 'host', nome: 'Projeto atual' }]);
  assert.deepEqual(estudo.populacao.parcelas, [parcelaVazia, parcelaVazia, { id: 'p', quantidade: 2, ...parcelaVazia }]);
  assert.deepEqual(estudo.reservatorios.adotados, { inf: [null, tanque], sup: [5], unico: null });
});

test('pendência ou aviso que não é texto nem objeto sai da lista', () => {
  const pendencia = { campo: 'c', mensagem: 'm' };
  const estudo = completarEstudo({
    coleta: { avisos: [null, 'AVISO', 3, { mensagem: 'm' }], pendencias: [null, pendencia, false] },
    ambientes: [{ id: 'x', pendencias: [null, 'P', [1]] }],
  });
  assert.deepEqual(estudo.coleta.avisos, ['AVISO', { mensagem: 'm' }]);
  assert.deepEqual(estudo.coleta.pendencias, [pendencia]);
  assert.deepEqual(estudo.ambientes[0].pendencias, ['P']);
});

test('o que não tem a forma esperada vira o valor da ausência', () => {
  const estudo = completarEstudo({ ambientes: 'nenhum', coleta: null, populacao: { parcelas: {} }, reservatorios: [] });
  assert.deepEqual(estudo.ambientes, []);
  assert.deepEqual(estudo.coleta, novoEstudo().coleta);
  assert.deepEqual(estudo.populacao.parcelas, []);
  assert.deepEqual(estudo.reservatorios, novoEstudo().reservatorios);
  assert.deepEqual(completarEstudo(null), completarEstudo({}));
});
