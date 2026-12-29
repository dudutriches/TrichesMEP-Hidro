// @ts-check
// Tabelas e dimensões da referência congelada; não certificam vigência normativa.
export const referencia = Object.freeze({ arquivo:'recalque-potavel_49.html', sha256:'FA254900C768E06D7499E555F09B2BAA9099F22BF726DF0206A97B0BA5297BA1', tabelasVersao:'recalque-49' });

/**
 * @typedef {object} Criterio
 * @property {string} label
 * @property {number | null} perCap
 * @property {number | null} perBed
 * @property {string} capUnit
 * @property {string} popLabel
 * @property {string} baseLabel
 * @property {string} popTermo
 * @property {string | null} fonte
 * @property {boolean} [dorm]
 * @property {boolean} [foraDaPopulacao] O que o critério conta não é pessoa: consome água e não soma na população.
 * @property {string} [nota]
 * @typedef {Readonly<Criterio & { id: string }>} Ocupacao
 */

/** @type {Record<string, Criterio>} */
const TIPO_EDIF={
  multifam:   {label:'Residência multifamiliar', perCap:200, perBed:2, capUnit:'L/hab·dia', popLabel:'Pessoas / dormitório', baseLabel:'dormitórios', popTermo:'habitantes', fonte:'OT 04 · Vigilância Sanitária', dorm:true},
  unifam:     {label:'Residência unifamiliar', perCap:200, perBed:2, capUnit:'L/hab·dia', popLabel:'Pessoas / dormitório', baseLabel:'dormitórios', popTermo:'habitantes', fonte:'OT 04 · Vigilância Sanitária', dorm:true},
  coletiva:   {label:'Residência coletiva', perCap:300, perBed:4, capUnit:'L/hab·dia', popLabel:'Pessoas / dormitório', baseLabel:'dormitórios', popTermo:'habitantes', fonte:'OT 04 · Vigilância Sanitária', dorm:true},
  transit:    {label:'Residência transitória', perCap:120, perBed:2, capUnit:'L/hóspede·dia', popLabel:'Hóspedes / dormitório', baseLabel:'dormitórios', popTermo:'hóspedes', fonte:'OT 04 · Vigilância Sanitária', dorm:true},
  reuniaoSent:{label:'Locais de reunião · sentada', perCap:5, perBed:1, capUnit:'L/hab·dia', popLabel:'Pessoas / m²', baseLabel:'m² de área', popTermo:'habitantes', fonte:'OT 04 · Vigilância Sanitária', nota:'1 pessoa por m² (área sentada).'},
  reuniaoPe:  {label:'Locais de reunião · em pé', perCap:5, perBed:2, capUnit:'L/hab·dia', popLabel:'Pessoas / m²', baseLabel:'m² de área', popTermo:'habitantes', fonte:'OT 04 · Vigilância Sanitária', nota:'1 pessoa por 0,5 m² (área em pé).'},
  saudeInter: {label:'Estab. de saúde com internação', perCap:120, perBed:1, capUnit:'L/leito·dia', popLabel:'Leitos / unidade', baseLabel:'leitos', popTermo:'leitos', fonte:'OT 04 · Vigilância Sanitária', nota:'Acrescentar 50 L/dia por funcionário (somar à parte).'},
  saudeSemInter:{label:'Estab. de saúde sem internação', perCap:10, perBed:1, capUnit:'L/paciente·dia', popLabel:'Pacientes / unidade', baseLabel:'pacientes', popTermo:'pacientes', fonte:'OT 04 · Vigilância Sanitária', nota:'Acrescentar 50 L/dia por funcionário (somar à parte).'},
  educacional:{label:'Estab. educacional · por período', perCap:25, perBed:1, capUnit:'L/pessoa·período', popLabel:'Pessoas / período', baseLabel:'pessoas·período', popTermo:'pessoas', fonte:'OT 04 · Vigilância Sanitária', nota:'Até 3 períodos; população conforme regulamentação do órgão de educação.'},
  comercial:  {label:'Edificação comercial', perCap:50, perBed:0.1333, capUnit:'L/hab·dia', popLabel:'Pessoas / m²', baseLabel:'m² de área', popTermo:'habitantes', fonte:'OT 04 · Vigilância Sanitária', nota:'1 pessoa por 7,5 m².'},
  alimentacao:{label:'Serviços de alimentação', perCap:25, perBed:1, capUnit:'L/refeição', popLabel:'Refeições / unidade', baseLabel:'refeições', popTermo:'refeições', fonte:'OT 04 · Vigilância Sanitária', foraDaPopulacao:true},
  lavacao:    {label:'Lavação de veículos', perCap:150, perBed:1, capUnit:'L/veículo·dia', popLabel:'Veículos / unidade', baseLabel:'veículos', popTermo:'veículos', fonte:'OT 04 · Vigilância Sanitária', foraDaPopulacao:true},
  automotivo: {label:'Serviços automotivos', perCap:50, perBed:0.1, capUnit:'L/hab·dia', popLabel:'Pessoas / m²', baseLabel:'m² de área', popTermo:'habitantes', fonte:'OT 04 · Vigilância Sanitária', nota:'1 pessoa por 10 m². Lavagem de veículo, se houver, soma à parte.'},
  estacionamento:{label:'Estacionamentos e garagens', perCap:5, perBed:1, capUnit:'L/veículo·dia', popLabel:'Veículos / unidade', baseLabel:'veículos', popTermo:'veículos', fonte:'OT 04 · Vigilância Sanitária', foraDaPopulacao:true},
  mercado:    {label:'Mercados/Supermercados/Atacadistas', perCap:5, perBed:0.5, capUnit:'L/ocupante·dia', popLabel:'Ocupantes / m²', baseLabel:'m² de área', popTermo:'ocupantes', fonte:'OT 04 · Vigilância Sanitária', nota:'1 ocupante temporário por 2 m²; acrescentar 50 L/dia por funcionário (somar à parte).'},
  deposito:   {label:'Depósitos/Similares', perCap:50, perBed:0.02, capUnit:'L/hab·dia', popLabel:'Pessoas / m²', baseLabel:'m² de área', popTermo:'pessoas', fonte:'OT 04 · Vigilância Sanitária', nota:'1 pessoa por 50 m².'},
  petSaude:   {label:'Saúde/hospedagem de pequenos animais', perCap:25, perBed:1, capUnit:'L/animal·dia', popLabel:'Animais / unidade', baseLabel:'animais', popTermo:'animais', fonte:'OT 04 · Vigilância Sanitária', foraDaPopulacao:true},
  cavalarica: {label:'Cavalariças', perCap:100, perBed:1, capUnit:'L/cavalo·dia', popLabel:'Cavalos / unidade', baseLabel:'cavalos', popTermo:'cavalos', fonte:'OT 04 · Vigilância Sanitária', foraDaPopulacao:true},
  lavanderia: {label:'Serviços de lavanderia', perCap:30, perBed:1, capUnit:'L/kg de roupa', popLabel:'kg / unidade', baseLabel:'kg de roupa', popTermo:'kg de roupa', fonte:'OT 04 · Vigilância Sanitária', foraDaPopulacao:true},
  cozinhaSaude:{label:'Cozinha de estab. de saúde', perCap:25, perBed:1, capUnit:'L/refeição', popLabel:'Refeições / unidade', baseLabel:'refeições', popTermo:'refeições', fonte:'OT 04 · Vigilância Sanitária', foraDaPopulacao:true},
  areasAdmin: {label:'Áreas administrativas / não específicas', perCap:50, perBed:0.1333, capUnit:'L/hab·dia', popLabel:'Pessoas / m²', baseLabel:'m² de área', popTermo:'habitantes', fonte:'OT 04 · Vigilância Sanitária', nota:'1 pessoa por 7,5 m².'},
  casanBaln:  {label:'Residencial · Região Balneária', perCap:250, perBed:2, capUnit:'L/hab·dia', popLabel:'Pessoas / dormitório', baseLabel:'dormitórios', popTermo:'habitantes', fonte:'CASAN · Anexo 2', dorm:true},
  casanDemais:{label:'Residencial · Demais localidades', perCap:200, perBed:2, capUnit:'L/hab·dia', popLabel:'Pessoas / dormitório', baseLabel:'dormitórios', popTermo:'habitantes', fonte:'CASAN · Anexo 2', dorm:true},
  casanAeroporto:{label:'Aeroporto', perCap:15, perBed:1, capUnit:'L/passageiro·dia', popLabel:'Passageiros / unidade', baseLabel:'passageiros', popTermo:'passageiros', fonte:'CASAN · Anexo 2'},
  casanBanheiro:{label:'Banheiro público', perCap:25, perBed:1, capUnit:'L/usuário·dia', popLabel:'Usuários / unidade', baseLabel:'usuários', popTermo:'usuários', fonte:'CASAN · Anexo 2'},
  casanBar:   {label:'Bar', perCap:15, perBed:1, capUnit:'L/freguês·dia', popLabel:'Fregueses / unidade', baseLabel:'fregueses', popTermo:'fregueses', fonte:'CASAN · Anexo 2'},
  casanColegioInterno:{label:'Colégio interno / orfanato', perCap:180, perBed:1, capUnit:'L/residente·dia', popLabel:'Estudantes / unidade', baseLabel:'estudantes/residentes', popTermo:'residentes', fonte:'CASAN · Anexo 2'},
  casanEscola:{label:'Escola', perCap:80, perBed:1, capUnit:'L/estudante·dia', popLabel:'Estudantes / unidade', baseLabel:'estudantes', popTermo:'estudantes', fonte:'CASAN · Anexo 2'},
  casanEscritorio:{label:'Escritório', perCap:50, perBed:1, capUnit:'L/empregado·dia', popLabel:'Empregados / unidade', baseLabel:'empregados', popTermo:'empregados', fonte:'CASAN · Anexo 2', nota:'1 empregado por 6 m² de área de sala.'},
  casanHospEmp:{label:'Hospital/clínica/consultório · empregado', perCap:50, perBed:1, capUnit:'L/empregado·dia', popLabel:'Empregados / unidade', baseLabel:'empregados', popTermo:'empregados', fonte:'CASAN · Anexo 2'},
  casanHospResid:{label:'Hospital/clínica/repouso · residente', perCap:400, perBed:1, capUnit:'L/residente·dia', popLabel:'Residentes / unidade', baseLabel:'residentes', popTermo:'residentes', fonte:'CASAN · Anexo 2'},
  casanHotelHosp:{label:'Hotel · hóspede', perCap:200, perBed:1, capUnit:'L/hóspede·dia', popLabel:'Hóspedes / unidade', baseLabel:'hóspedes', popTermo:'hóspedes', fonte:'CASAN · Anexo 2'},
  casanHotelEmp:{label:'Hotel · empregado', perCap:50, perBed:1, capUnit:'L/empregado·dia', popLabel:'Empregados / unidade', baseLabel:'empregados', popTermo:'empregados', fonte:'CASAN · Anexo 2'},
  casanIndustria:{label:'Indústria', perCap:100, perBed:1, capUnit:'L/empregado·dia', popLabel:'Empregados / unidade', baseLabel:'empregados', popTermo:'empregados', fonte:'CASAN · Anexo 2', nota:'Acrescentar o consumo do processo industrial.'},
  casanLavanderia:{label:'Lavanderia', perCap:3000, perBed:1, capUnit:'L/máquina·dia', popLabel:'Máquinas / unidade', baseLabel:'máquinas', popTermo:'máquinas', fonte:'CASAN · Anexo 2', foraDaPopulacao:true},
  casanLojas: {label:'Lojas', perCap:60, perBed:1, capUnit:'L/empregado·dia', popLabel:'Empregados / unidade', baseLabel:'empregados', popTermo:'empregados', fonte:'CASAN · Anexo 2', nota:'1 empregado por 6 m² de área de sala.'},
  casanRestaurante:{label:'Restaurante', perCap:40, perBed:1, capUnit:'L/refeição', popLabel:'Refeições / unidade', baseLabel:'refeições', popTermo:'refeições', fonte:'CASAN · Anexo 2', foraDaPopulacao:true},
  custom:     {label:'Personalizado', perCap:null, perBed:null, capUnit:'L/hab·dia', popLabel:'Pessoas / dormitório', baseLabel:'dormitórios', popTermo:'habitantes', fonte:null, dorm:true}
};

const TANKS={
  'Fortlev':[500,1000,1500,2000,3000,5000,7500,10000,15000,20000,30000],
  'Acqualimp':[500,1000,1500,1750,2500,3000,5000,7500,10000,15000,20000],
  // união do catálogo atual do site (com dimensões e foto) com os volumes que já estavam
  // cadastrados no app — nenhuma configuração calibrada deixa de ser oferecida.
  'Bakof Tec':[500,750,1000,1250,1500,1950,2000,2200,2500,3000,5000,7000,7500,10000,12000,15000,16000,20000,25000,30000]
};

const FORTLEV_DIM={
  500:  {a:0.66, db:1.02, dt:1.17, linha:'tanque'},
  1000: {a:0.80, db:1.29, dt:1.47, linha:'tanque'},
  1500: {a:1.05, db:1.43, dt:1.77, linha:'caixa'},
  2000: {a:1.13, db:1.68, linha:'tanque'},
  3000: {a:1.29, db:1.90, linha:'tanque'},
  5000: {a:1.51, db:2.25, linha:'tanque'},
  7500: {a:2.37, db:2.26, dt:2.81, linha:'caixa'},
  10000:{a:1.93, db:2.78, linha:'tanque'},
  15000:{a:2.20, db:3.20, linha:'tanque'},
  20000:{a:2.83, db:3.17, linha:'tanque'},
  30000:{a:3.27, db:3.65, linha:'tanque'}   // variante alta: 4,22 m × Ø 3,20 m
};

const ACQUA_DIM={
  500:  {a:0.72, db:1.09, linha:'caixa'},
  1000: {a:0.86, db:1.38, linha:'caixa'},
  1500: {a:1.22, db:1.36, linha:'caixa'},
  1750: {a:1.40, db:1.36, linha:'caixa'},
  2500: {a:1.56, db:1.58, linha:'caixa'},
  3000: {a:1.26, db:1.89, linha:'tanque', obs:'sem reforço na cúpula e alças de içamento'},
  5000: {a:1.38, db:2.43, linha:'tanque'},
  7500: {a:2.19, db:2.22, linha:'tanque'},
  10000:{a:1.91, db:2.80, linha:'tanque'},
  15000:{a:2.19, db:3.19, linha:'tanque'},
  20000:{a:2.82, db:3.22, linha:'tanque'}
};

const BAKOF_DIM={
  500:  {a:0.77, db:0.91, dt:1.18, linha:'caixa', mat:'polietileno'},
  750:  {a:0.87, db:1.03, dt:1.37, linha:'caixa', mat:'polietileno'},
  1000: {a:1.02, db:1.14, dt:1.44, linha:'caixa', mat:'polietileno'},
  1500: {a:1.10, db:1.47, dt:1.78, linha:'caixa', mat:'polietileno'},
  2000: {a:1.22, db:1.47, dt:1.84, linha:'caixa', mat:'polietileno'},
  3000: {a:1.42, db:1.70, dt:2.19, linha:'caixa', mat:'polietileno'},
  5000: {a:2.05, db:1.87, dt:2.37, linha:'caixa', mat:'polietileno'},
  7000: {a:2.05, db:2.09, dt:2.48, linha:'caixa', mat:'fibra de vidro'},
  7500: {a:2.16, db:2.30, dt:2.73, linha:'caixa', mat:'polietileno'},
  10000:{a:2.48, db:2.44, dt:2.83, linha:'caixa', mat:'polietileno', obs:'há variante alta de 3,10 m × Ø 2,60 m'},
  12000:{a:2.43, db:2.50, dt:3.04, linha:'caixa', mat:'fibra de vidro'},
  15000:{a:2.93, db:2.53, dt:3.06, linha:'caixa', mat:'fibra de vidro'},
  20000:{a:3.65, db:2.50, dt:3.20, linha:'caixa', mat:'fibra de vidro'},
  25000:{a:4.40, db:2.50, dt:3.20, linha:'caixa', mat:'fibra de vidro'},
  30000:{a:5.26, db:2.43, dt:3.20, linha:'caixa', mat:'fibra de vidro'}
};

const SLIM_DIM={ 600:{a:1.20, l:1.30, p:0.60, linha:'slim'} };

const CIST_FTL_DIM={ 3000:{a:1.29, db:1.90, boca:0.60, linha:'cisterna'},
                     5000:{a:1.51, db:2.25, boca:0.60, linha:'cisterna'} };

const CIST_FTL_EST_DIM={ 5000:{a:1.35, l:3.23, p:3.23, boca:0.60, linha:'cisterna'} };

const CIST_ACQ_DIM={ 3000:{a:1.85, db:1.56, linha:'cisterna'},
                     5000:{a:1.85, db:2.22, linha:'cisterna'},
                     10000:{a:3.17, db:2.22, linha:'cisterna'} };

const CIST_BKF_V_DIM={ 2000:{a:1.12, db:1.49, dt:1.79, linha:'cisterna'}, 3000:{a:1.14, db:1.88, dt:2.17, linha:'cisterna'},
  5000:{a:1.75, db:1.90, dt:2.25, linha:'cisterna'}, 7000:{a:2.05, db:2.09, dt:2.48, linha:'cisterna'},
  7500:{a:2.17, db:2.09, dt:2.48, linha:'cisterna'}, 10000:{a:2.72, db:2.09, dt:2.54, linha:'cisterna'},
  12000:{a:2.43, db:2.50, dt:3.04, linha:'cisterna'}, 15000:{a:2.93, db:2.53, dt:3.06, linha:'cisterna'},
  20000:{a:3.65, db:2.53, dt:3.20, linha:'cisterna'}, 25000:{a:4.40, db:2.49, dt:3.20, linha:'cisterna'} };

const CIST_BKF_H_DIM={ 2500:{a:2.00, dh:1.70, c:1.70, linha:'cisterna'}, 5000:{a:2.00, dh:1.70, c:2.80, linha:'cisterna'},
  7500:{a:2.00, dh:1.70, c:4.10, linha:'cisterna'}, 10000:{a:2.00, dh:1.70, c:5.20, linha:'cisterna'},
  15000:{a:2.65, dh:2.50, c:3.85, linha:'cisterna'}, 20000:{a:2.65, dh:2.50, c:4.85, linha:'cisterna'},
  25000:{a:2.65, dh:2.50, c:5.85, linha:'cisterna'}, 30000:{a:3.15, dh:3.00, c:5.15, linha:'cisterna'},
  35000:{a:3.15, dh:3.00, c:5.85, linha:'cisterna'}, 40000:{a:3.15, dh:3.00, c:6.55, linha:'cisterna'},
  45000:{a:3.15, dh:3.00, c:7.25, linha:'cisterna'}, 50000:{a:3.15, dh:3.00, c:7.80, linha:'cisterna'} };

const RZ_TAB2=[
  {t:'Escritórios administrativos',cl:'Normal',n:0.3,K1:0.7,K2:0.28,K3:0.02},
  {t:'Lojas em geral',cl:'Alta',n:0.7,K1:0.7,K2:0.3,K3:0.02},
  {t:'Bares, restaurantes, lanchonetes',cl:'Muito alta',n:1.0,K1:0.4,K2:0.1,K3:0.5},
  {t:'Colégios e escolas',cl:'Normal',n:0.3,K1:0.4,K2:0.45,K3:0.15},
  {t:'Creches, maternais, jardins',cl:'Alta',n:0.7,K1:0.3,K2:0.56,K3:0.14},
  {t:'Consultórios, ambulatórios, enfermarias',cl:'Normal',n:0.3,K1:0.6,K2:0.38,K3:0.02},
  {t:'Farmácias',cl:'Alta',n:0.7,K1:0.2,K2:0.76,K3:0.04},
  {t:'Garagens e estacionamentos',cl:'Baixa',n:0.1,K1:0.5,K2:0.49,K3:0.01},
  {t:'Auditórios',cl:'Baixa',n:0.10,K1:0.5,K2:0.49,K3:0.01},
  {t:'Apart-hotéis',cl:'Alta',n:0.7,special:true},
  {t:'Hotéis e pensões',cl:'Muito alta',n:1.0,special:true},
  {t:'Asilos e Casas de Repouso',cl:'Normal',n:0.3,special:true},
  {t:'Hospitais e Maternidades',cl:'Muito alta',n:1.0,special:true}
];


/** @type {readonly Ocupacao[]} */
export const ocupacoes = Object.freeze(Object.entries(TIPO_EDIF).map(([id, valor]) => Object.freeze({id, ...valor})));
/** Critério cujos coeficientes são informados pelo responsável. */
export const CRITERIO_PERSONALIZADO = 'custom';
/** Critério de quem classifica um dormitório, ou cria uma parcela, sem escolher outro. */
export const CRITERIO_RESIDENCIAL = 'multifam';
export const catalogoTanques = Object.freeze(Object.fromEntries(Object.entries(TANKS).map(([marca, valores]) => [marca, Object.freeze(valores)])));
/** Marca de quem adota um tanque fora do catálogo: o volume é digitado e não é conferido. */
export const MARCA_PERSONALIZADA = 'Personalizado';
/**
 * @typedef {{ a: number, linha: string, db?: number, dt?: number, dh?: number, c?: number,
 *   l?: number, p?: number, boca?: number, mat?: string, obs?: string }} DimensoesTanque
 * Nem todo volume do catálogo tem dimensões: o tipo obriga quem lê a conferir.
 * @type {Readonly<Record<string, Partial<Record<number, DimensoesTanque>>>>}
 */
export const dimensoesTanques = Object.freeze({
 'Fortlev': FORTLEV_DIM, 'Acqualimp': ACQUA_DIM, 'Bakof Tec': BAKOF_DIM,
 'Fortlev · Tanque Slim': SLIM_DIM, 'Fortlev · Cisterna': CIST_FTL_DIM,
 'Fortlev · Cisterna Estrutural': CIST_FTL_EST_DIM, 'Acqualimp · Cisterna': CIST_ACQ_DIM,
 'Bakof Tec · Cisterna vertical': CIST_BKF_V_DIM, 'Bakof Tec · Cisterna horizontal': CIST_BKF_H_DIM,
});
// O id de cada tipo é a posição na tabela e fica gravado nos estudos (`residuos.comercial.tipo`): não reordenar.
export const tiposComerciais = Object.freeze(RZ_TAB2.map((v,id) => Object.freeze({id,label:v.t,classe:v.cl,n:v.n,K1:v.K1,K2:v.K2,K3:v.K3,special:!!v.special})));
// Litros por pessoa conforme as coletas por semana de cada fração; as chaves são as frequências admitidas.
/** @type {Readonly<Record<'seco' | 'rejeito' | 'organico', Record<number, number>>>} */
export const indicadoresResiduos = Object.freeze({ seco:{1:13,2:6.5,3:4.3,6:2.2}, rejeito:{2:8.7,3:5.8,6:2.9}, organico:{2:1.9} });
// O vidro não depende de frequência: o responsável adota um dos dois indicadores, em L/pessoa.
export const indicadoresVidro = Object.freeze([4, 2]);
/** @type {Readonly<Record<number, number>>} */
export const fatoresComerciais = Object.freeze({1:6,2:3,3:2,6:1});
/**
 * @typedef {{ larguraCm: number, profundidadeCm: number, alturaCm: number }} DimensoesContentor
 * @type {Readonly<Record<number, DimensoesContentor>>}
 */
export const contentores = Object.freeze({120:{larguraCm:48,profundidadeCm:55,alturaCm:93},240:{larguraCm:58,profundidadeCm:76,alturaCm:110},660:{larguraCm:127,profundidadeCm:77,alturaCm:119},1000:{larguraCm:140,profundidadeCm:106,alturaCm:127}});
/**
 * Uma unidade residencial conta uma pessoa a mais que os seus dormitórios.
 * @param {number} dormitorios
 */
export const pessoasPorUnidade = dormitorios => dormitorios + 1;
// Depósito de resíduos: acima de `volumeComRecuoL` de dimensionamento pede recuo para o caminhão; o arranjo não passa
// de `profundidadeMaximaCm` e guarda as folgas entre contentores e entre fileiras.
export const criteriosDoDeposito = Object.freeze({ volumeComRecuoL: 2400, profundidadeMaximaCm: 500, manobraMinimaCm: 75,
  larguraMinimaCm: 180, folgaLateralCm: 10, folgaEntreFileirasCm: 15 });
