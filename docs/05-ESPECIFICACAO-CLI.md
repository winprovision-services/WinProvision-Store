# 05 — Especificação da CLI (Estilo `winget` e `store.exe`)

O executável `winprovision.exe` (`WinProvision.Cli`) combina a ergonomia familiar do **`winget.exe`** e do **`store.exe`** com recursos de orquestração multi-motor e provisionamento `SetupComplete` / `FirstLogon`.

---

## 1. Comandos e Sintaxe

### Gerenciamento de Pacotes (Compatível com mentalidade `winget` + `store`)
```text
winprovision search <query> [--source winget|msstore|choco|all] [--exact] [--limit <n>] [--json]
winprovision show <id> [--source <src>] [--versions] [--json]
winprovision list [--source <src>] [--query <filtro>] [--json]        # alias: installed (estilo store.exe)
winprovision updates [--source <src>] [--json]                        # lista atualizações disponíveis (estilo store.exe)
winprovision install <id> [--source <src>] [--version <v>] [--scope user|machine] [--silent|--interactive] [--override <args>] [--force] [--json]
winprovision upgrade [<id>|--all] [--source <src>] [--include-unknown] [--silent] [--json]   # alias: update
winprovision uninstall <id> [--source <src>] [--scope user|machine] [--silent] [--json]
```

### Fontes, Exportação e Bundles (Compatível com `winget` e `UniGetUI`)
```text
winprovision source list [--provider winget|choco] [--json]
winprovision source add --name <nome> --url <url> [--provider winget|choco]
winprovision source remove --name <nome> [--provider winget|choco]
winprovision source reset [--provider winget] [--force]
winprovision export <caminho.json|.ubundle> [--source <src>] [--include-versions]
winprovision import <caminho.json|.ubundle> [--ignore-unavailable] [--ignore-versions]
```

### Diagnóstico, Auto-Provisionamento de Motores e Setup do Windows
```text
winprovision doctor [--json]                                          # Verifica saúde de WinGet, Store, Choco, Tools e Permissões
winprovision bootstrap [all|winget|msstore|choco|tools] [--force]     # Provisiona/repara motores ausentes
winprovision error <codigo-hex-ou-decimal>                            # Traduz HRESULT 0x8A1500XX / MSI / Win32 (estilo 'winget error')
winprovision apply <perfil.json> --phase setup-complete|first-logon|interactive [--continue-on-error] [--json]
```

---

### Office (ODT oficial, `BLOCO-85`)
```bash
winprovision office install --product <id> [--arch 64|32] [--channel <c>] [--lang <l1,l2>] [--exclude <a1,a2>] [--remove-msi] [--no-updates] [--json]
winprovision office download --product <id> --out <pasta> [...] [--json]
winprovision office export-xml --product <id> --out <arquivo.xml> [...]
```
`install` e `download` exigem a origem verificada do Office Deployment Tool: `--odt-url <https>` e `--odt-sha256 <hash>` (ou `WINPROVISION_ODT_URL` e `WINPROVISION_ODT_SHA256`), pois o `setup.exe` roda elevado.

## 2. Comportamento no `SetupComplete` e `FirstLogon`

1. **`winprovision apply perfil.json --phase setup-complete`** (rodando em `C:\Windows\Setup\Scripts\SetupComplete.cmd` sob `NT AUTHORITY\SYSTEM`):
   - Suprime qualquer prompt interativo e cores ANSI desnecessárias ao redirecionar saída para arquivo; grava log completo em `C:\ProgramData\WinProvision\Logs\setup-complete.log`.
   - Executa `SystemTweaks` de máquina, `AppxCleanup` (`ProvisionedAppx`), `Office` (ODT), pacotes `choco` e pacotes `winget` Win32 escopo `Machine` (via `pinget` / instaladores diretos verificados por SHA-256).
   - Caso o `perfil.json` contenha itens exclusivos de usuário (`Scope: User` ou `Source: msstore`), grava automaticamente o manifesto residual em `C:\ProgramData\WinProvision\Pending\first-logon.json` e registra o gatilho `RunOnce` (`HKLM\Software\Microsoft\Windows\CurrentVersion\RunOnce` ou Default User `NTUSER.DAT`) para concluir no `FirstLogon` sem perder nada!
2. **`winprovision apply perfil.json --phase first-logon`**:
   - Verifica/provisiona `WinGet` e `Store` no contexto do usuário recém-logado, aplica pacotes `User` / `msstore` e tweaks `HKCU`, limpando o manifesto pendente ao concluir com sucesso.

---

## 3. Códigos de Saída Padronizados (Exit Codes)

| Código | Significado | Consonância |
| :--- | :--- | :--- |
| `0` | Sucesso total (ou pacote já instalado/atualizado — idempotente). | `winget` / `store` / Win32 |
| `3010` | Sucesso, porém reinicialização do Windows é necessária (`ERROR_SUCCESS_REBOOT_REQUIRED`). | MSI / Windows Setup |
| `1` | Falha operacional em pacote ou tarefa (detalhe exato e `HRESULT` `0x8A1500XX` emitidos no log e em `--json`). | CLI padrão |
| `2` | Erro de sintaxe, argumento inválido ou arquivo de perfil malformado. | CLI padrão |
| `5` | Permissão insuficiente (operação exige Administrador e elevação automática foi negada/desativada). | Win32 `ERROR_ACCESS_DENIED` |
| `130` | Operação cancelada pelo usuário (`Ctrl+C`). | Convenção CLI |
