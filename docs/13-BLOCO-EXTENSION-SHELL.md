# 13 — Molde Único para Páginas de Extensões (`BLOCO-87`)

> **Objetivo**: Criar **1 único controle base** em `WinProvision.Gui/Shared/` (`ExtensionPageShell` + `ExtensionItemCard` + `ExtensionPageViewModelBase`) para que todas as extensões (`Drivers`, `Windows Update`, `Provisionamento`, `LAN`, `Agent Skills`, `Git` e `Office`) compartilhem exatamente o mesmo layout limpo, alinhado e padronizado, sem duplicar AXAML.

---

### `BLOCO-87` — `ExtensionPageShell` Único em `Shared/` e Migração das Extensões
- **O que fazer**:
  1. **Criar `Shared/Controls/ExtensionPageShell.axaml` (+ `.cs`) e `ExtensionPageViewModelBase.cs`**:
     - **Cabeçalho**: botão voltar (`<`) + título à esquerda; até 2–3 botões de ação (secundários + primário azul Fluent) + botão de engrenagem (configurações) à direita.
     - **Faixa de Resumo & Filtros**: card horizontal com texto de status à esquerda e pills de filtro/abas à direita (`ExtensionFilterTab`).
     - **Lista Virtualizada de Cards (`ExtensionItemViewModel`)**: checkbox opcional (`ShowSelection`), ícone Fluent (`SvgIcon`), título + subtítulo + badge colorido (`StatusText`, `StatusTone`), barra de progresso opcional (`ProgressValue` / `ShowProgress`, ex.: LAN) e botão de ação individual à direita (`ActionLabel` + `ItemActionCommand`).
  2. **Plugar as extensões no molde único** (sem AXAML repetido por extensão):
     - `Extensions.Drivers`, `Extensions.WindowsUpdate`, `Extensions.AgentSkills`, `Extensions.GitRepositories`, `Provisioning`, `LAN` e `Office` passam a usar `ExtensionPageShell` com seus respectivos ViewModels conectados aos serviços reais do `WinProvision.Next`.
  3. **Regras**: 100% pt-BR, apenas **Microsoft Fluent Icons (MIT)** (`Platform.Icons`), `AvaloniaUseCompiledBindingsByDefault=true` e `ModularBoundaryTests` verde.
- **Validação**: `dotnet test WinProvision.Next.slnx` (0 falhas, 0 warnings) + build da `WinProvision.Gui`.
- **Commit**: `[BLOCO-87] Criar ExtensionPageShell unico em Shared e padronizar paginas de extensoes`
