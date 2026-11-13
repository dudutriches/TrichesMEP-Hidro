import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { instalarDomFalso, montarIdsDoHtml, disparar, encontrarTodos } from './dom-falso.mjs';
const doc = instalarDomFalso();
montarIdsDoHtml(doc, readFileSync(new URL('../../src/TrichesMEP.Hidro/ui/estudos-preliminares/index.html', import.meta.url), 'utf8'));
const mensagens = [];
globalThis.chrome = { webview: { postMessage: m => mensagens.push(m), addEventListener() {} } };
const app = await import('../../src/TrichesMEP.Hidro/ui/estudos-preliminares/app.mjs');
const { novoEstudo } = await import('../../src/TrichesMEP.Hidro/ui/estudos-preliminares/estado.mjs');
const $ = id => doc.getElementById(id);
test('inicia estudo vazio; coleta sem fonte produz mensagem e não envia coleta', () => {
  app.iniciar();
  assert.equal(app.obterEstudo().populacao.parcelas.length, 0);
  disparar($('btn-coletar'), 'click');
  assert.match($('mensagem').textContent, /origem/i);
  assert.equal(mensagens.filter(m => m.cmd === 'coletar').length, 0);
});
test('prévia permanece separada; aplicação explícita conserva dado lido e correção adotada', () => {
  const estudo = novoEstudo();
  const ambiente = { id:'a', origem:{projetoId:'p',fonteId:'f',elementoId:'1',elementoUniqueId:'u'}, lido:{nome:'Quarto',numero:'1',nivel:'Térreo',unidade:'101',area:{valorM2:12,valorOriginal:'12',unidadeOriginal:'m²'}}, adotado:{incluir:true,uso:null,areaM2:null,dormitorios:null,unidadeId:null,revisado:false},pendencias:[] };
  app.receberCarga({estudo,fontes:[],previa:{ambientes:[ambiente],fontes:[{id:'f',nome:'Arquitetura',tipo:'RVT'}],pendencias:[]}});
  assert.equal(app.obterEstudo().ambientes.length,0);
  app.aplicarPreviaAtual();
  assert.equal(app.obterEstudo().ambientes[0].lido.nome,'Quarto');
  const controles = encontrarTodos($('ambientes'), e => e.getAttribute('aria-label') === 'Uso adotado · Quarto');
  controles[0].value='dormitorio'; disparar(controles[0],'change');
  assert.equal(app.obterEstudo().ambientes[0].adotado.uso,'dormitorio');
  assert.equal(app.obterEstudo().ambientes[0].adotado.revisado,false);
  const controle=rotulo=>encontrarTodos($('ambientes'),e=>e.getAttribute('aria-label')===rotulo)[0];
  controle('Dormitórios · Quarto').value='2';disparar(controle('Dormitórios · Quarto'),'change');
  controle('Unidade · Quarto').value='101';disparar(controle('Unidade · Quarto'),'change');
  controle('Revisado · Quarto').checked=true;disparar(controle('Revisado · Quarto'),'change');
  app.consolidar();
  assert.equal(app.obterEstudo().populacao.parcelas[0].quantidade,2);
  assert.equal(app.obterEstudo().residuos.unidades.u2,1);
  assert.equal(app.recalcular().populacao.pessoasAgua,4);
});
test('38 critérios expostos e vazio numérico não adota zero', () => {
  app.receberCarga({estudo:novoEstudo(),fontes:[]});
  disparar($('btn-parcela'), 'click');
  const criterio = encontrarTodos($('parcelas'), e => e.tagName === 'SELECT')[0];
  assert.equal(criterio.children.length,38);
  const quantidade = encontrarTodos($('parcelas'), e => e.getAttribute('aria-label') === 'Quantidade da parcela')[0];
  quantidade.value=''; disparar(quantidade,'change');
  assert.equal(app.obterEstudo().populacao.parcelas[0].quantidade,null);
  assert.equal(app.obterEstudo().resultado,null);
});

test('usar critério da tabela adiciona parcela sem substituir valores adotados nem parcelas existentes', () => {
  const estudo=novoEstudo();
  estudo.populacao.parcelas=[{id:'manual-antiga',descricao:'Mantida',criterio:'multifam',quantidade:4,repeticoes:2,origemIds:[]}];
  estudo.consumo.adotadoLdia=3200;
  app.receberCarga({estudo,fontes:[]});
  const antes=app.obterEstudo();
  const usar=encontrarTodos($('criterios-consumo'),e=>e.getAttribute('aria-label')==='Usar critério: Hospital/clínica/repouso · residente · CASAN · Anexo 2')[0];
  assert.ok(usar);
  disparar(usar,'click');
  const depois=app.obterEstudo();
  assert.deepEqual(depois.populacao.parcelas[0],antes.populacao.parcelas[0]);
  assert.equal(depois.populacao.parcelas[1].criterio,'casanHospResid');
  assert.equal(depois.populacao.parcelas[1].quantidade,null);
  assert.equal(depois.populacao.parcelas[1].repeticoes,1);
  assert.equal(depois.consumo.adotadoLdia,3200);
  assert.equal(depois.resultado,null);
});

test('selecionar volume atualiza a foto sem alterar quantidade ou capacidade útil adotadas', () => {
  const estudo=novoEstudo();
  estudo.reservatorios.adotados.inf=[{marca:'Fortlev',tamanhoL:1000,quantidade:3,utilL:800}];
  app.receberCarga({estudo,fontes:[]});
  const achar=nome=>encontrarTodos($('tanques'),e=>e.getAttribute('aria-label')===nome)[0];
  const volume=achar('Volume Inferior');
  volume.value='2000'; disparar(volume,'change');
  assert.equal(achar('Volume Inferior'),volume,'Mantém o controle para preservar foco e navegação por teclado');
  assert.deepEqual(app.obterEstudo().reservatorios.adotados.inf,[{marca:'Fortlev',tamanhoL:2000,quantidade:3,utilL:800}]);
  const imagens=encontrarTodos($('tanques'),e=>e.tagName==='IMG');
  assert.equal(imagens.length,1);
  assert.match(imagens[0].getAttribute('alt'),/Fortlev/);
  assert.match($('tanques').textContent,/2[.\s]?000|2000/);
});
test('mapeamento explícito de fase/opção/unidade segue no pedido da coleta', () => {
  app.receberCarga({estudo:novoEstudo(),fontes:[{id:'f',nome:'Arquitetura',tipo:'RVT',carregado:true,fases:[{id:'fase',nome:'Nova construção'}],opcoes:[{id:'op',nome:'Modelo principal'}],parametrosUnidade:['Apartamento']}]});
  const achar=label=>encontrarTodos($('fontes'),e=>e.getAttribute('aria-label')===label)[0];
  achar('Selecionar Arquitetura').checked=true;disparar(achar('Selecionar Arquitetura'),'change');
  for(const[label,valor]of [['Fase · Arquitetura','fase'],['Opção de projeto · Arquitetura','op'],['Parâmetro de unidade · Arquitetura','Apartamento']]){achar(label).value=valor;disparar(achar(label),'change');}
  disparar($('btn-coletar'),'click');
  assert.deepEqual(mensagens.at(-1).selecoes,[{fonteId:'f',faseId:'fase',opcaoId:'op',parametroUnidade:'Apartamento'}]);
});

test('projeto atual e vínculo exigem escolhas explícitas e mantêm a seleção ao receber a prévia', () => {
  const fontes = ['host', 'v1'].map((id, i) => ({
    id, nome: i ? 'Arquitetura vinculada' : 'Projeto atual — Edifício', tipo: 'RVT', carregado: true,
    fases: [{ id: `fase-${id}`, nome: 'Nova construção' }],
    opcoes: [{ id: '-1', nome: 'Modelo principal' }], parametrosUnidade: ['Apartamento'],
  }));
  const estudo = novoEstudo();
  estudo.populacao.parcelas = [{ id: 'manual', criterio: 'multifam', quantidade: 3, repeticoes: 1, origemIds: [] }];
  app.receberCarga({ estudo, fontes });
  const achar = label => encontrarTodos($('fontes'), e => e.getAttribute('aria-label') === label)[0];
  for (const f of fontes) {
    assert.equal(achar(`Selecionar ${f.nome}`).checked, false);
    achar(`Selecionar ${f.nome}`).checked = true;
    disparar(achar(`Selecionar ${f.nome}`), 'change');
  }
  assert.match($('confirmacao-origens').textContent, /ocorrências distintas/);
  const antes = mensagens.length;
  disparar($('btn-coletar'), 'click');
  assert.equal(mensagens.length, antes);
  assert.match($('mensagem').textContent, /fase e a opção.*Projeto atual/);
  for (const f of fontes) {
    for (const [nome, valor] of [['Fase', `fase-${f.id}`], ['Opção de projeto', '-1'], ['Parâmetro de unidade', 'Apartamento']]) {
      achar(`${nome} · ${f.nome}`).value = valor;
      disparar(achar(`${nome} · ${f.nome}`), 'change');
    }
  }
  disparar($('btn-coletar'), 'click');
  const pedido = mensagens.at(-1);
  assert.equal(pedido.cmd, 'coletar');
  assert.deepEqual(pedido.selecoes, fontes.map(f => ({ fonteId: f.id, faseId: `fase-${f.id}`, opcaoId: '-1', parametroUnidade: 'Apartamento' })));
  const previa = { ambientes: [], fontes: fontes.map((f, i) => ({ ...f, selecao: pedido.selecoes[i] })), pendencias: [] };
  app.receberCarga({ estudo: pedido.estudo, fontes, previa });
  assert.equal($('previa').hidden, false);
  assert.deepEqual(app.obterEstudo().populacao.parcelas, estudo.populacao.parcelas);
  assert.equal(app.obterEstudo().ambientes.length, 0);
  for (const f of fontes) {
    assert.equal(achar(`Selecionar ${f.nome}`).checked, true);
    assert.equal(achar(`Fase · ${f.nome}`).value, `fase-${f.id}`);
    assert.equal(achar(`Opção de projeto · ${f.nome}`).value, '-1');
    assert.equal(achar(`Parâmetro de unidade · ${f.nome}`).value, 'Apartamento');
  }
  app.receberCarga({ estudo: pedido.estudo, fontes });
  assert.equal(achar(`Selecionar ${fontes[0].nome}`).checked, false);
});

test('prévia só restaura fontes carregadas e escolhas ainda disponíveis no contexto', () => {
  const fontes = [
    { id: 'host', nome: 'Projeto atual', tipo: 'RVT', carregado: true, fases: [{ id: 'nova', nome: 'Nova' }], opcoes: [{ id: '-1', nome: 'Modelo principal' }], parametrosUnidade: [] },
    { id: 'v1', nome: 'Vínculo descarregado', tipo: 'RVT', carregado: false },
  ];
  const previa = { ambientes: [], fontes: ['host', 'v1', 'removida'].map(id => ({ id, selecao: { fonteId: id, faseId: 'antiga', opcaoId: '-1', parametroUnidade: 'Apartamento' } })), pendencias: [] };
  app.receberCarga({ estudo: novoEstudo(), fontes, previa });
  const achar = label => encontrarTodos($('fontes'), e => e.getAttribute('aria-label') === label)[0];
  assert.equal(achar('Selecionar Projeto atual').checked, true);
  assert.equal(achar('Fase · Projeto atual').value, '');
  assert.equal(achar('Opção de projeto · Projeto atual').value, '-1');
  assert.equal(achar('Parâmetro de unidade · Projeto atual').value, '');
  assert.equal(achar('Selecionar Vínculo descarregado').checked, false);
  assert.equal(achar('Selecionar Vínculo descarregado').disabled, true);
  const antes = mensagens.length;
  disparar($('btn-coletar'), 'click');
  assert.equal(mensagens.length, antes);
});
test('impressão síncrona bloqueia controles e limpeza restaura snapshot', () => {
  const e=novoEstudo();
  assert.equal(app.prepararImpressaoRelatorio({estudo:e,memorial:'integrado'}),true);
  assert.equal($('btn-calcular').disabled,true);
  assert.match($('impressao-relatorio').innerHTML,/PRELIMINAR/);
  assert.equal(app.limparImpressaoRelatorio(),true);
  assert.equal($('btn-calcular').disabled,false);
});
test('consumo estimado só muda adotado por ação; edição invalida cálculo', () => {
  const estudo=novoEstudo(); estudo.populacao.parcelas=[{id:'m',criterio:'multifam',descricao:'Residencial',quantidade:20,repeticoes:1,origemIds:[]}];
  app.receberCarga({estudo,fontes:[]}); app.recalcular();
  assert.equal(app.obterEstudo().consumo.adotadoLdia,null);
  disparar($('btn-aplicar-consumo'),'click');
  assert.equal(app.obterEstudo().consumo.adotadoLdia,8000);
  assert.equal(app.obterEstudo().resultado,null);
});
test('aplicar consumo arredonda ao litro sem adotar durante o cálculo', () => {
  const estudo = novoEstudo();
  estudo.populacao.parcelas = [{
    id: 'comercial', criterio: 'comercial', descricao: 'Loja',
    quantidade: 7.5, repeticoes: 1, origemIds: [],
  }];
  app.receberCarga({ estudo, fontes: [] });
  assert.ok(Math.abs(app.recalcular().consumo.estimadoLdia - 49.9875) < 1e-10);
  assert.equal(app.obterEstudo().consumo.adotadoLdia, null);
  disparar($('btn-aplicar-consumo'), 'click');
  assert.equal(app.obterEstudo().consumo.adotadoLdia, 50);
});
test('contagem manual fica marcada; retorno ao modelo exige botão explícito', () => {
  const e=novoEstudo();e.residuos.unidadesModelo.u2=10;
  app.receberCarga({estudo:e,fontes:[]});
  const campo=encontrarTodos($('campos-residuos'),n=>n.getAttribute('aria-label')==='Unidades de 2 dormitórios')[0];
  campo.value='12';disparar(campo,'change');
  assert.equal(app.obterEstudo().residuos.unidadesEditadas,true);
  const voltar=encontrarTodos($('campos-residuos'),n=>n.tagName==='BUTTON'&&n.textContent==='Usar contagem do modelo')[0];
  disparar(voltar,'click');
  assert.equal(app.obterEstudo().residuos.unidades.u2,10);
  assert.equal(app.obterEstudo().residuos.unidadesEditadas,false);
});
test('abrir e fechar pedem confirmação para descartar alterações não salvas', () => {
  app.receberCarga({estudo:novoEstudo(),fontes:[]});
  disparar($('btn-parcela'),'click');
  let pedidos=0;globalThis.confirm=()=>{pedidos++;return false;};
  const antes=mensagens.length;
  disparar($('btn-abrir'),'click');disparar($('btn-fechar'),'click');
  assert.equal(pedidos,2);assert.equal(mensagens.length,antes);
  globalThis.confirm=()=>true;
  disparar($('btn-fechar'),'click');
  assert.equal(mensagens.at(-1).cmd,'fechar');
  delete globalThis.confirm;
});
test('retorno da coleta mantém alterações pendentes com flag ou prévia sem flag', () => {
  for (const retorno of [
    { alteracoesPendentes: true, previa: { ambientes: [], fontes: [], pendencias: [] } },
    { previa: { ambientes: [], fontes: [], pendencias: [] } },
    { alteracoesPendentes: true, previa: null },
  ]) {
    app.receberCarga({ estudo: novoEstudo(), fontes: [] });
    disparar($('btn-parcela'), 'click');
    const estudo = app.obterEstudo();
    app.receberCarga({ estudo, fontes: [], ...retorno });
    globalThis.confirm = () => false;
    const antes = mensagens.length;
    disparar($('btn-fechar'), 'click');
    assert.equal(mensagens.length, antes);
    assert.equal(app.obterEstudo().populacao.parcelas.length, 1);
  }
  app.receberCarga({ estudo: novoEstudo(), fontes: [], alteracoesPendentes: false });
  disparar($('btn-fechar'), 'click');
  assert.equal(mensagens.at(-1).cmd, 'fechar');
  delete globalThis.confirm;
});
test('leitura parcial exige justificativa e conferência visíveis; edição invalida revisão', () => {
  const e=novoEstudo();e.coleta.avisos=[{mensagem:'Nenhum IfcSpace disponível.'}];
  app.receberCarga({estudo:e,fontes:[]});
  assert.match($('avisos-leitura').textContent,/Nenhum IfcSpace/);
  const achar=label=>encontrarTodos($('avisos-leitura'),n=>n.getAttribute('aria-label')===label)[0];
  achar('Como os dados ausentes foram completados').value='Conferência manual das plantas.';
  disparar(achar('Como os dados ausentes foram completados'),'change');
  achar('Completei e conferi manualmente as informações não obtidas').checked=true;
  disparar(achar('Completei e conferi manualmente as informações não obtidas'),'change');
  assert.equal(app.obterEstudo().coleta.leituraParcialConfirmada,true);
  assert.equal(app.obterEstudo().coleta.revalidada,false);
});
