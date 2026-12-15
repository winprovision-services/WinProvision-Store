# 11 — Interface Gráfica em Avalonia 12 Estilo UniGetUI (`BLOCO-31` a `BLOCO-36`)

> **Direção Visual**: Layout limpo, funcional e padronizado igual ao **`UniGetUI` (`UniGetUI.Avalonia`)**, utilizando **Microsoft Fluent Icons (MIT)** via `Platform.Icons`. **Sem categorias remotas/R2 nesta etapa** — foco em velocidade, virtualização, baixo consumo de RAM e paridade total com o motor já construído.

---

## Regras para a Fase de GUI

1. **Branch Exclusiva**: Criar a branch `feat/gui-avalonia` a partir da `main` (após o `BLOCO-30` estar concluído) para manter o motor na `main` intacto.
2. **Isolamento Modular**: `WinProvision.Gui` referencia **apenas** `WinProvision.Contracts`, `WinProvision.Core`, `WinProvision.Engine.Base`, `WinProvision.Orchestration` e `Platform.*`. **Proibido** referenciar `Providers/*` diretamente (a composição fica isolada em uma única classe `GuiComposition`).
3. **Desempenho e Memória**:
   - `AvaloniaUseCompiledBindingsByDefault=true` (zero bindings por reflexão).
   - `System.GC.ConserveMemory=5` e `PublishTrimmed=true` / `PublishAot=true` em Release.
   - Listas virtualizadas (`ItemsRepeater` / `DataGrid` virtualizado) e ícones decodificados sob demanda via `BoundedIconCache`.
4. **Ícones**: Exclusivamente **Microsoft Fluent Icons (MIT)** mapeados pelas chaves semânticas de `Platform.Icons` (`Assets/Icons/icons.json`).

---

## Blocos de Execução (`BLOCO-31` a `BLOCO-36`)

### `BLOCO-31` — Branch `feat/gui-avalonia`, Projeto `WinProvision.Gui` e Shell Estilo UniGetUI
- **O que fazer**:
  - Criar branch `feat/gui-avalonia` a partir da `main`.
  - Registrar pacotes Avalonia 12 (`Avalonia`, `Avalonia.Desktop`, `Avalonia.Themes.Fluent`, `Avalonia.Controls.DataGrid`, `CommunityToolkit.Mvvm`) em `Directory.Packages.props`.
  - Criar `src/WinProvision.Gui/WinProvision.Gui.csproj` (`OutputType=WinExe`, `IsAotCompatible=true`, `System.GC.ConserveMemory=5`) e `GuiComposition.cs` conectando os serviços já prontos.
  - Implementar o Shell (`MainWindow.axaml`): barra superior com busca global, navegação lateral esquerda com ícones Fluent (`Descobrir`, `Atualizações`, `Instalados`, `Coleções`, `Provisionamento`, `LAN` + rodapé `Configurações`, `Gerenciadores`, `Logs`), e barra inferior de progresso das operações ativas.
  - Atualizar `ModularBoundaryTests` para proibir `WinProvision.Gui` de referenciar `Providers.*` diretamente (exceto na raiz de composição se necessário, ou via assembly).
- **Validação**: `dotnet test WinProvision.Next.slnx` e build de `WinProvision.Gui` sem warnings.
- **Commit**: `[BLOCO-31] Criar branch feat/gui-avalonia, projeto WinProvision.Gui e shell estilo UniGetUI`

### `BLOCO-32` — Telas Principais (`Descobrir`, `Atualizações`, `Instalados`) sem Categorias
- **O que fazer**:
  - Implementar `Descobrir`, `Atualizações` (com badge numérico na barra lateral) e `Instalados` seguindo o layout do `UniGetUI` (**sem categorias**):
    - Painel lateral retrátil de filtros (`Fontes`: WinGet, Microsoft Store, Chocolatey + `Opções de pesquisa`).
    - Barra de ações no topo (`Instalar/Atualizar/Desinstalar seleção`, `Recarregar`, `Opções`).
    - Área central virtualizada com alternância de visualização no rodapé direito (`Lista` / `Compacto` / `Cards`).
  - Conectar ao `MultiProviderOrchestrator` e ao `BoundedIconCache` (`Platform.Icons`).
- **Validação**: Testes de ViewModels (`DiscoverViewModel`, `UpdatesViewModel`, `InstalledViewModel`) com provedores falsos.
- **Commit**: `[BLOCO-32] Implementar telas Descobrir, Atualizações e Instalados com filtros e modos de visualização`

### `BLOCO-33` — `Coleções`, `Provisionamento` e Diálogos de `Detalhes` / `Opções de Instalação`
- **O que fazer**:
  - Implementar página `Coleções`: abrir, editar, importar e exportar bundles `.ubundle` e `winget` JSON (`PackageBundleCodec`) e instalar em lote.
  - Implementar página `Provisionamento`: construtor visual de `ProvisioningProfile` (`Packages`, `Tweaks`, `AppxCleanup`, `Office`) com exportação para uso na CLI (`SetupComplete`/`FirstLogon`) e execução direta.
  - Implementar diálogos de `Detalhes do Pacote` (versões, descrição, publisher) e `Opções de Instalação` (escopo `User`/`Machine`, versão, `--force`, silencioso, argumentos customizados).
- **Validação**: Testes de ViewModels de `Coleções`, `Provisionamento` e `Opções de Instalação`.
- **Commit**: `[BLOCO-33] Implementar Coleções, construtor de Provisionamento e diálogos de Detalhes/Opções`

### `BLOCO-34` — `Gerenciadores`, `LAN (LocalSend)` e `Logs`
- **O que fazer**:
  - Página `Gerenciadores`: status de saúde (`WinGet`, `Microsoft Store`, `Chocolatey`), fontes (`IPackageSourceProvider`) e botão de reparo/bootstrap (`IEngineBootstrap`).
  - Página `LAN`: listar peers (`LocalSend v2`), ativar/desativar modo *Serve* (pasta de cache + PIN opcional), enviar ou puxar instaladores de outro PC.
  - Página `Logs`: visualização filtrada por arquivo/nível (`Platform.Logs`) e botão para exportar pacote `.zip` de diagnóstico.
- **Validação**: Testes de ViewModels de `Gerenciadores`, `LAN` e `Logs`.
- **Commit**: `[BLOCO-34] Implementar páginas Gerenciadores, LAN (LocalSend) e Logs na GUI`

### `BLOCO-35` — `Configurações` Completas (Gerais, Agendador, Notificações, Auto-Update e Backup Gist)
- **O que fazer**:
  - Implementar página `Configurações` organizada por seções claras conectadas a `Platform.Settings`, `Platform.Scheduler`, `Platform.Notifications`, `Platform.AutoUpdate` e `Platform.CloudBackup`:
    - Geral, Notificações, Agendador de Tarefas (EcoQoS), Auto-Atualização (`Check`/`Apply`), Backup Local e Backup em Nuvem via GitHub Gist (Device Flow / PAT, `Push` / `Pull`).
- **Validação**: Testes de ViewModels de `Configurações` e `Backup`.
- **Commit**: `[BLOCO-35] Implementar página Configurações conectada a Settings, Scheduler, AutoUpdate e Backup Gist`

### `BLOCO-36` — Hardening da GUI, Publish Release e Empacotamento Conjunto (`Gui` + `Cli` + `Tools/`)
- **O que fazer**:
  - Validar `dotnet publish src/WinProvision.Gui/WinProvision.Gui.csproj -c Release -r win-x64` (`PublishTrimmed` / `PublishAot`) sem warnings.
  - Garantir que `WinProvision.Gui` e `WinProvision.Cli` compartilhem o mesmo diretório de saída com `Tools/` (por arquitetura) e `Assets/Icons/`.
  - Medir tempo de abertura e RAM em idle da GUI e registrar no commit.
- **Validação**: `dotnet test WinProvision.Next.slnx` + publish Release de GUI e CLI aprovados.
- **Commit**: `[BLOCO-36] Validar publish Release da WinProvision.Gui e empacotamento conjunto com CLI e Tools`
