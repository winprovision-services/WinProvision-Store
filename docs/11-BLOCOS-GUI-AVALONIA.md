# 11 — Interface Gráfica em Avalonia 12: Portabilidade Direta do `UniGetUI.Avalonia` (`BLOCO-31` a `BLOCO-37`)

> **Regra de Ouro**: **NÃO crie layouts ou AXAML do zero.** Copie literalmente os arquivos `.axaml` e `.axaml.cs` de `C:\Users\Gabriel\Documents\UniGetUI-main\src\UniGetUI.Avalonia` e faça **apenas as modificações pertinentes** para o **WinProvision Store**.

---

## Como o Port Deve Funcionar (Obrigatório em Todos os Blocos)

1. **Branch Exclusiva**: Criar a branch `feat/gui-avalonia` a partir da `main` (onde está apenas o motor limpo).
2. **Cópia Fiel do `UniGetUI.Avalonia`**:
   - Copiar integralmente os `Styles/`, `Controls/`, `Views/MainWindow.axaml`, `Views/Pages/...` e `Views/DialogPages/...` do `UniGetUI.Avalonia`.
   - **Proibido** resumir, simplificar ou inventar outro layout: manter os mesmos `Grid`, `Margin`, `Padding`, `Spacing`, `CornerRadius`, `NavButton`, `SearchBox`, `Toolbar`, `FiltersPanel` e `StatusBar`.
3. **Únicas Modificações Permitidas**:
   - **Marca**: Trocar `UniGetUI` / `Devolutions` por `WinProvision Store` / `WinProvision`.
   - **Ícones**: Usar exclusivamente **Microsoft Fluent Icons (MIT)** (`Platform.Icons` / `SvgIcon` lendo de `Assets/Icons/fluent/`).
   - **Conexão ao Motor**: Conectar comandos e bindings reais ao `MultiProviderOrchestrator`, `Platform.*` e `Provisioning` (nunca deixar botões mortos ou placeholders).
   - **Limpeza de SO**: Remover apenas blocos exclusivos de macOS/Linux que não se aplicam ao Windows.
   - **Sem Categorias**: Não incluir categorias remotas/R2 nesta etapa.
4. **Organização Modular (`WinProvision.Gui`)**:
   - `Shell/` (`MainWindow.axaml`, `MainWindowViewModel`), `Shared/` (`Styles/`, `Controls/`, `AbstractPackagesPage.axaml`), `Features/<Pagina>/` (uma pasta por página, sem acoplamento entre páginas).
   - `WinProvision.Gui` nunca referencia `Providers/*` diretamente (apenas na raiz `GuiComposition`).
5. **Licença MIT**: Preservar o cabeçalho `Copyright (c) 2025 Martí Climent — MIT License` nos arquivos portados e atualizar `THIRD-PARTY-NOTICES.md`.

---

## Sequência de Execução (Começando pela Página Principal e Fluindo Página por Página)

### `BLOCO-31` — Branch `feat/gui-avalonia`, Projeto `WinProvision.Gui`, `Styles/` e Página Principal (`MainWindow.axaml`)
- **O que fazer**:
  - Criar branch `feat/gui-avalonia` a partir da `main`.
  - Criar `src/WinProvision.Gui/WinProvision.Gui.csproj` (Avalonia 12, `Avalonia.Desktop`, `Avalonia.Themes.Fluent`, `Avalonia.Controls.DataGrid`, `CommunityToolkit.Mvvm`, `AvaloniaUseCompiledBindingsByDefault=true`, `System.GC.ConserveMemory=5`).
  - Portar literalmente de `UniGetUI.Avalonia`:
    - `Styles/` (`Styles.Common.axaml`, `Styles.ScrollBars.axaml` e recursos de tema no `App.axaml`).
    - Controles base necessários (`SvgIcon` adaptado para `Assets/Icons/fluent/`, `StatusBadge`, `SettingsCard`, `NavButton`).
    - **`Views/MainWindow.axaml` + `.cs`** para `Shell/MainWindow.axaml`, mantendo barra de título, busca global no topo, barra lateral esquerda com ícones Fluent e barra inferior de operações.
  - Atualizar `ModularBoundaryTests` para validar o isolamento de `WinProvision.Gui`.
- **Validação**: `dotnet test WinProvision.Next.slnx` (0 falhas, 0 warnings) + subir `WinProvision.Gui` e confirmar que a janela principal abre fiel ao `UniGetUI`, sem textos sobrepostos.
- **Commit**: `[BLOCO-31] Criar feat/gui-avalonia e portar Styles e MainWindow.axaml do UniGetUI`

### `BLOCO-32` — Base de Pacotes + Página `Descobrir` (dividido em `BLOCO-32a`, `BLOCO-32b` e `BLOCO-32c`)
> **Motivo da divisão**: o `AbstractPackagesPage.axaml` (1.444 linhas) usa cerca de 150 membros de `PackagesPageViewModel` (1.559 linhas), que depende de `UniGetUI.PackageEngine` e `UniGetUI.Core`. Portar tudo de uma vez excede um bloco. Os arquivos ficam em `UniGetUI.Avalonia/Views/SoftwarePages/` (não em `Views/Pages/SoftwarePages/`).

#### `BLOCO-32a` — Infraestrutura da página de pacotes (VM e modelos)
- **O que fazer**:
  - Portar para `Shared/` os tipos que o `AbstractPackagesPage` exige: `PackageWrapper` (`Shared/Models/`), `ObservablePackageCollection`, `ToolbarEntry`, `SourceTreeNode`, `PackagesPageData`.
  - Portar `PackagesPageViewModel` para `Shared/ViewModels/` (mesmos membros públicos usados pelo XAML e pelo code-behind), ligado a `MultiProviderOrchestrator` (busca, instalados, atualizações) em vez de `UniGetUI.PackageEngine`.
  - Portar `TranslateExtension` (`Shared/MarkupExtensions/`) e `ScaleClampConverter` (`Shared/Converters/`), preservando cabeçalhos MIT.
  - `PackageIconLoader`, `PackageRowValueLoader` e `ToolbarOverflowPanel` (`Shared/Controls/`) são consumidos só pelo XAML; passam para o `BLOCO-32b`.
  - Sem alterar XAML nem code-behind neste bloco.
- **Validação**: testes de `PackagesPageViewModel` (filtro, ordenação, seleção, modos de visualização) e `dotnet test WinProvision.Next.slnx` (0 falhas, 0 warnings).
- **Commit**: `[BLOCO-32a] Portar infraestrutura da página de pacotes (VM, modelos, conversores e controles) do UniGetUI`

#### `BLOCO-32b` — `AbstractPackagesPage` (XAML e code-behind)
- **O que fazer**:
  - Copiar literalmente `Views/SoftwarePages/AbstractPackagesPage.axaml` + `.axaml.cs` + `.DetailsPane.cs` para `Shared/`, alterando apenas namespaces, marca e `t:Translate`.
  - Remover apenas o acoplamento com `MainWindow` do UniGetUI (`GetMainWindow`, banners, catálogo), substituindo por chamadas ao shell do WinProvision.
- **Validação**: a página compila sem avisos, abre com dados de teste e mantém toolbar, filtros, lista/compacto/cards e painel de detalhes.
- **Adiado para os blocos seguintes** (fora de 32b, registrado na execução): exportação CSV e "copiar link" (com `BLOCO-33`, que já lista `exportar`); `PackageDetailsWindow` e o painel de detalhes (`BLOCO-34`); persistência de larguras e preferências em `Settings` (`BLOCO-32c`/`BLOCO-33`); ícones remotos e valores preguiçosos de linha (`PackageIconLoader`/`PackageRowValueLoader` são marcadores por enquanto, ligados em `BLOCO-32c`).
- **Commit**: `[BLOCO-32b] Portar AbstractPackagesPage.axaml e code-behind do UniGetUI`

#### `BLOCO-32c` — Página `Descobrir` (`Features/Discover/`)
- **O que fazer**:
  - Portar `Views/SoftwarePages/DiscoverSoftwarePage.cs` para `Features/Discover/` (**sem categorias** e sem catálogo), mantendo o visual.
  - Conectar a busca global (`Enter`), `Recarregar` e `Instalar seleção` ao `MultiProviderOrchestrator` e ao `BoundedIconCache`, usando apenas ícones Microsoft Fluent (MIT).
  - Atualizar `THIRD-PARTY-NOTICES.md`.
- **Validação**: testes de busca e instalação com provedores fake; execução real da busca na janela.
- **Commit**: `[BLOCO-32c] Implementar página Descobrir sobre AbstractPackagesPage com busca e instalação reais`

### `BLOCO-33` — Páginas `Atualizações` e `Instalados` Completas
- **O que fazer**:
  - Portar `SoftwareUpdatesPage` para `Features/Updates/` (badge numérico na barra lateral, `Atualizar seleção`, `Atualizar tudo`, ignorar atualização) e `InstalledPackagesPage` para `Features/Installed/` (listagem de instalados, `Desinstalar seleção`, exportar).
  - Tudo herdando/reutilizando `Shared/AbstractPackagesPage.axaml` sem duplicação.
- **Validação**: Testes de `UpdatesViewModel` e `InstalledViewModel` + carregamento real de pacotes.
- **Commit**: `[BLOCO-33] Portar páginas Atualizações e Instalados completas sobre AbstractPackagesPage`

### `BLOCO-34` — Página `Coleções` (`.ubundle` / `winget`) e Diálogos `Detalhes` / `Opções de Instalação`
- **O que fazer**:
  - Portar `PackageBundlesPage` para `Features/Bundles/` (abrir, editar, importar/exportar `.ubundle` e `winget` JSON via `PackageBundleCodec`, instalar lote).
  - Portar `PackageDetailsWindow.axaml` e `InstallOptionsControl.axaml` para `Shared/Dialogs/` (versões, descrição, publisher, escopo `User`/`Machine`, `--force`, silencioso, argumentos customizados).
- **Validação**: Testes de ViewModels e abertura dos diálogos sem erros de binding.
- **Commit**: `[BLOCO-34] Portar página Coleções e diálogos PackageDetails e InstallOptions do UniGetUI`

### `BLOCO-35` — Páginas Exclusivas do WinProvision (`Provisionamento`, `Gerenciadores`, `LAN` e `Logs`)
- **O que fazer**:
  - Seguindo exatamente os mesmos estilos e `SettingsCard` / controles portados do `UniGetUI`:
    - `Features/Provisioning/`: editor visual de `ProvisioningProfile` (`Packages`, `Tweaks`, `AppxCleanup`, `Office`) com exportação e execução por fase (`SetupComplete`/`FirstLogon`).
    - `Features/Managers/`: saúde de `WinGet`, `Microsoft Store` e `Chocolatey` (`IEngineBootstrap`), fontes (`IPackageSourceProvider`) e botão de reparo.
    - `Features/Lan/`: descoberta de peers (`LocalSend v2`), ativar/parar modo *Serve* (PIN + pasta), enviar/puxar instaladores.
    - `Features/Logs/`: visualização filtrada (`Platform.Logs`) e exportação `.zip` de diagnóstico.
- **Validação**: Testes de ViewModels de `Provisioning`, `Managers`, `Lan` e `Logs`.
- **Commit**: `[BLOCO-35] Implementar páginas Provisionamento, Gerenciadores, LAN e Logs com visual UniGetUI`

### `BLOCO-36` — Página `Configurações` Completa (Portada de `SettingsPages/`)
- **O que fazer**:
  - Portar a estrutura de `Views/Pages/SettingsPages/` do `UniGetUI.Avalonia` para `Features/Settings/`, conectando todas as seções ao `Platform.Settings`, `Platform.Scheduler` (EcoQoS), `Platform.Notifications`, `Platform.AutoUpdate` e `Platform.CloudBackup` (GitHub Gist Device Flow / PAT, `Push` / `Pull`, snapshots locais).
- **Validação**: Testes de `SettingsViewModel` e persistência real de configurações.
- **Commit**: `[BLOCO-36] Portar página Configurações completa conectada aos módulos Platform`

### `BLOCO-37` — Hardening Release, Publish e Empacotamento Conjunto (`Gui` + `Cli` + `Tools/`)
- **O que fazer**:
  - Validar `dotnet publish src/WinProvision.Gui/WinProvision.Gui.csproj -c Release -r win-x64` (`PublishTrimmed` / `PublishAot`) sem warnings.
  - Garantir empacotamento conjunto com `WinProvision.Cli`, `Tools/` (por arquitetura) e `Assets/Icons/fluent/`.
- **Validação**: `dotnet test WinProvision.Next.slnx` + publish Release de GUI e CLI aprovados.
- **Commit**: `[BLOCO-37] Validar publish Release da WinProvision.Gui e empacotamento conjunto`

### `BLOCO-38` — Operações concluídas (painel e Histórico)
- **O que fazer**: portar do `UniGetUI.Avalonia` o painel de operações (cartões por operação, fechar/cancelar, limpar bem-sucedidas/concluídas, limpeza automática após 5 s) e a página `Histórico de operações` (persistência, filtros, log, reverter, executar novamente).
- **Validação**: `dotnet test WinProvision.Next.slnx` e execução da GUI.
- **Commit**: `[BLOCO-38] Portar operações concluídas e histórico do UniGetUI`
