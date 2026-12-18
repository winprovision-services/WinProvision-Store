# 12 — Extensão Office Configurável via ODT (`BLOCO-85` e `BLOCO-86`)

> **Estratégia**: Motor 100% próprio (MIT) sobre o **Office Deployment Tool (`setup.exe` / ODT)** oficial da Microsoft, sem código de terceiros. Dividido em **Backend + CLI (`BLOCO-85`)** e **Frontend GUI (`BLOCO-86`)**.

---

### `BLOCO-85` — Backend e CLI do Office (`Provisioning.Office` + `WinProvision.Cli`)
- **O que fazer**:
  1. **Expandir `OfficeDeploymentPlan` e `OfficeConfigurationBuilder`** em `src/Extensions/Provisioning/Provisioning.Office/`:
     - Suportar `Architecture` (`64` / `32`), `RemoveMsi` (`bool`), `UpdatesEnabled` (`bool`), múltiplos idiomas (`pt-br`, `en-us`, `MatchOS`) e lista de `ExcludedApps` (`Word`, `Excel`, `PowerPoint`, `Outlook`, `OneNote`, `Access`, `Publisher`, `Teams`, `OneDrive`).
     - Presets de catálogo oficial (`O365ProPlusRetail`, `ProPlus2024Volume`, `ProPlus2021Volume`, `HomeBusiness2024Retail`, `VisioPro2024Volume`, `ProjectPro2024Volume`).
     - Adicionar `DownloadAsync` (`setup.exe /download configuration.xml`) para gerar cache offline (integrável com `Platform.LanDistribution`), além de `InstallAsync` (`/configure`).
  2. **CLI (`winprovision office`)**:
     - `winprovision office install --product <id> [--arch 64|32] [--channel <c>] [--lang <l1,l2>] [--exclude <a1,a2>] [--remove-msi] [--json]`
     - `winprovision office download --product <id> --out <pasta> [...] [--json]`
     - `winprovision office export-xml --product <id> --out <arquivo.xml> [...]`
- **Validação**: Testes unitários de XML/validação/download/CLI + `dotnet test WinProvision.Next.slnx` (0 falhas, 0 warnings).
- **Commit**: `[BLOCO-85] Expandir Provisioning.Office (ODT download/presets) e adicionar comando office na CLI`

### `BLOCO-86` — Frontend da Extensão Office na GUI (`WinProvision.Gui`)
- **O que fazer**:
  - Criar `Features/Office/` (ou registrar em `Extensions` / menu `Mais`, seguindo exatamente a mesma receita modular padronizada do `BLOCO-84`).
  - Usar `SettingsCard`s e controles compartilhados (`Shared/`) com **Microsoft Fluent Icons (MIT)** (`Platform.Icons`), 100% em pt-BR:
    - Seleção de Produto, Arquitetura (`x64`/`x86`), Canal, Idioma e toggles dos aplicativos (`Word`, `Excel`, `PowerPoint`, `Outlook`, `OneNote`, `Access`, `Publisher`, `Teams`, `OneDrive`) + `Remover versões antigas (MSI)`.
    - Ações reais conectadas ao motor: **Instalar**, **Baixar Offline (Cache/LAN)** e **Exportar `configuration.xml`**.
- **Validação**: Testes de `OfficeViewModel` + `dotnet test WinProvision.Next.slnx` (0 falhas, 0 warnings).
- **Commit**: `[BLOCO-86] Implementar página da Extensão Office na GUI seguindo padrão modular do BLOCO-84`

---

### `BLOCO-87` — Office na interface padrão de pacotes
- A página Office usa a mesma receita das páginas de pacotes (`PageRecipe`): cada aplicativo é uma linha (Visio e Project incluídos).
- As configurações gerais (produto, padrão Office Home & Business 2024; arquitetura, canal, idioma, ODT) ficam em **Opções de instalação** e são gravadas em `settings.json` (`office`).
- É extensão como as demais: aparece em **Mais**, inclusive para quem já tinha a disposição do menu gravada.
