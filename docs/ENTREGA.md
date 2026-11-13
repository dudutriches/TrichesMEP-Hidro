# Entrega da separação — 13/11/2026

Repositório privado: [dudutriches/TrichesMEP-Hidro](https://github.com/dudutriches/TrichesMEP-Hidro).

| Branch | Base de código verificada | Conteúdo |
|---|---|---|
| `main` | `997bc2a` | Estudos Preliminares e diagnóstico |
| `feat/tracar-ramal` | `b517911` | Base da main e protótipo Traçar Ramal |

Os commits posteriores de documentação não alteram os binários verificados. As branches e instalações do TrichesMEP original foram preservadas. O novo histórico é uma extração seletiva, com rastreabilidade em [ORIGEM.md](ORIGEM.md).

## Evidências

- Main: build sem erros/avisos, 216 testes Core, 40 Loader, 74 UI e 14 verificações do instalador aprovados.
- Ramal: build sem erros/avisos, 230 Core e 40 Loader aprovados; mesma interface preservada.
- CI do GitHub aprovado para [main](https://github.com/dudutriches/TrichesMEP-Hidro/actions/runs/43469202861) e [feat/tracar-ramal](https://github.com/dudutriches/TrichesMEP-Hidro/actions/runs/43469386466).
- Ambos os pacotes reais foram instalados numa pasta temporária; cada manifesto de 30 arquivos foi conferido por SHA-256. A atualização do ramal manteve a pasta da versão anterior.
- Independência revisada: assemblies, GUID, faixa, chave AppDomain, caminhos de instalação, preferências, logs e perfil WebView2 próprios.
- Cálculos, catálogo, estado, memorial, CSS e seis arquivos visuais preservados por SHA-256.

## Cópia local e pacotes

Checkout independente: `C:\Users\Windows\Desktop\Plugins\TrichesMEP-Hidro`, com `main` selecionada e `feat/tracar-ramal` disponível.

- Main: `artifacts\0.1.0_20261113`, assembly `0.1.0.2508`; loader em `artifacts\loader`.
- Protótipo: `artifacts\prototipo-ramal\0.1.0_20261113_r01`, assembly `0.1.0.2509`; loader próprio na mesma raiz de artefatos.

Os binários de desenvolvimento permanecem locais e não foram publicados como release. Para o protótipo, informe `-Artefatos artifacts\prototipo-ramal` ao instalador. A troca do loader requer fechar o Revit e usar `-AtualizarLoader` quando ele divergir.

**Limites:** nenhum desses pacotes foi instalado na pasta ativa do Revit. Homologação nativa da nova identidade e leitura dos ambientes do projeto ativo permanecem pendentes. Consulte [VALIDACAO.md](VALIDACAO.md).
