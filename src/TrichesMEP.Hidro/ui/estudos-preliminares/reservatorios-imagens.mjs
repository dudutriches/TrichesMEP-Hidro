import { imagensTanques } from './reservatorios-assets/mapa.mjs';

export { imagensTanques };

// As fotos de catálogo podem representar uma família, e não cada capacidade individual.
export function criarFiguraTanque(marca, volume) {
  const figura = document.createElement('figure');
  figura.className = 'tanque-figura';
  const capacidade = Number(volume);
  const valida = volume !== null && volume !== '' && Number.isSafeInteger(capacidade) && capacidade > 0;
  const aviso = document.createElement('p');
  aviso.className = 'tanque-foto-ausente';
  if (!marca || !valida) {
    figura.classList.add('sem-imagem');
    aviso.textContent = 'Selecione a marca e o volume para visualizar o reservatório.';
    figura.append(aviso);
    return figura;
  }

  const descricao = `${marca} · ${capacidade.toLocaleString('pt-BR')} L`;
  const legenda = document.createElement('figcaption');
  legenda.textContent = descricao;
  const arquivo = Object.hasOwn(imagensTanques, marca) ? imagensTanques[marca][capacidade] : null;
  if (!arquivo) {
    figura.classList.add('sem-imagem');
    aviso.textContent = 'Imagem indisponível para esta marca e volume.';
    figura.append(aviso, legenda);
    return figura;
  }

  const imagem = document.createElement('img');
  imagem.setAttribute('src', new URL(`./reservatorios-assets/${arquivo}`, import.meta.url).href);
  imagem.setAttribute('alt', `Imagem da linha de catálogo ${marca}; volume selecionado: ${capacidade.toLocaleString('pt-BR')} L`);
  imagem.setAttribute('loading', 'lazy');
  imagem.setAttribute('decoding', 'async');
  imagem.className = 'tanque-foto';
  const nota = document.createElement('small');
  nota.className = 'tanque-foto-nota';
  nota.textContent = 'Imagem da linha de catálogo. O formato pode variar conforme o volume.';
  imagem.addEventListener('error', () => {
    figura.classList.add('sem-imagem');
    aviso.textContent = 'Não foi possível carregar a imagem deste reservatório.';
    figura.replaceChildren(aviso, legenda);
  }, { once: true });
  figura.append(imagem, legenda, nota);
  return figura;
}
