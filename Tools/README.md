# Pasta `Tools/` — Utilitários Externos e Licenciamento

Esta pasta armazena ferramentas de terceiros confiáveis utilizadas pelo **WinProvision.Next** para evitar reinventar motores complexos (como o antigo motor de download *Viper*).

## Regras Obrigatórias para Qualquer Ferramenta em `Tools/`

1. **Uma subpasta por ferramenta**: `Tools/<nome-da-ferramenta>/`.
2. **Conteúdo obrigatório de cada subpasta**:
   - Binários separados por arquitetura quando aplicável (`win-x64/`, `win-arm64/`).
   - `LICENSE` ou `LICENSE.txt` original e integral do projeto de origem.
   - `tool.json` com metadados auditáveis: `name`, `version`, `license`, `homepage`, `sourceUrl`, `invocationMode` (`out-of-process` ou `pinvoke-mit`) e `sha256` por arquitetura.
3. **Conformidade com a Licença MIT do Projeto**:
   - Bibliotecas carregadas no mesmo processo (`P/Invoke` / `DLL`) **DEVEM** possuir licença permissiva compatível com MIT (ex: MIT, Apache-2.0, BSD, Zlib).
   - Utilitários sob licenças copyleft (ex: `aria2c.exe` sob GPL-2.0 ou `7zr.exe` sob LGPL) **SÓ** podem ser incluídos como binários standalone **não modificados**, isolados em sua subpasta, invocados estritamente via processo externo (`ProcessRunner`), mantendo sua licença e URL exata do código-fonte em `tool.json` e `THIRD-PARTY-NOTICES.md`.
4. **Verificação de Integridade**:
   - O módulo `Core.Tools` valida a existência e o hash `SHA-256` declarado no `tool.json` antes de executar qualquer utilitário.
