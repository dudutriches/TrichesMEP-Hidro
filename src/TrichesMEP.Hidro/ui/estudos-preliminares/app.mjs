import { enviar, aoReceber } from '../comum/ponte.mjs';
import { lerNumero, formatarNumero } from '../comum/numeros.mjs';
import { novoEstudo, aplicarPrevia, consolidarAmbientes } from './estado.mjs';
import { calcularEstudo } from './calculos.mjs';
import { ocupacoes, catalogoTanques, tiposComerciais, referencia } from './catalogo.mjs';
import { gerarMemorial, renderizarResultado } from './memorial.mjs';
import { renderizarCriterios } from './criterios-consumo.mjs';
import { criarFiguraTanque } from './reservatorios-imagens.mjs';
let estudo = novoEstudo(), previa = null, fontes = [], selecoes = new Map(), escuro = true, iniciado = false;
let controlesImpressao = [];
let alterado = false;
const $ = id => document.getElementById(id);
const clone = x => JSON.parse(JSON.stringify(x));
const el = (tag, texto, classe) => {
  const n = document.createElement(tag);
  if (texto !== undefined) n.textContent = texto;
  if (classe) n.className = classe;
  return n;
};
function mensagem(texto = '') {
  $('mensagem').textContent = texto;
}

function invalidar(marcar = true) {
  if(marcar)alterado=true;
  estudo.resultado = null;
  $('painel-resultado').replaceChildren(el('p', 'Premissas alteradas. Calcule novamente para atualizar o resumo.', 'vazio'));
}

function confirmarDescarte() {
  return !alterado||(typeof globalThis.confirm==='function'&&globalThis.confirm('Este estudo tem alterações não salvas. Deseja descartá-las e continuar?'));
}

function texto(valor, mudar, nome) {
  const n=el('input');
  n.value=valor??'';
  n.setAttribute('aria-label',nome);
  n.addEventListener('change',()=> {
    mudar(n.value);
    invalidar();
  });
  return n;
}

function numero(valor,mudar,nome) {
  const n=el('input');
  n.value=valor===null||valor===undefined?'':formatarNumero(valor);
  n.setAttribute('aria-label',nome);
  n.setAttribute('inputmode','decimal');
  n.addEventListener('change',()=> {
    const v=lerNumero(n.value);
    const valido=Number.isFinite(v)&&v>=0;
    n.setAttribute('aria-invalid',String(!valido));
    mudar(valido?v:null);
    if(!valido)mensagem(`${nome}: informe um número válido, sem valores negativos.`);
    invalidar();
  });
  return n;
}

function escolha(valor,opcoes,mudar,nome) {
  const n=el('select');
  n.setAttribute('aria-label',nome);
  for(const [v,r]of opcoes) {
    const o=el('option',r);
    o.value=String(v);
    n.append(o);
  }
  n.value=String(valor??'');
  n.addEventListener('change',()=> {
    mudar(n.value);
    invalidar();
  });
  return n;
}

function check(valor,mudar,nome) {
  const n=el('input');
  n.type='checkbox';
  n.checked=Boolean(valor);
  n.setAttribute('aria-label',nome);
  n.addEventListener('change',()=> {
    mudar(n.checked);
    invalidar();
  });
  return n;
}

function campo(host,nome,controle) {
  const l=el('label',undefined,'entrada');
  l.append(el('span',nome),controle);
  host.append(l);
  return controle;
}

function numerico(host,nome,obj,chave) {
  return campo(host,nome,numero(obj[chave],v=>obj[chave]=v,nome));
}

function textual(host,nome,obj,chave) {
  return campo(host,nome,texto(obj[chave],v=>obj[chave]=v,nome));
}

function invalidarColeta() {
  estudo.coleta.revalidada=false;
  estudo.coleta.pendencias=estudo.coleta.pendencias.filter(p=>p.campo!=='ambientes.reconsolidar');
  estudo.coleta.pendencias.push({
    campo:'ambientes.reconsolidar',mensagem:'Revisão da arquitetura alterada. Confira e consolide os dados novamente.'
  });
}

function booleano(host,nome,obj,chave) {
  const l=el('label',undefined,'confirmacao');
  l.append(check(obj[chave],v=> {
    obj[chave]=v;
    if(obj===estudo.coleta)invalidarColeta();
  },nome),el('span',nome));
  host.append(l);
}

function tabela(host,cabecalhos) {
  const t=el('table'),h=el('tr'),b=el('tbody');
  for(const c of cabecalhos) {
    const th=el('th',c);
    th.setAttribute('scope','col');
    h.append(th);
  }
  const head=el('thead');
  head.append(h);
  t.append(head,b);
  host.append(t);
  return b;
}

function celula(linha,...nos) {
  const td=el('td');
  td.append(...nos);
  linha.append(td);
  return td;
}

function botao(rotulo,fn) {
  const b=el('button',rotulo,'botao');
  b.type='button';
  b.addEventListener('click',fn);
  return b;
}
const criterios = () => ocupacoes.map(o=>[o.id,o.label]);
function tema(valor) {
  escuro=valor;
  document.documentElement.setAttribute('data-tema',valor?'escuro':'claro');
  $('btn-tema').textContent=valor?'Tema claro':'Tema escuro';
}

function renderFontes() {
  const host=$('fontes');
  host.replaceChildren();
  if(!fontes.length)host.append(el('p','Nenhuma origem disponível no projeto atual ou nos vínculos. Você pode preencher parcelas manuais.','vazio'));
  for(const f of fontes) {
    const bloco=el('div',undefined,'fonte'),l=el('label',undefined,'confirmacao');
    const c=check(selecoes.has(f.id),v=> {
      if(v)selecoes.set(f.id, {
        fonteId:f.id,faseId:null,opcaoId:null,parametroUnidade:null
      });
      else selecoes.delete(f.id);
      estudo.coleta.ocorrenciasDistintasConfirmadas=false;
      renderFontes();
    },`Selecionar ${f.nome}`);
    c.disabled=f.carregado===false;
    l.append(c,el('strong',`${f.nome} · ${f.tipo}${f.carregado===false?' · Descarregado':''}`));
    bloco.append(l);
    const grade=el('div',undefined,'grade-campos');
    const s=selecoes.get(f.id);
    if(s) {
      for(const[chave,nome,lista]of[['faseId','Fase',f.fases],['opcaoId','Opção de projeto',f.opcoes],['parametroUnidade','Parâmetro de unidade',f.parametrosUnidade]]) {
        const op=[['','Escolher…'],...(lista??[]).map(v=>typeof v==='string'?[v,v]:[v.id??v.nome,v.nome??v.id])];
        campo(grade,nome,escolha(s[chave],op,v=>s[chave]=v||null,`${nome} · ${f.nome}`));
      }
      bloco.append(grade);
    }
    if(f.tipo==='IFC')bloco.append(el('p','A fase de importação não confirma a fase real da arquitetura.','ajuda'));
    host.append(bloco);
  }
  const c=$('confirmacao-origens');
  c.replaceChildren();
  if(selecoes.size>1||new Set((previa?.fontes??estudo.coleta.fontes??[]).map(f=>f.id)).size>1)booleano(c,'Confirmo que estas origens representam ocorrências distintas, sem duplicar a mesma arquitetura no projeto atual e nos vínculos RVT/IFC.',estudo.coleta,'ocorrenciasDistintasConfirmadas');
}

function renderAmbientes() {
  const host=$('ambientes');
  host.replaceChildren();
  if(!estudo.ambientes.length) {
    host.append(el('p','Nenhum ambiente aplicado. Leia o projeto atual e os vínculos ou preencha as parcelas manualmente.','vazio'));
    return;
  }
  const body=tabela(host,['Incluir','Dado lido / origem','Uso adotado','Área adotada (m²)','Dormitórios / unidade','Confirmar revisão']);
  for(const a of estudo.ambientes) {
    const ad=a.adotado,l=a.lido?? {
    },r=el('tr');
    const nome=l.nome??a.id;
    let revisao;
    const atualizar=fn=>v=> {
      ad.revisado=false;
      if(revisao)revisao.checked=false;
      estudo.coleta.revalidada=false;
      estudo.coleta.pendencias=estudo.coleta.pendencias.filter(p=>p.campo!=='ambientes.reconsolidar');
      estudo.coleta.pendencias.push({
        campo:'ambientes.reconsolidar',mensagem:'Ambientes editados. Revise e consolide os dados novamente.'
      });
      fn(v);
    };
    celula(r,check(ad.incluir,atualizar(v=>ad.incluir=v),`Incluir ${nome}`));
    const identidade=celula(r,el('strong',`${nome} ${l.numero??''}`),el('small',`${l.nivel??'Nível não informado'} · ${l.unidade??'Unidade não lida'}`),el('small',`Área lida: ${l.area?.valorOriginal??'não informada'} ${l.area?.unidadeOriginal??''} · ${l.area?.natureza??'natureza não definida'}`),el('small',`Propriedade: ${l.area?.propriedade??'não identificada'}`),el('small',`Origem ${a.origem?.fonteId??''} · elemento ${a.origem?.elementoId??''}`));
    if(a.pendencias?.length)identidade.append(el('small',a.pendencias.map(p=>p.mensagem??p).join(' · ')));
    const usos=escolha(ad.uso,[['','Classificar…'],['dormitorio','Dormitório'],['areaComum','Área comum'],['loja','Loja complementar'],['ocupacao','Outra ocupação'],['ignorar','Ignorar']],atualizar(v=> {
      ad.uso=v;
      renderAmbientes();
    }),`Uso adotado · ${nome}`);
    const uso=celula(r,usos);
    if(ad.uso==='ocupacao'||ad.uso==='dormitorio') {
      uso.append(escolha(ad.criterio??'multifam',ad.uso==='dormitorio'?ocupacoes.filter(o=>o.dorm).map(o=>[o.id,o.label]):criterios(),atualizar(v=> {
        ad.criterio=v;
        renderAmbientes();
      }),`Critério · ${nome}`));
    }
    if(ad.uso==='ocupacao')uso.append(numero(ad.quantidade,atualizar(v=>ad.quantidade=v),`Quantidade · ${nome}`));
    if(ad.criterio==='custom')uso.append(numero(ad.perBed,atualizar(v=>ad.perBed=v),`Pessoas por unidade · ${nome}`),numero(ad.perCap,atualizar(v=>ad.perCap=v),`Consumo por pessoa (L/dia) · ${nome}`));
    celula(r,numero(ad.areaM2,atualizar(v=>ad.areaM2=v),`Área adotada · ${nome}`));
    celula(r,numero(ad.dormitorios,atualizar(v=>ad.dormitorios=v),`Dormitórios · ${nome}`),texto(ad.unidadeId,atualizar(v=>ad.unidadeId=v),`Unidade · ${nome}`));
    revisao=check(ad.revisado,v=>ad.revisado=v,`Revisado · ${nome}`);
    celula(r,revisao);
    body.append(r);
  }
}

function renderAvisosLeitura() {
  const host=$('avisos-leitura');
  host.replaceChildren();
  const avisos=estudo.coleta.avisos??[];
  const antigas=estudo.coleta.fontesDesatualizadas??[];
  if(antigas.length)host.append(el('p',`Releia as origens ainda não atualizadas: ${antigas.map(id=>estudo.coleta.fontes.find(f=>f.id===id)?.nome??id).join(', ')}.`, 'aviso aviso-atencao'));
  if(!avisos.length)return;
  const bloco=el('div',undefined,'pendencias');
  bloco.append(el('strong','Informações não obtidas na leitura'));
  const lista=el('ul');
  for(const aviso of avisos)lista.append(el('li',aviso.mensagem??String(aviso)));
  bloco.append(lista);
  const justificativa=el('textarea');
  justificativa.value=estudo.coleta.justificativaLeitura??'';
  justificativa.setAttribute('aria-label','Como os dados ausentes foram completados');
  justificativa.addEventListener('change',()=> {
    estudo.coleta.justificativaLeitura=justificativa.value;
    estudo.coleta.leituraParcialConfirmada=false;
    estudo.coleta.revalidada=false;
    invalidar();
    renderAvisosLeitura();
  });
  campo(bloco,'Como os dados ausentes foram completados',justificativa);
  booleano(bloco,'Completei e conferi manualmente as informações não obtidas',estudo.coleta,'leituraParcialConfirmada');
  bloco.append(el('p','Depois de completar e conferir, consolide os dados revisados novamente.','ajuda'));
  host.append(bloco);
}

function renderParcelas() {
  const host=$('parcelas');
  host.replaceChildren();
  if(!estudo.populacao.parcelas.length) {
    host.append(el('p','Nenhuma parcela de população. Adicione uma parcela ou consolide ambientes revisados.','vazio'));
    return;
  }
  const body=tabela(host,['Descrição / origem','Critério','Quantidade','Repetições','Ação']);
  for(const p of estudo.populacao.parcelas) {
    const r=el('tr'),desc=texto(p.descricao,v=>p.descricao=v,'Descrição da parcela');
    desc.className='descricao';
    celula(r,desc,el('small',p.origemIds?.length?`${p.origemIds.length} ambiente(s) consolidado(s)`:'Parcela manual'));
    const c=celula(r,escolha(p.criterio,criterios(),v=> {
      p.criterio=v;
      renderParcelas();
    },'Critério da parcela'));
    const o=ocupacoes.find(o=>o.id===p.criterio);
    c.append(el('small',`${o?.baseLabel??''} · ${o?.fonte??''}`));
    if(o?.nota)c.append(el('small',o.nota));
    if(p.criterio==='custom') {
      c.append(numero(p.perBed,v=>p.perBed=v,'Pessoas por unidade'),numero(p.perCap,v=>p.perCap=v,'Consumo por pessoa (L/dia)'));
    }
    celula(r,numero(p.quantidade,v=>p.quantidade=v,'Quantidade da parcela'));
    celula(r,numero(p.repeticoes,v=>p.repeticoes=v,'Repetições da parcela'));
    celula(r,botao('Remover',()=> {
      estudo.populacao.parcelas=estudo.populacao.parcelas.filter(x=>x!==p);
      invalidar();
      renderParcelas();
    }));
    body.append(r);
  }
}

function renderCampos() {
  const id=$('campos-identificacao');
  id.replaceChildren();
  textual(id,'Nome do estudo',estudo,'nome');
  for(const[k,n]of Object.entries({
    obra:'Obra',cliente:'Cliente',responsavel:'Responsável técnico',registro:'Registro profissional',art:'ART',endereco:'Endereço',revisao:'Revisão'
  }))textual(id,n,estudo.identificacao,k);
  const p=$('campos-populacao');
  p.replaceChildren();
  numerico(p,'População de água registrada (pessoas, informativo)',estudo.populacao,'adotadaAgua');
  numerico(p,'População resíduos a transferir (pessoas, opcional)',estudo.populacao,'adotadaResiduos');
  p.append(el('p', 'O consumo é calculado pelas parcelas e complementos. A população de água registrada acima não altera esses cálculos.', 'ajuda'));
  const c=$('campos-consumo');
  c.replaceChildren();
  const co=estudo.consumo.complementos;
  for(const[k,n]of Object.entries({
    areasComunsM2:'Áreas comuns manuais (m²)',lojasM2:'Lojas complementares manuais (m²)',lojasDivisor:'Área por pessoa nas lojas (m²/pessoa)',zeladores:'Zeladoria (pessoas)',zeladoriaLdiaPorPessoa:'Consumo zeladoria (L/pessoa·dia, opcional)',lavanderiaMaquinas:'Lavanderia (máquinas)',lavanderiaLmaquina:'Lavanderia (L/máquina·dia)'
  }))numerico(c,n,co,k);
  numerico(c,'Consumo adotado (L/dia)',estudo.consumo,'adotadoLdia');
  if(estudo.consumo.complementosModelo)c.append(el('p',`Consolidados da arquitetura: áreas comuns ${formatarNumero(estudo.consumo.complementosModelo.areasComunsM2)} m²; lojas ${formatarNumero(estudo.consumo.complementosModelo.lojasM2)} m².`, 'ajuda'));
  const re=$('campos-reservatorios');
  re.replaceChildren();
  for(const[k,n]of Object.entries({
    dias:'Autonomia (dias)',inferiorPercentual:'Parcela inferior (%)',rtiL:'RTI informada (L)'
  }))numerico(re,n,estudo.reservatorios,k);
  campo(re,'Configuração',escolha(estudo.reservatorios.configuracao,[['dividido','Inferior + superior'],['unico','Reservatório único']],v=> {
    estudo.reservatorios.configuracao=v;
    renderTanques();
  },'Configuração dos reservatórios'));
  renderTanques();
  const rr=$('campos-residuos');
  rr.replaceChildren();
  numerico(rr,'População residencial adotada para resíduos (pessoas)',estudo.residuos,'populacao');
  textual(rr,'Justificativa da população adotada',estudo.residuos,'justificativaPopulacao');
  for (let i = 1; i <= 4; i++) {
    const nome = `Unidades de ${i} dormitório${i > 1 ? 's' : ''}`;
    campo(rr, nome, numero(estudo.residuos.unidades[`u${i}`], valor => {
      estudo.residuos.unidades[`u${i}`] = valor;
      estudo.residuos.unidadesEditadas = true;
    }, nome));
  }
  if(estudo.residuos.unidadesModelo) {
    const contagem=estudo.residuos.unidadesModelo;
    rr.append(el('p',`Contagem lida e agrupada da arquitetura: 1 dormitório ${contagem.u1}; 2 dormitórios ${contagem.u2}; 3 dormitórios ${contagem.u3}; 4 dormitórios ${contagem.u4}. Os campos acima são os valores adotados.`, 'ajuda'),botao('Usar contagem do modelo',()=> {
      estudo.residuos.unidades=clone(contagem);
      estudo.residuos.unidadesEditadas=false;
      renderCampos();
      invalidar();
    }));
  }
  for(const[k,vs]of Object.entries({
    seco:[1,2,3,6],rejeito:[2,3,6],organico:[2]
  }))campo(rr,`Coleta ${k==='seco'?'recicláveis secos':k==='rejeito'?'rejeito':'orgânicos'} (vezes/semana)`,escolha(estudo.residuos.frequencias[k],vs.map(v=>[v,String(v)]),v=>estudo.residuos.frequencias[k]=Number(v),`Frequência ${k}`));
  campo(rr,'Indicador de vidro (L/pessoa)',escolha(estudo.residuos.vidroIndicador,[[4,'4 L/pessoa'],[2,'2 L/pessoa']],v=>estudo.residuos.vidroIndicador=Number(v),'Indicador de vidro'));
  booleano(rr,'Região Norte da ilha',estudo.residuos,'regiaoNorte');
  booleano(rr,'Coleta seletiva de vidro disponível',estudo.residuos,'coletaSeletivaVidro');
  numerico(rr,'Testada do depósito (m)',estudo.residuos,'testadaM');
  numerico(rr,'Altura para sacos (m)',estudo.residuos,'alturaSacosM');
  const cm=$('campos-comercial'),com=estudo.residuos.comercial;
  cm.replaceChildren();
  booleano(cm,'Incluir resíduos comerciais',com,'ativo');
  numerico(cm,'Área comercial (m²)',com,'areaM2');
  campo(cm,'Atividade comercial',escolha(com.tipo,tiposComerciais.map(t=>[t.id,t.label]),v=>com.tipo=Number(v),'Atividade comercial'));
  booleano(cm,'Combinar contentores residenciais e comerciais por fração',com,'combinar');
  for(const k of ['seco','rejeito','organico'])campo(cm,`Coleta comercial ${k} (vezes/semana)`,escolha(com.frequencias[k],[1,2,3,6].map(v=>[v,String(v)]),v=>com.frequencias[k]=Number(v),`Frequência comercial ${k}`));
  numerico(cm,'Vidro comercial informado (L)',com,'vidroL');
}

function renderTanques() {
  const host=$('tanques');
  host.replaceChildren();
  for(const id of estudo.reservatorios.configuracao==='unico'?['unico']:['inf','sup']) {
    const titulo= {
      inf:'Inferior',sup:'Superior',unico:'Único'
    }
    [id];
    host.append(el('h3',`${titulo} · capacidade adotada`));
    const grade=el('div',undefined,'grade-campos');
    let lista=estudo.reservatorios.adotados[id];
    lista=Array.isArray(lista)?lista:lista?[lista]:[];
    for(const a of lista) {
      const foto=el('div',undefined,'tanque-visual');
      foto.append(criarFiguraTanque(a.marca,a.tamanhoL));
      const linha=el('div',undefined,'grade-campos');
      campo(linha,'Marca',escolha(a.marca,[...Object.keys(catalogoTanques),'Personalizado'].map(m=>[m,m]),v=> {
        a.marca=v;
        a.tamanhoL=null;
        invalidar();
        renderTanques();
      },`Marca ${titulo}`));
      if(a.marca==='Personalizado')numerico(linha,'Volume nominal (L)',a,'tamanhoL');
      else campo(linha,'Volume de catálogo (L)',escolha(a.tamanhoL,[['','Escolher…'],...(catalogoTanques[a.marca]??[]).map(v=>[v,`${v} L`])],v=> {
        a.tamanhoL=v?Number(v):null;
        foto.replaceChildren(criarFiguraTanque(a.marca,a.tamanhoL));
      },`Volume ${titulo}`));
      numerico(linha,'Quantidade',a,'quantidade');
      numerico(linha,'Volume útil por tanque (L, opcional)',a,'utilL');
      linha.append(botao('Remover tanque',()=> {
        estudo.reservatorios.adotados[id]=lista.filter(x=>x!==a);
        invalidar();
        renderTanques();
      }));
      const ficha=el('div',undefined,'tanque-adotado');
      ficha.append(foto,linha);
      host.append(ficha);
    }
    grade.append(botao(`Adicionar tanque ${titulo.toLowerCase()}`,()=> {
      lista.push({
        marca:Object.keys(catalogoTanques)[0],tamanhoL:null,quantidade:1
      });
      estudo.reservatorios.adotados[id]=lista;
      invalidar();
      renderTanques();
    }));
    host.append(grade);
  }
}

function resumoPrevia() {
  if(!previa)return '';
  const idsFontes=new Set((previa.fontes??[]).map(f=>f.id));
  const anteriores=estudo.ambientes.filter(a=>idsFontes.has(a.origem?.fonteId));
  const mapa=new Map(anteriores.map(a=>[a.id,a]));
  const ids=new Set((previa.ambientes??[]).map(a=>a.id));
  const novos=(previa.ambientes??[]).filter(a=>!mapa.has(a.id)).length;
  const alterados=(previa.ambientes??[]).filter(a=>mapa.has(a.id)&&JSON.stringify(mapa.get(a.id).lido)!==JSON.stringify(a.lido)).length;
  const retirados=anteriores.filter(a=>!ids.has(a.id)).length;
  return `Prévia: ${previa.ambientes?.length??0} ambientes, ${previa.fontes?.length??0} origens. ${novos} novos, ${alterados} alterados, ${retirados} retirados. Aplicar pode substituir os dados destas origens; os demais permanecem. ${(previa.pendencias??[]).map(p=>p.mensagem??p).join(' · ')}`;
}

function render() {
  renderFontes();
  renderAvisosLeitura();
  renderAmbientes();
  renderParcelas();
  renderCampos();
  $('previa').hidden=!previa;
  $('previa').textContent=resumoPrevia();
  $('btn-aplicar-previa').disabled=!previa;
  $('referencia').textContent=`${referencia.arquivo??'Recalque Potável 49'} · ${referencia.tabelasVersao??'recalque-49'} · SHA-256 ${referencia.sha256??''}`;
}

export function obterEstudo() {
  return clone(estudo);
}

export function receberCarga(dados) {
  estudo=clone(dados.estudo??novoEstudo());
  estudo.resultado=null;
  alterado = typeof dados.alteracoesPendentes === 'boolean'
    ? dados.alteracoesPendentes : dados.previa != null;
  previa=dados.previa?clone(dados.previa):null;
  fontes=clone(dados.fontes??[]);
  selecoes=new Map();
  for(const origem of previa?.fontes??[]) {
    const f=fontes.find(f=>f.id===origem.id&&f.carregado===true),anterior=origem.selecao;
    if(!f||anterior?.fonteId!==f.id)continue;
    const s={fonteId:f.id};
    for(const[chave,lista]of[['faseId',f.fases],['opcaoId',f.opcoes],['parametroUnidade',f.parametrosUnidade]]) {
      s[chave]=(lista??[]).some(v=>(typeof v==='string'?v:v.id??v.nome)===anterior[chave])?anterior[chave]:null;
    }
    selecoes.set(f.id,s);
  }
  tema(dados.preferencias?.IsDarkTheme??escuro);
  $('versao').textContent=dados.versao??'';
  mensagem();
  render();
  renderContentores();
  invalidar(false);
}

export function aplicarPreviaAtual(substituir=false) {
  if(!previa)return false;
  try {
    estudo=aplicarPrevia(estudo,previa,substituir);
    previa=null;
    mensagem('Prévia aplicada. Revise os valores adotados e confirme cada linha antes de consolidar.');
    render();
    invalidar();
    return true;
  }catch(e) {
    mensagem(e.message);
    return false;
  }
}

export function consolidar() {
  try {
    estudo=consolidarAmbientes(estudo);
    mensagem('Dados revisados consolidados. Confira parcelas e unidades de resíduos.');
    render();
    invalidar();
    return true;
  }catch(e) {
    mensagem(e.message);
    return false;
  }
}

function renderContentores(resultado) {
  const host=$('contentores-adotados');
  host.replaceChildren();
  host.append(el('h3','Contentores · sugestão e adoção manual'));
  if(!resultado?.residuos?.fluxos?.length) {
    host.append(el('p','Calcule o estudo para conferir alternativas e escolher contentores por fração.','ajuda'));
    return;
  }
  estudo.residuos.adotados??= {
  };
  for(const f of resultado.residuos.fluxos) {
    const chave=`${f.grupo}:${f.fracao}`,adotado=estudo.residuos.adotados[chave];
    const grupo=el('div',undefined,'fonte');
    grupo.append(el('strong',`${{residencial:'Residencial',comercial:'Comercial',combinado:'Combinado'}[f.grupo]??f.grupo} · ${{seco:'Recicláveis secos',rejeito:'Rejeito',organico:'Orgânicos',vidro:'Vidro'}[f.fracao]??f.fracao}`));
    const l=el('label',undefined,'confirmacao');
    l.append(check(Boolean(adotado),v=> {
      if(v)estudo.residuos.adotados[chave]= {
        tamanhoL:f.adotado?.tamanhoL??f.alternativas?.find(a=>a.tamanhoL)?.tamanhoL,quantidade:f.adotado?.quantidade??1
      };
      else delete estudo.residuos.adotados[chave];
      renderContentores(resultado);
    },`Adoção manual ${chave}`),el('span','Adotar contentor manualmente'));
    grupo.append(l);
    if(adotado) {
      const grade=el('div',undefined,'grade-campos');
      const volumes=[...new Set((f.alternativas??[]).map(a=>a.tamanhoL).filter(Number.isFinite))];
      if(Number.isFinite(adotado.tamanhoL)&&!volumes.includes(adotado.tamanhoL))volumes.push(adotado.tamanhoL);
      campo(grade,'Capacidade por contentor (L)',escolha(adotado.tamanhoL,volumes.map(v=>[v,`${v} L`]),v=>adotado.tamanhoL=Number(v),`Capacidade ${chave}`));
      numerico(grade,'Quantidade de contentores',adotado,'quantidade');
      grupo.append(grade);
    }else grupo.append(el('p','Usando sugestão do cálculo. As alternativas aparecem no resumo.','ajuda'));
    host.append(grupo);
  }
}

export function recalcular() {
  estudo.resultado=calcularEstudo(estudo);
  $('painel-resultado').innerHTML=renderizarResultado(estudo.resultado);
  renderContentores(estudo.resultado);
  mensagem(estudo.resultado.completo?'Cálculo atualizado. Confira os valores e critérios antes de emitir.':'Cálculo preliminar: resolva as pendências listadas no resumo.');
  return estudo.resultado;
}

function operacao(cmd,extras= {
}) {
  return enviar(cmd, {
    estudo:obterEstudo(),aba:'resumo',...extras
  });
}

export function prepararImpressaoRelatorio(payload) {
  const html=gerarMemorial(payload);
  limparImpressaoRelatorio();
  $('impressao-relatorio').innerHTML=html;
  document.documentElement.setAttribute('data-imprimindo','true');
  const visitar=n=> {
    if(['BUTTON','INPUT','SELECT','TEXTAREA'].includes(n.tagName)) {
      controlesImpressao.push([n,n.disabled]);
      n.disabled=true;
    }
    for(const filho of n.children??[])visitar(filho);
  };
  visitar(document.body);
  return true;
}

export function limparImpressaoRelatorio() {
  $('impressao-relatorio').replaceChildren();
  document.documentElement.removeAttribute('data-imprimindo');
  for(const[n,desabilitado]of controlesImpressao)n.disabled=desabilitado;
  controlesImpressao=[];
  return true;
}

function adicionarParcela(criterio='multifam',descricao='Nova parcela') {
  estudo.populacao.parcelas.push({
    id:`manual-${Date.now()}-${estudo.populacao.parcelas.length}`,descricao,criterio,quantidade:null,repeticoes:1,origemIds:[]
  });
  invalidar();
  renderParcelas();
}

export function iniciar() {
  if(iniciado)return;
  iniciado=true;
  render();
  renderizarCriterios($('criterios-consumo'),id=> {
    const regra=ocupacoes.find(r=>r.id===id);
    if(!regra)return;
    adicionarParcela(id,regra.label);
    mensagem(`Critério ${regra.label} adicionado à população. Preencha quantidade e repetições da nova parcela.`);
    $('populacao').scrollIntoView?.({block:'start'});
  });
  tema(escuro);
  globalThis.prepararImpressaoRelatorio=prepararImpressaoRelatorio;
  globalThis.limparImpressaoRelatorio=limparImpressaoRelatorio;
  const acoes= {
    'btn-coletar':()=> {
      if(!selecoes.size) {
        mensagem('Selecione ao menos uma origem carregada para ler os ambientes.');
        return;
      }
      for(const s of selecoes.values()) {
        const f=fontes.find(f=>f.id===s.fonteId);
        if(f?.tipo==='RVT'&&((f.fases?.length&&!s.faseId)||(f.opcoes?.length&&!s.opcaoId))) {
          mensagem(`Escolha a fase e a opção de projeto de ${f.nome} antes da leitura.`);
          return;
        }
      }
      operacao('coletar', {
        selecoes:[...selecoes.values()],aba:'origem'
      });
    }, 'btn-aplicar-previa':()=>aplicarPreviaAtual($('substituir-correcoes').checked),'btn-consolidar':consolidar,'btn-calcular':recalcular, 'btn-parcela':()=>adicionarParcela(), 'btn-aplicar-consumo':()=> {
      const r=calcularEstudo(estudo);
      if(!Number.isFinite(r.consumo.estimadoLdia)) {
        mensagem('Complete as parcelas de consumo antes de aplicar o estimado.');
        return;
      }
      estudo.consumo.adotadoLdia = Math.round(r.consumo.estimadoLdia);
      renderCampos();
      invalidar();
      mensagem('Consumo estimado aplicado ao consumo adotado.');
    }, 'btn-aplicar-populacao':()=> {
      const entrada=clone(estudo);
      entrada.residuos.populacao=null;
      const r=calcularEstudo(entrada);
      const p=estudo.populacao.adotadaResiduos??r.residuos.populacao;
      if(!Number.isFinite(p)) {
        mensagem('Informe população ou unidades residenciais válidas antes de aplicar.');
        return;
      }
      estudo.residuos.populacao=p;
      estudo.residuos.justificativaPopulacao=estudo.populacao.adotadaResiduos!==null&&estudo.populacao.adotadaResiduos!==undefined?'População adotada explicitamente pelo responsável.':'Critério residencial por unidades de 1/2/3/4 dormitórios da referência.';
      renderCampos();
      invalidar();
      mensagem('População de resíduos aplicada. Confira a justificativa e o critério.');
    }, 'btn-salvar':()=>operacao('salvar'),'btn-abrir':()=> {
      if(confirmarDescarte())operacao('abrir');
    },'btn-pdf':()=>operacao('exportarPdf', {
      memorial:'integrado'
    }),'btn-pdf-residuos':()=>operacao('exportarPdf', {
      memorial:'residuos'
    }),'btn-fechar':()=> {
      if(confirmarDescarte())enviar('fechar');
    },'btn-tema':()=> {
      tema(!escuro);
      enviar('tema', {
        escuro
      });
    },
  };
  for(const[id,fn]of Object.entries(acoes))$(id).addEventListener('click',fn);
  aoReceber('carregar',m=>receberCarga(m.dados?? {
  }));
  aoReceber('resultado',m=> {
    const d=m.dados?? {
    };
    if(d.estudo)receberCarga({
      ...d,fontes:d.fontes??fontes
    });
    if(m.ok===false||d.ok===false)mensagem(m.erro??m.mensagem??d.erro??'Não foi possível concluir a operação.');
    else if(m.mensagem)mensagem(m.mensagem);
  });
  enviar('pronto');
}
