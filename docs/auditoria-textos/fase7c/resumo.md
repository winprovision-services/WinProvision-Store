# Fase 7c — resumo

## Pendências das fases anteriores

- O aumento de 4 para 5 testes ignorados não aparece no código nem nos commits da Fase 7b. O teste explicitamente ignorado é `PackageManagerCatalogTests.EmbeddedManagerSvgAssetsResolveToSvgUris`, em `tests/WinProvision.Core.Tests/PackageManagerCatalogTests.cs:35`; o `git blame` aponta `d76e6fa` (base, 19/11), com motivo registrado “preexistente, SVG empacotado”. Os três skips de integração COM também já estão declarados no projeto modular. Nesta execução: **4 ignorados** (3 COM + 1 SVG); a quinta ocorrência reportada na 7b não foi confirmada.
- Coleções ainda exibe `Stage` e `Reason` do relatório offline em `src/WinProvision.Store/Views/CollectionsPage.xaml:78–81`, conforme condição do status/razão; esses campos podem mostrar detalhe de execução. Nome e versão dos itens vêm do relatório externo em `:70–74`. Não foram alterados nesta fase.
- Descobrir ainda exibe nome/publicador, avaliação e métricas de dados da vitrine em `src/WinProvision.Store/Controls/DiscoverShowcase.xaml:9,25–28,43–47,55,84–89,122`; a prateleira curada “Navegadores” permanece em `src/WinProvision.Store/ViewModels/StorefrontViewModel.cs:1274`. Dados de curadoria/catálogo e a estrela decorativa não entraram no catálogo.

## Migração

| Área | Entradas de catálogo pt-BR antes → depois | Mudança |
|---|---:|---|
| Provisionamento | 27 → 119 (+92) | Rótulos, escolhas e prévia migrados; `en-US` permanece marcado como rascunho.
| LAN | 0 → 111 (+111) | Rótulos, ações, status, confirmações e estado vazio adicionados.
| Mapa de falhas | 13 → 14 (+1) | Novo `error.network`, em pt-BR/en-US.

- Reuso: `ICopyProvider`, `OperationCopy` e `Describe.EmptyState("lan.installers")`; sem novo mecanismo de entrega. Contagens usam plural e placeholders por idioma.
- Falhas de conexão, sincronização e início do servidor convergem para `OperationCopy.NetworkFailure()` (`src/WinProvision.Store/Services/OperationCopy.cs:64`; quatro pontos em `SettingsViewModel.Lan.cs:510,553,588,651`). Falhas brutas continuam no log; a interface comum mostra a mensagem do mapa.
- Termos tratados: “LAN” saiu dos títulos (“Itens compartilhados”, “Itens recebidos”); “Adaptadores de rede” virou “Endereços para conexão”; “token” aparece como “código”; “endereço” e “porta” ficam com rótulos simples por serem necessários à configuração. O esquema `http://` foi retirado da apresentação do endereço, mas permanece na URI interna para conexão/cópia.
- Detalhes recolhidos: arquivo, hash/SHA-256, assinatura, `Zone.Identifier`, argumentos e tempo limite (`SettingsPage.xaml:561–574`). Tipo do instalador não aparece na linha comum (colunas com largura zero em `:549–552`).
- Exposição restante fora do catálogo: atividade/log em `SettingsPage.xaml:465–473` ainda mostra hora, IP, nome de arquivo e código HTTP; logs/saída bruta estão fora do sistema por regra. A lista de itens compartilhados mostra nome/versão dinâmicos em `:450–455`; o exemplo de endereço `192.168.1.20:8080` permanece como formato de entrada em `:503`. Na prévia de Provisionamento, nomes de produtos/marcas permanecem em `ProvisioningPage.xaml:190–195`, conforme a exclusão definida. A entrada hexadecimal do ColorPicker (`IsHexInputVisible`, `ProvisioningPage.xaml:60`) é texto do controle do Windows; sua renderização não foi inspecionada.
- Descoberta de dispositivos automática não foi localizada: o fluxo disponível recebe endereço e código e testa/conecta ao servidor (`SettingsViewModel.Lan.cs:544,570`).

## WMC1510, build e testes

- Referência informada: 35 avisos únicos. Após rebuild limpo Release, medição: **39 únicos** (78 ocorrências nos dois alvos). Nenhum aviso está em `ProvisioningPage.xaml` ou `SettingsPage.xaml`; os 39 permanecem em NoticeBar, navegação, MainWindow e Preferências do Office, fora do escopo. A referência de 35 não foi reproduzida neste rebuild.
- Debug x64: sucesso, 0 avisos/erros. Testes dirigidos de catálogo/idiomas: 19/19.
- Suíte completa: **1.854 aprovados**, 4 ignorados e 1 falha conhecida de arquitetura COM (`WinGetComArchitectureTests.WinGetComProjectionTypesAreConfinedToProviderExceptStoreAotMetadata`). Uma execução intermediária também teve bloqueio transitório de arquivo em `ProtectedElevationTests`; o teste isolado passou e a execução completa final voltou ao baseline COM.
- Release Native AOT: publish concluído em `%TEMP%\WinProvision-Fase7c-AOT-final\WinProvision.Store.exe` (48.616.448 bytes); executado e permaneceu ativo. O CUA não vinculou a janela, então não confirmei a renderização visual.
- Conferir manualmente no EXE: campos, prévia e estados vazios de Provisionamento; compartilhar itens, copiar código/endereço, conectar, sincronizar, seleção em lote e plural; alternar pt-BR/en-US com essas telas abertas e validar a atualização dos rótulos e o fallback.

## Commits e limites

- `b24f944` — textos de Provisionamento.
- `2d65f87` — textos LAN, falha de rede e testes dirigidos.
- Não foi possível confirmar visualmente a navegação, troca de idioma em tempo real ou execução dos fluxos reais de rede/instalação. Catálogos foram validados como objetos JSON não vazios e a suíte dirigida passou.

