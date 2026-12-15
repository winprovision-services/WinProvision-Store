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

### `BLOCO-32` — Base de Pacotes (`AbstractPackagesPage.axaml`) + Página `Descobrir` Completa
- **O que fazer**:
  - Portar literalmente `Views/Pages/SoftwarePages/AbstractPackagesPage.axaml` + `.cs` para `Shared/` (toolbar, painel retrátil de filtros `Fontes` + `Opções de pesquisa`, lista/compacto/cards virtualizados, ordenação, colunas, menu de contexto e painel de detalhes).
  - Portar `DiscoverSoftwarePage` para `Features/Discover/` (**sem categorias**), conectando a busca global (`Enter`), filtros de fonte (`WinGet`, `Microsoft Store`, `Chocolatey`), `Instalar seleção` e `Recarregar` ao `MultiProviderOrchestrator` + `BoundedIconCache`.
- **Validação**: Testes de `DiscoverViewModel` + busca e instalação reais funcionando na interface.
- **Commit**: `[BLOCO-32] Portar AbstractPackagesPage.axaml e página Descobrir completa do UniGetUI`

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
