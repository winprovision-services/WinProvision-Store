# 06 — Plano Completo de Implantação por Blocos (Para Execução pelo Claude)

> **Instrução ao Agente Executor (Claude)**:
> Execute **estritamente um bloco por vez**, na ordem abaixo.
> Ao concluir cada bloco:
> 1. Rode `dotnet test WinProvision.Next.slnx` e garanta **100% de aprovação** (incluindo `ModularBoundaryTests`) e zero warnings de AOT.
> 2. Atualize `THIRD-PARTY-NOTICES.md` caso tenha portado código MIT do `UniGetUI` / `winget-cli` ou adicionado binário em `Tools/`.
> 3. Faça **um commit Git exclusivo para o bloco** no formato `[BLOCO-XX] Título` descrevendo no corpo **todos os arquivos criados/alterados**.
> **NÃO implemente GUI/aparência**: o escopo vai do `BLOCO-01` ao `BLOCO-14` cobrindo 100% do motor, provedores, bootstrap, ferramentas, provisionamento e CLI.

---

## Fase A — Fundação, Ferramentas e Infraestrutura Compartilhada (`Core` & `Engine.Base`)

### `BLOCO-01` — Refinamento de `Contracts`, `Core` (Logs Rotativos, Locks MSI e ARP) e Fronteiras
- **O que fazer**:
  - Expandir `WinProvision.Contracts` com contratos de `IEngineBootstrap`, `IDownloadService`, `PackageDetails`, `PackageSource` e códigos `HRESULT` do WinGet (`0x8A1500XX`).
  - Adicionar em `WinProvision.Core`:
    - `BoundedFileLogger` (rotação rígida de 5 MB x 2 arquivos para proteger SSD).
    - `WindowsInstallerLock` (`Global\_MSIExecute` via `LibraryImport` AOT-safe — adaptar com atribuição MIT de `UniGetUI.PackageEngine.Managers.WinGet/Helpers/WindowsInstallerLock.cs`).
    - `ArpRegistryReader` (leitura rápida de chaves `Uninstall` x64/x86/HKCU — inspirado em `ArpRegistryHelper.cs` do UniGetUI).
  - Atualizar `ModularBoundaryTests` para cobrir `WinProvision.Engine.Base`, `Providers/*`, `Orchestration` e `Cli`, limpando warnings de analisadores (`CA1000`, `CA1707`, `CA1716`).
- **Validação**: `dotnet test` passando 100% sem warnings.
- **Commit**: `[BLOCO-01] Refinar Contracts, Core (MSI lock, ARP, logger rotativo) e testes de arquitetura`

### `BLOCO-02` — Gerenciador de `Tools/` (SHA-256) e Motor de Download com `Aria2c` + Fallback HTTP
- **O que fazer**:
  - Implementar `Core/Tools/ToolRegistry.cs` que lê `Tools/<nome>/tool.json` (usando JSON Source-Gen), localiza o binário por arquitetura (`win-x64`/`win-arm64`) e valida seu hash `SHA-256`.
  - Criar script `scripts/Sync-Tools.ps1` para baixar/atualizar de fontes oficiais e gravar hashes SHA-256 e `LICENSE.txt` de `aria2` (`aria2c.exe`), `pinget` (`pinget.exe`) e `7zip-extra` (`7zr.exe`) em `Tools/`.
  - Implementar `Core/Download/DownloadService.cs`: usa `SocketsHttpHandler` streaming para arquivos pequenos (< 5 MB) e `aria2c.exe` out-of-process para payloads maiores, com verificação obrigatória de `SHA-256` e limpeza transacional `.partial`.
- **Validação**: Testes unitários de `ToolRegistry` (hash válido vs adulterado) e `DownloadService`.
- **Commit**: `[BLOCO-02] Implementar ToolRegistry com SHA-256, Sync-Tools e DownloadService via Aria2c`

### `BLOCO-03` — `WinProvision.Engine.Base` (Base Compartilhada Estilo UniGetUI)
- **O que fazer**:
  - Criar `src/WinProvision.Engine.Base/WinProvision.Engine.Base.csproj` (`IsAotCompatible=true`).
  - Implementar `PackageProviderBase` (cache de snapshot de instalados com TTL de 5 min, idempotência de instalação, estado de saúde).
  - Implementar `ProgressLineCollapser` e `TableColumnParser` (streaming sem alocação excessiva — adaptado sob MIT do UniGetUI).
  - Implementar `VersionComparer` semântico e `NuGetLiteClient` (suporte enxuto NuGet V3/V2/pasta local inspirado no `AGENTS.md` do UniGetUI).
- **Validação**: `WinProvision.Engine.Tests` testando parser de tabelas, comparação de versões, TTL de snapshot e fronteira arquitetural.
- **Commit**: `[BLOCO-03] Criar WinProvision.Engine.Base com parsers streaming, cache TTL e NuGetLiteClient`

---

## Fase B — Domínio Modular `WinGet` (`src/Providers/WinGet/`)

### `BLOCO-04` — `WinGet.Interop` e `WinGet.Bootstrap` (Auto-Provisionamento + `SYSTEM`/`pinget`)
- **O que fazer**:
  - Criar `WinGet.Interop`: abstrai execução de `winget.exe`, ativação COM (`winrtact.dll`) e execução portátil via `Tools/pinget/pinget.exe`, mais tabela oficial de tradução de `HRESULT` (`0x8A1500XX`, portando dados de `OfficialReturnCodes.tsv` do legado/winget-cli).
  - Criar `WinGet.Bootstrap`:
    - `ProbeAsync()`: detecta `winget.exe`, saúde das sources e privilégio (`SYSTEM` vs `User`).
    - `EnsureReadyAsync()`: em contexto de usuário sem WinGet, baixa e registra `VCLibs`, `UI.Xaml` e `Microsoft.DesktopAppInstaller` via WinRT `PackageManager`; para reparo, limpa cache/reseta sources (consonante com `WinGetRepair.cs` do UniGetUI). Em `SYSTEM` (`SetupComplete`), valida prontidão do `pinget.exe`.
- **Validação**: Testes unitários simulando cenários `Healthy`, `MissingInUser`, `BrokenSources` e `RunningAsSystem`.
- **Commit**: `[BLOCO-04] Implementar WinGet.Interop e WinGet.Bootstrap com suporte a SYSTEM e auto-reparo`

### `BLOCO-05` — `WinGet.Catalog` e `WinGet.Inventory` (Especialistas Isolados de Leitura)
- **O que fazer**:
  - Criar `WinGet.Catalog`: busca (`Search`), detalhes/versões (`Show`) e gerenciamento de fontes (`Source list/add/remove/reset`), sem conhecer `WinGet.Installer` nem `WinGet.Inventory`.
  - Criar `WinGet.Inventory`: listagem de instalados (`List`), detecção de atualizações (`Upgrades`), pins e cruzamento com `ArpRegistryReader`.
- **Validação**: Testes de parsing realistas com fixtures de saída do `winget` e `pinget` + `ModularBoundaryTests`.
- **Commit**: `[BLOCO-05] Implementar submódulos isolados WinGet.Catalog e WinGet.Inventory`

### `BLOCO-06` — `WinGet.Installer` e `WinGet.Orchestrator`
- **O que fazer**:
  - Criar `WinGet.Installer`: operações `Install`, `Upgrade`, `Uninstall` e `Repair`, respeitando `WindowsInstallerLock`, escopo (`User`/`Machine`), argumentos silenciosos/customizados e mapeando exit codes (`0`, `3010`, `0x8A1500XX`) para `OperationResult`.
  - Criar `WinGet.Orchestrator`: único ponto público do domínio `WinGet` (`IPackageProvider`), orquestrando `Bootstrap`, `Catalog`, `Inventory` e `Installer` (e roteando automaticamente para `pinget`/modo `Machine` sob `NT AUTHORITY\SYSTEM`).
- **Validação**: Testes de orquestração completa do WinGet (incluindo fallback, erro `1618` MSI busy e `3010` reboot).
- **Commit**: `[BLOCO-06] Implementar WinGet.Installer e WinGet.Orchestrator completando o domínio WinGet`

---

## Fase C — Domínio Modular `MicrosoftStore` (`src/Providers/MicrosoftStore/`)

### `BLOCO-07` — `Store.Bootstrap`, `Store.Catalog` e `Store.Inventory` (Consonante com `store.exe` do UniGetUI)
- **O que fazer**:
  - Criar `Store.Bootstrap`: verifica presença de `store.exe` (`Microsoft.WindowsStore_8wekyb3d8bbwe`), bloqueia/difere execução em `SYSTEM` (`Session 0`) e aciona restauração (`wsreset -i`) em sessão de usuário quando necessário.
  - Criar `Store.Catalog`: `store search` e `store show`, cacheando mapeamento `ProductId` <-> `PackageFamilyName` (adaptado sob MIT de `MicrosoftStorePkgDetailsHelper.cs` e `MicrosoftStoreOutput.cs` do UniGetUI).
  - Criar `Store.Inventory`: `store installed` e `store updates` + índice local de AppX (`InstalledAppxIndex`).
- **Validação**: Testes unitários com fixtures reais de saída do `store.exe` e verificação de fronteira.
- **Commit**: `[BLOCO-07] Implementar Store.Bootstrap, Store.Catalog e Store.Inventory baseados em store.exe`

### `BLOCO-08` — `Store.Installer` e `Store.Orchestrator`
- **O que fazer**:
  - Criar `Store.Installer`: `store install <id>`, `store update <target> --apply` (tratando `0xC000013A` / `0x40010004` / `1067` na auto-atualização da própria Store como sucesso, igual ao `MicrosoftStore.cs` do UniGetUI) e desinstalação via API WinRT `PackageManager.RemovePackageAsync` (visto que `store.exe` não possui `uninstall`).
  - Criar `Store.Orchestrator`: implementa `IPackageProvider` coordenando os submódulos da Store.
- **Validação**: Testes cobrindo install, self-update da Store, erro de licença paga (`MentionsPurchaseRequired`) e uninstall AppX.
- **Commit**: `[BLOCO-08] Implementar Store.Installer e Store.Orchestrator`

---

## Fase D — Domínio Modular `Chocolatey` e Bundles (`src/Providers/Chocolatey/`)

### `BLOCO-09` — Domínio Completo `Chocolatey` (`Bootstrap`, `Catalog`, `Inventory`, `Installer`, `Orchestrator`)
- **O que fazer**:
  - `Chocolatey.Bootstrap`: detecta `choco.exe` e realiza provisionamento headless do `chocolatey.nupkg` quando ausente (compatível com `SYSTEM` e `Admin`).
  - `Chocolatey.Catalog`: busca rápida via `NuGetLiteClient` de `Engine.Base` (e fallback CLI `choco search --limit-output`).
  - `Chocolatey.Inventory`: `choco list -r` e `choco outdated -r`.
  - `Chocolatey.Installer`: `choco install/upgrade/uninstall -y --no-progress` com detecção de elevação obrigatória (ou uso de `Tools/gsudo` em modo interativo).
  - `Chocolatey.Orchestrator`: implementa `IPackageProvider`.
- **Validação**: Testes de parsing `-r` (`Nome|Versao`), bootstrap simulado e `ModularBoundaryTests`.
- **Commit**: `[BLOCO-09] Implementar domínio modular completo do Chocolatey com auto-bootstrap`

### `BLOCO-10` — `WinProvision.Orchestration` e Compatibilidade de Bundles (`winget` + `.ubundle` UniGetUI)
- **O que fazer**:
  - Criar `src/WinProvision.Orchestration`: registro lazy dos providers (`winget`, `msstore`, `choco`), busca paralela com timeout por provider, deduplicação de pacotes instalados, fila serializada de mutações e histórico leve de operações.
  - Implementar em `Engine.Base/Bundles` + `Orchestration`: importação e exportação compatível tanto com `winget export` JSON quanto com `.ubundle` (JSON de pacotes do UniGetUI).
- **Validação**: Testes de orquestração multi-provider, deduplicação e round-trip de export/import `.ubundle` e `winget`.
- **Commit**: `[BLOCO-10] Implementar WinProvision.Orchestration e suporte a bundles winget e UniGetUI`

---

## Fase E — Domínio `Provisioning` (`SetupComplete` & `FirstLogon`) e `WinProvision.Cli`

### `BLOCO-11` — Domínio `Provisioning` (`SystemTweaks`, `AppxCleanup`, `Office`, `Orchestrator`)
- **O que fazer**:
  - Criar submódulos isolados em `src/Extensions/Provisioning/`:
    - `Provisioning.SystemTweaks`: aplicação idempotente e reversível de políticas de Registro/Serviços/Energia (separando escopo `HKLM`/`Machine` para `SetupComplete` e `HKCU`/`User` para `FirstLogon`).
    - `Provisioning.AppxCleanup`: remoção segura de bloatware (`Remove-AppxProvisionedPackage` online via Dism/WinRT em `SetupComplete` e pacotes de usuário em `FirstLogon`, com allowlist protegendo `DesktopAppInstaller`, `WindowsStore`, `VCLibs`, `UI.Xaml`).
    - `Provisioning.Office`: download/execução silenciosa do Office Deployment Tool (ODT) com XML gerado sem lixo em disco.
    - `Provisioning.Orchestrator`: interpreta o `ProvisioningProfile` JSON, executa a fase atual (`SetupComplete` ou `FirstLogon`), e agenda automaticamente em `C:\ProgramData\WinProvision\Pending\first-logon.json` + `RunOnce` tudo o que exigir sessão de usuário!
- **Validação**: Testes unitários de roteamento de fase (`SetupComplete` -> diferimento automático de tarefas `User`/`msstore` para `FirstLogon`) e proteção da allowlist de AppX.
- **Commit**: `[BLOCO-11] Implementar domínio Provisioning com roteamento SetupComplete e FirstLogon`

### `BLOCO-12` — `WinProvision.Cli` (Comandos Estilo `winget` e `store.exe` + NativeAOT)
- **O que fazer**:
  - Criar `src/WinProvision.Cli/WinProvision.Cli.csproj` (`OutputType=Exe`, `PublishAot=true`, `System.GC.ConserveMemory=5`, **zero** WindowsAppSDK/Avalonia).
  - Implementar parser de linha de comando zero-reflection cobrindo todos os verbos de `docs/05-ESPECIFICACAO-CLI.md`:
    `search`, `show`, `list`/`installed`, `updates`, `install`, `upgrade`/`update`, `uninstall`, `source`, `export`, `import`, `doctor`, `bootstrap`, `error`, `apply`.
  - Suportar saída humana limpa (progresso compacto em terminal interativo; texto plano limpo quando redirecionado/em `Session 0`) e `--json` determinístico via `JsonSerializerContext`.
- **Validação**: `WinProvision.Cli.Tests` validando parsing de todos os verbos, flags, saída `--json` e códigos de saída (`0`, `3010`, `1`, `2`, `5`, `130`).
- **Commit**: `[BLOCO-12] Implementar WinProvision.Cli com sintaxe winget/store e suporte NativeAOT`

---

## Fase F — Hardening NativeAOT, Benchmark de Recursos e Fechamento do Motor

### `BLOCO-13` — Publicação NativeAOT (`win-x64` e `win-arm64`) e Auditoria de CPU/RAM/SSD
- **O que fazer**:
  - Executar `dotnet publish src/WinProvision.Cli/WinProvision.Cli.csproj -c Release -r win-x64` (NativeAOT) e corrigir qualquer aviso de trimming/ILC (`IlcTreatWarningsAsErrors=true`).
  - Criar `scripts/Measure-Footprint.ps1` para medir automaticamente tempo de startup (`winprovision --version`, `winprovision doctor --json`), pico de Working Set (RAM < 25 MB) e ausência de arquivos órfãos em disco.
- **Validação**: Build NativeAOT limpo com `0` warnings e relatório de footprint aprovado.
- **Commit**: `[BLOCO-13] Validar publicação NativeAOT sem warnings e benchmark de recursos (CPU/RAM/SSD)`

### `BLOCO-14` — Harness de Simulação `SetupComplete` / `FirstLogon` e Documentação Final do Motor
- **O que fazer**:
  - Criar `scripts/Test-ProvisioningPhases.ps1` e suíte de integração validando o ciclo completo:
    1. `winprovision doctor --json`
    2. `winprovision apply samples/workstation-profile.json --phase setup-complete` (simulando `SYSTEM` / diferimento de `msstore`+`HKCU`)
    3. `winprovision apply C:\ProgramData\WinProvision\Pending\first-logon.json --phase first-logon`
  - Criar `samples/workstation-profile.json` documentado e revisar `THIRD-PARTY-NOTICES.md` + `README.md` deixando a camada `WinProvision.Orchestration` pronta para receber futuramente a GUI sem alterar nenhuma linha do motor.
- **Validação**: Todos os testes da solution + script de simulação de fases aprovados.
- **Commit**: `[BLOCO-14] Adicionar harness E2E SetupComplete/FirstLogon, perfil exemplo e fechar motor v2`
