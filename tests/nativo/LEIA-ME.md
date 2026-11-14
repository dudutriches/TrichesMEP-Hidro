# Ensaios nativos do Traçar Ramal

Harness que exercita o Traçar Ramal dentro do Revit 2023: lê o estado da sessão interativa, envia mouse e teclado reais e confere o modelo antes e depois. Não roda no CI. Depende de um Revit aberto, da Ponte (add-in local que executa DLLs de comando no Revit) e de uma cópia própria de um modelo de ensaio.

Os testes automáticos ficam em `tests\TrichesMEP.Hidro.Core.Tests`, `tests\TrichesMEP.Hidro.Loader.Tests` e `tests\ui`. Este harness cobre o que eles não alcançam: DPI, foco, cursor, famílias de conexão, Desfazer e Refazer.

## O que está aqui e o que fica fora do git

| Versionado nesta pasta | Função |
|---|---|
| `TaskCommand.Robustez.cs`, `QaCommon.cs` | Comando que a Ponte executa no Revit. Cada pedido tem um modo (`estado`, `iniciar`, `fixar`, `pedir`, `tecla`, `editar` e outros, descritos no fonte). |
| `compilar.ps1` | Compila uma revisão nova do harness e grava a DLL na pasta de execução. |
| `ponte.ps1` | Envia um pedido e guarda o recibo. Não injeta entrada. |
| `entrada.ps1` | Mouse e teclado reais (SendInput) em pixels físicos. |
| `passo.ps1`, `ligar.ps1` | Passos compostos: entrada, pedido opcional e leitura do estado. |
| `gerar-evidencia.py` | Gera o resumo `docs\testes\tracado-robustez-*.json` com nome e SHA-256 dos recibos. |
| `Local.ps1`, `local.exemplo.json` | Leitura da configuração da máquina e o modelo dela. |

Ficam fora do git, na pasta `.local\ensaios-revit` do clone principal (o `.gitignore` ignora `.local/`):

- `local.json`: configuração da máquina;
- `robustez\recibos\`: um arquivo por passo de ensaio, com inventários e caminhos locais;
- `robustez\logs\`: log do plugin nas sessões abertas pelo harness.

As DLLs compiladas, o `pedido.json` e as cópias do modelo ficam na pasta de execução, que precisa ser uma das pastas de onde a Ponte aceita executar.

## Preparar uma máquina

1. Copie `local.exemplo.json` para `.local\ensaios-revit\local.json`, no clone principal, e preencha:
   - `ponte`: pasta da Ponte, onde está o `send.ps1`;
   - `execucao`: pasta de execução do harness. Dentro dela ficam `robustez\` (DLLs, `pedido.json`, segunda cópia do modelo) e `tracado-interativo\` (cópia do modelo de ensaio);
   - `vistaId`: ID da planta de piso de ensaio na cópia do modelo;
   - `tuboDeReferencia`: ID de um tubo sanitário da cópia, usado como amostra de tipo e sistema.
2. Rode `compilar.ps1 -Revisao R1`. Os valores de `local.json` entram na DLL: ela recusa rodar em outra pasta de execução.
3. Abra no Revit 2023 a cópia do modelo e a planta de ensaio.

Numa janela comum do PowerShell a política de execução pode recusar os scripts; abra com `powershell -ExecutionPolicy Bypass`.

## Uso

```powershell
& .\ponte.ps1 -Pedido '{"modo":"estado"}' -Recibo 'nome-do-recibo'
& .\passo.ps1 -Recibo 'prefixo' -Passos 'frente; move 1500 900; clique; espera 600'
& .\compilar.ps1 -Revisao R19
python gerar-evidencia.py ..\..\docs\testes\tracado-robustez-<pacote>-<data>.json
```

- O nome do recibo aceita letras, dígitos e hífen, e não pode se repetir.
- Sem `-Processo`, a entrada vai para o único Revit aberto; com mais de um aberto, informe o PID.
- `entrada.ps1` confere, antes de cada evento, que a janela em primeiro plano é do Revit; antes de um clique, que a janela sob o cursor também é. Se não for, aborta e solta botões e teclas.
- O harness lê a versão instalada do plugin a cada pedido. Encerre a sessão do traçado antes de instalar outro pacote.

## Regras dos ensaios

- A cópia do modelo nunca é salva. Só o modo `editar` altera o modelo, e só a cópia.
- Documentos do usuário não são fechados nem alterados.
- Esc não é enviado por teclado sintético global: vai por mensagem na fila da thread do Revit (modo `tecla`).
- Os recibos trazem inventários e caminhos da máquina. Por isso ficam fora do repositório; a documentação cita só nome e SHA-256.
