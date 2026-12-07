# Fase 15 — revisão geral de textos e navegação WIP

Base da auditoria: `2efb684` (`wip: preserve Fase 15 text guard changes`) e `e84d6c8` (`Fix WIP package screen navigation crashes`).

## 1. Suíte serial

Comando: `dotnet test WinProvision.Store.slnx -c Debug -p:Platform=x64 --no-restore -m:1`.

A primeira tentativa parou porque o checkout não tinha `project.assets.json`; após `dotnet restore WinProvision.Store.slnx -p:Platform=x64 --disable-parallel`, a execução final terminou com 1.872 aprovados, 4 ignorados e 1 falha.

| Projeto | Aprovados | Ignorados | Falhas |
|---|---:|---:|---:|
| WinProvision.Architecture.Tests | 7 | 0 | 0 |
| WinProvision.Modules.WinGet.Cli.Tests | 279 | 0 | 0 |
| WinProvision.Modules.WinGet.Com.Tests | 313 | 3 | 0 |
| WinProvision.Orchestration.Packages.Tests | 50 | 0 | 0 |
| WinProvision.Packages.Contracts.Tests | 3 | 0 | 0 |
| WinProvision.Core.Tests | 1.187 | 1 | 1 |
| WinProvision.Viper.Tests | 33 | 0 | 0 |
| **Total** | **1.872** | **4** | **1** |

Falha restante, já conhecida na linha de base: `WinProvision.Core.Tests.WinGetComArchitectureTests.WinGetComProjectionTypesAreConfinedToProviderExceptStoreAotMetadata`.

Ignorados:

- `WinProvision.Modules.WinGet.Com.Tests.WinGetComEnvironmentTests.In_process_activation_searches_the_catalog_without_package_identity`
- `WinProvision.Modules.WinGet.Com.Tests.WinGetHostManifestTests.Windows_compatibility_is_declared_by_each_executable_in_the_inventory`
- `WinProvision.Modules.WinGet.Com.Tests.WinGetComEnvironmentTests.Explicit_versions_with_cli_installer_also_have_a_com_installer`
- `WinProvision.Core.Tests.PackageManagerCatalogTests.EmbeddedManagerSvgAssetsResolveToSvgUris`

Os três guards `AppWideXamlVisibleLiteralsAreEitherCatalogBindingsOrExactExceptions`, `AppWideBoundViewModelAndModelTextExpressionsUseCatalogs` e `AllAppSelectorsUseStableSelectionChannels`, junto com `PackageScreenCatalogTests` e `EveryEmptyStateAreaHasTitleAndUsesLanguageFallback`, passaram na execução focada: 16 aprovados, 0 ignorados e 0 falhas. Duas falhas transitórias da primeira execução — `InstallerInspectionIntegrationTests.UnknownUsesInspectionAndLogsStructuredEvidence` e `OperationHistoryLogTests.HistoryPersistsTheOperationSnapshotForFaithfulReplay` — passaram isoladas e não reapareceram na execução serial final.

## 2. Textos migrados e exceções

O commit `e84d6c8` adicionou os catálogos PT-BR e EN-US de Office e Coleções e corrigiu o tratamento do título dinâmico de perfil em `PackageScreen.xaml.cs` e dos placeholders em `ElevationSettingsCatalogService.cs`. Os testes de catálogo para essas telas passaram; nenhum literal novo exigiu exceção nos guards XAML ou C#.

`VisibleTextExceptions.json` permanece com 28 entradas, incluindo a única exceção `csharp-property`; nenhuma exceção nova foi adicionada.

As chaves `empty.operations.title` e `empty.operations.subtitle` foram mantidas em PT-BR e traduzidas em `en-US/operations.json` como “No technical details” e “This operation produced no output.”, marcadas como `draft`. Embora não haja referência literal às chaves, `OperationOutputDialog` usa `EmptyState("operations")`; removê-las eliminaria o título desse estado vazio e faria `EveryEmptyStateAreaHasTitleAndUsesLanguageFallback` falhar.

## 3. Build e execução

- Clean de `WinProvision.Store.slnx` em Debug x64 seguido de `scripts/build.ps1 -Configuration Debug -RuntimeIdentifier win-x64`: 0 avisos e 0 erros. A busca por `WMC1510` no log de build encontrou 0 ocorrências.
- Publicação `Release`, `win-x64`, Native AOT: concluída com 0 avisos e 0 erros. O executável publicado foi aberto e permaneceu responsivo.
- Pela automação de acessibilidade, a navegação pt-BR **Office → Coleções** foi exercitada. Office mostrou 8 aplicativos; Coleções exibiu seu estado vazio. A janela continuou respondendo.
- A tela Atualizações mostrou uma oferta WinGet do WinRAR 7.20 para 7.23. A verificação do atualizador informou que a versão WIP 1.0.15 tem a versão 1.0.18 disponível, mas não pode baixar nem aplicar atualizações; nenhuma instalação foi iniciada.
- A confirmação de **Restaurar padrões** foi aberta e cancelada, sem modificar preferências.

## 4. Pré-release de referência

`v1.0.15-icones-padronizacao-wip.1`: https://github.com/winprovision-services/WinProvision-Store/releases/tag/v1.0.15-icones-padronizacao-wip.1. É um pré-release WIP montado localmente; não passou pelo workflow oficial e não tem assinatura nem instalador.

## 5. Não verificado e pendências

- Inspeção visual completa; a conferência de navegação foi feita pela árvore de acessibilidade, sem revisão de capturas.
- Navegação manual de Office/Coleções em EN-US e troca PT-BR/EN-US com a janela aberta; não há seletor de idioma visível na interface.
- Confirmação/aplicação de uma atualização baixada: o próprio atualizador desta versão WIP desabilita o download e a aplicação.
- Binding na interface para `UseViperOfficeDownload` e Portabilidade; a ligação não foi confirmada nesta auditoria.
- Harness de smoke: `scripts/smoke-test.ps1` e `scripts/publish.ps1` não estão neste branch, e `tests/WinProvision.Store.Smoke/validation-harness.flag` não existe. O smoke não foi executado. Testes simulados não comprovam instalação ou atualização real.
