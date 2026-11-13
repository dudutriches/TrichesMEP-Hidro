# Separação do TrichesMEP Hidro

**Objetivo:** reunir Estudos Preliminares, diagnóstico de redes e Traçar Ramal em um plugin e repositório privados independentes, conforme solicitação do proprietário.

**Arquitetura:** extrair apenas os módulos hidrossanitários e a infraestrutura necessária. Preservar C#/.NET Framework 4.8, Revit 2023, WebView2 e o loader de versões. Usar assemblies e namespaces `TrichesMEP.Hidro`, `TrichesMEP.Hidro.Core` e `TrichesMEP.Hidro.Loader`; aba `TrichesMEP Hidro`, AddInId exclusivo e armazenamento separado.

**Decisões de implementação:** extração seletiva com registro dos commits de origem. Um fork integral manteria código e dependências das outras disciplinas; uma reescrita perderia comportamento já testado. As branches originais ficam preservadas. Não instalar no Revit aberto nesta etapa. Repositório privado `dudutriches/TrichesMEP-Hidro`, seguindo a visibilidade do repositório de origem.

## Restrições

- Preservar cálculos, leitura de arquitetura vinculada e revisão manual. A leitura do projeto ativo, pedida anteriormente, ainda não existe na origem e permanece pendente nesta separação.
- Preservar capa, logo e desenho dos memoriais, sem quadro de ambientes.
- Traçar Ramal mantém status de protótipo; não promover evidências anteriores a homologação da nova distribuição.
- Nenhum IFC/RVT, dump privado, DLL comercial ou credencial entra no repositório.
- Não alterar as branches, instalações ou documentos abertos de Furações/SPDA.

## Etapas e validação

- [x] Extrair Core e testes de Estudos Preliminares, diagnóstico, geometria e ramal.
- [x] Extrair comandos, integração Revit e interface estritamente necessários.
- [x] Isolar loader, faixa, instalador, dados, logs e identificadores.
- [x] Compilar Release e executar testes Core, Loader, UI e instalação em diretório temporário.
- [x] Revisar independência, arquivos publicados, compatibilidade dos estudos e ausência de módulos das outras disciplinas.
- [x] Criar repositório privado, publicar `main` (Estudos e diagnóstico) e `feat/tracar-ramal` (protótipo), preparar checkout permanente e pacote de desenvolvimento.

## Reversão

As origens permanecem intactas. A nova instalação usa diretório, manifesto e GUID próprios; retirar somente seu `.addin` desativa Hidro. A instalação não copia nem altera os dados do TrichesMEP anterior. Estudos externos continuam arquivos escolhidos pelo usuário.
