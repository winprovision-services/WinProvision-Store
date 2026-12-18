# 09 — Distribuição LAN (LocalSend v2) e Catálogo de Ícones Fluent (`BLOCO-26` a `BLOCO-28`)

> **Objetivo desta fase**: Substituir a antiga aba de LAN do WinUI3 por um módulo especialista leve, seguro e interoperável baseado no **protocolo aberto LocalSend v2** (`localsend/protocol`, **Apache-2.0**), além de preparar o **catálogo semântico de ícones Microsoft Fluent Icons (MIT)** sem acoplar a nenhuma framework de UI.

---

## Blocos de Execução (`BLOCO-26` a `BLOCO-28`)

### `BLOCO-26` — `Platform.LanDistribution`: Descoberta LAN e Transferência LocalSend v2 (`Apache-2.0`)
- **O que fazer**:
  - Criar `src/Extensions/Lan/Platform.LanDistribution/` (sem referenciar outros módulos `Platform.*` nem `Providers/*`; apenas `Contracts` e `Core`).
  - Implementar o protocolo aberto **LocalSend v2** nativamente em C# AOT-safe (streaming direto para disco, sem carregar instaladores inteiros na RAM):
    - `LanPeerDiscovery`: anúncio e descoberta via UDP Multicast (`224.0.0.167:53317`) + fallback HTTP explícito (`POST /api/localsend/v2/register`) para redes corporativas onde multicast esteja bloqueado.
    - `LanTransferServer` & `LanTransferClient`: endpoints `GET /api/localsend/v2/info`, `POST /api/localsend/v2/prepare-upload`, `POST /api/localsend/v2/upload` e `POST /api/localsend/v2/cancel`, além de suporte a `download` (modo *Seed* de instaladores em cache para múltiplas máquinas na mesma rede).
    - **Segurança e Previsibilidade**: PIN opcional de sessão, validação rigorosa de nomes de arquivo (sem *path traversal*) e **verificação obrigatória de `SHA-256`** após cada transferência.
  - Registrar atribuição do **LocalSend (`localsend/localsend` / `localsend/protocol` — Apache License 2.0)** em `THIRD-PARTY-NOTICES.md` e nos cabeçalhos dos arquivos adaptados.
- **Validação**: Testes unitários e de loopback local (`127.0.0.1`) cobrindo `info`, `prepare-upload`, `upload` em streaming, cancelamento, bloqueio de *path traversal* e validação de `SHA-256`.
- **Commit**: `[BLOCO-26] Implementar Platform.LanDistribution com protocolo LocalSend v2 e validacao SHA-256`

### `BLOCO-27` — Integração LAN para Distribuição de Instaladores e CLI (`winprovision lan`)
- **O que fazer**:
  - Adicionar em `WinProvision.Contracts` a abstração `ILanPeerCache` (consulta se um payload com determinado `SHA-256` já está disponível em um peer confiável na LAN).
  - Conectar opcionalmente no `Core.Download` / `Provisioning`: quando habilitado em `ISettingsStore` (desligado por padrão), o download busca primeiro na LAN (validando o `SHA-256` esperado!) antes de baixar da internet — evitando saturar o link em implantações simultâneas (`SetupComplete` / laboratório).
  - Expor na CLI:
    - `winprovision lan peers [--json]` (lista máquinas visíveis na LAN)
    - `winprovision lan serve [--port 53317] [--pin <pin>] [--dir <pasta>]` (compartilha instaladores/cache na rede)
    - `winprovision lan send <arquivo|pasta> --to <peer-ou-ip> [--pin <pin>] [--json]`
    - `winprovision lan pull <arquivo-ou-sha256> --from <peer-ou-ip> [--out <pasta>] [--json]`
- **Validação**: Testes de CLI (`CliParserTests` e `CliRunnerTests`), teste de fallback LAN -> Internet quando hash não bate ou peer está offline, e `ModularBoundaryTests`.
- **Commit**: `[BLOCO-27] Integrar cache LAN no download e adicionar comandos winprovision lan na CLI`

### `BLOCO-28` — Catálogo Semântico de Ícones (`Platform.Icons` — Microsoft Fluent Icons MIT)
- **O que fazer**:
  - Preparar a base de ícones antes da futura interface gráfica, mantendo **zero acoplamento a Avalonia/WinUI**:
  - Migrar do repositório legado (`repo-cdn-perf/src/WinProvision.Store/Assets/Icons/`) apenas os ativos limpos sob licença **MIT**:
    - `Assets/Icons/fluent/` (`@fluentui/svg-icons` + `LICENSE` + `NOTICE.md`)
    - `Assets/Icons/icons.json` e `icons.schema.json` (chaves semânticas únicas por função)
    - `scripts/Sync-Icons.ps1` (`-Generate` e `-Validate`).
  - Criar `src/Platform/Platform.Icons/`:
    - `IIconCatalog` (em `WinProvision.Contracts`): resolve chave semântica -> metadados/caminho SVG local.
    - `BoundedIconCache`: cache em disco com teto rígido de tamanho (ex: 50 MB, limpeza LRU) para ícones de pacotes baixados da Store/WinGet, protegendo o SSD.
  - Atualizar `THIRD-PARTY-NOTICES.md` com a atribuição de `@fluentui/svg-icons` (MIT).
- **Validação**: Execução de `scripts/Sync-Icons.ps1 -Validate`, testes unitários de resolução semântica e limite de disco do `BoundedIconCache` + `ModularBoundaryTests`.
- **Commit**: `[BLOCO-28] Implementar Platform.Icons com catalogo Microsoft Fluent Icons (MIT) e cache limitado`
