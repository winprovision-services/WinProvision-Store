# 08 — Módulos de Plataforma: Tarefas, Atualizações, Notificações, Logs, Backup Gist e Configurações (`BLOCO-20` a `BLOCO-25`)

> **Objetivo desta fase**: Completar a paridade funcional com o `UniGetUI` em serviços de plataforma (configurações, logs, notificações, agendador em segundo plano, auto-atualização e backup em nuvem via GitHub Gist), mantendo **isolamento 100% modular** (`src/Platform/<Modulo>/`) e **consumo zero em idle** (sem daemon residente em RAM).

---

## Regra Arquitetural para `src/Platform/`

Diferente do UniGetUI (onde `GitHubCloudBackupService`, `MaintenanceScheduler`, `Win32ToastNotifier` e `AvaloniaAutoUpdater` ficam acoplados ao projeto da UI), no **WinProvision.Next** cada serviço é um módulo especialista isolado em `src/Platform/<Modulo>/`:

- **`Platform.*` só referencia `WinProvision.Contracts`, `WinProvision.Core` (e `WinProvision.Engine.Base` / `WinProvision.Orchestration` quando estritamente necessário no caso de `AutoUpdate` e `CloudBackup`)**.
- **Nenhum módulo `Platform.*` referencia outro módulo `Platform.*` diretamente** — toda comunicação entre eles acontece por interfaces em `WinProvision.Contracts` (`ISettingsStore`, `ISecureSettingsStore`, `INotificationService`, `ISchedulerService`, etc.) injetadas na raiz de composição.
- **`ModularBoundaryTests`** deve ser atualizado no `BLOCO-20` para validar automaticamente essa regra em `src/Platform/*`.

---

## Blocos de Execução (`BLOCO-20` a `BLOCO-25`)

### `BLOCO-20` — Configurações Gerais (`Platform.Settings`) e Armazenamento Seguro (`DPAPI`)
- **O que fazer**:
  - Adicionar em `WinProvision.Contracts` as interfaces `ISettingsStore` e `ISecureSettingsStore` + modelo tipado `AppSettings` (preferências de pacotes, atualizações automáticas, notificações, agendador, backup Gist, limites de logs/cache e preferências por provider).
  - Adicionar em `WinProvision.Core/Security/` proteção de segredos via **Windows DPAPI** (`CryptProtectData` / `CryptUnprotectData` via `CsWin32` AOT-safe, sem reflexão).
  - Criar `src/Platform/Platform.Settings/`:
    - `JsonSettingsStore`: leitura/escrita atômica (`write-then-move`) com `JsonSerializerContext` source-generated, defaults seguros, `Reset`, `Export` e `Import` (consonante com `UniGetUI.Core.Settings`).
    - `DpapiSecureSettingsStore`: persiste tokens (ex: token GitHub) cifrados por usuário em `%LOCALAPPDATA%\WinProvision\secure.dat` (inspirado em `UniGetUI.Core.SecureSettings`).
  - Expor na CLI: `winprovision config [list|get|set|reset|export|import] [--json]`.
  - Atualizar `ModularBoundaryTests` para impor isolamento em `src/Platform/*`.
- **Validação**: Testes unitários de round-trip `SettingsStore`, criptografia/descriptografia DPAPI e `config` na CLI + `ModularBoundaryTests`.
- **Commit**: `[BLOCO-20] Implementar Platform.Settings, DPAPI SecureSettings e comando config na CLI`

### `BLOCO-21` — Sistema de Logs Unificado e Pacote de Diagnóstico (`Platform.Logs`)
- **O que fazer**:
  - Criar `src/Platform/Platform.Logs/`:
    - `LogReaderService`: lê e filtra os arquivos rotacionados de `BoundedFileLogger` (`setup-complete.log`, `first-logon.log`, `interactive.log`, `scheduler.log`) por nível (`Debug`/`Info`/`Warning`/`Error`), módulo/fase e últimas `N` linhas (`tail`).
    - `DiagnosticsBundleExporter`: gera um arquivo `.zip` de suporte contendo logs, saída estruturada do `doctor` e estado de `Tools/` **com sanitização automática de qualquer token/credencial ou caminho sensível**.
  - Expor na CLI: `winprovision logs [list|tail|clear|export <caminho.zip>] [--source <log>] [--level <nivel>] [--lines <n>] [--json]`.
- **Validação**: Testes de leitura/filtragem de logs rotacionados, sanitização e exportação `.zip`.
- **Commit**: `[BLOCO-21] Implementar Platform.Logs com leitura filtrada, sanitizacao e exportacao de diagnostico`

### `BLOCO-22` — Sistema de Notificações Nativas (`Platform.Notifications`)
- **O que fazer**:
  - Adicionar `INotificationService` e `AppNotification` (`Title`, `Body`, `Severity`, `Tag`, `ActionUri`) em `WinProvision.Contracts`.
  - Criar `src/Platform/Platform.Notifications/`:
    - `WindowsNotificationService`: envia notificações nativas leves no Windows (sem `WindowsAppSDK`, utilizando APIs nativas/WinRT ou `Shell_NotifyIcon` fallback seguro).
    - **Supressão Inteligente**:
      - Nunca dispara notificação em `Session 0` / `NT AUTHORITY\SYSTEM` (`SetupComplete`).
      - Respeita configurações do usuário em `ISettingsStore` (ex: notificações desativadas ou apenas erros).
      - Consulta `SHQueryUserNotificationState` (via `CsWin32`) para não interromper usuário em tela cheia/jogo/apresentação (`QUNS_BUSY`, `QUNS_RUNNING_D3D_FULL_SCREEN`, `QUNS_PRESENTATION_MODE`).
- **Validação**: Testes unitários da política de supressão (`SYSTEM`, `Settings`, estado ocupado/fullscreen) e disparo seguro.
- **Commit**: `[BLOCO-22] Implementar Platform.Notifications com supressao em Session 0 e modo foco`

### `BLOCO-23` — Sistema de Tarefas e Segundo Plano (`Platform.Scheduler`)
- **O que fazer**:
  - Criar `src/Platform/Platform.Scheduler/`:
    - **Arquitetura Zero-Daemon (0 MB RAM em idle)**: em vez de manter um processo residente em segundo plano, registra e gerencia tarefas nativas no **Agendador de Tarefas do Windows (Task Scheduler)** apontando para `winprovision.exe schedule run <tarefa> --background`.
    - `MaintenanceScheduleStore`: define e persiste os metadados das tarefas (`CheckUpdates`, `AutoUpdatePackages`, `SelfUpdate`, `CloudBackup`, `CleanupCache` — inspirado em `MaintenanceTaskKind` e `MaintenanceScheduleStore` do UniGetUI).
    - `BackgroundEfficiencyGuard`: quando executado com `--background`, aplica prioridade `BelowNormal` + EcoQoS (`SetProcessInformation` `ProcessPowerThrottling` via `CsWin32`) e verifica política de bateria/energia antes de rodar tarefas pesadas.
  - Expor na CLI: `winprovision schedule [list|enable|disable|status|run] [<tarefa>] [--interval <horas>] [--background] [--json]`.
- **Validação**: Testes do `MaintenanceScheduleStore`, geração de definição/argumentos do Task Scheduler, modo EcoQoS e despacho na CLI.
- **Commit**: `[BLOCO-23] Implementar Platform.Scheduler integrado ao Task Scheduler com modo EcoQoS`

### `BLOCO-24` — Atualizações Automáticas (`Platform.AutoUpdate`: Pacotes + Auto-Atualização do App)
- **O que fazer**:
  - Criar `src/Platform/Platform.AutoUpdate/`:
    - `PackageAutoUpdater`: consulta atualizações disponíveis via `MultiProviderOrchestrator`, filtra pacotes ignorados/fixados (`ISettingsStore`), aplica atualizações silenciosas com `WindowsInstallerLock`, grava histórico e notifica via `INotificationService`.
    - `AppSelfUpdater`: verifica novas versões do `WinProvision` no GitHub Releases (com cache `ETag`), valida `SHA-256` obrigatório via `IDownloadService` (`aria2c`), respeita um gate de segurança (`IdleSelfUpdateGate` — nunca substitui o binário se houver operação em curso) e agenda a troca atômica fora de processo.
  - Conectar `Platform.AutoUpdate` às tarefas `AutoUpdatePackages` e `SelfUpdate` do `Platform.Scheduler`.
  - Expor na CLI: `winprovision self-update [--check|--apply] [--json]`.
- **Validação**: Testes de lista de ignorados, gate de ociosidade, cache ETag, verificação SHA-256 obrigatória no self-update e CLI.
- **Commit**: `[BLOCO-24] Implementar Platform.AutoUpdate para pacotes e self-update seguro com SHA-256`

### `BLOCO-25` — Backup Local e em Nuvem via GitHub Gist (`Platform.CloudBackup`)
- **O que fazer**:
  - Criar `src/Platform/Platform.CloudBackup/` (inspirado em `GitHubCloudBackupService` e `LocalBackupManager` do UniGetUI, sob MIT):
    - `GitHubDeviceAuthClient`: fluxo OAuth Device Flow (`github.com/login/device/code`) + suporte a PAT manual, salvando o token exclusivamente no `ISecureSettingsStore` (DPAPI).
    - `GistBackupService`: serializa e envia para um GitHub Gist privado um pacote completo contendo `packages.ubundle`, `settings.json` (sem segredos!) e perfis de provisionamento; no `pull/restore`, **cria antes um snapshot local de segurança** (`LocalBackupManager` com rotação) antes de aplicar configurações ou importar pacotes.
  - Conectar ao `Platform.Scheduler` (`CloudBackup` automático).
  - Expor na CLI: `winprovision backup [local|gist] [login|logout|push|pull|list|status] [--file <caminho>] [--json]`.
- **Validação**: Testes com HTTP mockado do GitHub Gist API + Device Flow, preservação de segredos fora do backup, rollback local e auditoria final `dotnet test` + `dotnet publish` NativeAOT (`IlcTreatWarningsAsErrors=true`).
- **Commit**: `[BLOCO-25] Implementar Platform.CloudBackup via GitHub Gist, backup local e fechar plataforma v2`

## `BLOCO-59` — Login, Gist e backup iguais aos do UniGetUI (substitui o desenho do `BLOCO-25`)

- **Login**: OAuth Device Flow (BLOCO-229 a 233), escopos `read:user gist`, sem PAT e sem `client_secret`. Sessão cifrada com DPAPI em `%LOCALAPPDATA%\WinProvision\auth\`.
- **Nuvem**: até 3 Gists secretos independentes (BLOCO-231), cada um com configurações, coleção de pacotes ou ambos. O backup automático mantém o slot `Auto - <computador>`.
- **Local**: arquivos `.ubundle` em `Documentos\WinProvision` (ou pasta escolhida), com data opcional no nome e limite de cópias.
- **Automático**: os backups ativados rodam ao abrir o aplicativo e na tarefa agendada `CloudBackup`.
- O backup não inclui mais configurações nem perfis de provisionamento.

### OAuth App (obrigatório para o login)

1. Crie um OAuth App em <https://github.com/settings/developers> (o formulário exige uma *callback URL*, que o Device Flow não usa).
2. O login usa o OAuth Device Flow (BLOCO-229 a 233): marque **Enable Device Flow** no OAuth App. Antes do build ou publish, defina `WINPROVISION_GITHUB_CLIENT_ID` (público; não há `client_secret`). A mesma variável, definida na execução, tem prioridade.
