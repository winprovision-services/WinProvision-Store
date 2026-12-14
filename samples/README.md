# Perfis de exemplo

## `workstation-profile.json`

Perfil de provisionamento de uma estação de trabalho, usado pelo harness `scripts/Test-ProvisioningPhases.ps1`.
Este arquivo é **JSON puro** (sem comentários): a explicação de cada campo está aqui.

| Campo | Significado |
| :--- | :--- |
| `schemaVersion` | Versão do esquema. Deve ser `1`. |
| `tweaks[]` | Ajustes de registro do tipo DWORD. |
| `tweaks[].id` | Identificador livre, usado em logs e relatórios. |
| `tweaks[].scope` | `Machine` grava em `HKLM` e roda no `SetupComplete` (SYSTEM). `User` grava em `HKCU` e é adiado para o `FirstLogon`. |
| `tweaks[].subKey` / `valueName` / `value` | Chave, nome e valor DWORD. Caminhos inseguros são recusados pelo motor. |
| `appxCleanup.scope` | `Provisioned` remove pacotes provisionados (roda no `SetupComplete`). `CurrentUser` remove pacotes do usuário (adiado para o `FirstLogon`). |
| `appxCleanup.packages[]` | Nomes de pacote (família). A allowlist de pacotes do sistema é sempre respeitada. |
| `office` | Omitido neste exemplo. Quando presente, exige `productId`, `odtUrl` (HTTPS) e `odtSha256`. |

### O que este perfil faz

- `machine-telemetry` (Machine): define `AllowTelemetry = 1` em `HKLM`. Roda já no `SetupComplete`.
- `user-tips` (User): desativa dicas de conteúdo em `HKCU`. Adiado para o `FirstLogon`.
- `appxCleanup` (Provisioned): remove o pacote `Microsoft.BingWeather`. **Este passo é destrutivo**: o app é removido da imagem. Remova o bloco se não quiser isso.

### Ciclo de fases

1. `winprovision apply samples/workstation-profile.json --phase setup-complete` (SYSTEM, no `SetupComplete`):
   aplica os itens de máquina e grava o manifesto residual em `C:\ProgramData\WinProvision\Pending\first-logon.json`,
   com um valor `RunOnce` em `HKLM\Software\Microsoft\Windows\CurrentVersion\RunOnce`.
2. `winprovision apply C:\ProgramData\WinProvision\Pending\first-logon.json --phase first-logon` (usuário, no primeiro logon):
   aplica os itens de usuário e remove o manifesto pendente se nada falhar.

Para simular o ciclo completo em uma máquina de teste (VM descartável, como Administrador), use:

```powershell
pwsh -File scripts/Test-ProvisioningPhases.ps1 -Live
```
