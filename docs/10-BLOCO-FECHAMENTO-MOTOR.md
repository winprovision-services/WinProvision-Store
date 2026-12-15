# 10 — Fechamento do Motor: Auditoria NativeAOT, Footprint e Ajustes Finais (`BLOCO-29`)

> **Objetivo**: Validar o motor completo após a entrada de `Platform.LanDistribution` (`BLOCO-26`/`27`) e `Platform.Icons` (`BLOCO-28`), garantindo compilação NativeAOT limpa (`IlcTreatWarningsAsErrors=true`), consumo dentro das metas (CPU, RAM < 25 MB, SSD) e zero pontas soltas antes da fase de interface gráfica ou novos provedores.

---

### `BLOCO-29` — Auditoria NativeAOT Pós-`BLOCO-28`, Footprint e Configuração de Self-Update
- **O que fazer**:
  1. **Configuração em `AppSettings` para `SelfUpdate` e `CloudBackup`**:
     - Adicionar em `AppSettings` (e no `SettingCatalog` do `Platform.Settings`) suporte opcional para `update.releaseApiUrl` e `backup.githubClientId` (mantendo override pelas variáveis de ambiente `WINPROVISION_RELEASE_API` e `WINPROVISION_GITHUB_CLIENT_ID`).
     - Atualizar `CliComposition` para ler do `ISettingsStore` quando a variável de ambiente não estiver definida, mantendo comportamento seguro caso ambos estejam vazios.
  2. **Validação de Ativos e Ferramentas**:
     - Executar `pwsh -NoProfile -File scripts/Sync-Icons.ps1 -Validate`.
     - Confirmar que `Tools/` e `Platform.Icons` passam sem avisos em `dotnet test WinProvision.Next.slnx`.
  3. **Publicação NativeAOT (`win-x64`) Pós-`BLOCO-28`**:
     - Executar `dotnet publish src/WinProvision.Cli/WinProvision.Cli.csproj -c Release -r win-x64`.
     - Garantir `0` warnings de trimming/ILC (`IlcTreatWarningsAsErrors=true`) após a inclusão de `Platform.LanDistribution` na CLI.
  4. **Benchmark de Recursos e Smoke CLI**:
     - Executar `pwsh -NoProfile -File scripts/Measure-Footprint.ps1` contra o executável NativeAOT publicado e registrar no commit os números medidos (tamanho do executável, tempo médio de startup, pico de RAM < 25 MB e 0 arquivos órfãos).
     - Executar `pwsh -NoProfile -File scripts/Test-ProvisioningPhases.ps1` (modo seguro) e smoke rápido de `winprovision --help` e `winprovision doctor --json`.
- **Validação**: `dotnet test WinProvision.Next.slnx` (0 falhas, 0 warnings), `dotnet publish` NativeAOT limpo, `Sync-Icons.ps1 -Validate` e `Measure-Footprint.ps1` aprovados.
- **Commit**: `[BLOCO-29] Fechar motor v2 com auditoria NativeAOT pos-BLOCO-28, footprint e config de self-update`
