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
const estudoLegado = () => { const estudo=novoEstudo(); delete estudo.populacao.modo; delete estudo.populacao.manual; return estudo; };
test('inicia estudo vazio; coleta sem fonte produz mensagem e não envia coleta', () => {
  app.iniciar();
  assert.equal(app.obterEstudo().populacao.parcelas.length, 0);
  disparar($('btn-coletar'), 'click');
  assert.match($('mensagem').textContent, /origem/i);
  assert.equal(mensagens.filter(m => m.cmd === 'coletar').length, 0);
});
test('prévia permanece separada; aplicação explícita conserva dado lido e correção adotada', () => {
  const estudo = estudoLegado();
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
  app.receberCarga({estudo:estudoLegado(),fontes:[]});
  disparar($('btn-parcela'), 'click');
  const criterio = encontrarTodos($('parcelas'), e => e.tagName === 'SELECT')[0];
  assert.equal(criterio.children.length,38);
  const quantidade = encontrarTodos($('parcelas'), e => e.getAttribute('aria-label') === 'Quantidade da parcela')[0];
  quantidade.value=''; disparar(quantidade,'change');
  assert.equal(app.obterEstudo().populacao.parcelas[0].quantidade,null);
  assert.equal(app.obterEstudo().resultado,null);
});

test('usar critério da tabela adiciona parcela sem substituir valores adotados nem parcelas existentes', () => {
  const estudo=estudoLegado();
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
  const estudo=estudoLegado();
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
test('mapeamento explícito de fase/opção/unidade segue no pedido de uma única origem', () => {
  app.receberCarga({estudo:estudoLegado(),fontes:[{id:'f',nome:'Arquitetura',tipo:'RVT',carregado:true,fases:[{id:'fase',nome:'Nova construção'}],opcoes:[{id:'op',nome:'Modelo principal'}],parametrosUnidade:['Apartamento']}]});
  $('origem-arquitetura').value='f';disparar($('origem-arquitetura'),'change');
  const achar=label=>encontrarTodos($('opcoes-origem'),e=>e.getAttribute('aria-label')===label)[0];
  for(const[label,valor]of [['Fase · Arquitetura','fase'],['Opção de projeto · Arquitetura','op'],['Parâmetro de unidade · Arquitetura','Apartamento']]){achar(label).value=valor;disparar(achar(label),'change');}
  disparar($('btn-coletar'),'click');
  assert.deepEqual(mensagens.at(-1).selecoes,[{fonteId:'f',faseId:'fase',opcaoId:'op',parametroUnidade:'Apartamento',faseDefinidaPor:'manual',opcaoDefinidaPor:'manual'}]);
});

test('seletor único alterna projeto atual e vínculo sem apagar parcelas e restaura a escolha salva', () => {
  const fontes = ['host', 'v1'].map((id, i) => ({
    id, nome: i ? 'Arquitetura vinculada' : 'Projeto atual — Edifício', tipo: 'RVT', carregado: true,
    fases: [{ id: `fase-${id}`, nome: 'Nova construção' }],
    opcoes: [{ id: '-1', nome: 'Modelo principal' }], parametrosUnidade: ['Apartamento'],
  }));
  const estudo = estudoLegado();
  estudo.populacao.parcelas = [{ id:'manual', criterio:'multifam', quantidade:3, repeticoes:1, origemIds:[] }];
  app.receberCarga({estudo,fontes});
  assert.equal(encontrarTodos($('fontes'),e=>e.tagName==='SELECT').length,1);
  assert.equal(encontrarTodos($('fontes'),e=>e.tagName==='INPUT').length,0);
  assert.equal($('origem-arquitetura').value,'');
  for(const fonte of fontes) {
    $('origem-arquitetura').value=fonte.id;disparar($('origem-arquitetura'),'change');
    disparar($('btn-coletar'),'click');
    const pedido=mensagens.at(-1);
    assert.equal(pedido.cmd,'coletar');
    assert.equal(pedido.selecoes.length,1);
    assert.equal(pedido.selecoes[0].fonteId,fonte.id);
    assert.equal(pedido.selecoes[0].faseId,`fase-${fonte.id}`);
    assert.equal(pedido.selecoes[0].faseDefinidaPor,'fase única');
    assert.equal(pedido.selecoes[0].opcaoId,'-1');
    assert.deepEqual(pedido.estudo.populacao.parcelas,estudo.populacao.parcelas);
  }
  const pedido=mensagens.at(-1);
  const previa={ambientes:[],fontes:[{...fontes[1],selecao:pedido.selecoes[0]}],pendencias:[]};
  app.receberCarga({estudo:pedido.estudo,fontes,previa});
  assert.equal($('origem-arquitetura').value,'v1');
  assert.equal($('previa').hidden,false);
  assert.deepEqual(app.obterEstudo().populacao.parcelas,estudo.populacao.parcelas);
  app.receberCarga({estudo:pedido.estudo,fontes});
  assert.equal($('origem-arquitetura').value,'v1');
});

test('escolha antiga inválida não é substituída por sugestão; vínculo descarregado fica indisponível', () => {
  const fontes=[
    {id:'host',nome:'Projeto atual',tipo:'RVT',carregado:true,fases:[{id:'nova',nome:'Nova'}],opcoes:[{id:'-1',nome:'Modelo principal'}],parametrosUnidade:[]},
    {id:'v1',nome:'Vínculo descarregado',tipo:'RVT',carregado:false},
  ];
  const estudo=estudoLegado();estudo.coleta.fonteSelecionadaId='host';
  const previa={ambientes:[],fontes:['host','v1','removida'].map(id=>({id,selecao:{fonteId:id,faseId:'antiga',opcaoId:'-1',parametroUnidade:'Apartamento'}})),pendencias:[]};
  app.receberCarga({estudo,fontes,previa});
  const achar=label=>encontrarTodos($('opcoes-origem'),e=>e.getAttribute('aria-label')===label)[0];
  assert.equal(achar('Fase · Projeto atual').value,'');
  assert.equal(achar('Opção de projeto · Projeto atual').value,'-1');
  assert.equal(achar('Parâmetro de unidade · Projeto atual').value,'');
  assert.equal($('origem-arquitetura').children.find(o=>o.value==='v1').disabled,true);
  const antes=mensagens.length;
  disparar($('btn-coletar'),'click');
  assert.equal(mensagens.length,antes);
  assert.equal($('detalhes-leitura-modelo').open,true);
});

test('fase do contexto é registrada; vínculo ambíguo pede revisão em População', () => {
  const fontes=[
    {id:'host',nome:'Projeto atual',carregado:true,fases:[{id:'1',nome:'Existente'},{id:'2',nome:'Nova'}],opcoes:[{id:'-1',nome:'Principal'}],selecaoSugerida:{faseId:'2',faseDefinidaPor:'fase da vista ativa',opcaoId:'-1',opcaoDefinidaPor:'modelo principal'}},
    {id:'v1',nome:'Arquitetura',carregado:true,fases:[{id:'a',nome:'A'},{id:'b',nome:'B'}],opcoes:[{id:'-1',nome:'Principal'}]},
  ];
  app.receberCarga({estudo:novoEstudo(),fontes});
  $('origem-arquitetura').value='host';disparar($('origem-arquitetura'),'change');disparar($('btn-coletar'),'click');
  assert.equal(mensagens.at(-1).selecoes[0].faseId,'2');
  assert.equal(mensagens.at(-1).selecoes[0].faseDefinidaPor,'fase da vista ativa');
  $('origem-arquitetura').value='v1';disparar($('origem-arquitetura'),'change');
  const antes=mensagens.length;disparar($('btn-coletar'),'click');
  assert.equal(mensagens.length,antes);
  assert.match($('mensagem').textContent,/fase.*revisão/);
});

test('impressão síncrona bloqueia controles e limpeza restaura snapshot', () => {
  const e=estudoLegado();
  assert.equal(app.prepararImpressaoRelatorio({estudo:e,memorial:'integrado'}),true);
  assert.equal($('btn-calcular').disabled,true);
  assert.match($('impressao-relatorio').innerHTML,/PRELIMINAR/);
  assert.equal(app.limparImpressaoRelatorio(),true);
  assert.equal($('btn-calcular').disabled,false);
});
test('consumo estimado só muda adotado por ação; edição invalida cálculo', () => {
  const estudo=estudoLegado(); estudo.populacao.parcelas=[{id:'m',criterio:'multifam',descricao:'Residencial',quantidade:20,repeticoes:1,origemIds:[]}];
  app.receberCarga({estudo,fontes:[]}); app.recalcular();
  assert.equal(app.obterEstudo().consumo.adotadoLdia,null);
  disparar($('btn-aplicar-consumo'),'click');
  assert.equal(app.obterEstudo().consumo.adotadoLdia,8000);
  assert.equal(app.obterEstudo().resultado,null);
});
test('aplicar consumo arredonda ao litro sem adotar durante o cálculo', () => {
  const estudo = estudoLegado();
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
  const e=estudoLegado();e.residuos.unidadesModelo.u2=10;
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
  app.receberCarga({estudo:estudoLegado(),fontes:[]});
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
    app.receberCarga({ estudo: estudoLegado(), fontes: [] });
    disparar($('btn-parcela'), 'click');
    const estudo = app.obterEstudo();
    app.receberCarga({ estudo, fontes: [], ...retorno });
    globalThis.confirm = () => false;
    const antes = mensagens.length;
    disparar($('btn-fechar'), 'click');
    assert.equal(mensagens.length, antes);
    assert.equal(app.obterEstudo().populacao.parcelas.length, 1);
  }
  app.receberCarga({ estudo: estudoLegado(), fontes: [], alteracoesPendentes: false });
  disparar($('btn-fechar'), 'click');
  assert.equal(mensagens.at(-1).cmd, 'fechar');
  delete globalThis.confirm;
});
test('leitura parcial exige justificativa e conferência visíveis; edição invalida revisão', () => {
  const e=estudoLegado();e.coleta.avisos=[{mensagem:'Nenhum IfcSpace disponível.'}];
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

test('modo manual alimenta população e consumo sem apagar dados anteriores ao alternar', () => {
  const estudo=novoEstudo();
  estudo.populacao.parcelas=[{id:'antiga',criterio:'multifam',quantidade:3,repeticoes:1,origemIds:[]}];
  estudo.populacao.adotadaAgua=999;
  app.receberCarga({estudo,fontes:[]});
  $('origem-populacao').value='manual';disparar($('origem-populacao'),'change');
  const achar=nome=>encontrarTodos($('entrada-populacao-manual'),n=>n.getAttribute('aria-label')===nome)[0];
  for(const[nome,valor]of [['População informada (pessoas)','12'],['Consumo por pessoa (L/pessoa·dia)','150']]) {
    achar(nome).value=valor;disparar(achar(nome),'change');
  }
  assert.equal(app.recalcular().populacao.pessoasAgua,12);
  assert.equal(app.recalcular().consumo.estimadoLdia,1800);
  assert.equal($('leitura-populacao').hidden,false,'A leitura compartilhada continua disponível para resíduos');
  const calculado=encontrarTodos($('resultados-populacao'),n=>n.getAttribute('aria-label')==='População usada no cálculo (pessoas)')[0];
  assert.equal(calculado.value,'12');
  assert.equal(calculado.readOnly,true);
  assert.match($('resultados-populacao').textContent,/Calculado/);
  $('origem-populacao').value='modelo';disparar($('origem-populacao'),'change');
  assert.deepEqual(app.obterEstudo().populacao.manual,{pessoas:12,perCap:150});
  assert.deepEqual(app.obterEstudo().populacao.parcelas,estudo.populacao.parcelas);
  assert.equal(app.obterEstudo().populacao.adotadaAgua,999);
  $('origem-populacao').value='manual';disparar($('origem-populacao'),'change');
  assert.equal(achar('População informada (pessoas)').value,'12');
});

test('prévia populacional mostra reconhecido e pendências sem aplicar ou aprovar ambientes', () => {
  const estudo=novoEstudo();estudo.coleta.fonteSelecionadaId='host';
  const linhas=['Quarto','Ambiente indefinido'].map((nome,i)=>({
    id:`a${i}`,origem:{fonteId:'host',elementoUniqueId:`a${i}`},lido:{nome},adotado:{incluir:true,revisado:false},pendencias:[],
  }));
  const previa={ambientes:linhas,fontes:[{id:'host'}],pendencias:[]};
  const antes=structuredClone(previa);
  app.receberCarga({estudo,fontes:[{id:'host',nome:'Projeto atual',carregado:true}],previa});
  const valor=nome=>encontrarTodos($('resultados-populacao'),n=>n.getAttribute('aria-label')===nome)[0].value;
  assert.equal(valor('População reconhecida no modelo (pessoas)'),'2');
  assert.equal(valor('População usada no cálculo (pessoas)'),'Não determinado');
  assert.match($('pendencias-populacao').textContent,/Prévia parcial/);
  assert.match($('pendencias-populacao').textContent,/Revisão pendente/);
  assert.equal(app.obterEstudo().ambientes.length,0);
  assert.deepEqual(previa,antes);
});

test('origem vazia ou indisponível nunca aparece como população zero', () => {
  for(const fontes of [[],[{id:'host',nome:'Projeto atual',carregado:true}]]) {
    const estudo=novoEstudo();estudo.coleta.fonteSelecionadaId='host';
    app.receberCarga({estudo,fontes,previa:{ambientes:[],fontes:[{id:'host'}],pendencias:['Sem ambientes']}});
    const valores=encontrarTodos($('resultados-populacao'),n=>n.tagName==='INPUT');
    assert.ok(valores.every(n=>n.value==='Não determinado'));
    if(!fontes.length)assert.match($('pendencias-populacao').textContent,/indisponível/);
  }
});

test('abrir legado não escolhe modo; ativar parcelas é ação explícita e conserva manual', () => {
  const legado=estudoLegado();
  legado.populacao.parcelas=[{id:'antiga',criterio:'multifam',quantidade:3,repeticoes:1,origemIds:[]}];
  app.receberCarga({estudo:legado,fontes:[]});
  assert.equal($('origem-populacao').value,'');
  assert.deepEqual(app.obterEstudo(),legado);
  assert.equal(app.recalcular().populacao.pessoasAgua,6);
  $('origem-populacao').value='manual';disparar($('origem-populacao'),'change');
  const antes=app.obterEstudo().populacao.manual;
  disparar($('btn-parcela'),'click');
  assert.equal(app.obterEstudo().populacao.modo,'manual');
  assert.match($('mensagem').textContent,/Calcular pelas parcelas preservadas/);
  disparar($('btn-usar-parcelas'),'click');
  assert.equal(app.obterEstudo().populacao.modo,undefined);
  assert.deepEqual(app.obterEstudo().populacao.manual,antes);
  assert.match($('aviso-modo-populacao').textContent,/Cálculo pelas parcelas preservadas/);
});

test('Arquitetura guarda somente seletor; revisão e parcelas ficam recolhidas na População', () => {
  const html=readFileSync(new URL('../../src/TrichesMEP.Hidro/ui/estudos-preliminares/index.html',import.meta.url),'utf8');
  const arquitetura=html.match(/<section id="origem"[\s\S]*?<\/section>/)[0];
  assert.match(arquitetura,/id="fontes"/);
  assert.doesNotMatch(arquitetura,/<button|id="ambientes"|id="previa"/);
  const detalhes=html.match(/<details id="detalhes-populacao"[^>]*>[\s\S]*?<\/details>/)[0];
  assert.doesNotMatch(detalhes.split('>')[0],/\sopen(?:\s|=|$)/);
  assert.match(detalhes,/id="btn-parcela"/);
  assert.match(detalhes,/id="btn-usar-parcelas"/);
});

test('unidades de resíduos seguem a fonte; edição copia as quatro contagens e preserva histórico', () => {
  const estudo=novoEstudo();estudo.coleta.fonteSelecionadaId='host';
  const linha=(id,fonte,unidade,quartos)=>({id,origem:{fonteId:fonte},lido:{nome:id},adotado:{incluir:true,revisado:true,uso:'dormitorio',dormitorios:quartos,unidadeId:unidade}});
  estudo.ambientes=[linha('h1','host','A',2),linha('h2','host','B',1),linha('v1','v1','C',3),linha('v2','v1','D',1)];
  estudo.residuos.unidades={u1:99,u2:88,u3:77,u4:66};
  estudo.residuos.unidadesModelo=structuredClone(estudo.residuos.unidades);
  const historico=structuredClone(estudo.residuos.unidadesModelo);
  const fontes=['host','v1'].map(id=>({id,nome:id,carregado:true}));
  app.receberCarga({estudo,fontes});
  const campoUnidade=n=>encontrarTodos($('campos-residuos'),e=>e.getAttribute('aria-label')===`Unidades de ${n} dormitório${n>1?'s':''}`)[0];
  const valores=()=>[1,2,3,4].map(n=>campoUnidade(n).value);
  assert.deepEqual(valores(),['1','1','0','0']);
  $('origem-arquitetura').value='v1';disparar($('origem-arquitetura'),'change');
  assert.deepEqual(valores(),['1','0','1','0']);
  campoUnidade(2).value='4';disparar(campoUnidade(2),'change');
  assert.deepEqual(app.obterEstudo().residuos.unidades,{u1:1,u2:4,u3:1,u4:0});
  assert.equal(app.obterEstudo().residuos.unidadesEditadas,true);
  assert.deepEqual(app.obterEstudo().residuos.unidadesModelo,historico);
  $('origem-arquitetura').value='host';disparar($('origem-arquitetura'),'change');
  assert.deepEqual(valores(),['1','4','1','0']);
  const usar=encontrarTodos($('campos-residuos'),e=>e.tagName==='BUTTON'&&e.textContent==='Usar contagem do modelo')[0];
  disparar(usar,'click');
  assert.deepEqual(valores(),['1','1','0','0']);
  assert.deepEqual(app.obterEstudo().residuos.unidades,{u1:1,u2:1,u3:0,u4:0});
  assert.equal(app.obterEstudo().residuos.unidadesEditadas,false);
  assert.deepEqual(app.obterEstudo().residuos.unidadesModelo,historico);
});

test('contagem derivada incompleta mostra ausência e primeira edição não adota zeros invisíveis', () => {
  const estudo=novoEstudo();estudo.coleta.fonteSelecionadaId='host';
  estudo.residuos.unidades={u1:9,u2:8,u3:7,u4:6};
  const historico=structuredClone(estudo.residuos.unidadesModelo);
  app.receberCarga({estudo,fontes:[{id:'host',nome:'Projeto atual',carregado:true}]});
  const unidade=n=>encontrarTodos($('campos-residuos'),e=>e.getAttribute('aria-label')===`Unidades de ${n} dormitório${n>1?'s':''}`)[0];
  for(const n of [1,2,3,4]) { assert.equal(unidade(n).value,'');assert.equal(unidade(n).placeholder,'Não determinado'); }
  assert.match($('campos-residuos').textContent,/dados ausentes não são zero/);
  const usar=encontrarTodos($('campos-residuos'),e=>e.tagName==='BUTTON'&&e.textContent==='Usar contagem do modelo')[0];
  assert.equal(usar.disabled,true);
  unidade(1).value='2';disparar(unidade(1),'change');
  assert.deepEqual(app.obterEstudo().residuos.unidades,{u1:2,u2:null,u3:null,u4:null});
  assert.deepEqual(app.obterEstudo().residuos.unidadesModelo,historico);
});

test('limpar população de resíduos atualiza contagens antes da próxima edição', () => {
  const estudo=novoEstudo();estudo.coleta.fonteSelecionadaId='v1';
  estudo.ambientes=[{id:'v',origem:{fonteId:'v1'},lido:{nome:'Quarto'},adotado:{incluir:true,revisado:true,uso:'dormitorio',dormitorios:1,unidadeId:'A'}}];
  estudo.residuos.populacao=21;estudo.residuos.unidades={u1:1,u2:1,u3:2,u4:3};
  app.receberCarga({estudo,fontes:[{id:'v1',nome:'Arquitetura',carregado:true}]});
  const achar=nome=>encontrarTodos($('campos-residuos'),n=>n.getAttribute('aria-label')===nome)[0];
  const populacao=achar('População residencial adotada para resíduos (pessoas)');
  populacao.value='';disparar(populacao,'change');
  assert.equal(achar('Unidades de 2 dormitórios').value,'0');
  const duas=achar('Unidades de 2 dormitórios');duas.value='4';disparar(duas,'change');
  assert.deepEqual(app.obterEstudo().residuos.unidades,{u1:1,u2:4,u3:0,u4:0});
});

test('abas preservam valores e resultado existente, filtram resumo e navegação sem recalcular', () => {
  const estudo=estudoLegado();
  estudo.populacao.parcelas=[{id:'a',criterio:'multifam',quantidade:3,repeticoes:1,origemIds:[]}];
  estudo.consumo.adotadoLdia=1200;estudo.residuos.populacao=5;estudo.residuos.justificativaPopulacao='Revisada';
  app.receberCarga({estudo,fontes:[],aba:'agua'});
  app.recalcular();
  const antes=app.obterEstudo();
  assert.match($('painel-resultado').innerHTML,/Consumo estimado/);
  assert.doesNotMatch($('painel-resultado').innerHTML,/Resíduos sólidos · volumes/);
  disparar($('aba-residuos'),'click');
  assert.equal($('painel-agua').hidden,true);
  assert.equal($('painel-residuos').hidden,false);
  assert.equal($('aba-residuos').getAttribute('aria-selected'),'true');
  assert.equal($('aba-residuos').getAttribute('tabindex'),'0');
  assert.equal($('aba-agua').getAttribute('tabindex'),'-1');
  assert.equal($('nav-populacao').hidden,true);
  assert.equal($('nav-consumo').hidden,true);
  assert.equal($('nav-reservatorios').hidden,true);
  assert.equal($('nav-residuos').hidden,false);
  assert.equal($('btn-pdf-residuos').hidden,false);
  assert.match($('painel-resultado').innerHTML,/Resíduos sólidos · volumes/);
  assert.doesNotMatch($('painel-resultado').innerHTML,/Consumo estimado/);
  assert.deepEqual(app.obterEstudo(),antes);
  disparar($('aba-agua'),'click');
  assert.equal($('painel-agua').hidden,false);
  assert.equal($('btn-pdf-residuos').hidden,true);
  assert.match($('painel-resultado').innerHTML,/Consumo estimado/);
  assert.deepEqual(app.obterEstudo(),antes);
});

test('abas funcionam por teclado e troca sem cálculo mantém resultado nulo', () => {
  app.receberCarga({estudo:novoEstudo(),fontes:[],aba:'agua'});
  assert.equal(disparar($('aba-agua'),'keydown',{key:'ArrowRight'}).defaultPrevented,true);
  assert.equal($('aba-residuos').getAttribute('aria-selected'),'true');
  assert.equal(app.obterEstudo().resultado,null);
  disparar($('aba-residuos'),'keydown',{key:'Home'});
  assert.equal($('aba-agua').getAttribute('aria-selected'),'true');
  disparar($('aba-agua'),'keydown',{key:'End'});
  assert.equal($('aba-residuos').getAttribute('aria-selected'),'true');
  disparar($('aba-residuos'),'keydown',{key:'ArrowLeft'});
  assert.equal($('aba-agua').getAttribute('aria-selected'),'true');
  assert.equal(app.obterEstudo().resultado,null);
});

test('leitura compartilhada preserva a aba resíduos no pedido e na reabertura', () => {
  const fontes=[{id:'host',nome:'Projeto atual',carregado:true,fases:[{id:'1',nome:'Nova'}],opcoes:[{id:'-1',nome:'Principal'}]}];
  const estudo=novoEstudo();estudo.coleta.fonteSelecionadaId='host';
  app.receberCarga({estudo,fontes,aba:'residuos'});
  disparar($('btn-coletar'),'click');
  const pedido=mensagens.at(-1);
  assert.equal(pedido.aba,'residuos');
  assert.equal(pedido.cmd,'coletar');
  app.receberCarga({estudo:pedido.estudo,fontes,aba:pedido.aba,previa:{ambientes:[],fontes:[{id:'host',selecao:pedido.selecoes[0]}],pendencias:[]}});
  assert.equal($('painel-residuos').hidden,false);
  assert.equal($('leitura-populacao').hidden,false);
  assert.equal($('previa').hidden,false);
  const html=readFileSync(new URL('../../src/TrichesMEP.Hidro/ui/estudos-preliminares/index.html',import.meta.url),'utf8');
  assert.ok(html.indexOf('id="detalhes-leitura-modelo"')<html.indexOf('id="painel-agua"'));
  assert.equal((html.match(/id="btn-coletar"/g)||[]).length,1);
  assert.equal(encontrarTodos($('campos-populacao'),n=>n.getAttribute('aria-label')==='População resíduos a transferir (pessoas, opcional)').length,0);
  assert.equal(encontrarTodos($('campos-residuos'),n=>n.getAttribute('aria-label')==='População resíduos a transferir (pessoas, opcional)').length,1);
});

test('complementos históricos não são apresentados como base efetiva nos modos novos', () => {
  for(const modo of ['modelo','manual']) {
    const estudo=novoEstudo();estudo.populacao.modo=modo;
    estudo.consumo.complementosModelo={areasComunsM2:1002,lojasM2:999};
    app.receberCarga({estudo,fontes:[]});
    assert.doesNotMatch($('campos-consumo').textContent,/Consolidados da arquitetura/);
    assert.deepEqual(app.obterEstudo().consumo.complementosModelo,estudo.consumo.complementosModelo);
  }
  app.receberCarga({estudo:estudoLegado(),fontes:[]});
  assert.match($('campos-consumo').textContent,/Consolidados da arquitetura/);
});
