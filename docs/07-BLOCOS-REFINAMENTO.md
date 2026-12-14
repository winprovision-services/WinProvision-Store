# 07 — Blocos de Refinamento Especialista, Correções e Hardening (`BLOCO-15` a `BLOCO-19`)

> **Objetivo desta fase**: Eliminar todas as simplificações, avisos de "ainda não suportado", lacunas de elevação/COM/APIs do Windows e falta de binários verificados em `Tools/`. **Proibido usar gambiarras, stubs ou fallbacks silenciosos falsos.**

---

## Diagnóstico das Lacunas Encontradas na Auditoria

1. **`Tools/gsudo/tool.json` sem `sha256` e elevação não centralizada**: `ToolRegistry.ResolveAsync("gsudo")` falha porque o manifesto não declara `sha256`. Além disso, a elevação UAC via `gsudo` precisa ser um serviço compartilhado em `WinProvision.Core/Elevation/` (`IElevationService`), não código ad-hoc por provider.
2. **Binários de `Tools/` pendentes e `doctor` superficial**: `aria2`, `pinget` e `7zip-extra` ainda não foram sincronizados, e `CliRunner.DoctorAsync` só checa `Directory.Exists(ToolsRoot)` em vez de validar cada ferramenta via `IToolLocator`.
3. **WinGet COM (`winrtact.dll`) ocioso e Bootstrap dependente da PSGallery**: `WinGetClient` resolve `winrtact.dll`, mas ainda não realiza ativação COM nativa (`ComWrappers` AOT-safe); e `WinGetBootstrap` depende de `Install-Module Microsoft.WinGet.Client` em vez de instalar diretamente `VCLibs`, `UI.Xaml` e `DesktopAppInstaller` via WinRT `PackageManager.AddPackageAsync`.
4. **Comandos e flags da CLI com `NotImplemented` / avisos**: `source add/remove/reset`, `show --versions`, `install --force`, `upgrade --include-unknown` e `apply --continue-on-error` ainda não têm implementação real ponta a ponta.
5. **`ProvisioningProfile` sem `Packages`**: o `apply --phase setup-complete|first-logon` ainda não instala pacotes nem difere pacotes `User`/`msstore` para `first-logon.json`.
6. **APIs nativas do Windows (`CsWin32`)**: falta `RestartManager` (`RmGetList`) em `Core.WindowsApi` para detectar processos travando arquivos antes de atualizar/desinstalar (como no `UniGetUI`).

---

## Blocos de Execução (`BLOCO-15` a `BLOCO-19`)

### `BLOCO-15` — Elevação Especialista (`IElevationService` / `gsudo`), Integridade de `Tools/` e `doctor` Real
- **O que fazer**:
  - Calcular e registrar o `sha256` real de `Tools/gsudo/win-x64/WinProvision Elevator.exe` em `Tools/gsudo/tool.json` (e garantir `LICENSE.txt` válido).
  - Executar `scripts/Sync-Tools.ps1` (ou validar com testes determinísticos + provisionar binários reais quando houver rede) para popular `aria2c.exe`, `pinget.exe` e `7zr.exe` com `sha256` real e `status: "provisioned"`.
  - Criar `IElevationService` e `GsudoElevationService` em `WinProvision.Core/Elevation/`:
    - Se já for `Administrator` ou `SYSTEM`, executa direto via `IProcessRunner`.
    - Se for `StandardUser` em sessão interativa, invoca `Tools/gsudo` (`WinProvision Elevator.exe` validado por `IToolLocator`) passando argumentos sem concatenar shell injection.
    - Se for `StandardUser` em sessão não interativa, retorna `OperationErrorCode.ElevationRequired` explicitamente.
  - Atualizar `ChocolateyInstaller`, `WinGetInstaller` e `CliRunner.DoctorAsync` / `BootstrapAsync("tools")`:
    - `doctor` e `bootstrap tools` devem consultar `IToolLocator.ResolveAsync` para **cada ferramenta** (`gsudo`, `winget-interop`, `aria2`, `pinget`, `7zip-extra`), reportando versão, arquitetura e validade do `SHA-256`.
- **Validação**: `ToolRegistry` resolve `gsudo` com sucesso; testes unitários de `GsudoElevationService` (Admin vs StandardUser interativo vs não interativo) e `doctor` validando cada tool.
- **Commit**: `[BLOCO-15] Centralizar elevacao via gsudo em Core, corrigir SHA-256 de Tools e validacao real no doctor`

> **Divisão decidida**: `BLOCO-16` foi dividido em `BLOCO-16A` (ativação COM nativa, executado primeiro) e `BLOCO-16B` (bootstrap WinRT direto, pendente de aprovação de dependência de projeção WinRT e de hashes oficiais). O texto original está preservado abaixo como referência de escopo.

### `BLOCO-16A` — Ativação COM Nativa (`winrtact.dll`) em `WinGet.Interop` e Seleção COM/CLI
- **O que fazer**:
  - Em `WinGet.Interop/WinRt/`: `WinRtActivator` AOT-safe que resolve `winrtact.dll` via `IToolLocator` (hash verificado), carrega com `NativeLibrary`, obtém o export `WinGetServerManualActivation_CreateInstance` (verificado: `winrtact.dll` não exporta `DllGetActivationFactory`) e cria `Microsoft.Management.Deployment.PackageManager` (CLSID `C53A4F16-787E-42A4-B304-29EFFB4BF597`, IID `IUnknown`), confirmando a classe de runtime por `GetRuntimeClassName`. Usa `delegate* unmanaged` e `LibraryImport` (`combase.dll`), captura `SEHException` na fronteira nativa e libera o objeto antes de descarregar a DLL.
  - `WinGetTransportSelector`: decisão pura COM → CLI → Unavailable, com motivo textual.
  - Sem consultas COM ainda: as operações continuam via CLI até o `BLOCO-16B`.
- **Validação**: testes de seleção, de ferramenta ausente (sem carregar DLL) e de resolução real do export na `winrtact.dll` verificada.
- **Commit**: `[BLOCO-16A] Ativar winrtact.dll via COM AOT-safe em WinGet.Interop e selecionar transporte COM/CLI`

### `BLOCO-16B` — Bootstrap WinRT Direto Offline/LTSC (concluído)
- **O que foi feito**: `WinGetDirectBootstrap` baixa via `IDownloadService` (com SHA-256) o pacote oficial de dependências e o App Installer da release v1.30.320, extrai e verifica cada dependência por hash e registra tudo com `IWinGetPackageRegistrar` (`WinRtPackageRegistrar`, `PackageManager.AddPackageByUriAsync`). `WinGetBootstrap` usa esse caminho primeiro e cai no reparo PowerShell se ele falhar. Os hashes ficam em `WinGetReleasePins.Official`.
- **Dependência de projeção**: a projeção WinRT já vem do TFM `net10.0-windows10.0.26100.0` (como em `MicrosoftStore.Installer`), então nenhum pacote NuGet novo foi adicionado.
- **Validação**: 10 testes em `WinGetDirectBootstrapTests.cs` (ordem de instalação, hash do arquivo e de cada dependência, arquitetura sem pin, falha de registro, limpeza, `EnsureReady` com e sem fallback). Publicação NativeAOT do CLI sem warnings.
- **Limite**: o registro real via `AddPackageByUriAsync` não foi executado neste ambiente, para não alterar o sistema do usuário. Só os hashes e o fluxo foram verificados.
- **Commit**: `[BLOCO-16B] Bootstrap WinRT direto do WinGet com hashes oficiais fixados e fallback PowerShell`

### `BLOCO-16` (escopo original, referência)
- **O que fazer**:
  - Em `WinGet.Interop`:
    - Implementar `WinGetComClient` AOT-safe (usando `System.Runtime.InteropServices.Marshalling` / `ComWrappers` e `NativeLibrary.Load` apontando para `Tools/winget-interop/<rid>/winrtact.dll` quando a ativação padrão falhar) para consultas rápidas de catálogo/inventário em memória sem custo de spawnar `winget.exe`, mantendo fallback limpo e explícito para `winget.exe` / `pinget.exe`.
  - Em `WinGet.Bootstrap`:
    - Implementar caminho primário sem PowerShell Gallery para máquinas limpas/LTSC: baixar via `IDownloadService` (`aria2c`) os pacotes oficiais da Microsoft (`Microsoft.VCLibs.140.00.UWPDesktop`, `Microsoft.UI.Xaml.2.8`, `Microsoft.DesktopAppInstaller.msixbundle`) com verificação de hash/assinatura e registrar via API WinRT `Windows.Management.Deployment.PackageManager.AddPackageAsync`.
    - Manter `Repair-WinGetPackageManager` via PowerShell apenas como fallback secundário quando o registro WinRT direto falhar.
- **Validação**: Testes unitários do fluxo de seleção COM vs CLI, bootstrap WinRT (com mocks de download/registro) e zero warnings NativeAOT (`IlcTreatWarningsAsErrors=true`).
- **Commit**: `[BLOCO-16] Implementar ativacao COM nativa em WinGet.Interop e bootstrap WinRT direto no WinGet.Bootstrap`

### `BLOCO-17` — Fontes Reais (`IPackageSourceProvider`), Detalhes/Versões e Flags Completas da CLI (concluído)
- **O que fazer**:
  - Adicionar em `WinProvision.Contracts`:
    - `PackageSourceInfo(string Name, string Url, string? Type)` e `IPackageSourceProvider` (`GetSourcesAsync`, `AddSourceAsync`, `RemoveSourceAsync`, `ResetSourcesAsync`).
    - Estender `IPackageProvider` (ou criar `IPackageDetailsProvider` em `Contracts`) com `GetDetailsAsync(PackageIdentity)` retornando versões disponíveis, publisher, descrição e URL.
    - Adicionar `bool IncludeUnknown = false` em queries/upgrade e respeitar `InstallRequest.Force` (já ou adicionando `bool Force = false` em `InstallRequest`).
  - Implementar nos especialistas:
    - `WinGet.Catalog` + `WinGet.Orchestrator`: `source list/add/remove/reset` e `show --versions` reais.
    - `Chocolatey.Catalog` + `Chocolatey.Orchestrator`: `source list/add/remove` reais (`choco source`).
    - `WinGet.Installer` e `Chocolatey.Installer`: honrar `Force = true` (`--force`).
    - `WinGet.Inventory` e `MicrosoftStore.Inventory`: respeitar `IncludeUnknown` no `upgrade --all --include-unknown`.
  - Atualizar `CliRunner`: remover os avisos falsos e o `NotImplemented` de `source`; todas as flags documentadas em `docs/05-ESPECIFICACAO-CLI.md` passam a funcionar de verdade.
- **Validação**: Testes em `WinProvision.Providers.Tests` e `WinProvision.Cli.Tests` cobrindo `source add/remove/reset`, `show --versions`, `install --force` e `upgrade --all --include-unknown`.
- **Commit**: `[BLOCO-17] Implementar IPackageSourceProvider, show --versions, --force e --include-unknown reais`
- **Limites honestos**:
  - `MicrosoftStore`: `--include-unknown` é aceito pelo contrato e ignorado de propósito (a Store não tem essa flag).
  - `Chocolatey`: `--include-unknown` também é ignorado (`choco outdated` não tem equivalente); `source reset` retorna `NotSupported` (o choco não tem restauração de fontes padrão); `GetDetailsAsync` retorna `NotSupported` (só `show --versions` é suportado).
  - Testes de CLI cobrem `source add` (delegação real), `show --versions`, `upgrade --all --include-unknown` e `install --force`. `source remove`/`reset` e a emissão de `NotSupported` para provedores sem fontes não têm teste de CLI dedicado.

### `BLOCO-18` — Pacotes no `ProvisioningProfile` (`SetupComplete` -> `FirstLogon`) e `--continue-on-error`
- **O que fazer**:
  - Criar em `WinProvision.Contracts` a abstração `IPackageBatchApplier` (ou `ApplyPackageRequest`), preservando **100% do isolamento** (o domínio `Provisioning` continua sem referenciar `WinGet`, `Chocolatey` ou `MicrosoftStore`).
  - Expandir `ProvisioningProfile` (`SchemaVersion = 1` mantendo retrocompatibilidade) com `List<ProfilePackage>? Packages` (`Provider`, `Id`, `Version`, `Scope`, `CustomArguments`).
  - Atualizar `ProvisioningRouting.Route`:
    - Em `SetupComplete` (`SYSTEM`): pacotes `choco` e `winget` escopo `Machine` (ou `Default` resolvido para `Machine`) executam imediatamente (via `pinget` / `choco`); pacotes `msstore` ou explicitamente `Scope = User` são **diferidos automaticamente** para `Pending/first-logon.json` + `RunOnce`.
    - Em `FirstLogon`: executa os pacotes diferidos no contexto do usuário.
  - Implementar `bool continueOnError` real no `ProvisioningOrchestrator` e conectar a flag `--continue-on-error` no `CliRunner` (sem aviso falso!).
  - Atualizar `samples/workstation-profile.json` com exemplo real de `packages` + `tweaks` + `appxCleanup`.
- **Validação**: Testes cobrindo roteamento de pacotes `SetupComplete` -> `FirstLogon`, `--continue-on-error` (falha parcial vs parada imediata) e preservação de isolamento em `ModularBoundaryTests`.
- **Commit**: `[BLOCO-18] Suportar pacotes por fase no ProvisioningProfile e --continue-on-error sem acoplar providers`

### `BLOCO-19` — APIs Nativas do Windows com `CsWin32` (`RestartManager` + Conectividade) e Auditoria Final NativeAOT
- **O que fazer**:
  - Adicionar `Microsoft.Windows.CsWin32` em `WinProvision.Core` com `NativeMethods.txt` AOT-safe (zero P/Invoke artesanal duplicado).
  - Implementar em `WinProvision.Core/WindowsApi/`:
    - `RestartManagerLockDetector` (`RmStartSession`, `RmRegisterResources`, `RmGetList`, `RmEndSession`): identifica processos travando arquivos/instaladores antes de upgrades ou desinstalações (padrão UniGetUI `LockedFiles`), emitindo mensagem clara com o nome/PID do processo bloqueador.
    - `WindowsConnectivityProbe`: verificação leve de conectividade antes de `Bootstrap`/`Download`.
  - Rodar validação final completa:
    1. `dotnet test WinProvision.Next.slnx` (0 falhas, 0 warnings).
    2. `dotnet publish src/WinProvision.Cli/WinProvision.Cli.csproj -c Release -r win-x64` (`IlcTreatWarningsAsErrors=true`, 0 warnings).
    3. `scripts/Measure-Footprint.ps1` (RAM < 25 MB, 0 órfãos) e `scripts/Test-ProvisioningPhases.ps1`.
- **Validação**: Todos os testes, publish NativeAOT e scripts de auditoria aprovados.
- **Commit**: `[BLOCO-19] Integrar CsWin32 (RestartManager e conectividade) e fechar auditoria NativeAOT`
