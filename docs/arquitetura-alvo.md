# Arquitetura-alvo WinProvision

**Estado:** proposta arquitetural para aprovação; a arquitetura não foi implementada. A remoção isolada do publicador legado está documentada em `remocao-auto.md`. Esta meta substitui orientações anteriores em `cli-desativacao.md` e `downloads-arquitetura.md`.

## Objetivo e direção de dependência

```text
Host composition root (único lugar que instancia)
  ├─ liga Orchestration.Area → Modules.Area
  ├─ injeta Adapters.* que implementam Contracts.*
  └─ configura UI/CLI/IPC/Indexer do respectivo host

Orchestration.Area → Modules.Area + Contracts.Area
Modules.Area       → somente Contracts declarados
Adapters.*         → somente Contracts implementados + APIs de plataforma
```

**Composição tem um único dono: o composition root do host.** Store, CLI, Worker e Indexer têm, cada um, um composition root explícito; não há registry/service locator que componha por fora, nem composição dentro de módulos ou adaptadores. Cada root registra Contracts, Orchestration, módulos e adaptadores da aplicação daquele host. Orchestration não instancia adaptadores nem escolhe implementações concretas: executa sequências de caso de uso recebendo portas por construtor. Hosts traduzem entrada/saída e encaminham chamadas; não repetem wiring fora do root.

Direção de referência: `Modules.* → Contracts.*`; `Adapters.* → Contracts.*`; `Orchestration.* → Contracts.* + Modules.*`; somente composition roots dos Hosts → Orchestration + módulos/adaptadores concretos. Módulos não referenciam hosts, outros módulos, adaptadores concretos nem motor de download. Um módulo que precisa de arquivo declara uma solicitação (URL, hash explícito, destino e metadados) em contrato. Orchestration conecta essa solicitação ao módulo Downloads, sem tornar o módulo consumidor dependente dele.

COM é mecanismo de acesso dentro da capacidade **Pacotes/WinGet**, por meio de `Adapters.WinGet.Com`; CLI WinGet é outro adaptador atrás da mesma porta `IPackageProvider` (não um módulo separado). LAN, Updates e Office são capacidades funcionais distintas, em módulos C#. O worker elevado é fronteira de processo/segurança, não dono de COM/LAN/Updates; seu composition root instancia o módulo requerido e o adaptador apropriado dentro do processo elevado e o protocolo só transporta a chamada/resultado.

## Grafo atual observado

### Projetos e referências de projeto

```text
WinProvision.WinGet.Contracts
  └─ sem referências de projeto

WinProvision.Elevation
  └─ sem referências de projeto

WinProvision.Viper
  └─ sem referências de projeto

WinProvision.Providers.WinGet.Com → WinProvision.WinGet.Contracts
WinProvision.Providers.WinGet.Cli → WinProvision.Elevation

WinProvision.Core → WinProvision.Elevation
                  → WinProvision.Providers.WinGet.Cli
                  → WinProvision.WinGet.Contracts
                  → WinProvision.Viper

WinProvision.PackageManagement → WinProvision.Providers.WinGet.Cli
                              → WinProvision.Providers.WinGet.Com
                              → WinProvision.Core

WinProvision.Store → WinProvision.Core
                   → WinProvision.PackageManagement
                   → WinProvision.Providers.WinGet.Com

WinProvision.Cli → WinProvision.Core
                 → WinProvision.PackageManagement
                 → WinProvision.Providers.WinGet.Com

WinProvision.Viper.Cli → WinProvision.Viper

Testes: Core.Tests referencia Core, CLI, Viper, Elevation e providers; Installation.Validation referencia o executável CLI; Viper.Tests referencia Viper. Store.Smoke compila partes da Store de modo condicional.
```

As referências acima são as `ProjectReference` declaradas nos `.csproj` encontrados. Pacotes NuGet são dependências externas e não estão desenhados como projetos internos.

### Namespaces/camadas e violações

| Evidência atual | Classe do problema | Regra-alvo que elimina a classe |
| --- | --- | --- |
| `WinProvision.Core` contém `Models`, `Services`, `Office` e APIs de aplicação; também referencia `WinProvision.Viper`. `WinProvisionApiService`, `RequestRateLimitHandler`, `OfficeDeploymentToolService`, `OfficeOfflinePayload` chamam tipos Viper (`WinProvision.Viper`). | Núcleo amplo mistura modelos/serviços de negócio com implementação de transporte, progresso e hash de um motor específico; relação de dependência invertida entre capacidades. | Extrair contratos sem I/O e módulos por capacidade. Mover HTTP/aria2/hash de transporte a adaptadores; módulos expressam declarações de dados e não referenciam o adaptador. Remover Viper na primeira fatia vertical de downloads, depois de substituição funcional compilável. |
| `WinProvision.PackageManagement` depende de `WinProvision.Core`, e `Core` expõe tipos usados pelo PackageManagement; ambos possuem namespaces de serviço/orquestração de WinGet (`WinProvision.Core.Services`, `WinProvision.PackageManagement`). | Dependência circular conceitual entre módulo e núcleo; uma capacidade não é isolada por contrato. | Delimitar os contratos compartilhados em `Contracts`; cada módulo implementa sua capacidade sem referência entre módulos. Orquestração coordena a composição. |
| `WinProvision.Providers.WinGet.Cli` referencia `WinProvision.Elevation`; `Core` referencia esse provider diretamente. `PackageManagement` referencia os providers CLI e COM concretos. | Adaptadores de processo/COM/elevacão aparecem abaixo de lógica de negócio e são selecionados por módulos. | Mover políticas e portas para Contratos/Módulos; adaptadores implementam portas. Só a Orquestração conhece implementações concretas. |
| `WinProvision.Store` referencia Core, PackageManagement e provider COM; há lógica de aplicação em `ViewModels`, `Services`, `Controls` e code-behind além da composição de UI. | Host conhece detalhes e conceitos internos de módulos; composição e regra de negócio distribuídas pela UI. | Store vira casca de UI/composição: traduz eventos/estado visual a contratos de aplicação. Regras de caso de uso migram para módulos/orquestração. |
| `WinProvision.Cli/Program.cs` chama `CoInitializeEx`, configura elevation, dispatcha workers LAN/COM/background/deferred update e cria `CliApplication`; lógica CLI e workers coexistem no mesmo executável. | Host mistura composição, protocolo de workers e execução de capacidades. | `Program.Main` só configura host, traduz argv/IPC, resolve composição e encaminha chamadas; regras ficam nos módulos C#. Worker elevado recebe protocolo e encaminha para módulo. |
| `WinProvision.Viper.Cli` é um host separado; `WinProvision.Viper` é referenciado pelo Core e por testes. `Core.Tests.csproj` ainda inclui `ViperTestServer.cs` do projeto de testes Viper. | Remover apenas o executable Viper não remove o acoplamento do motor; testes e Core ainda o consomem. | Mover testes de contrato para teste do módulo/adaptador de downloads; eliminar projeto/namespace, referência de Core, harness, aliases, opções e recursos de Viper em uma única migração rastreável. |
| `WinProvision.Installation.Validation` referencia o CLI self-contained como projeto executável. | Fronteira de teste acoplada ao artefato executável e incompatível com referência de assembly (`NETSDK1151`). | Contratos em biblioteca; testar comportamento do host por processo, com protocolo, stdout/stderr e exit code. |

Nomes de namespace são usados como localizadores de código, não como arquitetura suficiente. A verificação deve considerar referência de projeto, pacote, `using`, chamada concreta e fluxo de runtime.

## Inventário completo: existe hoje → destino

Escopo do inventário: todos os arquivos/folders de código sob `WinProvision.Core`, `WinProvision.PackageManagement`, `WinProvision.Store/ViewModels`, `Store/Services`, `Store/Controls`, `WinProvision.Cli`; projetos de Indexer existentes (nenhum foi encontrado). Arquivos gerados em `bin/obj` não são fontes. ViewModels e Controls podem continuar no host como apresentação; regra de caso de uso sai deles. O namespace `WinProvision.Core` e o projeto `WinProvision.Core` desaparecem por completo após migração, sem projeto/namespaces residuais chamados Core.

Namespaces atuais correspondem a essas raízes/pastas: `WinProvision.Core.Models[.*]`, `WinProvision.Core.Services[.*]`, `WinProvision.PackageManagement`, `WinProvision.Store.ViewModels`, `WinProvision.Store.Services`, `WinProvision.Store.Controls` e `WinProvision.Cli`. O destino abaixo se aplica ao namespace inteiro e a cada fonte listada, não cria namespaces “Core.Contracts” residuais.

### `WinProvision.Core` — todas as pastas e serviços

| Pasta/namespace/itens atuais | Destino e razão |
| --- | --- |
| Projeto `WinProvision.Core`, `Properties/AssemblyInfo.cs`, namespace raiz, `WinProvision.Core.csproj`, `packages.lock.json`, `packages.aot.lock.json` | **Remover** após migração de todos os consumidores; conteúdo de dependências será regenerado no projeto de destino e gerido por `Directory.Packages.props`. Nenhum “Core” guarda-chuva permanece. Cada modelo/serviço abaixo muda para módulo, adapter, orchestration, host ou sai. |
| `Models/`: `AppEntry`, `AppUpdateCheckResult`, `CatalogInstaller`, `InstallProgressUpdate`, `LanProvisioningModels`, `ManagerTaskLogRecord`, `OfflineCollection`, `OperationHistoryEntry`, `OperationHistoryRecord`, `OperationItem`, `OperationSnapshot`, `PackageDetailsRecord`, `PackageInstallMethod`, `PackageInstallOptions`, `PackageManagerCatalog`, `PackageManagerSettingsDescriptor`, `PackageManagerStatus`, `PackageScreenCatalog`, `PackageScreenDefinition`, `PackageUpdateMethod`, `ProfileAppRef`, `ProfileBackupSet`, `ProfileManifest`, `UpgradablePackage`, `WinGetEnginePreference` | Dividir por vocabulário/capacidade: Packages, Catalog, Profiles, Backup e Operations Contracts. `AppEntry` e dados de UI compostos deixam de ser modelo monolítico; contratos transportam apenas dados neutros necessários a seus consumidores. |
| `Models/Office/`: `OfficeCatalogDocument`, `OfficeInstallOptions`, `OfficePlan`; `Models/Provisioning/ProvisioningManifest` | `Contracts.Office` e `Contracts.Profiles`; plano/validação de negócio em `Modules.Office`/`Modules.Profiles`. Eliminar campos de motor como `UseViperDownload`. |
| `Services/` catálogo/API: `CatalogEndpoints`, `CatalogV2Client`, `FeaturedCatalogService`, `IStoreCatalog`, `NetworkEndpoints`, `WinProvisionApiService`, `PackageIdentityMatcher`, `PackageMetricsService`, `PackageNameNormalizer`, `PackageSearchRanking`, `StoreService`, `WingetPackageDetailsService` | Casos de catálogo/busca/API própria em `Modules.Catalog` ou `Modules.Packages`; HTTP genérico, client construction e rate limit em `Adapters.Http`; escolhas compostas em `Orchestration.Catalog/Packages`. API específica mantém autenticação/validação de domínio no módulo Catalog, nunca transporta aria2/Viper. |
| `Services/` WinGet/provider: `WingetAutoRetryPolicy`, `WingetBootstrapper`, `WingetCliAudit`, `WingetCommandLineBuilder`, `WingetErrorTranslator`, `WingetExecutor`, `WinGetInstallerTypeArgumentMapper`, `WingetLocator`, `WingetUpgradeListParser`, `WinGetVariantSelectionOptions` namespace contracts existente | Regras de seleção/retry/provisionamento em `Modules.Packages`; parsing de saída/args e localização de exe em `Adapters.WinGet.Cli`; contratos provider-neutral em `Contracts.Packages`. Retirar providers concretos de Contracts e da lógica de módulo. |
| `Services/` instalação/remoção: `InstallerDownloadPolicy`, `InstallerElevationInspector`, `InstallerElevationResolver`, `InstallerExitCodes`, `InstallerInspectionStore`, `InstallerProcessStarter`, `InstallerSilentArgumentsResolver`, `InstallerSizeResolver`, `MsiInstallerElevationReader`, `PackageInstallHookRunner`, `PackageProcessCloser`, `PackageUninstallService`, `SteamUninstallService`, `UninstallerEngineService`, `UninstallerProcessStarter`, `WindowsInstallerInventory`, `WinProvisionElevationState` | Política de install/uninstall em `Modules.Packages`; portas de processo/elevação/registro em Contracts; `Adapters.Process`, `Adapters.Registry`, `Adapters.Elevation` implementam I/O. Código de processo/registro sai do módulo e do host. |
| `Services/` perfis/coleções/provisionamento: `ProfileDocumentReader`, `ProfileDocumentService`, `ProfileManifestParser`, `LanConnectionCode`, `PowerShell7Bootstrapper`, `PowerShellScriptAnalyzerService`, `ShellShortcut`, `TemporaryDirectoryTraversal`; subpastas `Profile/OfflineCollectionExportService`, `OfflineCollectionLayout`, `OfflineCollectionSource`, `OfflineOfficeConfiguration`, `OfflineOfficeModuleBuilder`, `OfflineOfficeSource`, `ScriptSelfElevation`; `Provisioning/MicrosoftSignedToolVerifier` | Profile/provisioning e geração de coleções em `Modules.Profiles`; seções Office continuam sendo pedidos de `Modules.Office`; filesystem/processo/PowerShell/assinatura como adapters específicos. Formato/DTO em `Contracts.Profiles`. |
| `Services/Backup/`: `BackupModels`, `CloudBackupFile`, `GitHubBackupService`, `GitHubBackupService.Files`, `ICloudBackupProvider`, `LocalBackupService`, `SecureTokenStore` | Fluxo de backup/local/Gist em `Modules.Backup`; porta provider em `Contracts.Backup`; GitHub/Gist HTTP em `Adapters.Http`/`Adapters.GitHub`; arquivos em `Adapters.FileSystem`; token seguro em `Adapters.Credentials` (ou Windows Credential Manager adapter). Store só apresenta e compõe. |
| `Services/` histórico/ações de operações: `OperationHistoryService`, `OperationPreferencesService`, `OperationRunner`, `OperationsQueueService`, `NotificationHistoryStore`, `Notifications`, `LanWorkerStartupFailurePolicy`, `LanWorkerSelfTest` | Casos de uso, fila, histórico e políticas em `Modules.Operations`, `Modules.Lan`, `Modules.Notifications`; eventos/estado em `Contracts.Operations`; persistência em adapter. `LanWorkerSelfTest` sai de runtime de produção para teste de processo/contrato. |
| `Services/` log/crash: `AppLog`, `AppLogExportService`, `AppLogLegacyImporter`, `AppLogSettingsStore`, `AppLogTaskCorrelator`, `AppLogTaskExecutor`, `CoreLog`, `JsonLinesFileLogSink`, `SensitiveDataRedactor`, `WinProvisionJsonOptions`, `AotJson`, `CoreJsonContext`, `HistoryJsonContext` | Tipos e evento neutro em `Contracts.Observability`; política de correlação/export/redação em `Modules.Logging`; sink, rotação, arquivo e crash report em `Adapters.Logging`/`Adapters.FileSystem`. Geradores/contextos JSON vão junto dos contratos/módulo dono do DTO; não recriar CoreJsonContext global. |
| `Services/` operação e preferência operacional: `OperationPreferencesService`, `CacheService`, `CacheStorageUsage`, `IgnoredUpdatesService`, `InstalledPackageMethodHistory`, `ApplicationPackagePolicy`, `ElevationPreferencesService`, `PackageInstallOptions` support | Preferências/políticas por capacidade (Packages, Updates, Operations) em Modules; persistência/settings em adapters. Cache de downloads passa a Downloads; cache de busca/catalog pertence Catalog. `ApplicationPackagePolicy` passa a Packages; política de elevação vem de Contracts.Packages/Updates/Lan conforme o consumidor e é armazenada pelo adapter, sem criar módulo genérico de Security. |
| `Services/Office/`: `OdtProcessRunner`, `OfficeCliDownloadService`, `OfficeConfigXmlBuilder`, `OfficeDeploymentToolService`, `OfficeInstalledProductsDetector`, `OfficeInstallIdempotence`, `OfficeOfflinePayload`, `OfficeProfileConfiguration`, `OfficeTemporaryDirectory`, `OfficeUninstallService`, `OfficeViperProgress` | Regras/plano/manifesto/cache/reuso/reparo/progresso em `Modules.Office`; Contracts.Office + Contracts.Integrity; ODT subprocess em `Adapters.Process`; transferências declaradas e compostas pela Orchestration via Contracts.Downloads; hash local em `Adapters.Cryptography`; remover `OfficeViperProgress`/nomes Viper após migração. |
| `Services/` LAN: `LanInstallerClient`, `LanInstallerExecutionService`, `LanInstallerHttpServer`, `LanInstallerMetadataReader`, `LanInstallerModules`, `LanInstallerTypeDetector`, `LanInstallerValidation`, `LanInstallService`, `LanTokenAuthenticator`, `LanTransportSecurity`, `LanWorkerStartupFailurePolicy` | Política/protocolo funcional em `Modules.Lan`; contratos de pedido/autorização em Contracts.Lan; HTTP/TLS, rede, token crypto, elevation e process adapters por responsabilidade. Nenhum serviço LAN vive no host Worker. |
| `Services/` atualizações: `AppUpdateInstallationCapability`, `AppUpdateService`, `AppUpdateWorkflow`, `BackgroundUpdateCommand`, `BackgroundUpdateRunState`, `DeferredAppUpdate`, `InstallerDownloadPolicy` | `Modules.Updates` coordena descoberta, verificação, staging, troca/deferred update e estados; download via Contracts.Downloads; processo/registro/filesystem/installer como adapters. Host Store/Worker apenas chama módulo. |
| `Services/` rede/imagem/ícones: `ImageCachePolicy`, `IconService`, `IconService.Native`, `WebpImageDecoder`, `NetworkClientFactory`, `RequestRateLimitHandler`, `CatalogEndpoints` | Imagens de catálogo como artefato sob módulo Catalog + Downloads quando transferidas; renderização e geometria Fluent continuam em Store/Presentation; HTTP/CDN e decoder nativo em adapters. Retirar Viper do `RequestRateLimitHandler`; a conexão HTTP não vira subcapacidade Viper. |
| `Services/` Indexing: `Services/Indexing/MsStoreCatalogService`, `IndexedCollectionReader` | Consulta/fonte Microsoft Store em `Adapters.Catalog.MsStore`; construção/atualização de índices em `Modules.Indexing`; leitura de coleções em `Adapters.FileSystem` + `Modules.Profiles`; CLI de ingestão/indexação é host Indexer novo. Nenhum projeto `WinProvision.Indexer` ou namespace desse host foi encontrado no checkout. |
| `Services/` notificações/integração OS: `NoticeCatalog`, `InstallerElevationResolver`, `WindowsIdentityContext`, `ShellShortcut`, `PackageProcessCloser` | Conteúdo/política de aviso em Notices/Notifications module, identidade/shell/processo/notifications em adapters. UI que desenha aviso segue no host Store. |
| `Services/AtomicFile`, `CacheStorageUsage`, `TemporaryDirectoryTraversal`, `InstallerInspectionStore`, `ManagerTaskLogStore`, `ManagerTaskLogFormatter`, `MsiInstallerElevationReader`, `ElevatedProcessRunner`, `NetworkEndpoints`, `CommandLineDisplayFormatter`, `WinGetInstallerTypeArgumentMapper`, `WingetErrorTranslator`, `SensitiveDataRedactor`, `CatalogInstallerOptions`, `InstalledAppsService`, `InteractiveCliInput` | Distribuir sem “Core.Common”: filesystem, process, HTTP, registry, crypto e OS em adapters; formatação/parse de CLI no host CLI novo; contratos e política nos módulos donos. `CatalogInstallerOptions` → Contracts.Packages/Catalog; `InstalledAppsService` → Packages + Registry adapter; `InteractiveCliInput` pertence à CLI interativa atual, que será descartada e reformulada do zero. Remover utilitário duplicado se outra capability passar a ser proprietária, sem biblioteca generalista residual. |

### `WinProvision.PackageManagement`

| Pasta/namespace/itens | Destino |
| --- | --- |
| Projeto e namespace `WinProvision.PackageManagement`, `AssemblyInfo.cs`, `WinProvision.PackageManagement.csproj`, `packages.lock.json`, `packages.aot.lock.json`: `ApplicationEngine`, `CoreLogLogger`, `PackageDiagnostics`, `WinGetService`, `WinGetSearchService`, `WinGetUpdateDiscoveryService`, `WinGetFallbackService`, `WinGetOperationVerificationService`, `WinGetRouteResolver`, `WinGetVariantSelectionBuilder`, `WinGetFactoryHelper`, `WinGetReadinessService`, `WinGetCliSearchService`, `WinGetComOperationService`, `WinGetComQueryService`, `WinGetElevatedComService`, `WinGetComOperationResult`, `WingetSourceTypeRetry`, `PackageMatchDeduplicator`, `StuckUpgradeTracker`, `ElevatedComProtocol` | Extrair regra de pacote para `Modules.Packages`; `ApplicationEngine` vira um caso de uso do módulo, sem `Core` nem providers concretos; logs retornam via `Contracts.Observability`. `ElevatedComProtocol` torna-se protocolo do host Worker/adapter de elevação, não API usada pela regra de packages. O projeto/locks atuais somem após a divisão e regeneração centralizada. |
| `WinProvision.Providers.WinGet.Cli` e `.Com` | Renomear para `Adapters.WinGet.Cli` e `Adapters.WinGet.Com`; implementar mesma porta neutra `IPackageProvider`/capabilities de Packages. CLI e COM são mecanismos alternativos, não capacidades de produto independentes. |
| `WinProvision.WinGet.Contracts` e namespace `WinProvision.WinGet.Contracts` | Dividir DTOs por `Contracts.Packages`; remover projeto separado se contiver somente esses contratos, evitando fronteira de provider dentro do contrato neutro. |

### `WinProvision.Store`: ViewModels, Services e Controls

Todos os `ViewModels` permanecem apenas como estado de apresentação/command bindings no host, sem regras de negócio, retry, I/O ou seleção de adaptador. Lista completa observada: `AccountSyncViewModel.Commands`, `AccountSyncViewModel`, `AppDetailsViewModel`, `CloudBackupFileRow`, `CollectionsPackageScreenProvider`, `CollectionsViewModel`, `DiscoverPackageScreenProvider`, `HomeViewModel`, `InstalledPackageScreenProvider`, `InstalledPackagesViewModel`, `NoticeOption`, `OfficePackageScreenProvider`, `OfficeViewModel`, `OperationHistoryViewModel`, `OperationsViewModel`, `PackageItemViewModel`, `PackageManagerRowViewModel`, `PackageManagerSettingsFieldViewModel`, `PackageManagersViewModel`, `PackageScreenFilterOption`, `PackageScreenRow`, `PageViewModel`, `ProvisioningViewModel`, `ProvisioningWallpaperOption`, `SettingsCatalogOptions`, `SettingsViewModel`, `SettingsViewModel.Cache`, `SettingsViewModel.Commands`, `SettingsViewModel.Elevation`, `SettingsViewModel.Execution`, `SettingsViewModel.General`, `SettingsViewModel.Lan`, `SettingsViewModel.Maintenance`, `SettingsViewModel.Operations`, `SettingsViewModel.Portability`, `SettingsViewModel.Search`, `StorefrontViewModel`, `UpdatesPackageScreenProvider`, `UpdatesViewModel`. Os Providers/VMs de tela viram presenters tipados alimentados por Contracts; regras dos pacotes/catalog/Office/operations/profiles/backup/updates passam aos módulos correspondentes. `SettingsViewModel.*` e `ApplicationPreferencesService` não são destinos de política/configuração; a UI encaminha preferências a módulo/adapter.

| `Store/Services` atual | Destino |
| --- | --- |
| Shell/UI/presentation: `AboutContentCatalog`, `ApplicationThemeService`, `BoolVisibilityConverter`, `ContentDialogCoordinator`, `ClipboardService`, `DetailsImageService`, `PresentationService`, `StorefrontConverters`, `ToastMessageItem`, `ToastMessageService`, `UiDispatcher`, `WindowBackdropCatalog`, `WindowBackdropController`, `UpdatePackageIconUrlConverter`, `UpdateSourceVisibilityConverter`, `WingetMethodBrushConverter`, `OfficeStatusBrushConverter`, `OfflineReportStageVisibilityConverter`, `OperationMessageTypography`, `OperationTextProvider`, `ManualInstallPresentationService` | Permanecem em `WinProvision.Store/Presentation` se forem puramente UI/localização; qualquer decisão de domínio vai ao módulo e entrega result/código neutro. Recursos `Assets/Localization/*.json`, XAML `Resources`, `Styles` e mensagens de página permanecem no host Store; módulos retornam códigos/estado localizáveis, não texto de UI. |
| Package/catalog/provider: `ChocolateyCommandLineBuilder`, `ChocolateyService`, `WingetPackageDetailsService`, `WingetSourcesService`, `PackageBackend`, `PackageDetailsAdapters`, `PackageDetailsProvider`, `PackageInstallOptionsService`, `PackageManagerSettingsAdapters`, `PackageManagerSettingsAdapters.BuiltIn`, `PackageScreenActionExecutor`, `PackageScreenProviderRegistry`, `PackageScreenSourceRegistry`, `InstalledPackagesService`, `InstalledIconResolver`, `WinGetManifestIconService`, `OfficeCatalogRemoteService`, `OfficePageCatalogService`, `OfficeCollectionInstaller`, `PackageVisualPreferencesCatalog`, `PackageVisualPreferencesService`, `MainShellCatalog`, `OfflineChocolateyPackageSource`, `IPackageScreenProvider`, `ITitleBarSearchTarget` | Lógica de catálogo/pacote em módulos; CLIs e endpoints em adapters; ações/formatos entre UI e Contracts em orchestration. `MainShellCatalog`, screen providers e interfaces de busca pertencem à apresentação; `OfficeCollectionInstaller` coordena Packages/Office e migra para Orchestration.Office; visual preferences e offline source são service ports/adapters por domínio. Os serviços visuais permanecem presentation, mas não definem capacidade de download. |
| Operations/histórico: `OperationActionIconRegistry`, `OperationActionResolver`, `OperationIconFallbackResolver`, `OperationReplayService`, `OperationsPanelCatalog`, `OperationsPanelReloadService`, `OperationsPanelResourcePublisher`, `OperationStatePresentationResolver`, `OperationsServices` | Regra, fila e replay em `Modules.Operations`; ícone/brush/layout e resource publisher exclusivamente visuais podem permanecer no host Store Presentation. Contratos de estado e IDs em Contracts. |
| Preferências/instalação: `ApplicationPreferencesService`, `CacheSettingsService`, `InstallationPreferencesService`, `ElevatorSettingsService`, `ElevationSettingsCatalogService`, `ManualInstallCommandBuilder`, `ManualWinGetCommandService`, `PackageManagerLogReader`, `PackageVisualPreferencesService`, `UpdatesServices` | Preferences/settings e política em módulos próprios; registro/arquivo em adapters; construção de comando de apresentação no host apenas se não executar nem decidir negócio. `ElevatorSettingsService` chama abstração de elevação, não é módulo funcional. |
| Perfil/LAN/backup/notifications: `AccountBackupService`, `WinUiBackupSyncService`, `CollectionScriptService`, `LanProvisioningService`, `ProvisioningWallpaperCatalogService`, `WindowsAppNotificationService`, `NoticeCatalogService`, `BackgroundUpdateStartupService`, `AutomaticAppUpdateCheckService` | Casos de uso em Modules.Backup/Profiles/Lan/Notifications/Updates; Store fica com UI e agenda/integração de ciclo de vida simples no composition root; filesystem/network/notification/registry em adapters. Wallpaper fica Presentation se for apenas asset/view, caso contrário Catalog/Profiles. |
| Log/diagnóstico: `AppLogRuntime`, `DebugMemoryTelemetry`, `DebugPerformanceTelemetry`, `MemoryMilestoneLog`, `WinProvisionLog`, `UnhandledExceptionLog` | Política de diagnóstico e eventos em `Modules.Logging`; integração XAML dispatcher no host; sink local/event viewer/crash filesystem em `Adapters.Logging`. |
| Image/process/window integration: `AsyncImage`, `DesktopIntegrationService`, `WinUiBackupSyncService`, `WindowBackdropController`, `ContentDialogCoordinator`, `ClipboardService`, `ClipboardService` | `AsyncImage` e visual/Window/Desktop integration permanecem adapters/UI do host Store; regras de produto saem. Duplicidade de nomes/menções é consolidada, sem novo “Common”. |

`Store/Controls` inteiro é apresentação WinUI: `AppDetailsOverlay.cs`, `AppDetailsOverlay.xaml`, `DiscoverShowcase.cs`, `DiscoverShowcase.xaml`, `FluentMotion.cs`, `InstallAction.cs`, `InstalledSelection.cs`, `LayoutPanels.cs`, `ManagerLogViewer.cs`, `ManagerLogViewer.xaml`, `NoticeBar.cs`, `NoticeBar.xaml`, `OperationOutputDialog.cs`, `OperationsQueuePanel.cs`, `OperationsQueuePanel.xaml`, `PackageScreen.cs`, `PackageScreen.xaml`, `PackageScreenRowView.cs`, `RadialGradientBrush.cs`, `RoundedClip.cs`, `SettingsNavigationCard.cs`, `SettingsNavigationCard.xaml`, `UpdatesDialogs.cs`, `UpdatesDialogs.xaml`, `UpdateSelection.cs`. Permanecem em Store/Presentation se limitados a renderizar e emitir comandos; ações como install, replay, execution e seleção de estratégia chamam Contracts/Orchestration. Não ficam worker, transporte nem regra de negócio em Controls. `Store/Icons`, recursos, Styles e Localization permanecem assets de apresentação; geração/validação de ícones é tooling de build.

### `WinProvision.Cli`, Store `Program`, e Indexer

| Item atual | Destino |
| --- | --- |
| Projeto `WinProvision.Cli`, `WinProvision.Cli.csproj`, `Program.cs`, `AssemblyInfo.cs`, `packages.lock.json`, `packages.aot.lock.json` | Projeto host CLI redesenhado fino (se mantido) com composition root; `Program` traduz argv/exit code. `CliApplication` interativa é descartada, não migrada. Locks são regenerados com versões centrais e dependências apenas do host/módulos. |
| `CliApplication.cs`, `CliApplication.Transfer.cs`, `CliConsole.cs`, `CliFailure.cs`, `ResilientCliBackend.cs` | CLI interativa descartada; backend/retry/composição de módulo Packages sai para Orchestration/host wiring. Só a tradução de mensagens necessária reaparece no host, sem reaproveitar a aplicação atual. |
| `BackgroundUpdateApplication.cs`, `BackgroundJsonContext.cs` | Fluxo para `Modules.Updates`; JSON context para Contracts. Host worker/Store apenas inicia o caso de uso. |
| `CliDiagnostics.cs`, `AssemblyInfo.cs` | Diagnóstico de processo em `Adapters.Logging`, metadata no host correspondente; referências internas de teste revisadas. |
| `Store/Program.cs`, `App.xaml.cs`, `App.Services.cs` | `Program`/`App.Services` são composition root explícito, com bootstrap/UI e wiring; ciclo de vida traduz shutdown e navegação. Não contém casos de uso. O publicador de bootstrap legado foi removido; veja `remocao-auto.md` para o fluxo sem substituto implementado. |
| `WinProvision.Indexer` / namespace de Indexer | Nenhum projeto/pasta/namespace Indexer foi encontrado. Adicionar futuro host fino `WinProvision.Indexer` com entrada/saída de ingestão e composition root; indexação em `Modules.Indexing`, fontes HTTP/Store em adapters e modelo em Contracts.Catalog. |

## Capacidade versus mecanismo: classificação

| Nome aparente | Capacidade funcional? | Mecanismo/adapter ou fronteira correta |
| --- | --- | --- |
| COM | Não é módulo separado: é mecanismo de pacotes WinGet | `Adapters.WinGet.Com` e `.Cli` implementam a mesma porta `IPackageProvider`/capability set declarada em `Contracts.Packages`. Orchestration escolhe por política de Packages; módulos não escolhem concreto. Worker elevado inicia seu composition root no processo autorizado, registra `Modules.Packages` + `Adapters.WinGet.Com` + adapters de processo/elevação exigidos, decodifica request e encaminha ao caso de uso. Resposta é serializada de volta por IPC; regra COM/protocolo comercial fica no módulo/adaptador, não `Program.Main`. |
| LAN | Sim, capacidade de distribuir/instalar pacotes por rede | `Modules.Lan` define autorização, descoberta, validação e workflow. HTTP/TLS, sockets, token/crypto, processo e elevação são adapters. O worker elevado compõe o módulo Lan no processo admin; não é um `Lan.exe` com negócio próprio. |
| Atualizações | Sim, capacidade de verificar, baixar, validar e instalar update em background | `Modules.Updates` dono da política/estado e coordenação; `Adapters.Process`, `Registry`, `FileSystem`, `Elevation`, `Http` fornecem mecanismos; Downloads fornece bytes sob contrato. CLI ou Worker não implementam o workflow. |
| Office | Sim, capacidade de planejar configuração, descobrir manifesto, obter payload, validar/reutilizar/reparar e instalar | `Modules.Office` dono do fluxo de manifesto, plano, seleção de arquivos, hash oficial e publicação do payload; `Modules.Downloads` transfere os pedidos declarados; ODT, HTTP, filesystem, crypto e process são adapters. Office não depende diretamente do módulo Downloads nem de aria2. |

## Protocolo módulo ↔ Downloads para fluxos em várias fases

Uma chamada única com “URL → arquivo” não representa Office: o módulo precisa buscar o manifesto, descobrir componentes, comparar o cache, baixar em paralelo, reparar divergências e produzir progresso/cancelamento de ponta a ponta. O protocolo deve suportar essas rodadas sem acoplar o módulo consumidor ao motor.

**Plano em fases (opção A):** o módulo pede um artefato de manifesto; recebe bytes/localização; interpreta e produz um `DownloadBatch` com itens URL/hash/destino; envia o lote; Downloads retorna resultados por item. Simples de retomar/inspecionar e testar por fase; requer serializar/cachear explicitamente estado entre rodadas.

**Fluxo assíncrono de pedidos (opção B):** módulo entrega um `DownloadPlan` contendo declaração de fases/dependências; um runner de orchestration solicita ao módulo os pedidos da fase seguinte conforme resultados e emite eventos de progresso/cancelamento. Representa bem dependências, mas tende a virar DSL genérica/workflow engine e esconde estado/retries.

**Recomendação: opção A, plano tipado em fases, com operações explícitas e lote concorrente.** Não passar callback que permite ao módulo controlar mecanismo, não introduzir DSL. `Contracts.Downloads` define `DownloadRequest` (`RequestId`, URI, campo hash esperado explícito/ausência declarada, destino lógico e staging, tamanho opcional, identidade do artefato e política de cache), `DownloadBatch`, progresso por item/lote, `DownloadResult` e cancelamento por token. `Contracts.Office` define dados do plano de domínio. `Orchestration.Office` conduz chamadas entre Office e Downloads; ambos os módulos seguem independentes e só falam por DTOs de contratos.

### Exemplo percorrido: payload offline do Office

1. `Modules.Office` pede ao adapter HTTP, por sua porta de manifesto, a versão/metadados oficiais do Office; o adapter devolve documento e identidade/versão. Nenhum módulo depende de `HttpClient`.
2. Office interpreta o manifesto e identifica arquivos de metadado/hash necessários. Produz uma fase `Metadata` contendo pedidos para os arquivos descobertos, cada qual com URL, hash quando o manifesto o define, destino staging e artefato/versão. Orchestration submete um batch a Downloads.
3. `Modules.Downloads` compara staging/cache segundo a política do pedido e devolve para cada artefato `AlreadyVerified`, `NeedsTransfer` ou erro verificável. Não presume arquivo final confiável apenas por existir.
4. Office lê/verifica metadados retornados, calcula arquivos DAT/CAB requeridos e produz fase `Payload`, também como batch (URL, SHA oficial, tamanho se disponível, destino final lógico e staging). Orchestration envia o novo lote.
5. Adapter aria2 baixa pedidos concorrentes; Downloads reporta eventos com identificadores, bytes atuais/esperados, estado e fase genérica (queued/downloading/verifying/completed/failed/canceled). `Orchestration.Office` soma progresso de domínio por pesos/tamanhos conhecidos; sem tamanho, reporta progresso indeterminado. UI recebe snapshot por contrato de Operations; mecanismo aria2 não aparece na UI.
6. Cancelamento propaga do host → Orchestration → token de fase/lote → Downloads → adapter, encerra subprocessos e mantém somente staging retomável que siga política comum. Um pedido cancelado nunca é publicado como válido.
7. Em mismatch de hash, Downloads retorna integridade inválida e preserva o destino publicado anterior; Office solicita nova tentativa/reparo com nova staging e motivo `Repair`, sem sufixo `.viper-*` e sem adapter escolher destino final. Depois de hash oficial validado, Office promove atomicamente o arquivo e registra o artefato concluído. Reuso/reparo são resultados tipados, não branches por arquivo.

## Viper: alcance observado antes de migrar a fatia 1

“Alcançável” significa que o código tem caminho de runtime ativo hoje, não que o proprietário o usou em cada execução. Valor de preferência: `UseViperOfficeDownload` tem default `false` nas preferências e em opções Office. Como o aplicativo não foi publicado, não existe contrato de compatibilidade com valor persistido legado. A UI oferece toggle e o contrato de perfil consegue solicitar `true`, então o caminho Office permanece alcançável.

| Consumidor Viper atual | Valor default / alcance de runtime observado | Ação e evidência |
| --- | --- | --- |
| `Core/Services/WinProvisionApiService.cs` → `ViperEngine.DownloadAsync` | **Sem toggle; alcançável** quando fluxo Own API instala/baixa instalador e cache SHA não tem artefato verificado. `DownloadFileWithViperAsync` é chamada nos métodos de install e download staging. | **MIGRAR** na fatia 1: pedido Downloads com URL + SHA-256 do catálogo, staging, progresso/cancelamento; regra de validação/cache/publicação continua em módulo Catalog/Packages. |
| `Core/Services/RequestRateLimitHandler.cs` → `ViperHttpConnection.ConnectAsync` | **Alcançável por padrão**: `WinProvisionApiService` é registrado pela Store e usa client com handler; o callback Viper fornece conexão HTTP, não operação de download aria2. | **SEPARAR** para `Adapters.Http` (client/rate/conexão). Não migrar conexão HTTP ao adapter aria2; apagar a dependência Viper após todos os callers do handler serem neutros. |
| `Core/Services/Office/OfficeDeploymentToolService.cs` → `DownloadOfficePayloadWithViperAsync` | Default `UseViperOfficeDownload=false`, mas fluxo é **alcançável** com toggle da Settings ou `OfficeInstallOptions.UseViperDownload=true`. Quando ligado, cai para ODT oficial em falha; ramo restringe produto/idioma e implementa metadata → payload em batches. | **MIGRAR** plano por fases para `Modules.Office` + `Modules.Downloads`; remover toggle, propriedade e fallback específico de motor após fluxo aria2/ODT passar contratos. |
| `Core/Services/Office/OfficeViperProgress.cs` | Só construído no ramo Office Viper; **alcançável sob toggle**. | **MIGRAR** agregação de progresso para `Contracts.Operations`/`Orchestration.Office` genérica por item; remover classe e testes com `ViperProgress`. |
| `Core/Services/Office/OfficeOfflinePayload.cs` → `ViperFileIntegrity.ComputeSha256Async` | **Alcançável em runtime** ao verificar/escrever índice de payload offline, independentemente do toggle de download. É hashing de arquivo local, não Viper network transfer. | **SEPARAR** para `Adapters.Cryptography` por porta `Contracts.Integrity`; o Core temporário recebe a porta injetada sem referência ao adapter. Migrar testes de integridade antes de remover Viper. |
| `Core/Services/Office/OfficeDeploymentToolService.cs` `ConnectCallback`, `ViperExistingFilePolicy`, `.viper-part/.json/.lock/.viper-repair`, scratch de hashes | `ConnectCallback` no handler Office só quando o ramo Viper cria cliente; retomada/reparo também só nesse ramo. Caminho Office sem toggle usa ODT. | **MIGRAR** política de reutilização/reparo para DownloadRequest/batch genérico e staging do adapter; remover nomes/arquivos Viper após comprovar retomada/cancelamento e promoção atômica. |
| Preferência e UI: `Store/Services/ApplicationPreferencesService`, `SettingsViewModel.Operations`, `.Portability`, `OfficeViewModel`; campos `UseViperOfficeDownload`, `UseViperDownload` em preferências/perfil | Default false; **alcançável por usuário/import de perfil**. O profile JSON lê opção, não um serviço background automático. | **REMOVER** toggle/fields/locale do app sem migração de valor antigo; os demais campos de plano Office continuam sem noção de motor. |
| `Core.Tests/OfficeOfflineTests`, `OfficeViperProgressTests`, `RequestRateLimitTests`, `Core.Tests.csproj` include de `ViperTestServer.cs`; `Viper.Tests` | Somente testes/build; não são runtime. `ViperTestServer` também usado por `RequestRateLimitTests`. | **MIGRAR** cenários para testes de Contracts/Modules/Adapters e fixture neutra HTTP; remover project/include/namespace/testes Viper após cobertura equivalente. |
| `tests/WinProvision.Store.Smoke/SmokeTest.cs`; `Core.Tests/BackgroundUpdateApplicationTests.cs`, `AotJsonTests.cs`; `README.md`; `WinProvision.Store.sln/.slnx`; `Core.csproj` | Smoke verifica toggle/propagação para `OfficeViewModel`; testes provam persistência/portabilidade e serialização do campo (não chamam o motor em todo caso); README declara uso de Viper em instaladores Own API; solution inclui Viper, CLI e tests; Core.csproj referencia assembly. Runtime: declarações de build/configuração, chamadas de API já descritas acima. | **MIGRAR/REMOVER** smoke para contrato Downloads/Office, retirar asserts do toggle sem preservar defaults antigos, atualizar README, remover entradas de solution e ProjectReference. Nenhuma referência de compilação/publicação pode restar. |
| `WinProvision.Viper.Cli/Program.cs` e projeto `WinProvision.Viper.Cli` | Projeto separado, nenhuma chamada da Store/Core identificada; execução depende de invocação externa não comprovada neste checkout. | **REMOVER** CLI de diagnóstico do produto/repo junto do Viper, após verificar scripts/solução e qualquer caller externo. |
| `WinProvision.Viper` (engine, transport, session, HTTP connection, integrity, contracts) e references/locks | Runtime alcançável pelos consumidores descritos acima; package Core referencia projeto. | **REMOVER** projeto e namespace inteiros após migrações acima, zero `ProjectReference`/PackageReference/includes e busca case-insensitive global sem resultados em source, ignorados, bin e obj. |

## Rota atual dos ícones e eventos 404 (preflight b)

`WinGetManifestIconService` (`Store/Services`) expõe duas rotas distintas. `GetPublishedIconUrl` gera `https://cdn.winprovisionstore.com.br/winget/v2/{partição}/{id-segmentos-escapados}/media/icon.png` (usada como rota direta por Updates/Installed). `ResolveAsync` consulta primeiro `GET https://cdn.winprovisionstore.com.br/winget/v2/{partição}/{id-segmentos}/app.json`, lê `media.icons[0].path` ou `media.icon.path` sob `media/` e valida host HTTPS; sem ícone usa manifesto WinGet e pode retornar uma URL externa `cdn.winget.microsoft.com`. `AsyncImage` baixa a URL selecionada pelo consumidor; imagens Office/catálogo também têm seus próprios caminhos.

Os eventos observados em `app-2026-11-19.jsonl` registram `AsyncImage.Download host=cdn.winprovisionstore.com.br` e HTTP `404`, mas omitem URL, método e ID do pacote. Portanto não é possível associar os eventos existentes a `media/icon.png`, a um caminho derivado de `app.json`, nem afirmar qual SKU falhou. `AsyncImage` tenta `FallbackUrl` local quando configurado; em ausência de fallback, deixa `Image.Source` nulo e `HasContent=false` (área vazia/estado de placeholder do controle consumidor). A rota do ícone de catálogo deve ser mantida como capability/asset request do Catalog/Packages via Downloads; não a tornar rota geral do motor nem inferir que cada 404 veio dela. Telemetria futura precisa correlacionar request ID, rota normalizada e resultado sem expor dados sensíveis.

## Bibliotecas neutras permitidas e padrão transversal

Centralizar configurações em `Directory.Build.props` (TFM, nullable, analyzers, warnings, AOT/trimming policy, deterministic builds) e versões NuGet em `Directory.Packages.props` com `ManagePackageVersionsCentrally=true`. Regras de analyzer e baseline comum vivem em `Directory.Build.props`/`.editorconfig`; nenhum módulo define supressão local de arquitetura.

Bibliotecas neutras permitidas: BCL .NET (`System.*`, excluindo APIs de plataforma/I/O proibidas por camada); `Microsoft.Extensions.DependencyInjection.Abstractions` somente para wiring do composition root; `Microsoft.Extensions.Logging.Abstractions` para contrato de logging; `System.Text.Json` com source-generated contexts. Nenhuma outra biblioteca NuGet transversal é automaticamente permitida: inclusão exige versão central no `Directory.Packages.props` e aprovação explícita na matriz arquitetural comum, válida para uma camada inteira (sem exceção pontual por classe). WinUI/Windows App SDK, Registry, Credential Manager, `HttpClient` concreto, Process, sockets, filesystem e P/Invoke ficam em Adapters (WinUI apenas no host Store). Não permitir “Common”, “Utilities” ou pacote transversal que crie dependências laterais.

Enforcement: **BannedApiAnalyzers** proíbe APIs de I/O/mecanismo em Contracts, Modules, Orchestration e Hosts; testes de arquitetura verificam referências e namespaces; teste “host sem lógica” verifica chamadas de entrypoint por AST. Matriz de camadas é declarada uma vez, sem allowlist por arquivo/tipo. Exemplo de regra uniforme por camada: `Contracts.* : forbid all project references except Contracts.* and approved BCL`; `WinProvision.Modules.* : forbid reference to WinProvision.Adapters.* | WinProvision.Modules.* | WinProvision.Store | WinProvision.Cli | WinProvision.Worker | WinProvision.Indexer; ban System.IO.*, System.Net.*, System.Diagnostics.Process, Microsoft.Win32.Registry`; `WinProvision.Orchestration.* : forbid adapters and I/O APIs`; `WinProvision.Store | WinProvision.Cli | WinProvision.Worker | WinProvision.Indexer : forbid direct domain-module calls and System.Diagnostics.Process.Start, System.Net.Http.HttpClient, Microsoft.Win32.Registry; only the composition root may reference concrete Modules/Adapters, all runtime commands go through Orchestration`. Somente os projetos classificados `WinProvision.Adapters.*` podem usar APIs de mecanismo; exceções por método/tipo não existem.

## Evitar que Orchestration vire outro Core

Orchestration contém somente workflows nomeados que conectam contratos de módulos (por exemplo “instalar pacote do catálogo”, “gerar backup de perfil”, “aplicar perfil offline”). Não contém entidades centrais, repositório global, serviços utilitários, política de cada domínio, parser, acesso a I/O ou estado singleton. Separar projetos/namespaces por área (`Orchestration.Packages`, `.Profiles`, `.Updates`, `.Office`, `.Backup`, `.Catalog`) e Contracts por domínio acima; cada módulo referencia **somente** seu contrato de área e contratos transversais explicitamente necessários (por exemplo `Contracts.Downloads` para o módulo Office apenas se a sua API realmente precisar expor tipos Downloads; preferência: Orchestration medeia por DTOs para não introduzir dependência de módulo). Composition root em cada host liga áreas. Se Orchestration de uma área começar a conter regra/política, essa regra volta ao módulo dono. Projeto único só seria seguro se separação de namespaces e dependências fosse mecanicamente aplicada; a proposta prefere projetos por área para que o grafo de assembly imponha a regra.

## Árvore proposta de projetos e pastas

```text
src/
  Contracts/
    WinProvision.Contracts.Downloads/      # request, progresso, cancelamento, resultado/hash
    WinProvision.Contracts.Packages/       # pacote, provider-neutral request/result/porta
    WinProvision.Contracts.Catalog/        # catálogo, busca, instalação/manifesto neutros
    WinProvision.Contracts.Profiles/       # perfil/provisionamento/coleções
    WinProvision.Contracts.Lan/            # pedido/resultado/progresso LAN
    WinProvision.Contracts.Backup/         # backup local/remoto e token por abstração
    WinProvision.Contracts.Operations/     # operação, histórico, status/progresso
    WinProvision.Contracts.Updates/        # update request/result/run state
    WinProvision.Contracts.Office/          # plano, artefato e progresso Office
    WinProvision.Contracts.Integrity/       # hash/verificação de bytes e artefatos
    WinProvision.Contracts.Observability/   # logs/crash/diagnóstico sem sinks
    WinProvision.Contracts.Notifications/   # avisos/notificações sem framework UI

  Modules/
    WinProvision.Modules.Downloads/         # capacidade de transferência, sem motor/HTTP/processo
    WinProvision.Modules.Packages/           # capacidade WinGet; portas CLI e COM são a mesma
    WinProvision.Modules.Catalog/            # catálogo/API própria e busca
    WinProvision.Modules.Profiles/           # perfis, export/import, provisionamento
    WinProvision.Modules.Backup/             # backup local/Gist/orquestração de tokens
    WinProvision.Modules.Operations/         # fila, execução, histórico e apresentação sem UI
    WinProvision.Modules.Updates/            # atualização agendada/deferred
    WinProvision.Modules.Office/              # planejamento, manifesto, cache/reparo Office
    WinProvision.Modules.Lan/                 # capacidade de instalação LAN
    WinProvision.Modules.Indexing/            # construção/atualização de índices e catálogos
    WinProvision.Modules.Notifications/       # política e conteúdo de notificações
    WinProvision.Modules.Logging/             # política de eventos/diagnósticos, sem sinks

  WinProvision.Adapters.Aria2/             # executável aria2c, protocolo, processo e conversão de resultado
  WinProvision.Adapters.Http/              # HTTP genérico, clientes, retry de transporte
  WinProvision.Adapters.FileSystem/        # staging, leitura/escrita e publicação atômica
  WinProvision.Adapters.Cryptography/      # hash local e verificação criptográfica
  WinProvision.Adapters.Registry/          # registro Windows
  WinProvision.Adapters.Process/           # criação/controle de processos
  WinProvision.Adapters.Elevation/         # integração com helper/elevação e segurança de fronteira
  WinProvision.Adapters.WinGet.Cli/        # implementação IPackageProvider por WinGet CLI
  WinProvision.Adapters.WinGet.Com/        # implementação da MESMA IPackageProvider por WinGet COM

  Orchestration/
    WinProvision.Orchestration.Downloads/  # fluxo declarativo de transferência
    WinProvision.Orchestration.Packages/   # casos compostos que usam pacote/catalog/download
    WinProvision.Orchestration.Catalog/    # composição de descoberta e consulta
    WinProvision.Orchestration.Profiles/   # compõe perfil, pacote e backup
    WinProvision.Orchestration.Backup/     # composição dos contratos de backup
    WinProvision.Orchestration.Updates/    # fluxo coordenado de atualização
    WinProvision.Orchestration.Office/     # coordena fases Office com Downloads
    WinProvision.Orchestration.Lan/        # fluxo LAN atravessando auth/worker

  WinProvision.Store/                      # host UI: apresentação, tradução e composition root
  WinProvision.Cli/                        # host terminal: argv/stdin/output e composition root
  WinProvision.Worker/                     # host elevado: IPC/elevation e encaminhamento a módulos
  WinProvision.Indexer/                    # host de indexação: entrada, composição e saída

tests/
  WinProvision.Architecture.Tests/         # regras de dependência/host
  WinProvision.Contracts.Tests/
  WinProvision.Modules.*.Tests/
  WinProvision.Adapters.*.Tests/
  WinProvision.Hosts.Process.Tests/        # contrato executável observado por processo
```

Cada pasta de capacidade pode conter subpastas `Contracts` (somente no projeto Contracts), `Application`/`Policies` dentro do módulo, e implementação de mecanismo somente em `Adapters`. Os nomes finais podem mudar; fronteiras e grafo são os requisitos. “Biblioteca por capacidade” significa que COM, LAN, Updates, Downloads etc. não ficam dentro de Store/CLI/Worker e não dependem uns dos outros. Orquestração pode chamar mais de um módulo.

## Regras de dependência e enforcement

1. `Contracts` não referencia projeto de implementação, framework de UI, sistema de arquivos, rede, registro, processo ou elevação. DTOs são valores explícitos e interfaces não fazem I/O.
2. `Modules.*` podem referenciar apenas os assemblies `Contracts.*` da área declarados em sua própria API e bibliotecas neutras aprovadas. Não podem referenciar `Hosts.*`, `Adapters.*` nem outro `Modules.*`. Dependências funcionais entre capacidades passam por Orchestration; isso é validado por projeto/assembly, não apenas pelo namespace.
3. `Adapters.*` referenciam `Contracts` e bibliotecas de plataforma. Nunca referenciam Store, CLI, Worker, Indexer ou regras de módulo.
4. `Orchestration.*` é dividido por área e referencia apenas seus `Contracts.*` e módulos daquela composição. Não referencia adapters concretos nem outros projetos de Orchestration; não instancia dependências. Recebe interfaces e executa apenas a sequência de caso de uso entre módulos. Protocolos UI/CLI e I/O ficam fora.
5. Cada Host tem **um** composition root (no Store: `App.Services`; nos demais hosts, um arquivo/função composition root nomeado). Esse root é o único local que instancia/adiciona contratos, orquestração, módulos e adapters concretos. Fora dele, hosts traduzem entrada/saída, ciclo de vida e mensagens. O teste “host sem lógica” reprova regra/política, retry de negócio, seleção de mecanismo, parse de manifesto, validação funcional ou chamada direta a `HttpClient`, `Process.Start`, Registry APIs ou lógica COM/LAN/update em host.
6. COM, LAN e background update pertencem a `Modules.*`; o Worker elevado é só transporte/segurança de processo. `Main` de qualquer host não executa esses fluxos.
7. Módulos que precisam de arquivo declaram `DownloadRequest` (URL, campo explícito de hash esperado — ou ausência explícita quando a origem não fornece hash —, destino/escopo e política funcional). Ausência de hash é dado visível ao contrato e nunca decisão escondida do adapter. Módulos não conhecem aria2, HTTP, processos, `Viper`, argumentos de motor ou pastas de instalação concretas. Downloads recebe o pedido via Orchestration e retorna resultado verificável.

Imposição no build: testes de arquitetura percorrem todas as assemblies/projetos e rejeitam namespaces/referências proibidas; uma verificação MSBuild/Roslyn falha se Host fora do composition root invocar APIs de I/O/plataforma ou se houver `ProjectReference` fora da matriz permitida. A matriz permitida fica declarada uma vez em arquivo de arquitetura testável, sem listas de exceção por projeto/tipo. Adicionar um projeto exige classificar sua camada nessa matriz. CI executa os testes antes de build/publish; qualquer supressão pontual é proibida. Adicionar smoke de hosts: iniciar processo com protocolo conhecido e verificar resultado, sem chamar suas funções internas diretamente.

## Migração em fatias verticais compiláveis

Cada fatia precisa compilar solução e testes de sua capacidade, ter teste de contrato e manter um host executável ao final. Não fazer “extração em massa” sem estado compilável entre fatias.

1. **Downloads + aria2c e remoção de Viper (primeira fatia), com preflight obrigatório nesta ordem:** **(a)** analisar cada consumidor Viper da tabela de alcance, incluindo default e caminho alcançável em runtime; classificar/remover, migrar ou separar pela função, não pelo nome do arquivo; **(b)** registrar a rota do ícone de catálogo e limites dos 404 como no preflight acima; **(c)** somente depois migrar os consumidores Viper vivos para pedir URL/hash/destino via contratos e usar Downloads. Manter hash de domínio/publicação atômica com o módulo dono do artefato; o motor só transfere. Como API própria e Office ainda estão em Core nesta fatia, admitir uma ponte temporária em `Core` que dependa somente de `Contracts.Downloads` e `Contracts.Integrity` e chame portas injetadas; o composition root do host injeta implementações. Não manter Viper como fallback/ponte, não permitir Core conhecer aria2/adapters e não pôr composição no Core. A ponte sai quando `WinProvisionApiService` e `OfficeDeploymentToolService` migrarem por inteiro para `Modules.Catalog`/`Modules.Office`; isso pode ser fatia subsequente, mas deve ter compilação intermediária. RequestRateLimit troca Viper socket callback por `Adapters.Http`; hash local troca para `Adapters.Cryptography`. Remover toggle/configuração Viper, `.viper-*`, projetos/CLI/testes/referências/includes/locks/notices após os consumidores passarem a contratos neutros. Fatia 1 fecha sem nenhum assembly/código executável Viper, busca case-insensitive limpa e solution/tests compiláveis.
2. **Contratos e desaparecimento do Core.** Mover tipos sem I/O e portas para `Contracts.*`; extrair cada serviço/folder do inventário completo para área dona, quebrar a dependência circular Core ↔ PackageManagement e apagar `WinProvision.Core`/namespace sem resíduo. A ponte temporária de downloads também é removida quando seus dois últimos consumidores deixam Core. Preservar testes por comportamento de módulos e adaptadores.
3. **WinGet e COM.** Extrair lógica de negócio/COM para módulos C#; provider COM e CLI viram adaptadores. Integrar autorização pelo contrato de elevação, sem expor protocolo do worker aos módulos.
4. **LAN, Office e Updates.** Extrair cada capacidade de serviços do Core/CLI/Store para módulo próprio, substituindo chamadas diretas de processo/HTTP/registro por portas/adaptadores. Migrar junto seus testes e casos de retry/progresso.
5. **Orquestração e hosts finos.** Criar exatamente um composition root por host; mover casos de uso dos `Program.Main`, ViewModels e serviços de host para Orchestration/Modules. Converter worker elevado, CLI, Store e Indexer para cascas finas, cada uma com teste de processo/contrato.
6. **Gate de arquitetura.** Ativar enforcement obrigatório em CI, remover código de transição e referências concretas restantes; validar builds Debug/Release/AOT e os contratos de cada host antes de marcar a arquitetura adotada.

## Relação com propostas existentes

`cli-desativacao.md` e `downloads-arquitetura.md` são análises subordinadas a este documento: CLI interativa atual é descartada/reformulada do zero; workers COM/LAN/Updates migram a módulos C# e host Worker fino. A primeira fatia é a substituição de Viper pela camada de downloads aria2, não uma alteração isolada de publicação do CLI. Esta proposta não implementa nem aprova distribuição/licença do binário aria2; a política do executável deve ser decidida antes de empacotá-lo.


## Alternativas de contratos por capacidade

A matriz abaixo deve ser a fonte única de permissão de referências entre assemblies de contratos (por exemplo `architecture/contracts-matrix.json`). Testes de arquitetura leem essa matriz; projetos não devem declarar referências laterais fora dela. A estrutura fica organizada por capacidade, e o script `scripts/New-Capability.ps1 -Name <Cap>` gera pastas, projetos, testes e entradas da matriz sem código de negócio.

### Opção A — um Contracts compartilhado

`WinProvision.Contracts` contém todos os DTOs/portas. É a menor topologia, facilita mudanças coordenadas e tende a reduzir nós no restore/build. Porém cada módulo pode compilar contra contratos alheios; isso aumenta acoplamento de compilação e amplia o conjunto de tipos acessíveis como raízes de serialização/reflection. AOT ainda pode eliminar tipos não usados, mas isso depende de referências, anotações e source generation, portanto não garante binário menor.

### Opção B — contratos por capacidade e Kernel pequeno (recomendada)

Cada capacidade possui um único assembly `<Cap>.Contracts`, com subpastas `Requests`, `Results`, `Events`, `Ports` e `Serialization`; não se cria um projeto por pasta. Módulos e adapters referenciam apenas contratos de suas capacidades declaradas. Estrutura: `src/Capabilities/<Cap>/{<Cap>.Contracts,Modules.<Cap>,Orchestration.<Cap>,Adapters.*}`. O `WinProvision.Kernel` é separado e pequeno; admite apenas primitivas técnicas sem conceito de negócio, após teste demonstrar uso por pelo menos três capacidades. A regra de admissão é testável e reprova contratos de negócio no Kernel ou tipos não compartilhados por três capacidades.

A lista de capacidades inicial (Downloads, Packages, Catalog, Profiles, Backup, Operations, Updates, Office, Integrity, LAN, Observability e Notifications) gera 12 projetos de contratos mais Kernel: 13 assemblies/projetos contra 1 no Contracts único (acréscimo de 12 projetos). Isso adiciona nós ao restore e à avaliação MSBuild e pode aumentar o build inicial; o custo exato depende do cache e deve ser medido em CI com build limpo e incremental. AOT não recebe benefício automático: fronteiras menores permitem source-generated JSON contexts e referências mais estreitas, mas precisa ser confirmado comparando publish trimming/AOT, avisos IL e tamanho/tempo reais. A modularidade por capacidade reduz dependências acidentais e churn de compilação.

**Recomendação:** opção B, coerente com isolamento por capacidade e regra de referência explícita. O proprietário decide; se a medição de build/AOT mostrar custo desproporcional, a opção A permanece válida.

### Matriz e enforcement

`architecture/contracts-matrix.json` declara uma vez cada aresta permitida entre contratos e quais módulos podem consumi-los. Testes de arquitetura inspecionam `ProjectReference` e namespaces (incluindo dependências transitivas vedadas), com `BannedApiAnalyzers` para APIs proibidas. `New-Capability.ps1` cria a árvore, arquivo de projeto, teste de arquitetura e uma entrada inicial da matriz; nenhuma inclusão manual pontual de referência é aceita. Exemplo: `Modules.Office → Office.Contracts, Downloads.Contracts, Kernel`; uma referência `Modules.Office → Backup.Contracts` falha no teste até a matriz ser deliberadamente revisada. Kernel só é referenciável por capacidades que comprovem a regra dos três consumidores; nunca por host como depósito de utilidades.

## Auditoria dos restos WPF/WPF-UI e projetos antigos

A busca no checkout por `UseWPF`, `PresentationFramework`, `WPF-UI`, `Wpf.Ui`, pacotes WPF e recursos próprios WPF não encontrou uso em projeto ou aplicação. Os `using System.Windows.Input` encontrados usam a abstração `ICommand`, também consumida por código WinUI; não são evidência de framework WPF. Portanto não há artefato WPF confirmado a classificar para remoção sem risco de apagar API compartilhada. Projetos antigos efetivamente identificados permanecem marcados **REMOVER após migração** nas linhas do inventário acima; não foram apagados nesta revisão. O helper de elevação em `Tool/gsudo` é runtime compartilhado e não foi classificado como legado descartável.
