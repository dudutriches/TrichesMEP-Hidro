// Seções Consumo diário e Reservatórios.
import { formatarNumero } from '../comum/numeros.mjs';
import { catalogoTanques, MARCA_PERSONALIZADA } from './catalogo.mjs';
import { modoEscolhido, GRUPOS_DA_CONFIGURACAO, ehObjeto } from './documento.mjs';
import { nomeDoReservatorio } from './rotulos.mjs';
import { criarFiguraTanque } from './reservatorios-imagens.mjs';
import * as loja from './loja.mjs';
import { $, el, campo, seletor, botao } from './dom.mjs';
import { numerico, escolhido } from './campos.mjs';

const { estado } = loja;
const COMPLEMENTOS = [['areasComunsM2', 'Áreas comuns manuais (m²)'], ['lojasM2', 'Lojas complementares manuais (m²)'],
  ['lojasDivisor', 'Área por pessoa nas lojas (m²/pessoa)'], ['zeladores', 'Zeladoria (pessoas)'],
  ['zeladoriaLdiaPorPessoa', 'Consumo zeladoria (L/pessoa·dia, opcional)'], ['lavanderiaMaquinas', 'Lavanderia (máquinas)'],
  ['lavanderiaLmaquina', 'Lavanderia (L/máquina·dia)']];
const RESERVA = [['dias', 'Autonomia (dias)'], ['inferiorPercentual', 'Parcela inferior (%)'], ['rtiL', 'RTI informada (L)']];
const CONFIGURACOES = [['dividido', 'Inferior + superior'], ['unico', 'Reservatório único']];
// A tela oferece as marcas do catálogo e o tanque personalizado; as cisternas da referência só entram por arquivo.
const MARCAS = [...Object.keys(catalogoTanques), MARCA_PERSONALIZADA].map(marca => [marca, marca]);

function desenharConsumo(painel) {
  const host = $('campos-consumo'), { estudo } = estado, guardadas = estudo.consumo.complementosModelo;
  host.replaceChildren();
  for (const [chave, nome] of COMPLEMENTOS) numerico(painel, host, nome, ['consumo', 'complementos', chave]);
  numerico(painel, host, 'Consumo adotado (L/dia)', ['consumo', 'adotadoLdia']);
  // Com a base escolhida (modelo ou manual), as áreas guardadas pela consolidação não entram mais no cálculo.
  if (!modoEscolhido(estudo))
    host.append(el('p', `Consolidados da arquitetura: áreas comuns ${formatarNumero(guardadas.areasComunsM2)} m²; lojas ${formatarNumero(guardadas.lojasM2)} m².`, 'ajuda'));
}

function desenharReserva(painel) {
  const host = $('campos-reservatorios');
  host.replaceChildren();
  for (const [chave, nome] of RESERVA) numerico(painel, host, nome, ['reservatorios', chave]);
  escolhido(painel, host, 'Configuração', ['reservatorios', 'configuracao'], CONFIGURACOES, { nome: 'Configuração dos reservatórios' });
}

function desenharTanques(painel) {
  const host = $('tanques'), { configuracao } = estado.estudo.reservatorios;
  host.replaceChildren();
  for (const grupo of GRUPOS_DA_CONFIGURACAO[configuracao === 'unico' ? 'unico' : 'dividido']) {
    const titulo = nomeDoReservatorio[grupo], caminho = ['reservatorios', 'adotados', grupo];
    host.append(el('h3', `${titulo} · capacidade adotada`));
    (loja.ler(caminho) ?? []).forEach((tanque, indice) => {
      const remover = botao('Remover tanque', () => loja.editar(caminho, () => { loja.ler(caminho).splice(indice, 1); }));
      // Algo na lista que não é tanque veio do arquivo: o cálculo já o aponta como pendência; aqui ele só pode sair.
      if (!ehObjeto(tanque)) {
        const aviso = el('div', undefined, 'grade-campos');
        aviso.append(el('p', 'Este item do arquivo não descreve um tanque; remova-o.', 'aviso aviso-atencao'), remover);
        host.append(aviso);
        return;
      }
      const item = [...caminho, indice], foto = el('div'), linha = el('div', undefined, 'grade-campos');
      foto.append(criarFiguraTanque(tanque.marca, tanque.tamanhoL));
      // A marca decide como o volume é informado (lista do catálogo ou número digitado): trocá-la refaz o painel.
      campo(linha, 'Marca', seletor(tanque.marca, MARCAS, `Marca ${titulo}`, marca => loja.editar(item, () => {
        Object.assign(loja.ler(item), { marca, tamanhoL: null });
      })));
      if (tanque.marca === MARCA_PERSONALIZADA) numerico(painel, linha, 'Volume nominal (L)', [...item, 'tamanhoL']);
      else campo(linha, 'Volume de catálogo (L)', seletor(tanque.tamanhoL, [['', 'Escolher…'], ...(catalogoTanques[tanque.marca] ?? []).map(v => [v, `${v} L`])],
        `Volume ${titulo}`, texto => {
          // Só a foto é trocada: o seletor continua o mesmo, com o foco onde estava.
          const volume = texto ? Number(texto) : null;
          loja.gravar([...item, 'tamanhoL'], volume, painel);
          foto.replaceChildren(criarFiguraTanque(tanque.marca, volume));
        }));
      numerico(painel, linha, 'Quantidade', [...item, 'quantidade']);
      numerico(painel, linha, 'Volume útil por tanque (L, opcional)', [...item, 'utilL']);
      linha.append(remover);
      const ficha = el('div', undefined, 'tanque-adotado');
      ficha.append(foto, linha);
      host.append(ficha);
    });
    const grade = el('div', undefined, 'grade-campos');
    // Sem tanque adotado (null), o cálculo sugere um; o primeiro tanque adicionado passa a ser a adoção do responsável.
    grade.append(botao(`Adicionar tanque ${titulo.toLowerCase()}`, () => loja.editar(caminho, estudo => {
      (estudo.reservatorios.adotados[grupo] ??= []).push({ marca: MARCAS[0][0], tamanhoL: null, quantidade: 1 });
    })));
    host.append(grade);
  }
}

export function iniciarAgua() {
  const reserva = ['estudo', 'reservatorios'];
  loja.observar([['estudo', 'consumo'], ['estudo', 'populacao', 'modo']], desenharConsumo);
  loja.observar([...RESERVA.map(([chave]) => [...reserva, chave]), [...reserva, 'configuracao']], desenharReserva);
  loja.observar([[...reserva, 'configuracao'], [...reserva, 'adotados']], desenharTanques);
  $('btn-aplicar-consumo').addEventListener('click', loja.aplicarConsumoEstimado);
}
