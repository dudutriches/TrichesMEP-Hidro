# Changelog

Este arquivo registra as mudanças relevantes do TrichesMEP Hidro. O formato segue o [Keep a Changelog 1.1.0](https://keepachangelog.com/pt-BR/1.1.0/).

## [Não lançado]

### Adicionado

- Formulários para relatar falhas e sugerir melhorias. Se os testes do Core falharem no GitHub Actions, o relatório TRX fica disponível por sete dias quando gerado.
- Análise do código da interface com ESLint e TypeScript. [Como verificar a interface](CONTRIBUTING.md#verificar-a-interface)

- Comando **Criar Inspeção Horizontal** para ligar dois tubos ortogonais com junção, joelho de 45° e acesso com tampão. O prolongamento começa em 15 cm. Quando o encaixe exige subir o ramal, a ferramenta testa a montagem e pede confirmação da altura em centímetros.
- Comando **Criar Inspeção** para encaixar o joelho de 45° na saída oblíqua da junção e tampar o prolongamento da saída reta no pé da coluna. O prolongamento inicia em 150 mm e pode ser alterado a cada montagem. Aceita os tubos em qualquer ordem, tipos de sistema diferentes e até 0,5 mm de afastamento lateral entre os eixos.
- Verificação local de compilação, testes e scripts PowerShell em `tools/verificar.ps1`.
- Suporte a conectar, alinhar e medir mangueiras Haenke nas Ferramentas MEP.
- Instrumento de regressão para comparar resultados do Core entre duas revisões sem abrir o Revit. [Roteiro de regressão](tests/regressao/README.md)

### Alterado

- A imagem de Resíduos sólidos passou para WebP. O arquivo distribuído ficou 1.059.283 bytes menor e manteve a transparência.
- O One Click Modelling registra a primeira falha da dica visual por execução. As janelas registram falhas de carregamento da fonte e usam a fonte do sistema.

- Novo menu **Criar Junções** ao lado de **Ferramentas MEP**, com **Criar Inspeção** e **Junção Ortogonal a 45°**.
- A Junção Ortogonal a 45° permite elevar o trecho de chegada para encaixá-lo no subcoletor, com confirmação da subida em centímetros e preservação das inclinações.
- README reorganizado com guias próprios para as Ferramentas MEP e a instalação.
- Node.js 24 definido no `.nvmrc`, em linha com o CI.

### Corrigido

- A Junção Ortogonal confere o encaixe antes de propor uma subida e preserva o topo de prumadas com até 0,5 mm de desvio lateral. Criar Inspeção mantém o novo joelho nas seleções salvas em que estava o anterior.
- No One Click Modelling, a verificação dos comprimentos mínimos do ramal da caixa considera a geometria das peças até a junção. As verificações de interferência do tê da alça e de quebra de declividade também foram ajustadas.

## [0.2.0-r96] - 2026-12-01

### Alterado

- Rótulos de campos, mensagens de validação e organização visual nas janelas WPF. A prévia 3D de bocas ganhou rolagem e as dicas da faixa foram revisadas.

## [0.2.0-r95] - 2026-12-01

### Alterado

- A janela de Estudos Preliminares abre sem percorrer os elementos dos vínculos. A leitura da origem e a listagem de parâmetros de unidade passam a ocorrer sob demanda.
- Estudos Preliminares pede confirmação ao fechar a janela com alterações pendentes e indica quando falta selecionar uma origem carregada para leitura.

## [0.2.0-r94] - 2026-12-01

### Adicionado

- Comando Recalcular declividade nas Ferramentas MEP.
- Alternativa de giro da caixa no One Click Modelling quando o planejamento precisa tentar outra orientação.

### Corrigido

- A atualização preserva manifestos `.addin` personalizados e aceita o manifesto padrão da R91 com quebras de linha CRLF.
- O instalador valida os nomes e extensões do pacote e preserva a versão ativa se a troca de `current.txt` falhar.

## [0.2.0-r91] - 2026-11-26

### Adicionado

- Traçar Ramal interativo, com prévia sob o cursor, alternativas de rota e continuação pela ponta da montagem. [Traçado interativo](docs/TRACADO-INTERATIVO.md)
- One Click Modelling com prévias de interligações sanitárias e comparação de alternativas na vista do Revit. [One Click Modelling](docs/ONE-CLICK-MODELLING.md)
- Ventilar Ramal para modelar alças de ventilação.
- Menu Ferramentas MEP com operações de conexão, alinhamento, giro, extensão e derivação de tubulações, além de exclusão de sistemas.

### Alterado

- Estudos Preliminares passou a oferecer leitura de ambientes do projeto ativo, além da arquitetura vinculada.

### Removido

- O botão Diagnóstico saiu da faixa na revisão R86, anterior ao lançamento da R91. [Registro de validação](docs/VALIDACAO.md#faixa-compacta-sem-diagnóstico-na-r86)

## Entrega inicial de desenvolvimento - 2026-11-13

### Adicionado

- Extração do TrichesMEP Hidro para um repositório próprio, com assemblies, faixa e caminhos de instalação independentes. [Origem e separação](docs/ORIGEM.md)
- Estudos Preliminares com cálculos de população, consumo de água, reservação e resíduos, leitura revisável de arquitetura vinculada e memoriais em PDF.
- Diagnóstico de redes com leitura das redes conectadas aos tubos selecionados e geração de relatório.
- Protótipo de Traçar Ramal reto e a 45°, mantido em uma branch própria na entrega inicial. [Entrega da separação](docs/ENTREGA.md)

[Não lançado]: https://github.com/dudutriches/TrichesMEP-Hidro/compare/v0.2.0-r96...main
[0.2.0-r96]: https://github.com/dudutriches/TrichesMEP-Hidro/releases/tag/v0.2.0-r96
[0.2.0-r95]: https://github.com/dudutriches/TrichesMEP-Hidro/releases/tag/v0.2.0-r95
[0.2.0-r94]: https://github.com/dudutriches/TrichesMEP-Hidro/releases/tag/v0.2.0-r94
[0.2.0-r91]: https://github.com/dudutriches/TrichesMEP-Hidro/releases/tag/v0.2.0-r91
