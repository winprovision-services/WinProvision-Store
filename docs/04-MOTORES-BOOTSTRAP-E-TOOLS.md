# 04 — Verificação de Motores, Auto-Provisionamento e Pasta `Tools/`

Um diferencial central do **WinProvision.Next** sobre o UniGetUI é funcionar em **Windows recém-formatado, LTSC, Windows Sandbox, `SetupComplete.cmd` (`SYSTEM`) e `FirstLogon`**, onde `winget`, `store.exe` ou `choco` frequentemente ainda não existem ou estão quebrados.

---

## 1. Contrato de Saúde e Bootstrap (`IEngineBootstrap`)

Todo provedor possui um submódulo isolado `<Dominio>.Bootstrap` que implementa:
1. **`ProbeAsync()`**: verifica em < 200 ms se o motor está presente, funcional e compatível com o contexto atual (`SYSTEM` vs `User`).
2. **`EnsureReadyAsync()`**: se o motor estiver ausente ou corrompido (e a política permitir auto-provisionamento), instala/repara o motor silenciosamente reportando `OperationProgress`.

---

## 2. Estratégia por Motor

### A. `WinGet.Bootstrap` (Alinhado com `winget-cli`, `UniGetUI` e `pinget`)
- **Cenário 1 — Sessão de Usuário / `FirstLogon` (Motor saudável)**:
  - Usa COM nativo (`Microsoft.Management.Deployment` / `winrtact.dll` em `Tools/winget-interop/`) para leituras rápidas e `winget.exe` oficial (ou COM) para mutações.
- **Cenário 2 — Sessão de Usuário / `FirstLogon` (WinGet ausente ou quebrado — ex: LTSC / ISO limpa)**:
  - Baixa via `Core.Download` (`aria2c`) os pacotes oficiais assinados pela Microsoft (`Microsoft.VCLibs.140.00.UWPDesktop`, `Microsoft.UI.Xaml.2.8` e `Microsoft.DesktopAppInstaller.msixbundle` da release oficial `microsoft/winget-cli`), valida assinatura Authenticode/SHA-256 e registra via API WinRT `Windows.Management.Deployment.PackageManager` (sem scripts PowerShell lentos).
  - Para reparo de fontes corrompidas, executa a sequência determinística inspirada em `WinGetRepair.cs` do UniGetUI (limpeza de `%TEMP%\WinGet`, módulo e App Installer presos à release fixada, `winget source update` e `source reset --force` só se as fontes continuarem quebradas).
- **Cenário 3 — `NT AUTHORITY\SYSTEM` (`SetupComplete.cmd` / `Session 0`)**:
  - Por limitação oficial da Microsoft, o MSIX `Microsoft.DesktopAppInstaller` não ativa sob `LocalSystem`.
  - O `WinGet.Orchestrator` detecta `PrivilegeLevel.System` via `IExecutionEnvironment` e roteia automaticamente a resolução do catálogo WinGet e o download de instaladores Win32 (`exe`/`msi`/`inno`/`nullsoft` com escopo `Machine`) para o utilitário **`Tools/pinget/pinget.exe`** (MIT, `Devolutions/pinget`) + execução silenciosa com `WindowsInstallerLock`! Pacotes exclusivos de usuário (`msix` de perfil ou `Scope=User`) são enfileirados automaticamente para o gancho de `FirstLogon`.

### B. `Store.Bootstrap` (`store.exe` / Microsoft Store)
- Alinhado diretamente com `UniGetUI.PackageEngine.Managers.MicrosoftStore`:
  - Verifica disponibilidade de `store.exe` (pacote `Microsoft.WindowsStore_8wekyb3d8bbwe`, Product ID `9WZDNCRFJBMP`).
  - Se a Microsoft Store não estiver registrada na máquina (ex: LTSC/imagem enxuta) e um pacote `msstore` for solicitado em sessão de usuário, aciona `wsreset.exe -i` e aguarda o provisionamento do AppX da Store com timeout controlado.
  - Em `SetupComplete` (`SYSTEM`), operações `msstore` são automaticamente diferidas para `FirstLogon` (pois licenciamento SFS/Store exige sessão de usuário).
  - Desinstalação: como `store.exe` não possui verbo `uninstall`, utiliza remoção direta de MSIX/AppX via `PackageManager` WinRT (mesmo princípio do UniGetUI).
  - Auto-atualização da própria Store: trata os códigos `0xC000013A` (`STATUS_CONTROL_C_EXIT`), `0x40010004` e `1067` como sucesso quando o AppX Deployment Service reinicia o `store.exe` ao atualizar a si mesmo.

### C. `Chocolatey.Bootstrap` (`choco.exe`)
- Verifica `%ChocolateyInstall%\bin\choco.exe` (padrão `C:\ProgramData\chocolatey\bin\choco.exe`).
- Se ausente quando um pacote `choco` for requisitado (funciona perfeitamente tanto em `SYSTEM`/`SetupComplete` quanto em `Admin`/`FirstLogon`):
  - Baixa o pacote oficial `chocolatey.nupkg` de `https://community.chocolatey.org/api/v2/package/chocolatey`, valida integridade, extrai e executa a inicialização offline/headless sem depender de configurações frágeis de ExecutionPolicy externa, atualizando o `PATH` do processo atual imediatamente.

---

## 3. Padrão de `Tools/` e Gerenciador de Download (`aria2c`)

Não mantemos código próprio de acelerador HTTP (*Viper* foi aposentado).
- **`Core.Download` (`Aria2DownloadService` + `HttpFallbackDownloadService`)**:
  - Para arquivos pequenos (< 5 MB, metadados/JSON): usa `SocketsHttpHandler` nativo do .NET (evita custo de criar processo).
  - Para instaladores e bundles (>= 5 MB): invoca `Tools/aria2/<rid>/aria2c.exe` (`--max-connection-per-server=8 --split=8 --min-split-size=1M --file-allocation=falloc --allow-overwrite=true --auto-file-renaming=false --summary-interval=1`), parseia progresso em streaming e valida o `SHA-256` final em C#. Se `aria2c.exe` não estiver presente, faz fallback transparente para `SocketsHttpHandler` em streaming para disco (`FileOptions.Asynchronous | FileOptions.SequentialScan`).
- **Estrutura estrita de `Tools/<Ferramenta>/`**:
  - `tool.json` (versão, URL oficial, licença, modo de invocação e hashes SHA-256).
  - `LICENSE` ou `LICENSE.txt` obrigatório na própria subpasta.
  - Registro correspondente em `THIRD-PARTY-NOTICES.md`.
