// @ts-check
// Seções Consumo diário e Reservatórios.
import { formatarNumero } from '../comum/numeros.mjs';
import { catalogoTanques, MARCA_PERSONALIZADA } from './catalogo.mjs';
import { modoEscolhido, GRUPOS_DA_CONFIGURACAO, ehObjeto } from './documento.mjs';
import { nomeDoReservatorio, botaoAdicionarTanque, USANDO_SUGESTAO } from './rotulos.mjs';
import { criarFiguraTanque } from './reservatorios-imagens.mjs';
import * as loja from './loja.mjs';
import { $, el, campo, seletor, botao } from './dom.mjs';
import { numerico, escolhido } from './campos.mjs';

/** @import { Opcao } from './dom.mjs' */
/** @import { Consumo, Reservatorios } from './documento.mjs' */

const { estado } = loja;
/** @type {[keyof Consumo['complementos'], string][]} */
const COMPLEMENTOS = [['areasComunsM2', 'Áreas comuns manuais (m²)'], ['lojasM2', 'Lojas complementares manuais (m²)'],
  ['lojasDivisor', 'Área por pessoa nas lojas (m²/pessoa)'], ['zeladores', 'Zeladoria (pessoas)'],
  ['zeladoriaLdiaPorPessoa', 'Consumo zeladoria (L/pessoa·dia, opcional)'], ['lavanderiaMaquinas', 'Lavanderia (máquinas)'],
  ['lavanderiaLmaquina', 'Lavanderia (L/máquina·dia)']];
/** @type {[keyof Reservatorios, string][]} */
const RESERVA = [['dias', 'Autonomia (dias)'], ['inferiorPercentual', 'Parcela inferior (%)'], ['rtiL', 'RTI informada (L)']];
/** @type {[Reservatorios['configuracao'], string][]} */
const CONFIGURACOES = [['dividido', 'Inferior + superior'], ['unico', 'Reservatório único']];
// A tela oferece as marcas do catálogo e o tanque personalizado; as cisternas da referência só entram por arquivo.
/** @type {[string, string][]} */
const MARCAS = [...Object.keys(catalogoTanques), MARCA_PERSONALIZADA].map(marca => [marca, marca]);

/** @param {loja.Painel} painel */
function desenharConsumo(painel) {
  const host = $('campos-consumo'), { estudo } = estado, guardadas = estudo.consumo.complementosModelo;
  host.replaceChildren();
  for (const [chave, nome] of COMPLEMENTOS) numerico(painel, host, nome, ['consumo', 'complementos', chave]);
  numerico(painel, host, 'Consumo adotado (L/dia)', ['consumo', 'adotadoLdia']);
  // Com a base escolhida (modelo ou manual), as áreas guardadas pela consolidação não entram mais no cálculo.
  if (!modoEscolhido(estudo))
    host.append(el('p', `Consolidados da arquitetura: áreas comuns ${formatarNumero(guardadas.areasComunsM2)} m²; lojas ${formatarNumero(guardadas.lojasM2)} m².`, 'ajuda'));
}

/** @param {loja.Painel} painel */
function desenharReserva(painel) {
  const host = $('campos-reservatorios');
  host.replaceChildren();
  for (const [chave, nome] of RESERVA) numerico(painel, host, nome, ['reservatorios', chave]);
  escolhido(painel, host, 'Configuração', ['reservatorios', 'configuracao'], CONFIGURACOES, { nome: 'Configuração dos reservatórios' });
}

const gruposDaTela = () => GRUPOS_DA_CONFIGURACAO[estado.estudo.reservatorios.configuracao === 'unico' ? 'unico' : 'dividido'];

// O título e a ajuda de cada reservatório seguem o cálculo, e só eles se refazem quando ele muda: um botão trocado entre
// apertar e soltar o mouse perderia o clique de quem acabou de editar um campo.
function desenharSituacoes() {
  for (const grupo of gruposDaTela()) {
    const host = $(`situacao-${grupo}`), adotados = estado.estudo.reservatorios.adotados[grupo], adicionar = botaoAdicionarTanque(grupo);
    // Reservatório sem volume no cálculo em dia não tem sugestão nem alternativa: a aba não as promete.
    const semVolume = estado.calculoAtual && estado.calculo?.reservatorios.grupos.some(g => g.id === grupo && g.necessarioL === 0);
    host.replaceChildren(el('h3', `${nomeDoReservatorio[grupo]} · ${adotados ? 'capacidade adotada' : semVolume ? 'sem volume a reservar' : 'sugestão do cálculo'}`));
    if (!adotados) host.append(el('p', semVolume ? `Sem tanque a sugerir: reservatório sem volume. Para adotar mesmo assim, use “${adicionar}”.`
      : `${USANDO_SUGESTAO} Para adotar, use “${adicionar}”.`, 'ajuda'));
    else if (adotados.length && !semVolume) host.append(el('p', 'Remover o último tanque devolve o reservatório à sugestão do cálculo.', 'ajuda'));
  }
}

/** @param {loja.Painel} painel */
function desenharTanques(painel) {
  const host = $('tanques');
  host.replaceChildren();
  for (const grupo of gruposDaTela()) {
    const titulo = nomeDoReservatorio[grupo], caminho = ['reservatorios', 'adotados', grupo], adotados = estado.estudo.reservatorios.adotados[grupo];
    const situacao = el('div');
    situacao.id = `situacao-${grupo}`;
    host.append(situacao);
    adotados?.forEach((tanque, indice) => {
      // Sem nenhum tanque, a escolha volta ao cálculo (null). A lista vazia só vem de estudo salvo, e ali é adoção.
      const remover = botao('Remover tanque', () => loja.editar(caminho, ({ reservatorios }) => {
        reservatorios.adotados[grupo]?.splice(indice, 1);
        if (!reservatorios.adotados[grupo]?.length) reservatorios.adotados[grupo] = null;
      }));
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
      campo(linha, 'Marca', seletor(tanque.marca, MARCAS, `Marca ${titulo}`, marca => loja.editar(item, estudo => {
        const atual = estudo.reservatorios.adotados[grupo]?.[indice];
        if (atual) {
          atual.marca = marca;
          atual.tamanhoL = null;
        }
      })));
      if (tanque.marca === MARCA_PERSONALIZADA) numerico(painel, linha, 'Volume nominal (L)', [...item, 'tamanhoL']);
      else {
        /** @type {Opcao[]} */
        const volumes = [['', 'Escolher…']];
        // A marca vem do arquivo: "constructor" ou "__proto__" não são marcas do catálogo.
        for (const volume of Object.hasOwn(catalogoTanques, tanque.marca) ? catalogoTanques[tanque.marca] : []) volumes.push([volume, `${volume} L`]);
        campo(linha, 'Volume de catálogo (L)', seletor(tanque.tamanhoL, volumes, `Volume ${titulo}`, texto => {
          // Só a foto é trocada: o seletor continua o mesmo, com o foco onde estava.
          const volume = texto ? Number(texto) : null;
          loja.gravar([...item, 'tamanhoL'], volume, painel);
          foto.replaceChildren(criarFiguraTanque(tanque.marca, volume));
        }));
      }
      numerico(painel, linha, 'Quantidade', [...item, 'quantidade']);
      numerico(painel, linha, 'Volume útil por tanque (L, opcional)', [...item, 'utilL']);
      linha.append(remover);
      const ficha = el('div', undefined, 'tanque-adotado');
      ficha.append(foto, linha);
      host.append(ficha);
    });
    const grade = el('div', undefined, 'grade-campos');
    // Sem tanque adotado (null), o cálculo sugere um; o primeiro tanque adicionado passa a ser a adoção do responsável.
    grade.append(botao(botaoAdicionarTanque(grupo), () => loja.editar(caminho, estudo => {
      (estudo.reservatorios.adotados[grupo] ??= []).push({ marca: MARCAS[0][0], tamanhoL: null, quantidade: 1 });
    })));
    host.append(grade);
  }
  desenharSituacoes();
}

export function iniciarAgua() {
  const reserva = ['estudo', 'reservatorios'];
  loja.observar([['estudo', 'consumo'], ['estudo', 'populacao', 'modo']], desenharConsumo);
  loja.observar([...RESERVA.map(([chave]) => [...reserva, chave]), [...reserva, 'configuracao']], desenharReserva);
  loja.observar([[...reserva, 'configuracao'], [...reserva, 'adotados']], desenharTanques);
  loja.observar([['calculo']], desenharSituacoes);
  $('btn-aplicar-consumo').addEventListener('click', loja.aplicarConsumoEstimado);
}
