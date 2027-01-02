import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import { instalarDomFalso, montarIdsDoHtml, disparar, encontrarTodos } from './dom-falso.mjs';
const doc = instalarDomFalso();
const html = readFileSync(new URL('../../src/TrichesMEP.Hidro/ui/estudos-preliminares/index.html', import.meta.url), 'utf8');
montarIdsDoHtml(doc, html);
// A ponte com o C#: guarda o que a página envia e entrega à página o que o C# enviaria.
const mensagens = [], ouvintes = [];
globalThis.chrome = { webview: { postMessage: m => mensagens.push(m), addEventListener: (_tipo, fn) => ouvintes.push(fn) } };
const doCSharp = mensagem => { for (const fn of ouvintes) fn({ data: mensagem }); };
const ui = '../../src/TrichesMEP.Hidro/ui/estudos-preliminares';
const { iniciar } = await import(`${ui}/app.mjs`);
const loja = await import(`${ui}/loja.mjs`);
const impressao = await import(`${ui}/impressao.mjs`);
const { novoEstudo, completarEstudo } = await import(`${ui}/documento.mjs`);
iniciar();
const $ = id => doc.getElementById(id);
const porRotulo = (host, rotulo) => encontrarTodos($(host), e => e.getAttribute('aria-label') === rotulo)[0];
const mudar = (no, valor) => { no.value = valor; disparar(no, 'change'); };
const marcar = (no, valor) => { no.checked = valor; disparar(no, 'change'); };
const estudoLegado = () => { const estudo=novoEstudo(); delete estudo.populacao.modo; delete estudo.populacao.manual; return estudo; };
// Como o ColetorEstudosPreliminares sugere a seleção de uma origem de fase única.
const sugestao = fase => ({ faseId: fase, faseDefinidaPor: 'fase única', opcaoId: '-1', opcaoDefinidaPor: 'modelo principal' });

test('inicia estudo vazio; coleta sem fonte produz mensagem e não envia coleta', () => {
  assert.deepEqual(mensagens.map(m => m.cmd), ['pronto']);
  assert.equal(loja.obterEstudo().populacao.parcelas.length, 0);
  disparar($('btn-coletar'), 'click');
  assert.match($('mensagem').textContent, /origem/i);
  assert.equal(mensagens.filter(m => m.cmd === 'coletar').length, 0);
});
test('origem sem parâmetros listados oferece o botão, pede a descrição e volta com o seletor', () => {
  const fonte = { id: 'ifc', nome: 'Arquitetura IFC', tipo: 'IFC', carregado: true, fases: [{ id: 'f', nome: 'Nova' }],
    opcoes: [{ id: '-1', nome: 'Modelo principal' }], parametrosUnidade: null, selecaoSugerida: sugestao('f') };
  loja.receberCarga({ estudo: novoEstudo(), fontes: [fonte] });
  mudar($('origem-arquitetura'), fonte.id);
  assert.equal(porRotulo('opcoes-origem', 'Parâmetro de unidade · Arquitetura IFC'), undefined);
  assert.ok(porRotulo('opcoes-origem', 'Fase · Arquitetura IFC'));
  const listar = porRotulo('opcoes-origem', 'Listar parâmetros de unidade · Arquitetura IFC');
  const antes = mensagens.length;
  disparar(listar, 'click');
  assert.equal(mensagens.length, antes + 1);
  const pedido = mensagens.at(-1);
  assert.equal(pedido.cmd, 'descrever');
  assert.equal(pedido.fonteId, 'ifc');
  assert.equal(pedido.estudo.coleta.fonteSelecionadaId, 'ifc');
  assert.equal(pedido.alterado, true);
  loja.receberCarga({ estudo: pedido.estudo, fontes: [{ ...fonte, parametrosUnidade: ['Apartamento'] }], alteracoesPendentes: true });
  assert.ok(porRotulo('opcoes-origem', 'Parâmetro de unidade · Arquitetura IFC'));
  assert.equal(porRotulo('opcoes-origem', 'Listar parâmetros de unidade · Arquitetura IFC'), undefined);
  assert.equal(loja.selecaoAtual().faseId, 'f');
});
test('lista de parâmetros de unidade devolve a seleção da página, acima da prévia anterior', () => {
  const fonte = { id: 'ifc', nome: 'Arquitetura IFC', tipo: 'IFC', carregado: true, fases: [{ id: 'f', nome: 'Nova' }, { id: 'g', nome: 'Existente' }],
    opcoes: [{ id: '-1', nome: 'Modelo principal' }], parametrosUnidade: null, selecaoSugerida: sugestao('f') };
  // A prévia pendente leu a fase sugerida; depois disso a fase foi trocada na página.
  const previa = { ambientes: [], fontes: [{ id: 'ifc', selecao: { fonteId: 'ifc', faseId: 'f', opcaoId: '-1', parametroUnidade: null } }], pendencias: [] };
  loja.receberCarga({ estudo: novoEstudo(), fontes: [fonte], previa });
  mudar($('origem-arquitetura'), fonte.id);
  mudar(porRotulo('opcoes-origem', 'Fase · Arquitetura IFC'), 'g');
  disparar(porRotulo('opcoes-origem', 'Listar parâmetros de unidade · Arquitetura IFC'), 'click');
  const pedido = mensagens.at(-1);
  assert.equal(pedido.cmd, 'descrever');
  assert.deepEqual(pedido.selecoes?.map(s => [s.fonteId, s.faseId]), [['ifc', 'g']]);
  // O C# reabre a janela com a prévia de antes e devolve as seleções que a página mandou.
  loja.receberCarga({ estudo: pedido.estudo, fontes: [{ ...fonte, parametrosUnidade: ['Apartamento'] }], previa, alteracoesPendentes: true, selecoes: pedido.selecoes });
  assert.equal(porRotulo('opcoes-origem', 'Fase · Arquitetura IFC').value, 'g');
});
test('leitura só habilita quando a origem escolhida está carregada', () => {
  const fonte = { id: 'rvt', nome: 'Arquitetura', carregado: true };
  loja.receberCarga({ estudo: novoEstudo(), fontes: [fonte] });
  assert.equal($('btn-coletar').disabled, true);
  assert.match($('ajuda-leitura').textContent, /Escolha o modelo/);
  mudar($('origem-arquitetura'), fonte.id);
  assert.equal($('btn-coletar').disabled, false);
  const estudo = loja.obterEstudo();
  loja.receberCarga({ estudo, fontes: [{ ...fonte, carregado: false }] });
  assert.equal($('btn-coletar').disabled, true);
  assert.match($('ajuda-leitura').textContent, /Nenhum modelo/);
});
test('prévia permanece separada; aplicação explícita conserva dado lido e correção adotada', () => {
  const estudo = estudoLegado();
  const ambiente = { id:'a', origem:{projetoId:'p',fonteId:'f',elementoId:'1',elementoUniqueId:'u'}, lido:{nome:'Quarto',numero:'1',nivel:'Térreo',unidade:'101',area:{valorM2:12,valorOriginal:'12',unidadeOriginal:'m²'}}, adotado:{incluir:true},pendencias:[] };
  loja.receberCarga({estudo,fontes:[],previa:{ambientes:[ambiente],fontes:[{id:'f',nome:'Arquitetura',tipo:'RVT'}],pendencias:[]}});
  assert.equal(loja.obterEstudo().ambientes.length,0);
  loja.aplicarPreviaAtual();
  assert.equal(loja.obterEstudo().ambientes[0].lido.nome,'Quarto');
  mudar(porRotulo('ambientes','Uso adotado · Quarto 1'),'dormitorio');
  assert.equal(loja.obterEstudo().ambientes[0].adotado.uso,'dormitorio');
  assert.equal(loja.obterEstudo().ambientes[0].adotado.revisado,false);
  mudar(porRotulo('ambientes','Dormitórios · Quarto 1'),'2');
  mudar(porRotulo('ambientes','Unidade · Quarto 1'),'101');
  marcar(porRotulo('ambientes','Revisado · Quarto 1'),true);
  loja.consolidar();
  assert.equal(loja.obterEstudo().populacao.parcelas[0].quantidade,2);
  assert.equal(loja.obterEstudo().residuos.unidades.u2,1);
  assert.equal(loja.recalcular().populacao.pessoasAgua,4);
});

test('na releitura, a recusa diz a caixa que autoriza, e a tabela só desmarca o ambiente alterado', () => {
  const lidos=()=>['1','2'].map(numero=>({id:`a${numero}`,origem:{fonteId:'f'},lido:{nome:'Quarto',numero,area:{valorM2:12}},adotado:{incluir:true},pendencias:[]}));
  const estudo=novoEstudo();estudo.coleta.fontes=[{id:'f'}];
  estudo.ambientes=lidos().map(linha=>({...linha,adotado:{incluir:true,revisado:true,uso:'loja',areaM2:10}}));
  const ambientes=lidos();ambientes[1].lido.area.valorM2=20;
  loja.receberCarga({estudo,fontes:[],previa:{ambientes,fontes:[{id:'f'}],pendencias:[]}});
  assert.match($('previa').textContent,/0 novos, 1 alterados, 0 retirados\. Aplicar troca as correções só dos ambientes alterados; os retirados saem, e os demais conservam as correções\./);
  disparar($('btn-aplicar-previa'),'click');
  const [,rotulo]=/id="substituir-correcoes">\s*([^<]+?)\s*<\/label>/.exec(html);
  assert.ok($('mensagem').textContent.includes(`“${rotulo}”`),$('mensagem').textContent);
  $('substituir-correcoes').checked=true;
  disparar($('btn-aplicar-previa'),'click');
  assert.deepEqual(['1','2'].map(numero=>porRotulo('ambientes',`Revisado · Quarto ${numero}`).checked),[true,false]);
  assert.deepEqual(['1','2'].map(numero=>porRotulo('ambientes',`Uso adotado · Quarto ${numero}`).value),['loja','dormitorio']);
});

test('a prévia avisa quando a duplicidade some e a tabela pede a revisão do quarto recuperado', () => {
  const estudo = novoEstudo();
  estudo.coleta.fontes = [{ id: 'f' }];
  const quarto = numero => ({ id: numero, origem: { fonteId: 'f', ifcGuid: 'repetido' },
    lido: { nome: 'Quarto', numero }, adotado: { incluir: false, revisado: false }, pendencias: ['GUID duplicado'] });
  estudo.ambientes = [quarto('1'), quarto('2')];
  const corrigido = { ...quarto('1'), adotado: { incluir: true }, pendencias: [] };
  loja.receberCarga({ estudo, fontes: [], previa: { ambientes: [corrigido], fontes: [{ id: 'f' }], pendencias: [] } });
  assert.match($('previa').textContent, /GUID IFC.*inclusão/);
  disparar($('btn-aplicar-previa'), 'click');
  assert.match($('mensagem').textContent, /GUID IFC/);
  assert.equal(loja.obterEstudo().ambientes.length, 2);
  $('substituir-correcoes').checked = true;
  disparar($('btn-aplicar-previa'), 'click');
  assert.equal(porRotulo('ambientes', 'Incluir Quarto 1').checked, true);
  assert.equal(porRotulo('ambientes', 'Revisado · Quarto 1').checked, false);
});

test('a autorização para substituir correções vale para uma releitura só', () => {
  const autorizada=$('substituir-correcoes'),fontes=['f','g'].map(id=>({id,nome:id,carregado:true}));
  const quarto=(valorM2,adotado)=>({id:'a',origem:{fonteId:'f'},lido:{nome:'Quarto',area:{valorM2}},adotado,pendencias:[]});
  const estudo=novoEstudo();Object.assign(estudo.coleta,{fontes:[{id:'f'}],fonteSelecionadaId:'f'});
  estudo.ambientes=[quarto(12,{incluir:true,revisado:true,uso:'loja',areaM2:10})];
  const carga={estudo,fontes,previa:{ambientes:[quarto(20,{incluir:true})],fontes:[{id:'f'}],pendencias:[]}};
  loja.receberCarga(carga);
  // Marcada, ela espera o clique: corrigir uma linha não a desmarca.
  autorizada.checked=true;
  mudar(porRotulo('ambientes','Área adotada · Quarto'),'11');
  assert.equal(autorizada.checked,true);
  disparar($('btn-aplicar-previa'),'click');
  assert.equal(loja.obterEstudo().ambientes[0].lido.area.valorM2,20);
  assert.equal(autorizada.checked,false,'Aplicar');
  const desmarcam={
    'Trocar a origem':()=>mudar($('origem-arquitetura'),'g'),
    'Abrir um estudo do arquivo':()=>doCSharp({tipo:'resultado',cmd:'abrir',ok:true,mensagem:'',erros:[],dados:{estudo:novoEstudo(),alteracoesPendentes:false}}),
    'Receber a carga da janela':()=>loja.receberCarga(carga),
  };
  for(const [nome,agir] of Object.entries(desmarcam)){
    loja.receberCarga(carga);
    autorizada.checked=true;
    agir();
    assert.equal(autorizada.checked,false,nome);
  }
});

test('título e rótulos do ambiente juntam nome e número sem repetir o número', () => {
  const casos=[
    ['Dormitório','101','Dormitório 101'],['Dormitório 101','101','Dormitório 101'],['Dormitório-101','101','Dormitório-101'],['101','101','101'],
    ['Sala 1101','101','Sala 1101 101'],['Sala A101','101','Sala A101 101'], // os mesmos algarismos no fim de outro número
    ['Dormitório',null,'Dormitório'],['Dormitório',' ','Dormitório'],['','101','101'],[null,101,'101'],[null,null,'a10'], // sem nenhum, a identidade
    [' Sala ','1','Sala 1'], // espaço em volta do nome não entra no título
  ];
  const ambientes=casos.map(([nome,numero],i)=>({id:`a${i}`,origem:{fonteId:'f'},lido:{nome,numero,nivel:'Térreo'},adotado:{incluir:true,uso:'ocupacao',criterio:'custom'},pendencias:[]}));
  loja.receberCarga({estudo:{...novoEstudo(),ambientes},fontes:[],previa:null});
  const titulos=casos.map(([,,titulo])=>titulo);
  assert.deepEqual(encontrarTodos($('ambientes'),e=>e.tagName==='STRONG').map(e=>e.textContent),titulos);
  // Com critério personalizado, a linha tem os dez campos: cada um diz o mesmo ambiente que o título, sem o pavimento.
  const rotulos=encontrarTodos($('ambientes'),e=>e.hasAttribute('aria-label')).map(e=>e.getAttribute('aria-label'));
  assert.deepEqual(rotulos,titulos.flatMap(titulo=>[`Incluir ${titulo}`,...['Uso adotado','Critério','Quantidade','Pessoas por unidade',
    'Consumo por pessoa (L/dia)','Área adotada','Dormitórios','Unidade','Revisado'].map(campo=>`${campo} · ${titulo}`)]));
});

test('a área lida aparece em m², com a natureza por extenso; o texto que a leitura não converteu, como está no modelo', () => {
  const lida=(valorM2,valorOriginal,unidadeOriginal=null,natureza='liquida')=>({valorM2,valorOriginal,unidadeOriginal,natureza}),pes='ft² (valor interno Revit)';
  const estudo=novoEstudo();
  estudo.ambientes=[lida(10.2,109.79,pes),lida(1250.456,1250.456,'m²'),lida(null,'1.250 m²'),lida(null,0,pes),undefined,
    ...['ambiente_revit','bruta','nao_identificada'].map(natureza=>lida(12,12,'m²',natureza)),lida(null,null,null,'ausente')]
    .map((area,i)=>({id:`a${i}`,origem:{},lido:{nome:'Sala',numero:`${i+1}`,area},adotado:{incluir:true},pendencias:[]}));
  loja.receberCarga({estudo,fontes:[]});
  assert.deepEqual(encontrarTodos($('ambientes'),e=>e.tagName==='SMALL'&&e.textContent.startsWith('Área lida')).map(e=>e.textContent),
    ['10,2 m² · líquida','1.250,46 m² · líquida','1.250 m² · líquida','não informada · líquida','não informada · natureza não definida',
      '12 m² · Room do Revit','12 m² · bruta','12 m² · natureza não identificada','não informada · natureza não definida'].map(texto=>`Área lida: ${texto}`));
});

test('na ocupação, o critério da tela é o do estudo: escolher grava, e voltar para “Escolher…” apaga', () => {
  const estudo=novoEstudo();Object.assign(estudo.coleta,{fonteSelecionadaId:'f',fontes:[{id:'f'}]});
  estudo.ambientes=[{id:'a',origem:{fonteId:'f'},lido:{nome:'Sala',numero:'8'},adotado:{incluir:true},pendencias:[]}];
  loja.receberCarga({estudo,fontes:[{id:'f',nome:'Projeto atual',carregado:true}],previa:null});
  const criterio=()=>porRotulo('ambientes','Critério · Sala 8'), guardado=()=>loja.obterEstudo().ambientes[0].adotado;
  const opcoes=()=>encontrarTodos(criterio(),e=>e.tagName==='OPTION'), mostrado=()=>opcoes().find(o=>o.value===criterio().value)?.textContent;
  mudar(porRotulo('ambientes','Uso adotado · Sala 8'),'ocupacao');
  mudar(porRotulo('ambientes','Quantidade · Sala 8'),'3');
  marcar(porRotulo('ambientes','Revisado · Sala 8'),true);
  assert.equal(mostrado(),'Escolher…');
  loja.consolidar();
  assert.deepEqual(loja.obterEstudo().coleta.pendencias.map(p=>p.mensagem),['Escolha o critério de Sala 8.']);
  // O residencial, que a tela mostrava sem o estudo ter, agora se escolhe de uma vez.
  mudar(criterio(),'multifam');
  assert.equal(mostrado(),'Residência multifamiliar');
  assert.equal(guardado().criterio,'multifam');
  marcar(porRotulo('ambientes','Revisado · Sala 8'),true);
  loja.consolidar();
  assert.deepEqual(loja.obterEstudo().coleta.pendencias,[]);
  assert.deepEqual(loja.obterEstudo().populacao.parcelas.map(p=>[p.descricao,p.criterio,p.quantidade]),[['Sala 8','multifam',3]]);
  mudar(criterio(),'');
  assert.equal(mostrado(),'Escolher…');
  assert.ok(!('criterio' in guardado()),'Voltar para “Escolher…” deixa o estudo como antes da escolha');
  // No dormitório, a tela mostra o padrão residencial que a conta usa, sem gravar nada.
  mudar(porRotulo('ambientes','Uso adotado · Sala 8'),'dormitorio');
  assert.equal(mostrado(),'Residência multifamiliar');
  assert.ok(!opcoes().some(o=>o.value===''));
  assert.ok(!('criterio' in guardado()));
});

test('ao virar dormitório, o ambiente larga o critério que só existe na ocupação e mantém o de dormitório', () => {
  const estudo=novoEstudo();Object.assign(estudo.coleta,{fonteSelecionadaId:'f',fontes:[{id:'f'}]});
  estudo.ambientes=[{id:'a',origem:{fonteId:'f'},lido:{nome:'Sala',numero:'8'},adotado:{incluir:true},pendencias:[]}];
  loja.receberCarga({estudo,fontes:[{id:'f',nome:'Projeto atual',carregado:true}],previa:null});
  const campo=nome=>porRotulo('ambientes',`${nome} · Sala 8`), guardado=()=>loja.obterEstudo().ambientes[0].adotado;
  const mostrado=()=>encontrarTodos(campo('Critério'),e=>e.tagName==='OPTION').find(o=>o.value===campo('Critério').value)?.textContent;
  mudar(campo('Uso adotado'),'ocupacao');
  mudar(campo('Critério'),'casanEscritorio');
  // Passar por outro uso não apaga a escolha: só o dormitório não tem esse critério.
  mudar(campo('Uso adotado'),'loja');
  mudar(campo('Uso adotado'),'ocupacao');
  assert.equal(guardado().criterio,'casanEscritorio');
  mudar(campo('Uso adotado'),'dormitorio');
  assert.equal(mostrado(),'Residência multifamiliar');
  assert.ok(!('criterio' in guardado()),'O critério de escritório não fica guardado sem a tela o mostrar');
  mudar(campo('Dormitórios'),'2');
  mudar(campo('Unidade'),'Apto 1');
  marcar(campo('Revisado'),true);
  loja.consolidar();
  assert.deepEqual(loja.obterEstudo().coleta.pendencias,[]);
  assert.deepEqual(loja.obterEstudo().populacao.parcelas.map(p=>[p.criterio,p.quantidade]),[['multifam',2]]);
  // O critério que o dormitório também tem vai e volta com o ambiente.
  mudar(campo('Critério'),'transit');
  mudar(campo('Uso adotado'),'ocupacao');
  assert.equal(guardado().criterio,'transit');
  mudar(campo('Uso adotado'),'dormitorio');
  assert.equal(mostrado(),'Residência transitória');
  assert.equal(guardado().criterio,'transit');
});

test('estudo salvo com dormitório e critério de outra ocupação abre em “Escolher…”, e a escolha resolve', () => {
  const estudo=novoEstudo();Object.assign(estudo.coleta,{fonteSelecionadaId:'f',fontes:[{id:'f'}]});
  estudo.ambientes=[{id:'a',origem:{fonteId:'f'},lido:{nome:'Dormitório',numero:'2'},adotado:{incluir:true,revisado:true,uso:'dormitorio',dormitorios:1,unidadeId:'1',criterio:'casanEscritorio'},pendencias:[]}];
  loja.receberCarga({estudo,fontes:[{id:'f',nome:'Projeto atual',carregado:true}],previa:null});
  const criterio=()=>porRotulo('ambientes','Critério · Dormitório 2'), opcoes=()=>encontrarTodos(criterio(),e=>e.tagName==='OPTION').map(o=>o.textContent);
  assert.equal(criterio().value,'');
  assert.equal(opcoes()[0],'Escolher…');
  assert.ok(!opcoes().includes('Escritório'));
  assert.match($('pendencias-populacao').textContent,/Escolha o critério de Dormitório 2\./);
  mudar(criterio(),'transit');
  assert.equal(criterio().value,'transit');
  assert.ok(!opcoes().includes('Escolher…'),'Escolhido o critério, a lista volta a ter só os do dormitório');
  assert.doesNotMatch($('pendencias-populacao').textContent,/critério/);
});

test('o que a leitura apontou diz o ambiente no Resumo, no memorial e na estimativa; na tabela, ele já está em cima', () => {
  const apontado='Nível/pavimento não identificado.';
  const estudo=novoEstudo();Object.assign(estudo.coleta,{fonteSelecionadaId:'f',fontes:[{id:'f'}]});
  estudo.ambientes=[['101','Térreo'],['102','Térreo'],['103','Térreo'],['103','Superior']].map(([numero,nivel],i)=>({id:`a${i}`,origem:{fonteId:'f'},
    lido:{nome:'Dormitório',numero,nivel},adotado:{incluir:true,uso:'dormitorio',dormitorios:1},pendencias:[apontado]}));
  loja.receberCarga({estudo,fontes:[{id:'f',nome:'Projeto atual',carregado:true}],previa:null});
  loja.recalcular();
  const esperado=['Dormitório 101','Dormitório 102','Dormitório 103 (Térreo)','Dormitório 103 (Superior)'].map(nome=>`${nome}: ${apontado}`);
  const itens=html=>[...html.matchAll(/<li>([^<]*)<\/li>/g)].map(m=>m[1]).filter(texto=>texto.includes(apontado));
  for(const aba of ['aba-residuos','aba-agua']) { disparar($(aba),'click');assert.deepEqual(itens($('painel-resultado').innerHTML),esperado,aba); }
  for(const memorial of ['integrado','residuos'])assert.deepEqual(itens(impressao.gerarMemorial({estudo:loja.obterEstudo(),memorial})),esperado,memorial);
  assert.deepEqual(encontrarTodos($('pendencias-populacao'),e=>e.tagName==='LI').map(e=>e.textContent),esperado);
  assert.deepEqual(encontrarTodos($('ambientes'),e=>e.tagName==='SMALL'&&e.textContent.includes(apontado)).map(e=>e.textContent),Array(4).fill(apontado));
  assert.deepEqual(loja.obterEstudo().ambientes.map(a=>a.pendencias),Array(4).fill([apontado]),'O texto gravado na linha não muda');
});

test('Room não posicionado fica na tabela, desmarcado e com o motivo, e não entra na população reconhecida', () => {
  const linha=(id,numero,incluir,pendencias)=>({id,origem:{fonteId:'f'},lido:{nome:'Suíte',numero},adotado:{incluir},pendencias});
  const previa={ambientes:[linha('a','1',true,[]),linha('b','2',false,['Room não posicionado.'])],fontes:[{id:'f'}],pendencias:[]};
  const estudo=novoEstudo();estudo.coleta.fonteSelecionadaId='f';
  loja.receberCarga({estudo,fontes:[{id:'f',nome:'Projeto atual',carregado:true}],previa});
  assert.equal(porRotulo('resultados-populacao','População reconhecida no modelo (pessoas)').value,'2');
  loja.aplicarPreviaAtual();
  assert.deepEqual(['Suíte 1','Suíte 2'].map(nome=>porRotulo('ambientes',`Incluir ${nome}`).checked),[true,false]);
  assert.equal(encontrarTodos($('ambientes'),e=>e.tagName==='SMALL'&&e.textContent==='Room não posicionado.').length,1);
  assert.equal(porRotulo('resultados-populacao','População reconhecida no modelo (pessoas)').value,'2');
  assert.doesNotMatch($('pendencias-populacao').textContent,/posicionado/);
});

test('38 critérios expostos e vazio numérico não adota zero', () => {
  loja.receberCarga({estudo:estudoLegado(),fontes:[]});
  disparar($('btn-parcela'), 'click');
  const criterio = encontrarTodos($('parcelas'), e => e.tagName === 'SELECT')[0];
  assert.equal(criterio.children.length,38);
  mudar(porRotulo('parcelas','Quantidade da parcela'),'');
  assert.equal(loja.obterEstudo().populacao.parcelas[0].quantidade,null);
  assert.equal(loja.estado.calculoAtual,false);
});

test('usar critério da tabela adiciona parcela sem substituir valores adotados nem parcelas existentes', () => {
  const estudo=estudoLegado();
  estudo.populacao.parcelas=[{id:'manual-antiga',descricao:'Mantida',criterio:'multifam',quantidade:4,repeticoes:2,origemIds:[]}];
  estudo.consumo.adotadoLdia=3200;
  loja.receberCarga({estudo,fontes:[]});
  loja.recalcular();
  const antes=loja.obterEstudo();
  const usar=porRotulo('criterios-consumo','Usar critério: Hospital/clínica/repouso · residente · CASAN · Anexo 2');
  assert.ok(usar);
  disparar(usar,'click');
  const depois=loja.obterEstudo();
  assert.deepEqual(depois.populacao.parcelas[0],antes.populacao.parcelas[0]);
  assert.equal(depois.populacao.parcelas[1].criterio,'casanHospResid');
  assert.equal(depois.populacao.parcelas[1].quantidade,null);
  assert.equal(depois.populacao.parcelas[1].repeticoes,1);
  assert.equal(depois.consumo.adotadoLdia,3200);
  assert.equal(loja.estado.calculoAtual,false);
  assert.equal($('detalhes-populacao').open,true);
});

test('selecionar volume atualiza a foto sem alterar quantidade ou capacidade útil adotadas', () => {
  const estudo=estudoLegado();
  estudo.reservatorios.adotados.inf=[{marca:'Fortlev',tamanhoL:1000,quantidade:3,utilL:800}];
  loja.receberCarga({estudo,fontes:[]});
  const volume=porRotulo('tanques','Volume Inferior');
  mudar(volume,'2000');
  assert.equal(porRotulo('tanques','Volume Inferior'),volume,'Mantém o controle para preservar foco e navegação por teclado');
  assert.deepEqual(loja.obterEstudo().reservatorios.adotados.inf,[{marca:'Fortlev',tamanhoL:2000,quantidade:3,utilL:800}]);
  const imagens=encontrarTodos($('tanques'),e=>e.tagName==='IMG');
  assert.equal(imagens.length,1);
  assert.match(imagens[0].getAttribute('alt'),/Fortlev/);
  assert.match($('tanques').textContent,/2[.\s]?000|2000/);
});
test('sem tanque escolhido, a aba diz que usa a sugestão do cálculo e qual botão adota', () => {
  const ajuda='Usando sugestão do cálculo. As alternativas aparecem no resumo.';
  const textos=()=>encontrarTodos($('tanques'),e=>e.tagName==='H3'||e.tagName==='P'||e.tagName==='BUTTON').map(e=>e.textContent);
  loja.receberCarga({estudo:estudoLegado(),fontes:[]});
  assert.deepEqual(textos(),[
    'Inferior · sugestão do cálculo',`${ajuda} Para adotar, use “Adicionar tanque inferior”.`,'Adicionar tanque inferior',
    'Superior · sugestão do cálculo',`${ajuda} Para adotar, use “Adicionar tanque superior”.`,'Adicionar tanque superior']);
  disparar(encontrarTodos($('tanques'),e=>e.tagName==='BUTTON'&&e.textContent==='Adicionar tanque inferior')[0],'click');
  assert.ok(textos().includes('Inferior · capacidade adotada'));
  assert.ok(!textos().includes(`${ajuda} Para adotar, use “Adicionar tanque inferior”.`));
  assert.ok(textos().includes('Superior · sugestão do cálculo'),'O outro reservatório continua com a sugestão');
  mudar(porRotulo('campos-reservatorios','Configuração dos reservatórios'),'unico');
  assert.deepEqual(textos(),['Único · sugestão do cálculo',`${ajuda} Para adotar, use “Adicionar tanque único”.`,'Adicionar tanque único']);
  // A lista vazia também é escolha do responsável: o cálculo não sugere nada no lugar dela.
  const estudo=estudoLegado();estudo.reservatorios.adotados.inf=[];
  loja.receberCarga({estudo,fontes:[]});
  assert.deepEqual(textos().slice(0,2),['Inferior · capacidade adotada','Adicionar tanque inferior']);
});
test('remover o último tanque devolve o reservatório à sugestão do cálculo, como a ajuda diz; a lista vazia do arquivo fica', () => {
  const tanque=(tamanhoL,quantidade)=>({marca:'Fortlev',tamanhoL,quantidade}),inferior=()=>loja.obterEstudo().reservatorios.adotados.inf;
  const textos=()=>encontrarTodos($('tanques'),e=>e.tagName==='H3'||e.tagName==='P').map(e=>e.textContent).slice(0,2);
  const clicar=texto=>disparar(encontrarTodos($('tanques'),e=>e.tagName==='BUTTON'&&e.textContent===texto)[0],'click');
  const estudo=estudoLegado(),adotada=['Inferior · capacidade adotada','Remover o último tanque devolve o reservatório à sugestão do cálculo.'];
  estudo.populacao.parcelas=[{id:'r',criterio:'multifam',quantidade:20,repeticoes:1}];estudo.consumo.adotadoLdia=8000;
  loja.receberCarga({estudo,fontes:[]});
  const inferiorCalculado=()=>loja.recalcular().reservatorios.grupos[0],sugestao=inferiorCalculado();
  assert.equal(sugestao.sugerido,true);
  estudo.reservatorios.adotados.inf=[tanque(5000,1),tanque(2000,3)];
  loja.receberCarga({estudo,fontes:[]});
  assert.deepEqual(textos(),adotada);
  clicar('Remover tanque');
  assert.deepEqual([inferior(),textos()],[[tanque(2000,3)],adotada]);
  clicar('Remover tanque');
  assert.equal(inferior(),null);
  assert.deepEqual(textos(),['Inferior · sugestão do cálculo','Usando sugestão do cálculo. As alternativas aparecem no resumo. Para adotar, use “Adicionar tanque inferior”.']);
  assert.deepEqual(inferiorCalculado(),sugestao);
  // Só a remoção desfaz a adoção: a lista vazia gravada no arquivo continua sendo a escolha do responsável.
  estudo.reservatorios.adotados.inf=[];
  loja.receberCarga({estudo,fontes:[]});
  assert.deepEqual([inferior(),inferiorCalculado().sugerido,inferiorCalculado().adotados],[[],false,[]]);
  clicar('Adicionar tanque inferior');clicar('Remover tanque');
  assert.equal(inferior(),null);
});
test('reservatório sem volume no cálculo em dia: a aba não promete sugestão nem alternativa', () => {
  const textos=()=>encontrarTodos($('tanques'),e=>e.tagName==='H3'||e.className==='ajuda').map(e=>e.textContent);
  const comSugestao=nome=>[`${nome} · sugestão do cálculo`,`Usando sugestão do cálculo. As alternativas aparecem no resumo. Para adotar, use “Adicionar tanque ${nome.toLowerCase()}”.`];
  const semVolume=['Inferior · sem volume a reservar','Sem tanque a sugerir: reservatório sem volume. Para adotar mesmo assim, use “Adicionar tanque inferior”.'];
  const botao=nome=>encontrarTodos($('tanques'),e=>e.tagName==='BUTTON'&&e.textContent===nome)[0];
  const percentual=()=>porRotulo('campos-reservatorios','Parcela inferior (%)');
  const estudo=novoEstudo();
  Object.assign(estudo.populacao,{modo:'manual',manual:{pessoas:100,perCap:200}});
  estudo.consumo.adotadoLdia=20000;estudo.reservatorios.inferiorPercentual=0;
  loja.receberCarga({estudo,fontes:[],aba:'agua'});
  assert.deepEqual(textos(),[...comSugestao('Inferior'),...comSugestao('Superior')],'Antes de calcular, a aba não conhece o volume');
  disparar($('btn-calcular'),'click');
  assert.deepEqual(textos(),[...semVolume,...comSugestao('Superior')]);
  // Quem sai do campo clicando no botão solta o mouse no mesmo botão em que apertou: só o título e a ajuda se refazem.
  const adicionar=botao('Adicionar tanque inferior');
  mudar(percentual(),'50');
  assert.deepEqual(textos(),[...comSugestao('Inferior'),...comSugestao('Superior')],'O cálculo venceu');
  assert.equal(botao('Adicionar tanque inferior'),adicionar,'O botão foi trocado');
  // A edição de um tanque também vence o cálculo, e o campo editado continua o mesmo.
  mudar(percentual(),'0');
  disparar(botao('Adicionar tanque superior'),'click');
  disparar($('btn-calcular'),'click');
  const superiorAdotado=['Superior · capacidade adotada','Remover o último tanque devolve o reservatório à sugestão do cálculo.'];
  assert.deepEqual(textos(),[...semVolume,...superiorAdotado]);
  const quantidade=porRotulo('tanques','Quantidade');
  mudar(quantidade,'2');
  assert.deepEqual(textos(),[...comSugestao('Inferior'),...superiorAdotado]);
  assert.equal(porRotulo('tanques','Quantidade'),quantidade,'O campo editado foi trocado');
  // Adotado sem volume: remover o tanque não traria sugestão, e a ajuda não a promete.
  disparar(botao('Adicionar tanque inferior'),'click');
  disparar($('btn-calcular'),'click');
  assert.deepEqual(textos(),['Inferior · capacidade adotada',...superiorAdotado]);
});
test('a pendência do limite de células some ao fazer na aba o que ela manda', () => {
  const estudo=novoEstudo();
  Object.assign(estudo.populacao,{modo:'manual',manual:{pessoas:1000,perCap:200}});
  estudo.consumo.adotadoLdia=200000;estudo.reservatorios.configuracao='unico';
  loja.receberCarga({estudo,fontes:[],aba:'agua'});
  disparar($('btn-calcular'),'click');
  const painel=()=>$('painel-resultado').innerHTML;
  const [,quantidade,volume,nome]=/<li>Reservatório único: .+ A sugestão tem (\d+) × ([\d.]+) L\. Adote a configuração do projeto em “(.+?)”\.<\/li>/.exec(painel());
  // Só com o que o texto diz: o botão, a quantidade e o volume.
  disparar(encontrarTodos($('tanques'),e=>e.tagName==='BUTTON'&&e.textContent===nome)[0],'click');
  mudar(porRotulo('tanques','Volume Único'),volume.replaceAll('.',''));
  mudar(porRotulo('tanques','Quantidade'),quantidade);
  assert.deepEqual(loja.obterEstudo().reservatorios.adotados.unico,[{marca:'Fortlev',tamanhoL:20000,quantidade:20}]);
  disparar($('btn-calcular'),'click');
  assert.doesNotMatch(painel(),/Pendências|células/);
  assert.match(painel(),/Cálculo atualizado/);
});
test('mapeamento explícito de fase/opção/unidade segue no pedido de uma única origem', () => {
  loja.receberCarga({estudo:estudoLegado(),fontes:[{id:'f',nome:'Arquitetura',tipo:'RVT',carregado:true,fases:[{id:'fase',nome:'Nova construção'}],opcoes:[{id:'op',nome:'Modelo principal'}],parametrosUnidade:['Apartamento']}]});
  mudar($('origem-arquitetura'),'f');
  for(const[label,valor]of [['Fase · Arquitetura','fase'],['Opção de projeto · Arquitetura','op'],['Parâmetro de unidade · Arquitetura','Apartamento']]) mudar(porRotulo('opcoes-origem',label),valor);
  disparar($('btn-coletar'),'click');
  assert.deepEqual(mensagens.at(-1).selecoes,[{fonteId:'f',faseId:'fase',opcaoId:'op',parametroUnidade:'Apartamento',faseDefinidaPor:'manual',opcaoDefinidaPor:'manual'}]);
});

test('seletor único alterna projeto atual e vínculo sem apagar parcelas e restaura a escolha salva', () => {
  const fontes = ['host', 'v1'].map((id, i) => ({
    id, nome: i ? 'Arquitetura vinculada' : 'Projeto atual — Edifício', tipo: 'RVT', carregado: true,
    fases: [{ id: `fase-${id}`, nome: 'Nova construção' }],
    opcoes: [{ id: '-1', nome: 'Modelo principal' }], parametrosUnidade: ['Apartamento'], selecaoSugerida: sugestao(`fase-${id}`),
  }));
  const estudo = estudoLegado();
  estudo.populacao.parcelas = [{ id:'manual', criterio:'multifam', quantidade:3, repeticoes:1, origemIds:[] }];
  loja.receberCarga({estudo,fontes});
  assert.equal(encontrarTodos($('fontes'),e=>e.tagName==='SELECT').length,1);
  assert.equal(encontrarTodos($('fontes'),e=>e.tagName==='INPUT').length,0);
  assert.equal($('origem-arquitetura').value,'');
  for(const fonte of fontes) {
    mudar($('origem-arquitetura'),fonte.id);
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
  loja.receberCarga({estudo:pedido.estudo,fontes,previa});
  assert.equal($('origem-arquitetura').value,'v1');
  assert.equal($('previa').hidden,false);
  assert.deepEqual(loja.obterEstudo().populacao.parcelas,estudo.populacao.parcelas);
  loja.receberCarga({estudo:pedido.estudo,fontes});
  assert.equal($('origem-arquitetura').value,'v1');
});

test('sem sugestão do C#, a página não escolhe fase nem opção sozinha', () => {
  loja.receberCarga({estudo:novoEstudo(),fontes:[{id:'host',nome:'Projeto atual',carregado:true,fases:[{id:'1',nome:'Única'}],opcoes:[{id:'-1',nome:'Principal'}]}]});
  mudar($('origem-arquitetura'),'host');
  assert.equal(porRotulo('opcoes-origem','Fase · Projeto atual').value,'');
  assert.equal(porRotulo('opcoes-origem','Opção de projeto · Projeto atual').value,'');
});

test('escolha antiga inválida não é substituída por sugestão; vínculo descarregado fica indisponível', () => {
  const fontes=[
    {id:'host',nome:'Projeto atual',tipo:'RVT',carregado:true,fases:[{id:'nova',nome:'Nova'}],opcoes:[{id:'-1',nome:'Modelo principal'}],parametrosUnidade:[],selecaoSugerida:sugestao('nova')},
    {id:'v1',nome:'Vínculo descarregado',tipo:'RVT',carregado:false},
  ];
  const estudo=estudoLegado();estudo.coleta.fonteSelecionadaId='host';
  const previa={ambientes:[],fontes:['host','v1','removida'].map(id=>({id,selecao:{fonteId:id,faseId:'antiga',opcaoId:'-1',parametroUnidade:'Apartamento'}})),pendencias:[]};
  loja.receberCarga({estudo,fontes,previa});
  assert.equal(porRotulo('opcoes-origem','Fase · Projeto atual').value,'');
  assert.equal(porRotulo('opcoes-origem','Opção de projeto · Projeto atual').value,'-1');
  assert.equal(porRotulo('opcoes-origem','Parâmetro de unidade · Projeto atual').value,'');
  assert.equal($('origem-arquitetura').children.find(o=>o.value==='v1').disabled,true);
  const antes=mensagens.length;
  disparar($('btn-coletar'),'click');
  assert.equal(mensagens.length,antes);
  assert.equal($('detalhes-leitura-modelo').open,true);
});

test('fase do contexto é registrada; vínculo ambíguo pede revisão em População', () => {
  const fontes=[
    {id:'host',nome:'Projeto atual',carregado:true,fases:[{id:'1',nome:'Existente'},{id:'2',nome:'Nova'}],opcoes:[{id:'-1',nome:'Principal'}],selecaoSugerida:{faseId:'2',faseDefinidaPor:'fase da vista ativa',opcaoId:'-1',opcaoDefinidaPor:'modelo principal'}},
    {id:'v1',nome:'Arquitetura',carregado:true,fases:[{id:'a',nome:'A'},{id:'b',nome:'B'}],opcoes:[{id:'-1',nome:'Principal'}],selecaoSugerida:{opcaoId:'-1',opcaoDefinidaPor:'modelo principal'}},
  ];
  loja.receberCarga({estudo:novoEstudo(),fontes});
  mudar($('origem-arquitetura'),'host');disparar($('btn-coletar'),'click');
  assert.equal(mensagens.at(-1).selecoes[0].faseId,'2');
  assert.equal(mensagens.at(-1).selecoes[0].faseDefinidaPor,'fase da vista ativa');
  mudar($('origem-arquitetura'),'v1');
  const antes=mensagens.length;disparar($('btn-coletar'),'click');
  assert.equal(mensagens.length,antes);
  assert.match($('mensagem').textContent,/fase.*revisão/);
});

test('leitura que não volta devolve a fase escolhida; a que volta mostra a da prévia', () => {
  const fontes=[{id:'host',nome:'Projeto atual',carregado:true,fases:[{id:'1',nome:'Existente'},{id:'2',nome:'Nova'}],opcoes:[{id:'-1',nome:'Principal'}],selecaoSugerida:sugestao('1')}];
  const estudo=estudoLegado();estudo.coleta.fonteSelecionadaId='host';
  const pedida={fonteId:'host',faseId:'2',opcaoId:'-1',parametroUnidade:null,faseDefinidaPor:'manual'};
  // Leitura cancelada: a janela volta sem prévia, só com as seleções pedidas.
  loja.receberCarga({estudo,fontes,previa:null,selecoes:[pedida]});
  assert.equal(porRotulo('opcoes-origem','Fase · Projeto atual').value,'2');
  assert.match($('opcoes-origem').textContent,/Fase: manual/);
  // Leitura concluída: o C# troca as seleções pedidas pela prévia, e vale a que ela registrou.
  const previa={ambientes:[],fontes:[{id:'host',selecao:{...pedida,faseId:'1'}}],pendencias:[]};
  loja.receberCarga({estudo,fontes,previa,selecoes:null});
  assert.equal(porRotulo('opcoes-origem','Fase · Projeto atual').value,'1');
});

test('impressão síncrona bloqueia controles e limpeza restaura snapshot', () => {
  const e=estudoLegado();
  assert.equal(globalThis.prepararImpressaoRelatorio,impressao.prepararImpressaoRelatorio);
  assert.equal(globalThis.limparImpressaoRelatorio,impressao.limparImpressaoRelatorio);
  $('btn-pdf-residuos').disabled=true;
  assert.equal(globalThis.prepararImpressaoRelatorio({estudo:e,memorial:'integrado',emitidoUtc:'2026-11-04T12:00:00Z'}),true);
  assert.equal($('btn-calcular').disabled,true);
  assert.match($('impressao-relatorio').innerHTML,/PRELIMINAR/);
  assert.equal(globalThis.limparImpressaoRelatorio(),true);
  assert.equal($('btn-calcular').disabled,false);
  assert.equal($('btn-pdf-residuos').disabled,true,'O que já estava bloqueado continua bloqueado');
  $('btn-pdf-residuos').disabled=false;
});
test('consumo estimado só muda adotado por ação; edição invalida cálculo', () => {
  const estudo=estudoLegado(); estudo.populacao.parcelas=[{id:'m',criterio:'multifam',descricao:'Residencial',quantidade:20,repeticoes:1,origemIds:[]}];
  loja.receberCarga({estudo,fontes:[]}); loja.recalcular();
  assert.equal(loja.obterEstudo().consumo.adotadoLdia,null);
  assert.equal(loja.estado.calculoAtual,true);
  disparar($('btn-aplicar-consumo'),'click');
  assert.equal(loja.obterEstudo().consumo.adotadoLdia,8000);
  assert.equal(porRotulo('campos-consumo','Consumo adotado (L/dia)').value,'8000');
  assert.equal(loja.estado.calculoAtual,false);
  assert.match($('painel-resultado').textContent,/Premissas alteradas/);
});
test('aplicar consumo arredonda ao litro sem adotar durante o cálculo', () => {
  const estudo = estudoLegado();
  estudo.populacao.parcelas = [{
    id: 'comercial', criterio: 'comercial', descricao: 'Loja',
    quantidade: 7.5, repeticoes: 1, origemIds: [],
  }];
  loja.receberCarga({ estudo, fontes: [] });
  assert.ok(Math.abs(loja.recalcular().consumo.estimadoLdia - 49.9875) < 1e-10);
  assert.equal(loja.obterEstudo().consumo.adotadoLdia, null);
  disparar($('btn-aplicar-consumo'), 'click');
  assert.equal(loja.obterEstudo().consumo.adotadoLdia, 50);
});
test('contagem manual fica marcada; retorno ao modelo exige botão explícito', () => {
  const e=estudoLegado();e.residuos.unidadesModelo.u2=10;
  loja.receberCarga({estudo:e,fontes:[]});
  mudar(porRotulo('campos-residuos','Unidades de 2 dormitórios'),'12');
  assert.equal(loja.obterEstudo().residuos.unidadesEditadas,true);
  const voltar=encontrarTodos($('campos-residuos'),n=>n.tagName==='BUTTON'&&n.textContent==='Usar contagem do modelo')[0];
  disparar(voltar,'click');
  assert.equal(loja.obterEstudo().residuos.unidades.u2,10);
  assert.equal(loja.obterEstudo().residuos.unidadesEditadas,false);
});
test('Tutorial abre no capítulo da aba sem pedir descarte nem mudar o estudo', () => {
  for (const alterado of [false, true]) {
    loja.receberCarga({ estudo: novoEstudo(), fontes: [], aba: 'agua', alteracoesPendentes: alterado });
    const antes = loja.obterEstudo();
    for (const [aba, capitulo] of [['agua', 2], ['residuos', 3]]) {
      disparar($('aba-' + aba), 'click');
      const inicio = mensagens.length;
      disparar($('btn-tutorial'), 'click');
      assert.deepEqual(mensagens.slice(inicio), [{ cmd: 'tutorial', capitulo }]);
      doCSharp({ tipo: 'resultado', cmd: 'tutorial', ok: true, dados: null });
      assert.equal(loja.estado.alterado, alterado);
      assert.deepEqual(loja.obterEstudo(), antes);
    }
  }
});
test('abrir e fechar pedem confirmação para descartar alterações não salvas', () => {
  loja.receberCarga({estudo:estudoLegado(),fontes:[]});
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
test('fechamento nativo considera a edição que ainda está no campo e reconhece a gravação', () => {
  loja.receberCarga({ estudo: novoEstudo(), fontes: [] });
  assert.equal(globalThis.mensagemAoFechar(), '');
  const nome = porRotulo('campos-identificacao', 'Nome do estudo');
  nome.value = 'Novo estudo de água';
  const anterior = doc.activeElement;
  try {
    doc.activeElement = { matches: () => true, blur: () => disparar(nome, 'change') };
    assert.match(globalThis.mensagemAoFechar(), /alterações não salvas/);
    assert.equal(loja.obterEstudo().nome, nome.value);
  } finally { doc.activeElement = anterior; }
  loja.estudoGravado(false);
  assert.equal(globalThis.mensagemAoFechar(), '');
});
test('retorno da coleta mantém as alterações pendentes que o C# informa', () => {
  for (const previa of [{ ambientes: [], fontes: [], pendencias: [] }, null]) {
    loja.receberCarga({ estudo: estudoLegado(), fontes: [] });
    disparar($('btn-parcela'), 'click');
    const estudo = loja.obterEstudo();
    loja.receberCarga({ estudo, fontes: [], alteracoesPendentes: true, previa });
    globalThis.confirm = () => false;
    const antes = mensagens.length;
    disparar($('btn-fechar'), 'click');
    assert.equal(mensagens.length, antes);
    assert.equal(loja.obterEstudo().populacao.parcelas.length, 1);
  }
  loja.receberCarga({ estudo: estudoLegado(), fontes: [], alteracoesPendentes: false });
  disparar($('btn-fechar'), 'click');
  assert.equal(mensagens.at(-1).cmd, 'fechar');
  delete globalThis.confirm;
});
test('leitura parcial exige justificativa e conferência visíveis; edição invalida revisão', () => {
  const e=estudoLegado();e.coleta.avisos=[{mensagem:'Nenhum IfcSpace disponível.'}];
  loja.receberCarga({estudo:e,fontes:[]});
  assert.match($('avisos-leitura').textContent,/Nenhum IfcSpace/);
  mudar(porRotulo('avisos-leitura','Como os dados ausentes foram completados'),'Conferência manual das plantas.');
  marcar(porRotulo('avisos-leitura','Completei e conferi manualmente as informações não obtidas'),true);
  assert.equal(loja.obterEstudo().coleta.leituraParcialConfirmada,true);
  assert.equal(loja.obterEstudo().coleta.revalidada,false);
  mudar(porRotulo('avisos-leitura','Como os dados ausentes foram completados'),'Outra conferência.');
  assert.equal(loja.obterEstudo().coleta.leituraParcialConfirmada,false);
  assert.equal(porRotulo('avisos-leitura','Completei e conferi manualmente as informações não obtidas').checked,false);
});

test('modo manual alimenta população e consumo sem apagar dados anteriores ao alternar', () => {
  const estudo=novoEstudo();
  estudo.populacao.parcelas=[{id:'antiga',criterio:'multifam',quantidade:3,repeticoes:1,origemIds:[]}];
  estudo.populacao.adotadaAgua=999;
  loja.receberCarga({estudo,fontes:[]});
  mudar($('origem-populacao'),'manual');
  for(const[nome,valor]of [['População informada (pessoas)','12'],['Consumo por pessoa (L/pessoa·dia)','150']]) mudar(porRotulo('entrada-populacao-manual',nome),valor);
  assert.equal(loja.recalcular().populacao.pessoasAgua,12);
  assert.equal(loja.recalcular().consumo.estimadoLdia,1800);
  const calculado=porRotulo('resultados-populacao','População usada no cálculo (pessoas)');
  assert.equal(calculado.value,'12');
  assert.equal(calculado.readOnly,true);
  assert.match($('resultados-populacao').textContent,/Calculado/);
  mudar($('origem-populacao'),'modelo');
  assert.deepEqual(loja.obterEstudo().populacao.manual,{pessoas:12,perCap:150});
  assert.deepEqual(loja.obterEstudo().populacao.parcelas,estudo.populacao.parcelas);
  assert.equal(loja.obterEstudo().populacao.adotadaAgua,999);
  mudar($('origem-populacao'),'manual');
  assert.equal(porRotulo('entrada-populacao-manual','População informada (pessoas)').value,'12');
});

test('prévia populacional mostra reconhecido e pendências sem aplicar ou aprovar ambientes', () => {
  const estudo=novoEstudo();estudo.coleta.fonteSelecionadaId='host';
  const linhas=['Quarto','Ambiente indefinido'].map((nome,i)=>({
    id:`a${i}`,origem:{fonteId:'host',elementoUniqueId:`a${i}`},lido:{nome},adotado:{incluir:true,revisado:false},pendencias:[],
  }));
  const previa={ambientes:linhas,fontes:[{id:'host'}],pendencias:[]};
  const antes=structuredClone(previa);
  loja.receberCarga({estudo,fontes:[{id:'host',nome:'Projeto atual',carregado:true}],previa});
  const valor=nome=>porRotulo('resultados-populacao',nome).value;
  assert.equal(valor('População reconhecida no modelo (pessoas)'),'2');
  assert.equal(valor('População usada no cálculo (pessoas)'),'Não determinado');
  assert.match($('pendencias-populacao').textContent,/Prévia parcial/);
  assert.match($('pendencias-populacao').textContent,/Revisão pendente/);
  assert.equal(loja.obterEstudo().ambientes.length,0);
  assert.deepEqual(previa,antes);
});

test('origem vazia ou indisponível nunca aparece como população zero', () => {
  for(const fontes of [[],[{id:'host',nome:'Projeto atual',carregado:true}]]) {
    const estudo=novoEstudo();estudo.coleta.fonteSelecionadaId='host';
    loja.receberCarga({estudo,fontes,previa:{ambientes:[],fontes:[{id:'host'}],pendencias:['Sem ambientes']}});
    const valores=encontrarTodos($('resultados-populacao'),n=>n.tagName==='INPUT');
    assert.ok(valores.every(n=>n.value==='Não determinado'));
    if(!fontes.length)assert.match($('pendencias-populacao').textContent,/indisponível/);
  }
});

test('abrir legado não escolhe modo; ativar parcelas é ação explícita e conserva manual', () => {
  const legado=estudoLegado();
  legado.populacao.parcelas=[{id:'antiga',criterio:'multifam',quantidade:3,repeticoes:1,origemIds:[]}];
  loja.receberCarga({estudo:legado,fontes:[]});
  assert.equal($('origem-populacao').value,'');
  assert.equal(loja.obterEstudo().populacao.modo,undefined);
  assert.deepEqual(loja.obterEstudo(),completarEstudo(legado));
  assert.equal(loja.recalcular().populacao.pessoasAgua,6);
  mudar($('origem-populacao'),'manual');
  const antes=loja.obterEstudo().populacao.manual;
  disparar($('btn-parcela'),'click');
  assert.equal(loja.obterEstudo().populacao.modo,'manual');
  assert.match($('mensagem').textContent,/Calcular pelas parcelas preservadas/);
  disparar($('btn-usar-parcelas'),'click');
  assert.equal(loja.obterEstudo().populacao.modo,undefined);
  assert.deepEqual(loja.obterEstudo().populacao.manual,antes);
  assert.match($('aviso-modo-populacao').textContent,/Cálculo pelas parcelas preservadas/);
});

test('com mais de uma origem lida, a base no modelo avisa que a conta usa uma só; a caixa de confirmar fica no estudo antigo', () => {
  const fontes=['A','B','C'].map(torre=>({id:`id-${torre}`,nome:`Torre ${torre}`,carregado:true}));
  const estudo=novoEstudo();Object.assign(estudo.coleta,{fonteSelecionadaId:'id-B',fontes:fontes.map(({id,nome})=>({id,nome}))});
  loja.receberCarga({estudo,fontes});
  const avisos=()=>encontrarTodos($('pendencias-populacao'),e=>/aviso/.test(e.className)).map(e=>e.textContent);
  const caixas=()=>encontrarTodos($('confirmacao-origens'),e=>e.tagName==='INPUT').length;
  const guardadas='Ficam guardadas, fora da população, do consumo e dos resíduos:';
  assert.deepEqual([avisos(),caixas()],[[`O cálculo usa só Torre B. ${guardadas} Torre A, Torre C.`],0]);
  mudar($('origem-arquitetura'),'id-A');
  assert.deepEqual(avisos(),[`O cálculo usa só Torre A. ${guardadas} Torre B, Torre C.`]);
  mudar($('origem-populacao'),'manual');
  assert.deepEqual([avisos(),caixas()],[[],0]);
  disparar($('btn-usar-parcelas'),'click');
  assert.deepEqual([avisos(),caixas()],[[],1],'O estudo antigo soma as origens');
  estudo.coleta.fontes.length=2;
  loja.receberCarga({estudo,fontes});
  assert.deepEqual(avisos(),[`O cálculo usa só Torre B. ${guardadas} Torre A.`]);
  Object.assign(estudo.coleta,{fonteSelecionadaId:null});
  loja.receberCarga({estudo,fontes});
  assert.deepEqual(avisos(),[],'Sem origem escolhida, a conta não usa nenhuma');
  Object.assign(estudo.coleta,{fonteSelecionadaId:'id-C'});
  loja.receberCarga({estudo,fontes});
  assert.deepEqual(avisos(),[`O cálculo usa só a origem selecionada. ${guardadas} Torre A, Torre B.`],'Escolhida e ainda não lida');
  estudo.coleta.fontes.length=1;
  loja.receberCarga({estudo,fontes});
  assert.deepEqual(avisos(),[]);
});

test('onde os resíduos usam o modelo, a aba deles diz qual origem conta, também com a população informada à mão', () => {
  const fontes=['A','B','C'].map(torre=>({id:`id-${torre}`,nome:`Torre ${torre}`,carregado:true}));
  const estudo=novoEstudo();estudo.populacao.modo='manual';
  Object.assign(estudo.coleta,{fonteSelecionadaId:'id-B',fontes:fontes.map(({id,nome})=>({id,nome}))});
  loja.receberCarga({estudo,fontes});
  const avisos=()=>encontrarTodos($('campos-residuos'),e=>/aviso/.test(e.className)&&/usa só/.test(e.textContent)).map(e=>e.textContent);
  const usaSoTorreA=['O cálculo dos resíduos usa só Torre A. Ficam guardadas, fora dele: Torre B, Torre C.'];
  assert.deepEqual(avisos(),['O cálculo dos resíduos usa só Torre B. Ficam guardadas, fora dele: Torre A, Torre C.']);
  mudar($('origem-arquitetura'),'id-A');
  assert.deepEqual(avisos(),usaSoTorreA);
  mudar($('origem-populacao'),'modelo');
  assert.deepEqual(avisos(),usaSoTorreA,'A regra é a dos resíduos, e não a da população');
  // A população adotada e as quantidades digitadas tiram o modelo da conta dos resíduos.
  const adotada='População residencial adotada para resíduos (pessoas)';
  mudar(porRotulo('campos-residuos',adotada),'30');
  assert.deepEqual(avisos(),[]);
  mudar(porRotulo('campos-residuos',adotada),'');
  assert.deepEqual(avisos(),usaSoTorreA);
  mudar(porRotulo('campos-residuos','Unidades de 1 dormitório'),'3');
  assert.deepEqual(avisos(),[]);
  estudo.coleta.fontes.length=1;
  loja.receberCarga({estudo,fontes});
  assert.deepEqual(avisos(),[],'Uma origem só');
  estudo.coleta.fontes=fontes.map(({id,nome})=>({id,nome}));delete estudo.populacao.modo;
  loja.receberCarga({estudo,fontes});
  assert.deepEqual(avisos(),[],'O estudo antigo soma as origens');
});

test('Arquitetura guarda somente seletor; revisão e parcelas ficam recolhidas na População', () => {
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
  loja.receberCarga({estudo,fontes});
  const campoUnidade=n=>porRotulo('campos-residuos',`Unidades de ${n} dormitório${n>1?'s':''}`);
  const valores=()=>[1,2,3,4].map(n=>campoUnidade(n).value);
  assert.deepEqual(valores(),['1','1','0','0']);
  mudar($('origem-arquitetura'),'v1');
  assert.deepEqual(valores(),['1','0','1','0']);
  mudar(campoUnidade(2),'4');
  assert.deepEqual(loja.obterEstudo().residuos.unidades,{u1:1,u2:4,u3:1,u4:0});
  assert.equal(loja.obterEstudo().residuos.unidadesEditadas,true);
  assert.deepEqual(loja.obterEstudo().residuos.unidadesModelo,historico);
  mudar($('origem-arquitetura'),'host');
  assert.deepEqual(valores(),['1','4','1','0']);
  const usar=encontrarTodos($('campos-residuos'),e=>e.tagName==='BUTTON'&&e.textContent==='Usar contagem do modelo')[0];
  disparar(usar,'click');
  assert.deepEqual(valores(),['1','1','0','0']);
  assert.deepEqual(loja.obterEstudo().residuos.unidades,{u1:1,u2:1,u3:0,u4:0});
  assert.equal(loja.obterEstudo().residuos.unidadesEditadas,false);
  assert.deepEqual(loja.obterEstudo().residuos.unidadesModelo,historico);
});

test('unidades derivadas acompanham a revisão dos ambientes sem esperar outra ação', () => {
  const estudo=novoEstudo();estudo.coleta.fonteSelecionadaId='host';
  estudo.ambientes=[{id:'h1',origem:{fonteId:'host'},lido:{nome:'Suíte'},adotado:{incluir:true,revisado:true,uso:'dormitorio',dormitorios:2,unidadeId:'A'}}];
  loja.receberCarga({estudo,fontes:[{id:'host',nome:'Projeto atual',carregado:true}]});
  const duas=()=>porRotulo('campos-residuos','Unidades de 2 dormitórios');
  assert.equal(duas().value,'1');
  mudar(porRotulo('ambientes','Dormitórios · Suíte'),'3');
  assert.equal(duas().value,'');
  assert.equal(duas().placeholder,'Não determinado','A linha editada perdeu a confirmação');
  marcar(porRotulo('ambientes','Revisado · Suíte'),true);
  assert.equal(porRotulo('campos-residuos','Unidades de 3 dormitórios').value,'1');
});

test('contagem derivada incompleta mostra ausência e primeira edição não adota zeros invisíveis', () => {
  const estudo=novoEstudo();estudo.coleta.fonteSelecionadaId='host';
  estudo.residuos.unidades={u1:9,u2:8,u3:7,u4:6};
  const historico=structuredClone(estudo.residuos.unidadesModelo);
  loja.receberCarga({estudo,fontes:[{id:'host',nome:'Projeto atual',carregado:true}]});
  const unidade=n=>porRotulo('campos-residuos',`Unidades de ${n} dormitório${n>1?'s':''}`);
  for(const n of [1,2,3,4]) { assert.equal(unidade(n).value,'');assert.equal(unidade(n).placeholder,'Não determinado'); }
  assert.match($('campos-residuos').textContent,/dados ausentes não são zero/);
  const usar=encontrarTodos($('campos-residuos'),e=>e.tagName==='BUTTON'&&e.textContent==='Usar contagem do modelo')[0];
  assert.equal(usar.disabled,true);
  mudar(unidade(1),'2');
  assert.deepEqual(loja.obterEstudo().residuos.unidades,{u1:2,u2:null,u3:null,u4:null});
  assert.deepEqual(loja.obterEstudo().residuos.unidadesModelo,historico);
});

test('limpar população de resíduos atualiza contagens antes da próxima edição', () => {
  const estudo=novoEstudo();estudo.coleta.fonteSelecionadaId='v1';
  estudo.ambientes=[{id:'v',origem:{fonteId:'v1'},lido:{nome:'Quarto'},adotado:{incluir:true,revisado:true,uso:'dormitorio',dormitorios:1,unidadeId:'A'}}];
  estudo.residuos.populacao=21;estudo.residuos.unidades={u1:1,u2:1,u3:2,u4:3};
  loja.receberCarga({estudo,fontes:[{id:'v1',nome:'Arquitetura',carregado:true}]});
  mudar(porRotulo('campos-residuos','População residencial adotada para resíduos (pessoas)'),'');
  assert.equal(porRotulo('campos-residuos','Unidades de 2 dormitórios').value,'0');
  mudar(porRotulo('campos-residuos','Unidades de 2 dormitórios'),'4');
  assert.deepEqual(loja.obterEstudo().residuos.unidades,{u1:1,u2:4,u3:0,u4:0});
});

test('abas preservam valores e resultado existente, filtram resumo e navegação sem recalcular', () => {
  const estudo=estudoLegado();
  estudo.populacao.parcelas=[{id:'a',criterio:'multifam',quantidade:3,repeticoes:1,origemIds:[]}];
  estudo.consumo.adotadoLdia=1200;estudo.residuos.populacao=5;estudo.residuos.justificativaPopulacao='Revisada';
  loja.receberCarga({estudo,fontes:[],aba:'agua'});
  const calculo=loja.recalcular();
  const antes=loja.obterEstudo();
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
  assert.equal($('numero-nav-resumo').textContent,'03');
  assert.equal($('titulo-resumo').textContent,'03 Resumo · Resíduos sólidos');
  assert.equal($('btn-pdf-residuos').hidden,false);
  assert.match($('painel-resultado').innerHTML,/Resíduos sólidos · volumes/);
  assert.doesNotMatch($('painel-resultado').innerHTML,/Consumo estimado/);
  assert.deepEqual(loja.obterEstudo(),antes);
  disparar($('aba-agua'),'click');
  assert.equal($('painel-agua').hidden,false);
  assert.equal($('numero-nav-resumo').textContent,'05');
  assert.equal($('titulo-resumo').textContent,'05 Resumo · População e reservatórios');
  assert.equal($('btn-pdf-residuos').hidden,true);
  assert.match($('painel-resultado').innerHTML,/Consumo estimado/);
  assert.deepEqual(loja.obterEstudo(),antes);
  assert.equal(loja.estado.calculo,calculo);
  assert.equal(loja.estado.calculoAtual,true);
});

test('abas funcionam por teclado e troca sem cálculo mantém resultado nulo', () => {
  loja.receberCarga({estudo:novoEstudo(),fontes:[],aba:'agua'});
  assert.equal(disparar($('aba-agua'),'keydown',{key:'ArrowRight'}).defaultPrevented,true);
  assert.equal($('aba-residuos').getAttribute('aria-selected'),'true');
  assert.equal(loja.estado.calculo,null);
  disparar($('aba-residuos'),'keydown',{key:'Home'});
  assert.equal($('aba-agua').getAttribute('aria-selected'),'true');
  disparar($('aba-agua'),'keydown',{key:'End'});
  assert.equal($('aba-residuos').getAttribute('aria-selected'),'true');
  disparar($('aba-residuos'),'keydown',{key:'ArrowLeft'});
  assert.equal($('aba-agua').getAttribute('aria-selected'),'true');
  assert.equal(disparar($('aba-agua'),'keydown',{key:'a'}).defaultPrevented,false);
  assert.equal(loja.estado.calculo,null);
});

test('leitura compartilhada preserva a aba resíduos no pedido e na reabertura', () => {
  const fontes=[{id:'host',nome:'Projeto atual',carregado:true,fases:[{id:'1',nome:'Nova'}],opcoes:[{id:'-1',nome:'Principal'}],selecaoSugerida:sugestao('1')}];
  const estudo=novoEstudo();estudo.coleta.fonteSelecionadaId='host';
  loja.receberCarga({estudo,fontes,aba:'residuos'});
  disparar($('btn-coletar'),'click');
  const pedido=mensagens.at(-1);
  assert.equal(pedido.aba,'residuos');
  assert.equal(pedido.cmd,'coletar');
  loja.receberCarga({estudo:pedido.estudo,fontes,aba:pedido.aba,previa:{ambientes:[],fontes:[{id:'host',selecao:pedido.selecoes[0]}],pendencias:[]}});
  assert.equal($('painel-residuos').hidden,false);
  assert.equal($('previa').hidden,false);
  assert.ok(html.indexOf('id="detalhes-leitura-modelo"')<html.indexOf('id="painel-agua"'));
  assert.equal((html.match(/id="btn-coletar"/g)||[]).length,1);
  assert.equal(encontrarTodos($('campos-populacao'),n=>n.getAttribute('aria-label')==='População resíduos a transferir (pessoas, opcional)').length,0);
  assert.equal(encontrarTodos($('campos-residuos'),n=>n.getAttribute('aria-label')==='População resíduos a transferir (pessoas, opcional)').length,1);
});

test('complementos históricos não são apresentados como base efetiva nos modos novos', () => {
  for(const modo of ['modelo','manual']) {
    const estudo=novoEstudo();estudo.populacao.modo=modo;
    estudo.consumo.complementosModelo={areasComunsM2:1002,lojasM2:999};
    loja.receberCarga({estudo,fontes:[]});
    assert.doesNotMatch($('campos-consumo').textContent,/Consolidados da arquitetura/);
    assert.deepEqual(loja.obterEstudo().consumo.complementosModelo,estudo.consumo.complementosModelo);
  }
  loja.receberCarga({estudo:estudoLegado(),fontes:[]});
  assert.match($('campos-consumo').textContent,/Consolidados da arquitetura/);
});

// ---------- O que a troca de estudo e a ponte com o C# devem garantir ----------

const estudoComResiduos = () => {
  const estudo=estudoLegado();
  estudo.residuos.populacao=30;estudo.residuos.justificativaPopulacao='Conferida';estudo.residuos.testadaM=12;
  return estudo;
};

// O campo grava ao perder o foco, com o mouse já apertado no controle seguinte. A ordem do navegador é mousedown, change,
// mouseup e click, também no toque, e o clique só chega se esse controle continuar na página, no mesmo lugar.
const apertar = () => disparar(doc,'mousedown');
const soltar = (evento='mouseup') => disparar(doc,evento);
// O relógio é de mentira, e nenhum teste deixa a página à espera do mouse no seguinte.
const comRelogio = t => { t.mock.timers.enable({apis:['setTimeout']}); t.after(() => loja.mouseSolto()); };
const testadaDoDeposito = valor => mudar(porRotulo('campos-residuos','Testada do depósito (m)'),valor);
const contaVencida = () => $('contentores-adotados').textContent.includes('O estudo mudou desde o último cálculo');
const receberDuasSuites = () => {
  const estudo=novoEstudo();
  estudo.populacao.modo='modelo';estudo.coleta.fonteSelecionadaId='a';
  estudo.ambientes=[1,2].map(n=>({id:`s${n}`,origem:{fonteId:'a'},lido:{nome:'Suíte',numero:`${n}`},pendencias:[],adotado:{incluir:true,revisado:true,uso:'dormitorio',dormitorios:n,unidadeId:`${n}`}}));
  loja.receberCarga({estudo,fontes:[{id:'a',nome:'Torre A',carregado:true}],aba:'residuos'});
  disparar($('btn-calcular'),'click');
};
const usarContagem = () => encontrarTodos($('campos-residuos'),e=>e.tagName==='BUTTON'&&e.textContent==='Usar contagem do modelo')[0];

test('com o mouse apertado, o campo grava, e a página só se redesenha depois do clique; no teclado, na hora', t => {
  comRelogio(t);
  receberDuasSuites();
  const duas=()=>porRotulo('campos-residuos','Unidades de 2 dormitórios'),pagina=()=>encontrarTodos(doc.body,()=>true);
  const usar=usarContagem();
  const antes=pagina(),parada=()=>pagina().length===antes.length&&pagina().every((no,i)=>no===antes[i]);
  const doModelo=()=>$('campos-residuos').textContent.includes('Calculado do modelo');
  apertar();
  mudar(duas(),'7');
  assert.deepEqual([loja.obterEstudo().residuos.unidades.u2,loja.estado.calculoAtual],[7,false],'O estudo muda na hora');
  soltar();
  assert.ok(parada(),'O botão apertado ainda é o da página quando o clique chega');
  disparar(usar,'click');
  t.mock.timers.tick(1);
  assert.deepEqual([duas().value,doModelo(),contaVencida()],['1',true,true],'O primeiro clique vale, e a página se redesenha');
  mudar(duas(),'5');
  assert.ok(!doModelo(),'Sem o mouse apertado, nada espera');
});

test('sem saber que o mouse foi solto, a página se redesenha sozinha, num prazo que cobre o clique lento', t => {
  comRelogio(t);
  loja.receberCarga({estudo:estudoComResiduos(),fontes:[]});
  const calcular=()=>{disparar($('btn-calcular'),'click');assert.ok(!contaVencida());};
  // Sem mouseup: o mouse solto em cima de um controle desabilitado e o aperto que vira arrasto.
  for(const [fim,valor] of [['pointerup','20'],['pointercancel','21']]) {
    calcular();
    apertar();
    testadaDoDeposito(valor);
    soltar(fim);
    t.mock.timers.tick(1);
    assert.ok(contaVencida(),fim);
  }
  calcular();
  apertar();
  t.mock.timers.tick(100);
  testadaDoDeposito('22');
  t.mock.timers.tick(400);
  testadaDoDeposito('23');
  t.mock.timers.tick(400);
  apertar();
  t.mock.timers.tick(699);
  assert.ok(!contaVencida(),'O prazo conta da primeira edição desta espera');
  t.mock.timers.tick(1);
  assert.ok(contaVencida());
  calcular();
  testadaDoDeposito('24');
  assert.ok(contaVencida(),'Passado o prazo, nada mais espera');
});

test('várias edições numa espera só refazem cada painel uma vez, na ordem de sempre, menos o que editou', t => {
  comRelogio(t);
  loja.receberCarga({estudo:estudoComResiduos(),fontes:[]});
  disparar($('btn-calcular'),'click');
  const refeitos=[],paineis=['resultados-populacao','campos-consumo','campos-reservatorios','tanques','campos-residuos','contentores-adotados','painel-resultado'].map($);
  for(const no of paineis) { const trocar=no.replaceChildren.bind(no);no.replaceChildren=(...nos)=>{refeitos.push(no.id);trocar(...nos);}; }
  apertar();
  mudar(porRotulo('campos-consumo','Consumo adotado (L/dia)'),'9000');
  mudar(porRotulo('campos-reservatorios','Configuração dos reservatórios'),'unico');
  assert.deepEqual(refeitos,[]);
  soltar();
  t.mock.timers.tick(1);
  assert.deepEqual(refeitos,['resultados-populacao','tanques','contentores-adotados','painel-resultado']);
  for(const no of paineis) delete no.replaceChildren;
});

test('marcar um contentor logo depois de editar um campo não o adota: a conta já venceu', t => {
  comRelogio(t);
  const estudo=estudoComResiduos();estudo.residuos.adotados={'residencial:rejeito':{tamanhoL:240,quantidade:2}};
  loja.receberCarga({estudo,fontes:[]});
  const adocao=chave=>porRotulo('contentores-adotados',`Adoção manual ${chave}`),adotados=()=>Object.keys(loja.obterEstudo().residuos.adotados);
  const editarEClicar=(testada,chave,marcado)=>{disparar($('btn-calcular'),'click');apertar();testadaDoDeposito(testada);soltar();marcar(adocao(chave),marcado);t.mock.timers.tick(1);};
  editarEClicar('20','residencial:seco',true);
  assert.deepEqual(adotados(),['residencial:rejeito']);
  assert.deepEqual([adocao('residencial:seco').checked,adocao('residencial:seco').disabled],[false,true],'A caixa volta desmarcada, à espera do cálculo');
  editarEClicar('21','residencial:rejeito',false);
  assert.deepEqual(adotados(),[],'Desmarcar sempre pode');
});

test('usar a contagem do modelo logo depois de editar um ambiente não troca as unidades: sem a revisão, não há contagem', t => {
  comRelogio(t);
  receberDuasSuites();
  mudar(porRotulo('campos-residuos','Unidades de 2 dormitórios'),'9');
  const usar=usarContagem();
  assert.equal(usar.disabled,false);
  apertar();
  mudar(porRotulo('ambientes','Dormitórios · Suíte 2'),'3');
  soltar();
  disparar(usar,'click');
  t.mock.timers.tick(1);
  const {unidades,unidadesEditadas}=loja.obterEstudo().residuos;
  assert.deepEqual([unidades.u1,unidades.u2,unidadesEditadas],[1,9,true]);
  assert.equal(usarContagem().disabled,true,'O botão volta desabilitado, à espera da revisão');
});

test('contentor adotado depois de consolidar chega ao estudo que segue para o C#', () => {
  loja.receberCarga({estudo:estudoComResiduos(),fontes:[]});
  loja.recalcular();
  marcar(porRotulo('contentores-adotados','Adoção manual residencial:rejeito'),true);
  assert.deepEqual(loja.obterEstudo().residuos.adotados['residencial:rejeito'],{tamanhoL:240,quantidade:1});
  loja.consolidar();
  assert.ok(porRotulo('contentores-adotados','Adoção manual residencial:rejeito').checked,'O painel continua com os fluxos do último cálculo');
  mudar(porRotulo('contentores-adotados','Quantidade de contentores'),'7');
  assert.equal(loja.obterEstudo().residuos.adotados['residencial:rejeito'].quantidade,7);
  mudar(porRotulo('contentores-adotados','Capacidade residencial:rejeito'),'240');
  disparar($('btn-salvar'),'click');
  assert.deepEqual(mensagens.at(-1).estudo.residuos.adotados,{'residencial:rejeito':{tamanhoL:240,quantidade:7}});
  assert.equal(loja.recalcular().residuos.fluxos.find(f=>f.chave==='residencial:rejeito').adotado.quantidade,7);
});

test('aplicar prévia também não desliga o painel de contentores do estudo', () => {
  loja.receberCarga({estudo:estudoComResiduos(),fontes:[],previa:{ambientes:[],fontes:[{id:'f'}],pendencias:[]}});
  loja.recalcular();
  marcar(porRotulo('contentores-adotados','Adoção manual residencial:vidro'),true);
  loja.aplicarPreviaAtual();
  mudar(porRotulo('contentores-adotados','Quantidade de contentores'),'3');
  assert.equal(loja.obterEstudo().residuos.adotados['residencial:vidro'].quantidade,3);
});

test('adotar contentor pede o fluxo do cálculo atual e um contentor com tamanho', () => {
  const estudo=estudoComResiduos();
  estudo.residuos.comercial={...estudo.residuos.comercial,ativo:true,areaM2:100,vidroL:0};
  loja.receberCarga({estudo,fontes:[]});
  loja.recalcular();
  const adocao=chave=>porRotulo('contentores-adotados',`Adoção manual ${chave}`);
  assert.equal(adocao('comercial:vidro').disabled,true,'Fração sem volume não tem contentor a adotar');
  marcar(adocao('residencial:rejeito'),true);
  assert.ok(!adocao('residencial:seco').disabled,'Adotar numa fração não vence os fluxos das outras');
  mudar(porRotulo('campos-residuos','Testada do depósito (m)'),'20');
  assert.equal(adocao('residencial:seco').disabled,true,'Estudo editado: a sugestão é de um cálculo vencido');
  assert.ok(!adocao('residencial:rejeito').disabled,'Desmarcar continua possível');
  loja.recalcular();
  assert.ok(!adocao('residencial:seco').disabled);
});

test('cada memória de resíduos aparece uma vez no painel de resultado', () => {
  const estudo=estudoComResiduos();
  estudo.residuos.comercial={...estudo.residuos.comercial,ativo:true,areaM2:100,vidroL:10};
  loja.receberCarga({estudo,fontes:[],aba:'residuos'});
  loja.recalcular();
  const painel=$('painel-resultado').innerHTML;
  const vezes=trecho=>painel.split(trecho).length-1;
  for(const memoria of ['Rejeito: 30 pessoas','Recicláveis secos: 30 pessoas','Vidro: 30 pessoas','Orgânico: 30 pessoas','Rejeito: n 0,7','Vidro comercial informado: 10 L'])
    assert.equal(vezes(memoria),1,memoria);
  mudar(porRotulo('campos-comercial','Área comercial (m²)'),'100');
  marcar(porRotulo('campos-comercial','Combinar contentores residenciais e comerciais por fração'),true);
  loja.recalcular();
  const combinado=$('painel-resultado').innerHTML;
  // Combinados, a soma de cada fração aparece uma vez e cada parcela dela também.
  for(const memoria of ['Rejeito: 174 L residencial + 21 L comercial.','Rejeito: 30 pessoas','Rejeito: n 0,7','Vidro comercial informado: 10 L'])
    assert.equal(combinado.split(memoria).length-1,1,memoria);
});

test('estudo esparso aceito pelo C# é mostrado e calculado, sem erro engolido pela ponte', () => {
  // O estudo do teste AbreRegravaEReabreEstudoLegadoComMesmoDiscriminador, do ServicoEstudosPreliminares.
  const esparso={tipo:'TrichesMEP.EstudosPreliminares',schema:1,nome:'Prédio de teste',identificacao:{obra:'Obra original'},
    referencia:novoEstudo().referencia,coleta:{fontes:[]},ambientes:[],populacao:{parcelas:[]},consumo:{complementos:{},adotadoLdia:5500},
    reservatorios:{},residuos:{},resultado:null};
  const erros=[],original=console.error;console.error=(...args)=>erros.push(args);
  try { doCSharp({tipo:'carregar',dados:{estudo:esparso,fontes:[],alteracoesPendentes:false,previa:null,preferencias:{IsDarkTheme:true},versao:'r52',aba:null}}); }
  finally { console.error=original; }
  assert.deepEqual(erros,[]);
  assert.equal(porRotulo('campos-identificacao','Obra').value,'Obra original');
  assert.equal(porRotulo('campos-reservatorios','Autonomia (dias)').value,'2','O campo mostra o valor que o cálculo usa para a chave ausente');
  assert.equal(porRotulo('campos-residuos','Unidades de 2 dormitórios').value,'','Unidades ausentes não viram zero');
  assert.equal(porRotulo('campos-consumo','Consumo adotado (L/dia)').value,'5500');
  // Era "capacidade adotada", mas neste estudo ninguém escolheu tanque: `reservatorios` vem vazio.
  assert.equal($('tanques').textContent.includes('Inferior · sugestão do cálculo'),true);
  assert.equal(loja.obterEstudo().populacao.modo,undefined,'Completar não escolhe a base da população');
  const calculo=loja.recalcular();
  assert.equal(calculo.reservatorios.consumoL,11000);
  assert.equal(calculo.residuos.populacao,null);
  disparar($('aba-residuos'),'click');disparar($('aba-agua'),'click');
});

test('item do arquivo que não é origem, parcela nem tanque não quebra a tela', () => {
  // O C# confere só o envelope: dentro das listas do estudo pode vir qualquer coisa.
  const base=novoEstudo(), host={id:'host',nome:'Projeto atual — Teste',tipo:'RVT'};
  const estudo={...base,coleta:{...base.coleta,fontes:[null,5,host]},populacao:{...base.populacao,modo:null,parcelas:[null]},
    consumo:{...base.consumo,adotadoLdia:5000},reservatorios:{...base.reservatorios,adotados:{inf:[null],sup:null,unico:null}}};
  const erros=[],original=console.error;console.error=(...args)=>erros.push(args);
  try { doCSharp({tipo:'carregar',dados:{estudo,fontes:[],alteracoesPendentes:false,previa:null,preferencias:{IsDarkTheme:true},versao:'r52',aba:null}}); }
  finally { console.error=original; }
  assert.deepEqual(erros,[]);
  // Como o código de antes os lia: origem e parcela viram vazias; o tanque inválido fica, para o cálculo apontar.
  assert.deepEqual(loja.obterEstudo().coleta.fontes,[{},{},host]);
  assert.deepEqual(loja.obterEstudo().populacao.parcelas,[{repeticoes:1,origemIds:[]}]);
  const pendencias=loja.recalcular().pendencias.map(p=>typeof p==='string'?p:p.mensagem);
  assert.ok(pendencias.includes('Parcela 1: Escolha um critério de população disponível.'));
  assert.ok(pendencias.includes('Configuração de tanque inválida.'));
  assert.match($('parcelas').textContent,/Parcela manual/);
  assert.match($('tanques').textContent,/não descreve um tanque/);
  assert.match(impressao.gerarMemorial({estudo:loja.obterEstudo(),memorial:'integrado',emitidoUtc:'2026-11-20T12:00:00Z'}),/Projeto atual — Teste/);
  disparar(encontrarTodos($('tanques'),e=>e.tagName==='BUTTON'&&e.textContent==='Remover tanque')[0],'click');
  assert.equal(loja.obterEstudo().reservatorios.adotados.inf,null);
  disparar(encontrarTodos($('parcelas'),e=>e.tagName==='BUTTON'&&e.textContent==='Remover')[0],'click');
  assert.deepEqual(loja.obterEstudo().populacao.parcelas,[]);
});

test('a pendência de cada campo começa pelo rótulo que ele tem na tela', () => {
  // Vazios, estes não têm pendência de número: três são opcionais, e o consumo pede para ser aplicado ou informado.
  const semPendencia = ['Consumo zeladoria (L/pessoa·dia, opcional)', 'População resíduos a transferir (pessoas, opcional)', 'População residencial adotada para resíduos (pessoas)', 'Consumo adotado (L/dia)'];
  const abrir = () => {
    const estudo=novoEstudo();
    Object.assign(estudo.populacao,{modo:'manual',manual:{pessoas:40,perCap:200}});estudo.consumo.adotadoLdia=8000;
    Object.assign(estudo.residuos,{unidades:{u1:0,u2:10,u3:0,u4:0},unidadesEditadas:true,testadaM:12});Object.assign(estudo.residuos.comercial,{ativo:true,areaM2:100});
    loja.receberCarga({estudo,fontes:[]});
  };
  abrir();
  assert.deepEqual(loja.recalcular().pendencias,[]);
  for (const [painel,campos] of [['entrada-populacao-manual',2],['campos-consumo',6],['campos-reservatorios',3],['campos-residuos',6],['campos-comercial',2]]) {
    const rotulos=encontrarTodos($(painel),no=>no.getAttribute('inputmode')==='decimal').map(no=>no.getAttribute('aria-label')).filter(rotulo=>!semPendencia.includes(rotulo));
    assert.equal(rotulos.length,campos,painel);
    for (const rotulo of rotulos) {
      abrir();mudar(porRotulo(painel,rotulo),'');
      const mensagens=loja.recalcular().pendencias.map(p=>p.mensagem);
      assert.ok(mensagens[0]?.startsWith(`Informe ${rotulo}: `),`${rotulo}: ${mensagens}`);
    }
  }
  // No contentor, o título do painel vai na frente do campo.
  const contentores='contentores-adotados',titulo='Recicláveis secos · Residencial';
  abrir();loja.recalcular();
  assert.equal(encontrarTodos($(contentores),no=>no.tagName==='STRONG'&&no.textContent===titulo).length,1);
  marcar(porRotulo(contentores,'Adoção manual residencial:seco'),true);
  mudar(porRotulo(contentores,'Quantidade de contentores'),'');
  assert.ok(loja.recalcular().pendencias[0].mensagem.startsWith(`Informe ${titulo}: quantidade de contentores: `));
  // No tanque e na parcela, idem.
  abrir();
  disparar(encontrarTodos($('tanques'),no=>no.tagName==='BUTTON'&&no.textContent==='Adicionar tanque superior')[0],'click');
  mudar(porRotulo('tanques','Volume Superior'),'7500');
  mudar(porRotulo('tanques','Volume útil por tanque (L, opcional)'),'0');
  assert.ok(loja.recalcular().pendencias[0].mensagem.startsWith('Informe Tanque superior 1: volume útil por tanque (L, opcional): '));
  const comParcela=estudoLegado();comParcela.populacao.parcelas=[{id:'p',criterio:'multifam',quantidade:1,repeticoes:1}];
  loja.receberCarga({estudo:comParcela,fontes:[]});
  mudar(porRotulo('parcelas','Repetições da parcela'),'0');
  assert.ok(loja.recalcular().pendencias[0].mensagem.startsWith('Parcela 1: Informe Repetições da parcela: '));
  const registrada='População de água registrada (pessoas, informativo)';
  mudar(porRotulo('campos-populacao',registrada),'-1');
  assert.ok(loja.recalcular().pendencias.some(p=>p.mensagem.startsWith(`Informe ${registrada}: “-1” não é aceito.`)));
});

test('erro ao tratar mensagem do C# aparece na faixa de mensagens', () => {
  const original=console.error;console.error=()=>{};
  try { doCSharp({tipo:'carregar',dados:null}); } finally { console.error=original; }
  assert.match($('mensagem').textContent,/Não foi possível mostrar o que o Revit enviou/);
});

test('primeira carga sem estudo começa um estudo novo; o C# não fabrica documento', () => {
  doCSharp({tipo:'carregar',dados:{estudo:null,fontes:[],alteracoesPendentes:false,previa:null,preferencias:{IsDarkTheme:false},versao:'TrichesMEP Hidro r52',aba:null}});
  assert.deepEqual(loja.obterEstudo(),novoEstudo());
  assert.equal($('versao').textContent,'TrichesMEP Hidro r52');
  assert.equal(doc.documentElement.getAttribute('data-tema'),'claro');
  assert.equal($('btn-tema').textContent,'Tema escuro');
  disparar($('btn-tema'),'click');
  assert.deepEqual(mensagens.at(-1),{cmd:'tema',escuro:true});
  assert.equal(doc.documentElement.getAttribute('data-tema'),'escuro');
});

test('salvar não mexe na tela: versão, prévia, seleções e resultado continuam', () => {
  const fontes=[{id:'host',nome:'Projeto atual',carregado:true,fases:[{id:'1',nome:'Nova'}],opcoes:[{id:'-1',nome:'Principal'}],parametrosUnidade:['Apartamento','Bloco'],selecaoSugerida:sugestao('1')}];
  const estudo=estudoComResiduos();estudo.coleta.fonteSelecionadaId='host';
  const previa={ambientes:[],fontes:[{id:'host'}],pendencias:['Leitura parcial']};
  doCSharp({tipo:'carregar',dados:{estudo,fontes,alteracoesPendentes:true,previa,preferencias:{IsDarkTheme:true},versao:'r52',aba:'residuos'}});
  mudar(porRotulo('opcoes-origem','Parâmetro de unidade · Projeto atual'),'Bloco');
  const calculo=loja.recalcular();
  disparar($('btn-salvar'),'click');
  const enviado=mensagens.at(-1);
  assert.deepEqual(Object.keys(enviado),['cmd','estudo']);
  assert.equal(enviado.estudo.resultado,null,'O resultado calculado não viaja dentro do estudo');
  doCSharp({tipo:'resultado',cmd:'salvar',ok:true,mensagem:'Estudo salvo: C:\\estudo.json',erros:[],dados:{alteracoesPendentes:false}});
  assert.equal($('mensagem').textContent,'Estudo salvo: C:\\estudo.json');
  assert.equal($('versao').textContent,'r52');
  assert.equal($('previa').hidden,false);
  assert.equal($('btn-aplicar-previa').disabled,false);
  assert.equal(porRotulo('opcoes-origem','Parâmetro de unidade · Projeto atual').value,'Bloco');
  assert.equal(loja.estado.calculo,calculo);
  assert.equal(loja.estado.calculoAtual,true);
  assert.deepEqual(loja.obterEstudo(),enviado.estudo);
  const antes=mensagens.length;
  disparar($('btn-fechar'),'click');
  assert.equal(mensagens.length,antes+1,'Gravado, fecha sem pedir confirmação');
  // Gravação cancelada: o C# responde sem dados e o estudo continua por gravar.
  mudar(porRotulo('campos-identificacao','Obra'),'Outra');
  doCSharp({tipo:'resultado',cmd:'salvar',ok:true,mensagem:'Gravação cancelada.',erros:[],dados:null});
  assert.equal(loja.estado.alterado,true);
});

test('abrir troca o estudo, descarta a prévia e o cálculo e mantém versão e origens', () => {
  const fontes=[{id:'host',nome:'Projeto atual',carregado:true,fases:[{id:'1',nome:'Nova'}],opcoes:[{id:'-1',nome:'Principal'}],selecaoSugerida:sugestao('1')}];
  doCSharp({tipo:'carregar',dados:{estudo:estudoComResiduos(),fontes,alteracoesPendentes:true,previa:{ambientes:[],fontes:[{id:'host'}],pendencias:[]},preferencias:{IsDarkTheme:true},versao:'r52',aba:'agua'}});
  loja.recalcular();
  globalThis.confirm=()=>true;
  disparar($('btn-abrir'),'click');
  delete globalThis.confirm;
  assert.deepEqual(mensagens.at(-1),{cmd:'abrir'});
  const aberto=novoEstudo();aberto.nome='Aberto do arquivo';aberto.coleta.fonteSelecionadaId='host';aberto.coleta.exigeRecoleta=true;aberto.coleta.fontesDesatualizadas=['host'];
  aberto.coleta.fontes=[{id:'host',nome:'Projeto atual',selecao:{fonteId:'host',faseId:'1',opcaoId:'-1',faseDefinidaPor:'manual'}}];
  doCSharp({tipo:'resultado',cmd:'abrir',ok:true,mensagem:'Estudo aberto. Confira novamente a arquitetura e recalcule os resultados.',erros:[],dados:{estudo:aberto,alteracoesPendentes:false}});
  assert.equal(loja.obterEstudo().nome,'Aberto do arquivo');
  assert.match($('mensagem').textContent,/Estudo aberto/);
  assert.equal($('versao').textContent,'r52');
  assert.equal($('previa').hidden,true);
  assert.equal(loja.estado.calculo,null);
  assert.match($('painel-resultado').textContent,/Premissas alteradas/);
  assert.match($('contentores-adotados').textContent,/Calcule o estudo/);
  assert.match($('avisos-leitura').textContent,/Releia as origens ainda não atualizadas: Projeto atual/);
  assert.match($('opcoes-origem').textContent,/Fase: manual/);
  assert.equal(loja.estado.alterado,false);
  doCSharp({tipo:'resultado',cmd:'exportarPdf',ok:false,mensagem:'Uma exportação já está em andamento.',erros:[],dados:null});
  assert.equal($('mensagem').textContent,'Uma exportação já está em andamento.');
});

test('campo editado não é refeito; só o que muda a forma do painel o redesenha', () => {
  const estudo=estudoLegado();
  estudo.populacao.parcelas=[{id:'a',descricao:'A',criterio:'multifam',quantidade:3,repeticoes:1,origemIds:[]}];
  loja.receberCarga({estudo,fontes:[]});
  const quantidade=porRotulo('parcelas','Quantidade da parcela'),adotado=porRotulo('campos-consumo','Consumo adotado (L/dia)'),obra=porRotulo('campos-identificacao','Obra');
  mudar(quantidade,'5');mudar(adotado,'900');mudar(obra,'Bloco A');
  assert.equal(porRotulo('parcelas','Quantidade da parcela'),quantidade);
  assert.equal(porRotulo('campos-consumo','Consumo adotado (L/dia)'),adotado);
  assert.equal(porRotulo('campos-identificacao','Obra'),obra);
  assert.deepEqual([loja.obterEstudo().populacao.parcelas[0].quantidade,loja.obterEstudo().consumo.adotadoLdia,loja.obterEstudo().identificacao.obra],[5,900,'Bloco A']);
  mudar(porRotulo('parcelas','Critério da parcela'),'custom');
  assert.notEqual(porRotulo('parcelas','Quantidade da parcela'),quantidade,'Trocar o critério refaz a linha, com os coeficientes');
  assert.ok(porRotulo('parcelas','Pessoas por unidade'));
  assert.equal(porRotulo('campos-consumo','Consumo adotado (L/dia)'),adotado,'Os outros painéis não são tocados');
  mudar(porRotulo('parcelas','Quantidade da parcela'),'x');
  assert.match($('mensagem').textContent,/Quantidade da parcela: informe um número válido/);
  assert.equal(porRotulo('parcelas','Quantidade da parcela').getAttribute('aria-invalid'),'true');
  assert.equal(loja.obterEstudo().populacao.parcelas[0].quantidade,'x','O texto recusado fica no estudo: vazio, o campo opcional assumiria o padrão');
});

test('campo numérico recusa ponto de milhar: "15.000" não vira 15', () => {
  loja.receberCarga({estudo:estudoLegado(),fontes:[]});
  mudar(porRotulo('campos-consumo','Consumo adotado (L/dia)'),'15.000');
  assert.equal(porRotulo('campos-consumo','Consumo adotado (L/dia)').getAttribute('aria-invalid'),'true');
  assert.match($('mensagem').textContent,/Consumo adotado \(L\/dia\): informe um número válido/);
  assert.equal(loja.obterEstudo().consumo.adotadoLdia,'15.000');
  mudar(porRotulo('campos-consumo','Consumo adotado (L/dia)'),'1.5');
  assert.equal(loja.obterEstudo().consumo.adotadoLdia,1.5,'Ponto decimal que não parece milhar continua aceito');
});

test('número recusado em campo opcional vira pendência na janela e no memorial, em vez de o cálculo assumir o padrão', () => {
  const montar=()=>{const e=novoEstudo();
    Object.assign(e.populacao,{modo:'manual',manual:{pessoas:10,perCap:200}});e.consumo.adotadoLdia=2000;
    e.reservatorios.adotados.inf=[{marca:'Fortlev',tamanhoL:3000,quantidade:1}];
    Object.assign(e.residuos,{unidades:{u1:0,u2:0,u3:2,u4:0},unidadesEditadas:true,testadaM:12});return e;};
  for (const [host,rotulo,caminho] of [
    ['tanques','Volume útil por tanque (L, opcional)',['reservatorios','adotados','inf',0,'utilL']],
    ['campos-consumo','Consumo zeladoria (L/pessoa·dia, opcional)',['consumo','complementos','zeladoriaLdiaPorPessoa']],
    ['campos-residuos','População residencial adotada para resíduos (pessoas)',['residuos','populacao']]]) {
    loja.receberCarga({estudo:montar(),fontes:[]});
    assert.equal(loja.recalcular().completo,true,rotulo);
    mudar(porRotulo(host,rotulo),'2.000');
    const {pendencias,completo}=loja.recalcular();
    assert.deepEqual([completo,pendencias.length,loja.ler(caminho)],[false,1,'2.000'],rotulo);
    assert.match(pendencias[0].mensagem,/“2\.000” não é aceito\. Use só números, com vírgula para decimais, sem ponto de milhar nem sinal de menos\.$/);
    // O C# devolve o estudo à página para imprimir e ao reabrir a janela.
    const estudo=JSON.parse(JSON.stringify(loja.obterEstudo()));
    assert.match(impressao.gerarMemorial({estudo,memorial:caminho[0]==='residuos'?'residuos':'integrado'}),/PRELIMINAR/,rotulo);
    loja.receberCarga({estudo,fontes:[]});
    assert.deepEqual([porRotulo(host,rotulo).value,porRotulo(host,rotulo).getAttribute('aria-invalid')],['2.000','true'],rotulo);
    mudar(porRotulo(host,rotulo),' ');
    assert.deepEqual([loja.ler(caminho),loja.recalcular().completo],[null,true],`${rotulo}: apagado, volta ao padrão`);
  }
});

test('marca de tanque com nome de membro de Object não derruba a carga do estudo', () => {
  for (const marca of ['constructor','__proto__','toString']) {
    const estudo=estudoLegado(); estudo.reservatorios.adotados.inf=[{marca,tamanhoL:5000,quantidade:1}];
    assert.doesNotThrow(()=>loja.receberCarga({estudo,fontes:[]}),marca);
    assert.equal(encontrarTodos($('tanques'),e=>e.textContent==='Remover tanque').length,1,marca);
  }
});

test('todo id que os módulos procuram existe no index.html, e nenhum sobra', async () => {
  const pasta=new URL(`${ui}/`,import.meta.url);
  const fonte=readdirSync(pasta).filter(nome=>nome.endsWith('.mjs')).map(nome=>readFileSync(new URL(nome,pasta),'utf8')).join('\n');
  const usados=new Set([...fonte.matchAll(/\$\('([\w-]+)'\)/g)].map(m=>m[1]));
  // Ids montados em tempo de execução (abas.mjs: abas, painéis e etapas do menu) e as seções que o menu aponta por href.
  const { ETAPAS }=await import(`${ui}/abas.mjs`);
  for(const aba of loja.ABAS) usados.add(`aba-${aba}`).add(`painel-${aba}`);
  for(const etapa of Object.values(ETAPAS).flat()) usados.add(`nav-${etapa}`);
  for(const [,id] of html.matchAll(/href="#([\w-]+)"/g)) usados.add(id);
  const noHtml=new Set([...html.matchAll(/\sid="([^"]+)"/g)].map(m=>m[1]));
  assert.deepEqual([...usados].filter(id=>!noHtml.has(id)),[],'ids procurados que o HTML não tem');
  // `leitura-populacao` é só o agrupamento do botão de leitura; `substituir-correcoes` é lido pelo valor marcado.
  assert.deepEqual([...noHtml].filter(id=>!usados.has(id)),['leitura-populacao']);
});
