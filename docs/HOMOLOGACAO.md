# Homologação no Revit

Os testes automáticos (CI e estação com o Revit, em [VALIDACAO.md](VALIDACAO.md)) não abrem o Revit. Esta matriz diz o que precisa ser visto no Revit 2023 antes de um pacote ir para uso e como registrar. Cada cenário aponta para o roteiro que já existe; nada aqui substitui esses roteiros.

## Regras

- Usar só cópias descartáveis de modelos (`tests/nativo/local.exemplo.json` descreve a pasta de execução). Nunca abrir nem salvar um projeto de produção durante o ensaio.
- Fechar a cópia **sem salvar**. Se o roteiro precisar salvar, salvar uma segunda cópia e registrar o caminho.
- Um pacote por sessão do Revit: a mesma versão de assembly com binário diferente é recusada na mesma sessão.
- Registrar o que foi visto. "Não testado" é um resultado válido; "passou" sem recibo não é.

## Níveis

| Nível | Quando | Escopo |
|---|---|---|
| Fumaça | Todo pacote, antes de entregar | F1 a F7 |
| Regressão | Pacote que muda uma área | Fumaça + os cenários R da área |
| Completo | Release pública (EXE) | Fumaça + todos os R + I1 a I3 |
| Destrutivo | Só em estação de teste, com backup da pasta `Addins` | D1 a D3 |

### Fumaça

| Id | Cenário | Esperado |
|---|---|---|
| F1 | Abrir o Revit 2023 com o pacote instalado | Aba **TrichesMEP Hidro** com os botões de `faixa.json`; o log do dia tem `Aba TrichesMEP Hidro criada` e nenhum `[ERRO] [loader]` |
| F2 | Clicar em Estudos Preliminares numa cópia e fechar a janela | Janela abre com o tema; o log tem `Executando TrichesMEP.Hidro.Comandos.EstudosPreliminares da versão <versão>`; documento sem alteração |
| F3 | Traçar Ramal: iniciar num tubo sanitário e sair com Esc | Nenhum elemento criado; contagens iguais antes e depois |
| F4 | One Click Modelling: selecionar aparelhos, ver a prévia, sair com Esc | Prévia aparece; nenhum elemento criado |
| F5 | Ferramentas MEP → Extensão num tubo da cópia, depois Desfazer | Extensão criada; Desfazer volta às contagens iniciais |
| F6 | Clicar num botão com `current.txt` apontando para uma versão inexistente (estação de teste) | Diálogo "Versão ativa não encontrada"; nenhuma exceção chega ao Revit |
| F7 | Com o Revit aberto na versão anterior, instalar o pacote (loader igual ao instalado) e clicar num botão; numa cópia com mangueira Haenke TFINOXG, mover uma ponta | O log tem `Executando <comando> da versão <nova>` e nenhum `[ERRO] [loader]`; o `Comprimento instalado` da mangueira acompanha a ponta |

### Regressão por área

| Id | Área | Roteiro existente |
|---|---|---|
| R1 | Traçar Ramal | [tests/nativo/LEIA-ME.md](../tests/nativo/LEIA-ME.md) (robustez, Desfazer/Refazer, Esc) |
| R2 | One Click Modelling | READMEs em [tests/nativo/one-click-modelling](../tests/nativo/one-click-modelling) (destinos, vista, executivos, ventilação, vigas) |
| R3 | Ferramentas MEP | [tests/nativo/ferramentas-mep/LEIA-ME.md](../tests/nativo/ferramentas-mep/LEIA-ME.md) |
| R4 | Ventilar Ramal | [tests/nativo/ventilar-ramal](../tests/nativo/ventilar-ramal) |
| R5 | Estudos Preliminares | Projeto ativo e vínculo RVT carregado e descarregado; exportar e reabrir JSON; JSON de versão anterior; memorial PDF |
| R6 | Bancada de esgoto | [tests/nativo/BANCADA-ESGOTO-A.md](../tests/nativo/BANCADA-ESGOTO-A.md) |
| R7 | Conectar Prumada | [tests/nativo/conectar-prumada](../tests/nativo/conectar-prumada) |

### Instalação

| Id | Cenário | Roteiro |
|---|---|---|
| I1 | EXE em pasta de teste: instalação limpa, repetição, atualização, colisão e manifesto personalizado | `tools/installer/testar-executavel.ps1` |
| I2 | `instalar.ps1` em pasta `-Addins` temporária com o pacote real | README, seção Instalação |
| I3 | Coexistência com o TrichesMEP original instalado: as duas abas aparecem | Abrir o Revit com os dois |

### Destrutivo

| Id | Cenário | Cuidado |
|---|---|---|
| D1 | Instalar na pasta real do Revit com `-AtualizarLoader` | Revit fechado; copiar antes `%APPDATA%\Autodesk\Revit\Addins\2023\TrichesMEP.Hidro` e `TrichesMEP.Hidro.addin` |
| D2 | Apagar sistema numa cópia | Só cópia; conferir que tubos e conexões ficam |
| D3 | Loader travado: instalar com o Revit aberto | Deve recusar sem mudar nada; conferir `current.txt` e o loader por SHA-256 |

## Registro de cada execução

Um arquivo por rodada em `docs/testes/<area>-<revisao>-<aaaammdd>.md`, como os existentes. Campos obrigatórios:

| Campo | Como obter |
|---|---|
| Commit | `git rev-parse HEAD` do checkout que gerou o pacote |
| Versão pública e pasta | Conteúdo de `current.txt` (ex.: `0.2.0_20261126_r91`) |
| Revisão do assembly | Comando abaixo |
| Estado inicial | Modelo (cópia), vista, seleção; contagem de elementos e de tubos |
| Operação | Cenário (Id) e passos executados |
| Estado final | Mesmas contagens; elementos criados ou removidos por Id |
| Documento alterado? | Sim/não, e se foi salvo (deve ser não) |
| Desfazer/Refazer | Funcionou, não funcionou ou não testado |
| Resultado | Passou, falhou ou não testado, com o trecho do log do dia |

```powershell
$raiz = "$env:APPDATA\Autodesk\Revit\Addins\2023\TrichesMEP.Hidro"
$versao = (Get-Content -LiteralPath "$raiz\current.txt").Trim()
$versao
[Reflection.AssemblyName]::GetAssemblyName("$raiz\versoes\$versao\TrichesMEP.Hidro.dll").Version.ToString()
(Get-FileHash -Algorithm SHA256 -LiteralPath "$raiz\versoes\$versao\manifesto.sha256").Hash
```

O log de cada clique fica em `%APPDATA%\TrichesMEP.Hidro\logs\aaaa-mm-dd.log` (linhas `[loader] Executando <comando> da versão <pasta>`). Recibos do harness nativo ficam em `.local\ensaios-revit` (fora do git); o arquivo de `docs/testes` cita o nome e o SHA-256 deles, sem caminhos pessoais.
