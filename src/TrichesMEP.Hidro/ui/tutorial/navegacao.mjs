// Os números também identificam os arquivos, os links internos e o histórico de leitura.
export const capitulos = [
  { n: 1, grupo: 'Começar', titulo: 'Visão geral', subtitulo: 'Escolha uma ferramenta para começar' },
  { n: 2, grupo: 'Estudos Preliminares', titulo: 'Ler e revisar ambientes', subtitulo: 'Do projeto ou vínculo à população do estudo' },
  { n: 3, grupo: 'Estudos Preliminares', titulo: 'Calcular e emitir memoriais', subtitulo: 'Consumo, reservatórios, resíduos e entrega em PDF' },
  { n: 4, grupo: 'Analisar Shafts', titulo: 'Escolher posições no tipo', subtitulo: 'Fontes, áreas livres e descidas retas' },
  { n: 5, grupo: 'Analisar Shafts', titulo: 'Planejar e refinar desvios', subtitulo: 'Compare as transições antes de inserir as reservas' },
  { n: 6, grupo: 'Traçar Ramal', titulo: 'Iniciar um ramal', subtitulo: 'Ponta livre, derivação, diâmetro e inclinação' },
  { n: 7, grupo: 'Traçar Ramal', titulo: 'Traçar e desfazer trechos', subtitulo: 'Controle a prévia pelo cursor e pelo teclado' },
  { n: 8, grupo: 'Traçar Ramal', titulo: 'Ligar à ponta, à principal ou à prumada', subtitulo: 'Destino, sentido do escoamento e transição de DN' },
  { n: 9, grupo: 'One Click Modelling', titulo: 'Selecionar aparelhos e destinos', subtitulo: 'Prepare os ramais das redes sanitárias' },
  { n: 10, grupo: 'One Click Modelling', titulo: 'Comparar e montar alternativas', subtitulo: 'Confira as conexões na montagem temporária' },
  { n: 11, grupo: 'Ventilação', titulo: 'Ventilar e conectar à prumada', subtitulo: 'Da tomada de ventilação à ligação na coluna' },
  { n: 12, grupo: 'Ferramentas MEP', titulo: 'Conectar e desconectar', subtitulo: 'Ligações individuais, cadeias e sistemas' },
  { n: 13, grupo: 'Ferramentas MEP', titulo: 'Inserir tês e ajustar ramais', subtitulo: 'Escolha entre ligar, alinhar e aparar' },
  { n: 14, grupo: 'Ferramentas MEP', titulo: 'Ajustar declividade e posição', subtitulo: 'Queda, alinhamento em 3D e extensão de tubo' },
  { n: 15, grupo: 'Ferramentas MEP', titulo: 'Girar conexões e criar cotovelos', subtitulo: 'Escolha o eixo, o sentido e a saída' },
  { n: 16, grupo: 'Criar Junções', titulo: 'Criar inspeções e junções', subtitulo: 'Inspeções verticais, horizontais e junção ortogonal a 45°' },
  { n: 17, grupo: 'Ajuda', titulo: 'Solução de problemas', subtitulo: 'O que conferir quando a ferramenta não avança' },
];

export const grupos = [...new Set(capitulos.map(c => c.grupo))];

/** @param {number} n */
export function numero(n) {
  const grupo = capitulos[n - 1].grupo;
  return (grupos.indexOf(grupo) + 1) + '.' + (n - capitulos.findIndex(c => c.grupo === grupo));
}

const ultimo = 'hidro.tutorial.ultimo';
const lido = 'hidro.tutorial.lido.';

/** @param {Storage} perfil */
export function retomar(perfil) {
  const salvo = Number(perfil.getItem(ultimo));
  return {
    atual: capitulos.some(c => c.n === salvo) ? salvo : 1,
    visitados: new Set(capitulos.filter(c => perfil.getItem(lido + c.n) === '1').map(c => c.n)),
  };
}

// Uma marca por capítulo preserva a leitura em duas instâncias do Revit abertas ao mesmo tempo.
/** @param {Storage} perfil @param {number} n @param {boolean} abertura */
export function registrar(perfil, n, abertura) {
  perfil.setItem(lido + n, '1');
  if (!abertura) perfil.setItem(ultimo, String(n));
}

/** @param {KeyboardEvent} evento */
export function direcao(evento) {
  if (evento.altKey || evento.ctrlKey || evento.metaKey || evento.shiftKey) return 0;
  if (evento.key === 'ArrowLeft') return -1;
  if (evento.key === 'ArrowRight') return 1;
  return 0;
}

/** @param {unknown} texto */
export function normalizarBusca(texto) {
  return String(texto).normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase().trim().replace(/\s+/g, ' ');
}

/** @param {string} consulta @param {ReadonlyMap<number, string>} [textosPorCapitulo] */
export function filtrarCapitulos(consulta, textosPorCapitulo) {
  const busca = normalizarBusca(consulta);
  if (!busca) return null;
  const termos = busca.split(' ');
  return capitulos.filter(({ n, grupo, titulo, subtitulo }) => {
    const texto = normalizarBusca([numero(n), grupo, titulo, subtitulo, textosPorCapitulo?.get(n) ?? ''].join(' '));
    return termos.every(termo => texto.includes(termo));
  }).map(c => c.n);
}

/** @param {KeyboardEvent} evento @param {boolean} emCampoEditavel */
export function atalhoBusca(evento, emCampoEditavel) {
  if (evento.altKey || evento.shiftKey) return false;
  if (evento.ctrlKey || evento.metaKey) return evento.key?.toLowerCase() === 'f';
  return !emCampoEditavel && evento.key === '/';
}
