# Avisos e Licenças de Terceiros (Third-Party Notices)

O código-fonte original do **WinProvision.Next** é licenciado sob a **MIT License** (ver `LICENSE`).
Todo código adaptado de projetos da comunidade sob licença permissiva e todos os utilitários distribuídos na pasta `Tools/` mantêm seus direitos autorais, avisos e licenças originais conforme listado abaixo.

## 1. Código e Padrões Adaptados (Compatíveis com MIT)

- **UniGetUI (`Devolutions/UniGetUI` / `marticliment/UniGetUI`)**
  - Copyright (c) 2025 Martí Climent — **MIT License**.
  - Origem: https://github.com/Devolutions/UniGetUI/blob/main/LICENSE
  - Escopo de reuso autorizado: parsers de saída de CLI (`store.exe`, `winget.exe`, `choco.exe`), detecção de lock `Global\_MSIExecute` (`WindowsInstallerLock`), reconciliação ARP (`Uninstall` registry), cliente NuGet V3/V2 e fluxos de reparo de gerenciadores. Todo arquivo C# que portar ou adaptar algoritmos do UniGetUI DEVE manter cabeçalho de atribuição ao autor original.

  - **Ícones das listas (BLOCO-193)**: `src/WinProvision.Gui/Shared/Models/PackageIcons.cs` ← carregamento preguiçoso e LRU de `UniGetUI.Avalonia/Models/PackageCollections.cs`, com cabeçalho de atribuição.

  - **Extensões (BLOCO-63)**, com cabeçalho de atribuição no topo de cada arquivo:
    - `src/Extensions/Extensions.GitRepositories/{GitError.cs,Services/GitRunner.cs,Operations/GitRepositoryService.cs}` ← `UniGetUI.Extensions.GitRepositories/`.
    - `src/WinProvision.Contracts/Extensions/GitContracts.cs` ← `UniGetUI.Extensions.GitRepositories/GitModels.cs`.
    - `src/WinProvision.Core/WindowsUpdate/WindowsUpdateAgent.cs`, `src/WinProvision.Contracts/Extensions/WindowsUpdateContracts.cs` e `src/Extensions/Extensions.Drivers/` ← `UniGetUI.Extensions.Drivers/` (scripts WUA e modelos).

  - **Agent Skills (BLOCO-64)**:
    - `src/Vendor/Devolutions.AgentSkills/` ← `UniGetUI.AgentSkills` (Devolutions, MIT), sem alterações; ver `LICENSE` na pasta.
    - `src/Extensions/Extensions.AgentSkills/` ← `UniGetUI.Extensions.AgentSkills/`, com cabeçalho de atribuição; `Translations.cs` vem de `Languages/lang_pt_BR.json`.
    - Dependência nova: **YamlDotNet** (MIT — Copyright (c) Antoine Aubry e colaboradores).
  - **Ativação de extensões (BLOCO-65)**: `Features/Settings/Pages/ExtensionsPage.axaml` e a barra lateral seguem `ExtensionsHomepage`/`AppExtensions` do UniGetUI.
  - **Página "Mais" (BLOCO-67)**: `Features/More/MoreView.axaml(.cs)` ← `Views/Pages/MorePage`; `Shell/Navigation/NavigationDrag.cs` ← `Infrastructure/DragGhost.cs`, `EdgeAutoScroller.cs` e `NavigationDropTargets.cs`; o arraste da `SidebarView` e as regras de `NavigationPageOrder` foram adaptados em `Shell/`.

  - **Download de instaladores (BLOCO-116)**: `src/WinProvision.Core/Download/InstallerFileNaming.cs` ← `UniGetUI.Core.Tools/InstallerFileNaming.cs` e `src/WinProvision.Core/Download/InstallerDownloadPolicy.cs` ← `UniGetUI.Core.Tools/InstallerDownloadLocation.cs`, com cabeçalho de atribuição.

  - **Variáveis de ambiente nas opções de instalação (BLOCO-118)**: `src/Platform/Platform.InstallOptions/EnvironmentVariableExpander.cs` ← `InstallOptionsFactory._expandEnvironmentVariables` do UniGetUI, com cabeçalho de atribuição.

  - **Gerenciar atalhos (BLOCO-119)**: `src/WinProvision.Gui/Features/Shortcuts/{ShortcutVerdictStore,ShortcutManager,ManageShortcutsDialog}.cs` e a regra de `ShortcutWatcher.Decide` ← `DesktopShortcutsDatabase`, `StartMenuShortcutsDatabase` e `ManageShortcutsViewModel` do UniGetUI (veredito manter/excluir), com cabeçalho de atribuição.
  - **Pastas do Menu Iniciar (BLOCO-120)**: `src/WinProvision.Gui/Features/Shortcuts/{StartMenuFolderStore,StartMenuRelocator}.cs` ← `StartMenuShortcutsDatabase` do UniGetUI (regras pacote→pasta, correspondência atalho↔pacote, mover sem sobrescrever, limpar na desinstalação), com cabeçalho de atribuição. Fora do porte: fila de pendentes e renomear atalhos.

  - **Arquivos portados (BLOCO-01)**, com cabeçalho de atribuição no topo de cada arquivo:
    - `src/WinProvision.Core/WindowsApi/WindowsInstallerLock.cs` ← `UniGetUI.PackageEngine.Managers.WinGet/Helpers/WindowsInstallerLock.cs`.
    - `src/WinProvision.Core/Storage/ArpRegistryReader.cs` ← `UniGetUI.PackageEngine.PackageManagerClasses/Manager/Helpers/ArpRegistryHelper.cs`.

  - **Arquivos portados (BLOCO-03)**, com cabeçalho de atribuição no topo de cada arquivo:
    - `src/WinProvision.Engine.Base/Parsing/ProgressLineCollapser.cs` ← `UniGetUI.PackageOperations/ProgressLineCollapser.cs` (lógica de dobragem de linhas de progresso; tipo de linha próprio).

  - **Arquivos portados (BLOCO-04)**, com cabeçalho de atribuição no topo de cada arquivo:
    - `src/Providers/WinGet/WinGet.Bootstrap/WinGetBootstrap.cs` ← `UniGetUI.PackageEngine.Managers.WinGet/WinGetRepair.cs` (sequência de reparo: atualização de sources com reset condicional, reinstalação via `Microsoft.WinGet.Client` / `Repair-WinGetPackageManager` e `Reset-AppxPackage`; adaptada para `-EncodedCommand` com re-verificação).

  - **Arquivos portados (BLOCO-07)**, com cabeçalho de atribuição no topo de cada arquivo:
    - `src/WinProvision.Engine.Base/Parsing/BoxDrawingTableParser.cs` ← `UniGetUI.PackageEngine.Managers.MicrosoftStore/MicrosoftStoreOutput.cs` (`ParseBoxTable` e helpers de tabela com caixa, fusão de células quebradas).
    - `src/Providers/MicrosoftStore/MicrosoftStore.Catalog/StoreCatalog.cs` ← `MicrosoftStoreOutput.cs` (`ParseShow`, `ParseKeyValues`, seções de `store show`).
    - `src/Providers/MicrosoftStore/MicrosoftStore.Catalog/StoreProductIdLookup.cs` ← `UniGetUI.PackageEngine.Managers.MicrosoftStore/Internal/MicrosoftStoreCatalog.cs` (`LookupProductId`, `BuildFamilyLookupUrl`, `ParseFamilyLookupResponse`, `DownloadString`; versão assíncrona sem o cache genérico).
    - `src/Providers/MicrosoftStore/MicrosoftStore.Inventory/StoreInventory.cs` ← `MicrosoftStoreOutput.cs` (`ParseInstalled`, `ParseUpdates`).
    - `src/Providers/MicrosoftStore/MicrosoftStore.Inventory/InstalledAppxIndex.cs` ← `UniGetUI.PackageEngine.Managers.MicrosoftStore/Internal/InstalledAppxIndex.cs` (leitura do AppModel, índice com TTL e resolução de nomes localizados `ms-resource:`/`@{...}` via `SHLoadIndirectString`).
    - Fixtures de `tests/WinProvision.Providers.Tests/MicrosoftStoreTests.cs` ← `UniGetUI.PackageEngine.Tests/Fixtures/MicrosoftStore/` (saídas do `store.exe`, copiadas e recortadas onde indicado).

  - **Arquivos portados (BLOCO-08)**, com cabeçalho de atribuição no topo de cada arquivo:
    - `src/Providers/MicrosoftStore/MicrosoftStore.Installer/StoreOperationOutput.cs` ← `MicrosoftStoreOutput.cs` (`EvaluateOperationOutput`, `IsErrorLine`, `MentionsPurchaseRequired`) e `MicrosoftStore.cs` (códigos de autoatualização `0xC000013A`, `0x40010004` e `1067`).
    - Não é porte: `WinRtAppxPackageRemover.cs` usa a API WinRT `PackageManager.RemovePackageAsync` conforme a especificação do BLOCO-08. O UniGetUI remove o pacote com `Remove-AppxPackage`, e essa diferença é deliberada.

  - **Formatos de bundle (BLOCO-10)**, com cabeçalho de atribuição no topo do arquivo:
    - `src/WinProvision.Engine.Base/Bundles/PackageBundleCodec.cs` ← formato `.ubundle` de `UniGetUI.PackageEngine.Serializable/SerializableBundle.cs` e `SerializablePackage.cs` (esquema JSON, `export_version` 3, campos `Id`/`Name`/`Version`/`Source`/`ManagerName`). Apenas o formato de dados foi reproduzido; nenhum código foi copiado.

  - **Arquivos portados (BLOCO-19)**, com cabeçalho de atribuição no topo do arquivo:
    - `src/WinProvision.Core/WindowsApi/RestartManagerLockDetector.cs` ← `UniGetUI.PackageEngine.Operations/LockedFiles/RestartManager.cs` (fluxo `RmStartSession` → `RmRegisterResources` → `RmGetList` com `ERROR_MORE_DATA` → `RmEndSession`). Reimplementado com CsWin32 em vez de `DllImport` manual.

  - **Referência de desenho (BLOCO-25)**: `src/Platform/Platform.CloudBackup/` foi escrito do zero, inspirado nos conceitos de `GitHubCloudBackupService` e `LocalBackupManager` do UniGetUI (MIT — Copyright (c) 2025 Martí Climent). Nenhum código-fonte foi copiado. O pacote de programas usa o `PackageBundleCodec` já portado no BLOCO-10.

  - **Interface gráfica — UniGetUI.Avalonia (BLOCO-31)**, MIT — Copyright (c) 2025 Martí Climent. Origem: `src/UniGetUI.Avalonia/` do repositório `Devolutions/UniGetUI`. Portes literais com adaptações mínimas (`UniGetUI`/`Devolutions` → `WinProvision Store`, remoção de código exclusivo de macOS/Linux, sem serviços do `UniGetUI.Core`). Cada arquivo traz cabeçalho de atribuição:
    - `src/WinProvision.Gui/Shared/Styles/Styles.Common.axaml` ← `Assets/Styles/Styles.Common.axaml`.
    - `src/WinProvision.Gui/Shared/Styles/Styles.ScrollBars.axaml` (+ `.axaml.cs`) ← `Assets/Styles/Styles.ScrollBars.axaml`.
    - `src/WinProvision.Gui/Shared/Styles/Styles.WindowsMica.axaml` (+ `.axaml.cs`) ← `Assets/Styles/Styles.WindowsMica.axaml`; aplicado somente no Windows 11.
    - `src/WinProvision.Gui/Shared/Controls/SvgIcon.cs` e `StatusBadge.cs` ← controles base de `Views/Controls/`.
    - `src/WinProvision.Gui/Shared/Controls/Settings/SettingsCard.cs` ← `Views/Controls/Settings/SettingsCard.cs`. Remoção da lógica de cantos do macOS (`MacGlassWindowHelper`); textos traduzíveis trocados por literais em pt-BR.
    - `src/WinProvision.Gui/Shell/MainWindow.axaml` ← `Views/MainWindow.axaml`. Sem o estilo de vidro do macOS, sem `NavFlyout`, camada modal, toasts, popup de sugestões, `GridSplitter` e extensões `t:Translate`. Navegação e barra de operações ligadas ao `MainWindowViewModel`.
    - `src/WinProvision.Gui/Shell/MainWindow.axaml.cs` ← `Views/MainWindow.axaml.cs` (reescrito; o original depende do `UniGetUI.Core`).
    - `src/WinProvision.Gui/Shell/SidebarView.axaml` (+ `.axaml.cs`) e `NavItem.cs` ← estrutura do rail lateral de `MainWindow.axaml`, consolidada em um único controle.
    - `src/WinProvision.Gui/App.axaml`, `App.axaml.cs`, `Program.cs` e `app.manifest` ← inspirados em `App.axaml`, `App.axaml.cs`, `Program.cs` e `app.manifest` do `UniGetUI.Avalonia`.
    - Aviso: o `MainWindowViewModel` e o `OperationItemViewModel` são escritos do zero sobre o histórico do `WinProvision.Orchestration`; não copiam código do ViewModel original do UniGetUI.

    - **Infraestrutura da página de pacotes (BLOCO-32a)**, MIT — Copyright (c) 2025 Martí Climent. Cada arquivo traz cabeçalho de atribuição:
      - `src/WinProvision.Gui/Shared/ViewModels/PackagesPageViewModel.cs` ← `ViewModels/SoftwarePages/PackagesPageViewModel.cs` (membros públicos de contrato com o XAML; carregamento, filtro, ordenação, seleção e árvore de fontes reescritos sobre `PackageRow`; sem ícones remotos, preferências persistidas nem preloads).
      - `src/WinProvision.Gui/Shared/Models/PackageRow.cs` ← `PackageWrapper` (placeholders de colunas ainda não ligadas ao motor).
      - `src/WinProvision.Gui/Shared/Models/ObservablePackageCollection.cs` ← `ObservablePackageCollection` (ordenação e estado geral da seleção).
      - `src/WinProvision.Gui/Shared/Models/PageModels.cs` ← `ToolbarEntry`, `SourceTreeNode`, `PackagesPageData`, `SearchMode`, `PackageViewMode`, `SubtitleSegment`.
      - `src/WinProvision.Gui/Shared/MarkupExtensions/TranslateExtension.cs` ← `MarkupExtensions/TranslateExtension.cs` (tradução estática pt-BR).
      - `src/WinProvision.Gui/Shared/Converters/ScaleClampConverter.cs` ← `Converters/ScaleClampConverter.cs`.
    - **AbstractPackagesPage (BLOCO-32b)**, MIT — Copyright (c) 2025 Martí Climent:
      - `src/WinProvision.Gui/Shared/AbstractPackagesPage.axaml` ← `Views/SoftwarePages/AbstractPackagesPage.axaml` (ícones trocados por Microsoft Fluent, MIT; `t:Translate` mantido).
      - `src/WinProvision.Gui/Shared/Controls/FilterPane.axaml` ← painel de filtros do mesmo `AbstractPackagesPage.axaml`, extraído em controle próprio (BLOCO-69).
      - `src/WinProvision.Gui/Shared/Controls/PageToolbar.axaml` ← barra superior do mesmo `AbstractPackagesPage.axaml`, extraída em controle próprio (BLOCO-70).
      - `src/WinProvision.Gui/Shared/AbstractPackagesPage.axaml.cs` ← `AbstractPackagesPage.axaml.cs` e `src/WinProvision.Gui/Shared/AbstractPackagesPage.DetailsPane.cs` ← `AbstractPackagesPage.DetailsPane.cs` (sem MainWindow, Settings, exportação CSV, copiar link e PackageDetailsWindow).
      - `src/WinProvision.Gui/Shared/Interfaces/PageInterfaces.cs`: interfaces de atalhos, ciclo de vida e busca (reescritas; contrato mínimo).
      - `src/WinProvision.Gui/Shared/Controls/ToolbarOverflowPanel.cs` e `PackageRowControls.cs`: controles usados pelo XAML, reescritos (overflow de barra; marcadores de carregamento de ícone/valor ainda sem comportamento).
      - `src/WinProvision.Gui/Shared/Extensions/ObservableActionExtensions.cs`: adaptador de `IObservable<T>` para delegado.
    - **DiscoverSoftwarePage (BLOCO-32c)**, MIT — Copyright (c) 2025 Martí Climent:
      - `src/WinProvision.Gui/Features/Discover/DiscoverSoftwarePage.cs` ← `Views/SoftwarePages/DiscoverSoftwarePage.cs` (sem categorias nem catálogo; busca, recarregar e instalar seleção ligados ao `MultiProviderOrchestrator`; detalhes e opções de instalação adiados para o BLOCO-34).
      - `src/WinProvision.Gui/Features/Discover/DiscoverPackagesService.cs`: escrito para o WinProvision (sem equivalente no UniGetUI); busca, instalação e caminho de ícone do `BoundedIconCache`.
      - `src/WinProvision.Gui/Shell/MainWindowViewModel.cs` e `MainWindow.axaml(.cs)`: busca global (Enter e botão) enviada à página Descobrir; a janela hospeda a página.
      - Ícones: Microsoft Fluent UI System Icons (MIT), mesma origem dos ícones já listados (`Platform.Icons`).
    - **Provedores na GUI (BLOCO-32c)**: `src/WinProvision.Orchestration/DefaultProviderRegistry.cs` espelha a parte de provedores de `WinProvision.Cli/Runtime/CliComposition.cs`, sem LAN. Escrito para o WinProvision.
    - **Páginas Atualizações e Instalados (BLOCO-33)**, inspiradas no UniGetUI (MIT — Copyright (c) 2025 Martí Climent):
      - `src/WinProvision.Gui/Features/Updates/UpdatesSoftwarePage.cs`: estrutura inspirada em `Views/SoftwarePages/SoftwareUpdatesPage.cs` (atualizar seleção, atualizar tudo com confirmação, ignorar seleção); código escrito para o WinProvision. Detalhes e opções adiados para o BLOCO-34.
      - `src/WinProvision.Gui/Features/Updates/UpdatesPackagesService.cs`, `IgnoredUpdatesStore.cs`: escritos para o WinProvision. Ignorar grava a versão nova em `ignored-updates.json` (JSON com source generator).
          - `src/WinProvision.Gui/Features/Installed/InstalledSoftwarePage.cs`: estrutura inspirada em `Views/SoftwarePages/InstalledPackagesPage.cs` (desinstalar seleção com confirmação e exportar CSV); código escrito para o WinProvision. Detalhes e opções adiados para o BLOCO-34.
      - `src/WinProvision.Gui/Features/Installed/InstalledPackagesService.cs`, `src/WinProvision.Gui/Shared/Models/PackageCsvWriter.cs`: escritos para o WinProvision.
    - **Diálogos e operações (BLOCO-33)**: `src/WinProvision.Gui/Shared/Dialogs/MessageDialog.cs` e `Shared/Models/PackageOperationOutcome.cs` escritos para o WinProvision (sem equivalente direto no UniGetUI).
    - **Coleções, detalhes e opções (BLOCO-34)**, inspirados no UniGetUI (MIT — Copyright (c) 2025 Martí Climent):
      - `src/WinProvision.Gui/Features/Bundles/BundlesSoftwarePage.cs` ← estrutura de `Views/SoftwarePages/PackageBundlesPage.cs`: abrir, salvar (.ubundle ou JSON do winget), carregar instalados e instalar em lote, com confirmação e limite de 16 MB por arquivo.
      - `src/WinProvision.Gui/Shared/Dialogs/PackageDetailsDialog.cs` ← finalidade de `Views/DialogPages/PackageDetailsWindow`; `Shared/Dialogs/InstallOptionsDialog.cs` ← finalidade de `Views/DialogPages/InstallOptionsWindow` (versão exata, escopo, silencioso, forçar, argumentos). Código escrito para o WinProvision, em código (sem XAML).
      - `src/WinProvision.Gui/Features/Bundles/BundlesService.cs`, `src/WinProvision.Orchestration/Bundles/BundleDocuments.cs`, `Shared/Models/PackageInstallOptions.cs`: escritos para o WinProvision. O codec de bundles já vinha de `WinProvision.Engine.Base` (BLOCO-14/15).
    - **Barra lateral (BLOCO-33)**: `Shell/NavItem.cs` (badge numérico) e `SidebarView.axaml` (exibição do badge) escritos para o WinProvision; a barra lateral base já vinha do BLOCO-31.
    - **Janela de detalhes do pacote (BLOCO-34-DETAILS)**, porte de `src/UniGetUI.Avalonia/Views/DialogPages/PackageDetailsWindow.axaml` e `.axaml.cs` e de `ViewModels/DialogPages/PackageDetailsViewModel.cs` (MIT — Copyright (c) 2025 Martí Climent):
      - `src/WinProvision.Gui/Shared/Dialogs/PackageDetailsView.axaml` ← `PackageDetailsWindow.axaml` (duas colunas, cabeçalho com ícone, ação dividida, opções, carrossel de capturas e detalhes; o mesmo controle serve o diálogo e o painel lateral; marca, textos em pt-BR e ícones Fluent adaptados).
      - `src/WinProvision.Gui/Shared/Dialogs/PackageDetailsView.axaml.cs` ← `PackageDetailsWindow.axaml.cs` (layout responsivo, texto rico, menu do botão de ação, download do instalador; carrossel simplificado, sem a física de touchpad e sem telemetria).
      - `src/WinProvision.Gui/Shared/Models/InstallOptionsStore.cs` ← persistência por pacote inspirada em `InstallOptionsFactory`.
      - `src/Platform/Platform.Icons/PackageMediaDatabase.cs` ← `UniGetUI.Core.IconStore/IconDatabase.cs` e ids de `Package.GenerateIconId`. Lê o formato `screenshot-database-v2.json` do UniGetUI, mas não usa a base dele: nenhuma fonte está configurada.
      - `src/WinProvision.Gui/Shell/MainWindow.Modal.cs` e o `ModalLayer` de `MainWindow.axaml` ← camada modal de `Views/MainWindow` e `Views/DialogPages/ImmersiveDialog.cs`.
      - `src/WinProvision.Gui/Shared/Dialogs/PackageDetailsViewModel.cs` ← `PackageDetailsViewModel.cs` (reescrito sobre `PackageRow` e `PackageDetails`; sem `IPackage` do `UniGetUI.Core`; rótulos na ordem do original, em pt-BR).
      - `src/WinProvision.Gui/Shared/Controls/LinkTextBlock.cs` ← `Views/Controls/LinkTextBlock.cs` (versão enxuta: links clicáveis num bloco selecionável, dica de ferramenta e menu de cópia; sem navegação por teclado nem pares de automação).
      - `src/WinProvision.Gui/Shared/Dialogs/InstallOptionsControl.axaml(.cs)` e `InstallOptionsViewModel.cs` ← `InstallOptionsControl.axaml(.cs)` e `InstallOptionsViewModel.cs` (painel completo, em pt-BR; sem avisos do agente Devolutions, seção Python e troca de sintaxe de variáveis). `Assets/Symbols/open_folder.svg`, `clipboard_list.svg` copiados do original (o antigo `Assets/package_color.png` foi substituído por `Assets/Acessorios/caixa-generica.svg`, arte própria; o logo do instalador ficou em `installer/package-logo.png`).
    - **Páginas exclusivas do WinProvision (BLOCO-35)**: escritas para o WinProvision; nenhum código foi copiado do UniGetUI (ele não tem equivalentes para Provisionamento e LAN). `Features/Managers/ManagersViewModel.cs` + `ManagersView.axaml` (saúde, reparo e fontes via `IEngineManagement`); `Features/Lan/LanViewModel.cs` + `LanView.axaml` (LocalSend v2 via `Platform.LanDistribution`); `Features/Provisioning/ProvisioningViewModel.cs` + `ProvisioningView.axaml` (perfil JSON via `ProvisioningProfileCodec`); `Features/Logs/` (já existente, agora compilado). Composição: `src/WinProvision.Composition/GuiComposition.cs` e `src/WinProvision.Orchestration/EngineManagement.cs`, escritos para o WinProvision.
    - **Página Configurações (BLOCO-36)**, inspirada em `Views/Pages/SettingsPages/` (General, Notifications, Scheduler, Updates, Internet e Backup) do UniGetUI (MIT — Copyright (c) 2025 Martí Climent):
      - `src/WinProvision.Gui/Features/Settings/SettingsView.axaml` e `SettingsView.axaml.cs`: seções em cartões (`SettingsCardBackground` de `Shared/Styles`) numa única página com rolagem. Não é cópia literal: a pilha de navegação e os controles `ButtonCard`/`ComboboxCard` do UniGetUI dependem de serviços do UniGetUI.Core e não foram portados.
      - `src/WinProvision.Gui/Features/Settings/SettingsViewModel.cs`: escrito para o WinProvision sobre `ISettingsStore` (valida antes de gravar), `ISchedulerService` (tarefas do Agendador) e `IBackupService`, `IGitHubAuthService` (Device Flow) e `IGistBackupService`. Nenhum código do UniGetUI foi copiado.
      - `src/WinProvision.Composition/GuiComposition.cs`: compõe `JsonSettingsStore`, `SchedulerService` (sem runners: a GUI só registra e remove tarefas) e `BackupService` com a mesma fiação da CLI. `src/WinProvision.Composition/GuiPackageBackupSource.cs` é a ponte de inventário, equivalente a `CliPackageBackupSource`.
      - Testes: `tests/WinProvision.Gui.Tests/SettingsViewModelTests.cs` (fakes de backup e agendador; `JsonSettingsStore` real para validação).
      - Ícones: Microsoft Fluent UI System Icons (MIT), já listados acima; a página não adiciona ícones novos.
    - **Operações concluídas (BLOCO-38)**, portadas do UniGetUI (MIT — Copyright (c) 2025 Martí Climent):
      - Painel: `Shell/OperationItemViewModel.cs`, `MainWindowViewModel.cs` e `MainWindow.axaml(.cs)` ← `ViewModels/OperationViewModel`, `Infrastructure/AvaloniaOperationRegistry.cs` e o painel de `Views/MainWindow.axaml`.
      - Histórico: `Features/History/` ← `Views/Pages/LogPages/OperationHistoryPage.axaml(.cs)`, `ViewModels/Pages/LogPages/OperationHistory*.cs`, `Infrastructure/OperationHistoryActionService.cs` e `OperationHistoryLogDialog.cs`.
      - Motor: `src/WinProvision.Orchestration/OperationRun.cs` e `OperationHistory.cs` (persistência) ← `UniGetUI.PackageOperations.AbstractOperation` e `OperationHistoryStore`.
      - Não portados (o motor não tem o recurso): reordenar a fila, repetir como administrador ou sem verificação de integridade, desligar ao concluir.
    - Ícones: Microsoft Fluent UI System Icons (MIT), mesma origem dos ícones já listados (`Platform.Icons`).

- **Microsoft.Windows.CsWin32** (`microsoft/CsWin32`)
  - Copyright (c) Microsoft Corporation — **MIT License**. Dependência de build (gerador de código-fonte, `PrivateAssets="all"`) em `WinProvision.Core`; não é redistribuída como binário. Declarações nativas restritas a `src/WinProvision.Core/NativeMethods.txt` (Restart Manager, `InternetGetConnectedState` e `SHQueryUserNotificationState`, BLOCO-22).
  - **Exceção documentada (BLOCO-22)**: `Shell_NotifyIconW` e `NOTIFYICONDATAW` são declarados manualmente com `LibraryImport` em `src/WinProvision.Core/WindowsApi/ShellNotificationSink.cs`, porque o CsWin32 não gera essas APIs para AnyCPU (PInvoke005). O layout segue `shellapi.h` (976 bytes em 64 bits) e é coberto por teste. Nenhum código de terceiros foi copiado.

- **Windows Package Manager (`microsoft/winget-cli`)**
  - Copyright (c) Microsoft Corporation — **MIT License**.
  - Origem: https://github.com/microsoft/winget-cli/blob/master/LICENSE
  - Escopo de reuso: tabelas oficiais de `HRESULT` (`0x8A1500XX`), contratos COM (`Microsoft.WindowsPackageManager.ComInterop`) e semântica de opções de CLI.
  - **Arquivos portados (BLOCO-16A)**, com cabeçalho de atribuição no topo do arquivo:
    - `src/Providers/WinGet/WinGet.Interop/WinRt/WinRtActivator.cs` ← `UniGetUI.WindowsPackageManager.Interop/WindowsPackageManagerElevatedFactory.cs` (assinatura de `WinGetServerManualActivation_CreateInstance` e CLSID de produção de `Microsoft.Management.Deployment.PackageManager`, referenciados em `winget-cli/src/WinGetServer/WinGetServerManualActivation_Client.cpp`). Reimplementado com ponteiros de função e vtable; nenhum código gerenciado foi copiado.
  - **Bootstrap direto (BLOCO-16B)**: `src/Providers/WinGet/WinGet.Bootstrap/WinGetReleasePins.cs` fixa por SHA-256 os arquivos oficiais da release `microsoft/winget-cli` v1.30.320 (`DesktopAppInstaller_Dependencies.zip` e `Microsoft.DesktopAppInstaller_8wekyb3d8bbwe.msixbundle`), cujos hashes conferem com os `.txt` publicados na release. Os arquivos são baixados em tempo de execução e **não são redistribuídos** pelo repositório. Nenhum código de terceiros foi copiado.
  - **Arquivos portados (BLOCO-04)**:
    - `src/Providers/WinGet/WinGet.Interop/WinGetReturnCodes.cs` ← tabela `returnCodes.md` do winget-cli (commit `000f6b55151cb0f1afd2933bb54c62a4724b9ca8`), 202 códigos `APPINSTALLER_CLI_ERROR_*`, com cabeçalho de atribuição.
  - **Formato `winget export` 2.0 (BLOCO-10)**: `src/WinProvision.Engine.Base/Bundles/PackageBundleCodec.cs` reproduz o esquema JSON público (`https://aka.ms/winget-packages.schema.2.0.json`) para leitura e escrita. Sem código copiado.

- **LocalSend — protocolo v2 (`localsend/protocol` / `localsend/localsend`)**
  - Copyright dos autores do projeto LocalSend — **Apache License 2.0** (ver o arquivo LICENSE do repositório de origem).
  - Origem: https://github.com/localsend/protocol (especificação) e https://github.com/localsend/localsend/blob/main/LICENSE
  - Escopo de reuso: **a especificação do protocolo v2** (rotas `info`, `register`, `prepare-upload`, `upload`, `cancel`, anúncio UDP multicast `224.0.0.167:53317`, códigos de status e formato de `info`/manifesto). No BLOCO-211 o repositório `localsend/localsend` foi consultado só para conferir o comportamento. Nenhum código-fonte do LocalSend foi copiado: a implementação em `src/Extensions/Lan/Platform.LanDistribution/` é própria, em C# AOT-safe.
  - **Arquivos implementados conforme o protocolo**: as pastas `Protocol/`, `Discovery/`, `Transport/`, `Server/`, `Client/` e `Storage/` do módulo.
  - **Diferenças deliberadas**: `GET /seeds` e `GET /download?fileId=` são extensões do WinProvision (a API de download web do LocalSend não é implementada); nomes de arquivo com subpastas são recusados. Apache-2.0 exige a cópia da licença apenas na redistribuição de código do projeto, que não ocorre aqui; a atribuição fica registrada.


- **Microsoft Fluent UI System Icons (`microsoft/fluentui-system-icons`, pacote `@fluentui/svg-icons` 1.1.341)**
  - Copyright (c) 2020 Microsoft Corporation — **MIT License**.
  - Origem: https://github.com/microsoft/fluentui-system-icons (licença em `src/Platform/Platform.Icons/Assets/Icons/ui/LICENSE`; aviso em `ui/NOTICE.md`).
  - **Ativos migrados (BLOCO-28)**: `src/Platform/Platform.Icons/Assets/Icons/fluent/` (SVGs de `mcp/`, com `source-manifest.json` e SHA-256 por arquivo, e de `owner/`, com ícones monocromáticos de `currentColor`; os multicoloridos foram removidos e substituídos pelas variantes MCP), além de `icons.json`, `icons.schema.json`, `icon-sources.json` e o `icon-manifest.json` gerado.
  - Os SVGs são carregados por caminho relativo a partir do manifesto em tempo de execução; nenhum path data foi copiado para código C#.
  - Marcas de produto do legado (`chocolatey.svg`, `winget.svg`, `microsoft-store.svg` etc.) **não** foram migradas.
  - **Uso na interface gráfica (BLOCO-31)**: `src/WinProvision.Gui/WinProvision.Gui.csproj` embute os SVGs de `Platform.Icons/Assets/Icons/**` como `AvaloniaResource` (`avares://WinProvision.Gui/Assets/Icons/fluent/...`) para a navegação e os ícones da barra de operações.
  - **Tela Descobrir igual ao UniGetUI (BLOCO-40)**: SVGs adicionais do mesmo pacote e versão em `src/WinProvision.Gui/Assets/Symbols/` (com `LICENSE`). Também portados do `UniGetUI` (MIT, Copyright (c) 2025 Martí Climent): menu de contexto de `DiscoverSoftwarePage`, painel de navegação recolhido/ancorado de `SidebarViewModel`/`SidebarView`, botão Voltar e `SetupTitleBarSearchLayout` de `MainWindow`.
  - **Atualizações de Software (BLOCO-41)**, portadas do `UniGetUI` (MIT, Copyright (c) 2025 Martí Climent): `Features/Updates/UpdatesSoftwarePage.cs` (barra de ferramentas e menus de `SoftwareUpdatesPage`), `IgnoredUpdatesStore.cs` (`IgnoredUpdatesDatabase`), `ManageIgnoredUpdatesDialog.cs` (`ManageIgnoredUpdatesWindow`), `UpdatesAutoInstaller.cs` (`WhenPackagesLoaded`) e `Shared/Dialogs/PackageFileActions.cs`. Ícones: Microsoft Fluent (MIT).
  - **BLOCO-41-FIX1**: o armazenamento de regras ignoradas passou para `WinProvision.Core/Storage/IgnoredUpdatesStore.cs` (mesma origem MIT); selos "na fila/atualizando" em `PackageRow.cs` e verificação periódica em `App.axaml.cs` seguem o comportamento do `UniGetUI`.

## 2. Ferramentas Isoladas em `Tools/` (Agregação de Binários)

Cada utilitário de terceiro reside exclusivamente em `Tools/<NomeDaFerramenta>/` com seu próprio arquivo `LICENSE` / `LICENSE.txt` e manifesto `tool.json` (contendo versão, URL oficial e hash SHA-256):

- **`Tools/gsudo/`** — Baseado em `gsudo` (Gerardo Grignoli), **MIT License**. SHA-256 `806c1160…8e0` declarado em `tool.json` (BLOCO-15), conferido contra o binário.
- **`Tools/winget-interop/`** — `winrtact.dll` (`Microsoft.WinGet.Client`), **MIT License**.
- **`Tools/pinget/`** — `Devolutions/pinget` v0.15.0 (`pinget.exe` x64 e ARM64, assets oficiais `pinget-windows-x64.zip` e `pinget-windows-arm64.zip`), **MIT License**. `LICENSE.txt` original e SHA-256 registrados pelo `scripts/Sync-Tools.ps1` (BLOCO-15).
- **`Tools/aria2/`** — `aria2c.exe` 1.37.0 (`aria2/aria2`, asset oficial `aria2-1.37.0-win-64bit-build1.zip`), **GPL-2.0-or-later**. `LICENSE.txt` (GPL-2.0 integral) e SHA-256 registrados em BLOCO-15.
  - *Nota de Conformidade MIT + GPLv2*: O `aria2c.exe` NUNCA é linkado estática ou dinamicamente ao código do WinProvision. É distribuído sem modificações em subpasta isolada como *mera agregação* e invocado exclusivamente fora de processo (CLI / stdio / JSON-RPC), acompanhado da licença GPL-2.0 integral e referência oficial ao código-fonte da versão exata em `Tools/aria2/tool.json`.
- **`Tools/7zip-extra/`** — `7zr.exe` (Igor Pavlov / 7-Zip Extra), **Domínio Público / BSD / LGPL-2.1+** (executável standalone não modificado invocado fora de processo). Binário baixado de `https://www.7-zip.org/a/7zr.exe`; licença `license.txt` oficial registrada em `Tools/7zip-extra/LICENSE.txt` (BLOCO-15).
  - **Pacotes Instalados (BLOCO-42)**, portados do `UniGetUI` (MIT, Copyright (c) 2025 Martí Climent): `Features/Installed/InstalledSoftwarePage.cs` (barra de ferramentas, menu do botão e menu de contexto de `Views/SoftwarePages/InstalledPackagesPage.cs`) e `InstalledPackagesService.cs` (reinstalar, desinstalar e reinstalar). Ícones: Microsoft Fluent (MIT).

    - **Coleções de Pacotes (BLOCO-43)**, porte do UniGetUI (MIT — Copyright (c) 2025 Martí Climent):
      - `src/WinProvision.Gui/Features/Bundles/BundlesSoftwarePage.cs` e `BundlesService.cs` ← `Views/SoftwarePages/PackageBundlesPage.cs` e `PackageBundlesLoader.cs`.
      - `BundleImportFilter.cs` ← `BundleImportFilter.cs`; `BundleSecurityReportDialog.cs` ← `BundleSecurityReportDialog`; `BundleInstallScript.cs` ← `BundleInstallScript.cs` e o modelo de script da página.
      - `src/WinProvision.Engine.Base/Bundles/` preserva `InstallationOptions`, `Updates` e `incompatible_packages` do formato .ubundle.
      - Ícones: Microsoft Fluent UI System Icons (MIT), já listados.

## BLOCO-44 — Configurações do UniGetUI

Portado de `UniGetUI.Avalonia` (MIT, Copyright (c) 2025 Martí Climent): a estrutura de `Views/Pages/SettingsPages/`
(página inicial, subpáginas, cabeçalho com voltar e aviso de reinício) e os cartões de `Views/Controls/Settings/`,
em `src/WinProvision.Gui/Features/Settings/` e `src/WinProvision.Gui/Shared/Controls/Settings/SettingsCards.cs`.
Ícones: Microsoft Fluent UI System Icons (MIT).

## UniGetUI — Gerenciadores (BLOCO-45)

Porte adaptado de `ManagersHomepage`, `PackageManagerPage` e `SourceManagerCard` — Copyright (c) 2025 Martí Climent — MIT License.
Arquivos: `src/WinProvision.Gui/Features/Managers/`, `src/WinProvision.Gui/Shared/Models/ManagerPreferencesStore.cs`.
Ícones: Microsoft Fluent UI System Icons (MIT).

## BLOCO-46 — WinProvision Elevator (módulos de elevação)

Comportamento adaptado de **UniGetUI** (MIT) — Copyright (c) 2025 Martí Climent: cache de permissão do elevador
(`UniGetUI.Core.Tools/Tools.cs`), modo "piped" quando o Windows recusa a troca de token
(`ElevatorTokenSwitchFallback.cs`), proibição de elevação e tela "Direitos de administrador".
Arquivos: `src/WinProvision.Core/Elevation/**`. O binário é o fork MIT do **gsudo** (Gerardo Grignoli) em `Tools/gsudo`.

## UniGetUI — Operações manuais (BLOCO-47)

Porte adaptado de `ManualInstallHelper` (terminal com o comando pré-digitado), `StandaloneCommand` e da prévia de linha de
comando de `InstallOptionsControl` — Copyright (c) 2025 Martí Climent — MIT License.
Arquivos: `src/WinProvision.Gui/Features/Manual/`, `src/WinProvision.Gui/Shared/Dialogs/InstallOptionsControl.axaml`.

## BLOCO-52 — Sistema de logs padronizado

Portado/adaptado de UniGetUI (https://github.com/Devolutions/UniGetUI), Copyright (c) 2025 Martí Climent, licença MIT:

- `UniGetUI.Core.Logging.Logger` → `WinProvision.Core/Diagnostics/AppLog.cs` e `AppendLogWriter.cs`
- `ManagerLogger` / `ProcessTaskLogger` → `WinProvision.Core/Diagnostics/ManagerTaskLog.cs`
- Limites de `OperationHistoryStore` (1000 registros) → `WinProvision.Orchestration/OperationHistory.cs`

## BLOCO-53 — Consumo ocioso (CPU e RAM)

Portado/adaptado de UniGetUI (https://github.com/Devolutions/UniGetUI), Copyright (c) 2025 Martí Climent, licença MIT:

- `IdleMemoryTrimmer`, `MemoryTrimmer` e `BackgroundEfficiencyMode` → `WinProvision.Core/WindowsApi/ProcessIdleResources.cs` e `WinProvision.Gui/Shared/IdleResourceGovernor.cs`

## BLOCO-55 — Notificações

Portado/adaptado de UniGetUI (https://github.com/Devolutions/UniGetUI), Copyright (c) 2025 Martí Climent, licença MIT:

- `WindowsAppNotificationBridge` e `AvaloniaOperationRegistry` (quando e o que notificar) → `Platform.Notifications` e `WinProvision.Gui/Features/Notifications/OperationNotifier.cs`
- `Notifications` (página de configurações) → `WinProvision.Gui/Features/Settings/Pages/NotificationsPage.axaml`

## Login, Gist e backup (UniGetUI)

Portado de UniGetUI (MIT, Copyright (c) 2025 Martí Climent): `GitHubAuthService`, `GHAuthApiRunner`,
`GitHubApiClient`, `GitHubCloudBackupService`, `LocalBackupManager`, `BackupViewModel` e `Backup.axaml`, em
`src/Platform/Platform.CloudBackup` e na página Backup de pacotes da GUI. Licença MIT reproduzida acima.

## BLOCO-60 — PowerShell 5.x e 7.x

Portado/adaptado de UniGetUI (https://github.com/Devolutions/UniGetUI), Copyright (c) 2025 Martí Climent, licença MIT:

- `PowerShell.PrepareProcessEnvironment` e `WindowsPowerShellModulePath` → `Providers/PowerShell/PowerShell.Interop`
- `PowerShellGetDependency` (versões e hashes fixados) → `Providers/PowerShell/PowerShell.Bootstrap`
- `PowerShell7.InstalledListingCommand` e os `*PkgOperationHelper` → `Inventory` e `Installer` das duas edições

O instalador do PowerShell 7.6.11 (MIT, Microsoft) é baixado do GitHub oficial e verificado por SHA-256; não é redistribuído.

## Opções de instalação (UniGetUI, BLOCO-61)

Portado/adaptado de UniGetUI (https://github.com/Devolutions/UniGetUI), Copyright (c) 2025 Martí Climent, licença MIT:
`InstallOptions` (modelo), `InstallOptionsFactory` (herança gerenciador/pacote, saneamento e expansão de variáveis),
`PackageOperation` (processos a encerrar e comandos pré/pós), `InstallOptionsControl` (formulário) e os argumentos por
gerenciador dos `*PkgOperationHelper`. Arquivos: `Contracts/Packages/InstallOptions.cs`, `Platform.InstallOptions/`,
instaladores WinGet/Chocolatey, `PowerShellModuleOrchestrator`, `InstallOptionsForm`.

## BLOCO-75 — Manutenção agendada do UniGetUI

Portado de `UniGetUI.Avalonia` (MIT, Copyright (c) 2025 Martí Climent): `Views/Pages/SettingsPages/Scheduler.axaml` em
`src/WinProvision.Gui/Features/Settings/Pages/SchedulerPage.axaml` e `ViewModels/Pages/SettingsPages/ScheduledTaskViewModel.cs`
em `src/WinProvision.Gui/Features/Settings/ScheduledTaskViewModel.cs` (sobre o Agendador de Tarefas do Windows).

## BLOCO-76 — Manutenção agendada completa

Adaptados de `UniGetUI.Avalonia` (MIT, Copyright (c) 2025 Martí Climent): `Infrastructure/QuitAfterAutomaticUpdates.cs` em
`src/WinProvision.Gui/Features/Updates/AutomaticQuit.cs` e `ManageAutoUpdatesWindow` em
`src/WinProvision.Gui/Features/Settings/ManageAutoUpdatesDialog.cs`.

## BLOCO-78 — Operações de pacotes (conclusão)

Portado de `UniGetUI.PackageEngine.Operations` (MIT, Copyright (c) 2025 Martí Climent):

- `AbstractOperation` (fila, limite paralelo, executar agora/em seguida/por último) → `WinProvision.Orchestration/OperationQueue.cs`
- `PackageOperation` (explicações de falha e modos de repetição) → `WinProvision.Orchestration/OperationDiagnostics.cs` e `WinProvision.Gui/Features/History/OperationActions.cs`
- `LockedFiles/LockingProcessFinder`, `LockingProcess` e `CloseLockingProcessesOperation` → `WinProvision.Core/WindowsApi/LockingProcessFinder.cs`
- `Reboot/RetryAfterRestartStore` e `BootSession` → `WinProvision.Orchestration/RetryAfterRestartStore.cs`
- `OperationViewModel` (menu do cartão) → `WinProvision.Gui/Shell/MainWindow.axaml.cs`

## BLOCO-79 a 82 — Restante das operações do UniGetUI

Portado de UniGetUI (MIT, Copyright (c) 2025 Martí Climent): `DownloadOperation` (download como operação e progresso),
`Reboot/PendingRebootStore` e `SystemRestartService`, `SourceOperations`, menu e selos de `OperationViewModel`,
prioridade de operações em segundo plano, fechamento do app em execução, reinstalação ao atualizar, remoção de
versões anteriores e o rastreio de atalhos (`DesktopShortcutsDatabase` e `StartMenuShortcutsDatabase`).

## BLOCO-88 — Busca por página

Adaptado de UniGetUI (MIT, Copyright (c) 2025 Martí Climent): `ISearchBoxPage` e a troca de consulta e marcador ao navegar (`MainWindowViewModel`) → `WinProvision.Gui/Shared/Search/`, `Shared/Interfaces/PageInterfaces.cs` e `Shell/MainWindowViewModel.cs`.

## Layout padrão de diálogos (BLOCO-89)

Portado de UniGetUI (MIT, Copyright (c) 2025 Martí Climent): ImmersiveDialog, ImmersiveConfirmationDialog, InstallOptionsWindow e InstallOptionsControl, em `Shared/Dialogs/{ModalDialog,OptionsSheet,OptionsTabControl}.cs`, `Shared/Styles/Styles.Options.axaml` e `Shell/ModalLayer.cs`.
    - **Renderização por software (BLOCO-112)**, MIT — Copyright (c) 2025 Martí Climent: `src/WinProvision.Gui/Shell/RenderingPolicy.cs` ← `Infrastructure/WindowsAvaloniaRenderingPolicy.cs` (detecção de GPU de hardware por DXGI; preferência lida do `settings.json` do WinProvision, sem o `Logger` do UniGetUI).
    - **Segundo plano e bandeja (BLOCO-113)**, inspirados no UniGetUI (MIT — Copyright (c) 2025 Martí Climent): `src/WinProvision.Gui/Shell/BackgroundHost.cs` e `BackgroundMode.cs` seguem `Infrastructure/TrayService.cs` e a regra de fechamento de `Views/MainWindow.axaml.cs`; código escrito para o WinProvision.
    - **Espera pela Internet (BLOCO-134)**, MIT — Copyright (c) 2025 Martí Climent: `src/WinProvision.Core/Network/InternetConnectivity.cs` ← `UniGetUI.Core.Tools/Tools.cs` (`WaitForInternetConnection`, `HttpConnectivityCheck`: sistema reporta rede, depois página de teste da Microsoft com o corpo conferido, prazo de 30 s). Sem o `TaskRecycler`; a espera compartilhada é feita com uma `Task` única.
    - **Proxy personalizado (BLOCO-135)**, inspirado no UniGetUI (MIT — Copyright (c) 2025 Martí Climent): `src/WinProvision.Core/Network/ProxyRuntime.cs` segue `SettingsEngine_Extras.GetProxyUrl/GetProxyCredentials` e `ProcessEnvironmentConfigurator.ApplyProxySettingsToProcess` (HTTP_PROXY com usuário e senha codificados). Código escrito para o WinProvision: proxy instalado como `HttpClient.DefaultProxy`, senha no cofre DPAPI, rede local fora do proxy.

## WiX Toolset (BLOCO-104a)

Usado apenas para gerar o instalador (`installer/`): WixToolset.Sdk, WixToolset.UI.wixext e WixToolset.Util.wixext 5.0.2,
licença Microsoft Reciprocal License (MS-RL). https://github.com/wixtoolset/wix

## Ícones de provedor (BLOCO-181)

`src/Platform/Platform.Icons/Assets/Icons/brands/` (`chocolatey.svg`, `msstore.svg`, `powershell.svg`, `winget.svg`): arte própria do projeto,
criada pelo autor com o Gemini. Não são os logotipos oficiais dos produtos; os nomes Chocolatey, WinGet, PowerShell e Microsoft Store
pertencem aos respectivos titulares. Licenciados junto com o WinProvision (MIT).
