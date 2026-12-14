# 02 — Arquitetura 100% Modular e Fronteiras

## 1. Princípio de Isolamento Especialista

Cada domínio (ex: `WinGet`, `Chocolatey`, `MicrosoftStore`, `Provisioning`) é uma pasta com submódulos independentes:
- **Cada submódulo é especialista apenas na sua função**: sabe tudo sobre sua tarefa, mas **não conhece nenhum outro submódulo** nem outro provedor.
- **O Orquestrador do domínio (`<Dominio>.Orchestrator`)** é o único que conhece seus submódulos, coordena a sequência (ex: `Bootstrap` -> `Catalog` -> `Installer` -> `Inventory`) e recebe os códigos padronizados de progresso e erro.
- **Funções em comum nunca são refeitas**: ficam modularizadas em `WinProvision.Core` (infraestrutura de SO/rede/processos) ou `WinProvision.Engine.Base` (utilitários comuns de pacotes inspirados em `UniGetUI.PackageEngine.PackageManagerClasses`). Quem precisa apenas requisita via interface.

---

## 2. Mapa de Camadas e Diretórios

```text
WinProvision.Next/
├── Tools/                                   # Binários externos auditados (<ferramenta>/tool.json + LICENSE)
├── src/
│   ├── WinProvision.Contracts/              # Camada 0: Interfaces puras, Enums, OperationResult, ErrorCode, Progress
│   ├── WinProvision.Core/                   # Camada 1: Infraestrutura compartilhada de Windows e I/O
│   │   ├── Process/                         # ProcessRunner (streaming, timeout, kill tree)
│   │   ├── Download/                        # IDownloadService (Aria2c out-of-process + fallback HttpClient + SHA-256)
│   │   ├── WindowsApi/                      # CsWin32, WindowsInstallerLock (Global\_MSIExecute), RestartManager, Appx
│   │   ├── Elevation/                       # ExecutionEnvironment (SYSTEM/Admin/User, Session 0), GsudoRunner
│   │   ├── Tools/                           # ToolLocator & verificador SHA-256 da pasta Tools/
│   │   ├── Storage/                         # WindowsRegistryService, ArpRegistryReader, BoundedDiskCache
│   │   └── Diagnostics/                     # FileStructuredLogger (com rotação de tamanho)
│   │
│   ├── WinProvision.Engine.Base/            # Camada 1.5: Base reutilizável de pacotes (estilo UniGetUI PackageManagerClasses)
│   │   ├── PackageProviderBase.cs           # Ciclo de vida comum, cache de snapshot com TTL, health state
│   │   ├── NuGet/                           # Cliente leve NuGet V3/V2/Local compartilhável (Chocolatey, PSGallery, DotNet)
│   │   ├── Parsing/                         # ProgressLineCollapser, TableColumnParser, VersionComparer
│   │   └── Bundles/                         # Leitor/escritor compatível com winget export JSON e UniGetUI .ubundle
│   │
│   ├── Providers/                           # Camada 2: Domínios Isolados (PROIBIDA referência cruzada!)
│   │   ├── WinGet/
│   │   │   ├── WinGet.Orchestrator/         # Implementa IPackageProvider; orquestra os 5 submódulos abaixo
│   │   │   ├── WinGet.Bootstrap/            # Detecta saúde, provisiona VCLibs/UI.Xaml/AppInstaller ou seleciona pinget
│   │   │   ├── WinGet.Interop/              # Clientes de baixo nível (COM via winrtact, winget.exe, pinget.exe)
│   │   │   ├── WinGet.Catalog/              # Search, Show/Details, Sources (list/add/remove/reset)
│   │   │   ├── WinGet.Inventory/            # List installed, Upgrades, reconciliação ARP, Pins
│   │   │   └── WinGet.Installer/            # Install, Upgrade, Uninstall, Repair + tradução HRESULT 0x8A1500XX
│   │   │
│   │   ├── MicrosoftStore/
│   │   │   ├── Store.Orchestrator/          # Implementa IPackageProvider para msstore / store.exe
│   │   │   ├── Store.Bootstrap/             # Verifica/restaura Microsoft.WindowsStore (store.exe) e políticas SFS
│   │   │   ├── Store.Catalog/               # store search & store show + cache de ProductId/PFN
│   │   │   ├── Store.Inventory/             # store installed & store updates + InstalledAppxIndex
│   │   │   └── Store.Installer/             # store install, store update --apply (trata 0xC000013A), Remove-Appx WinRT
│   │   │
│   │   ├── Chocolatey/
│   │   │   ├── Chocolatey.Orchestrator/     # Implementa IPackageProvider para choco
│   │   │   ├── Chocolatey.Bootstrap/        # Verifica choco.exe e provisiona Chocolatey headless se ausente
│   │   │   ├── Chocolatey.Catalog/          # Busca rápida via Engine.Base.NuGet ou choco search/info
│   │   │   ├── Chocolatey.Inventory/        # choco list / outdated
│   │   │   └── Chocolatey.Installer/        # choco install / upgrade / uninstall (-y --no-progress)
│   │   │
│   │   └── Provisioning/                    # Especialistas em Automação Pós-Instalação do Windows
│   │       ├── Provisioning.Orchestrator/   # Executa perfis por fase (SetupComplete vs FirstLogon)
│   │       ├── Provisioning.SystemTweaks/   # Políticas, Registro, Energia, Serviços
│   │       ├── Provisioning.AppxCleanup/    # Remoção limpa de bloatware Appx/ProvisionedAppx
│   │       └── Provisioning.Office/         # Deploy automatizado via Office Deployment Tool (ODT)
│   │
│   ├── WinProvision.Orchestration/          # Camada 3: Fila global, deduplicação multi-provider, concorrência e histórico
│   └── WinProvision.Cli/                    # Camada 4: Executável CLI NativeAOT (winget/store-like + SetupComplete/FirstLogon)
└── tests/
    ├── WinProvision.Architecture.Tests/     # Guardião automático das regras de dependência
    ├── WinProvision.Core.Tests/
    ├── WinProvision.Engine.Tests/
    ├── WinProvision.Providers.Tests/
    └── WinProvision.Cli.Tests/
```

---

## 3. Regras de Dependência Validadas por Teste (`ModularBoundaryTests`)

1. `WinProvision.Contracts` → **0 dependências**.
2. `WinProvision.Core` → depende **apenas** de `WinProvision.Contracts`.
3. `WinProvision.Engine.Base` → depende **apenas** de `Contracts` e `Core`.
4. Submódulo especialista (`<Dominio>.<Funcao>`, exceto `Orchestrator` e `Catalog/Inventory/Installer` usando apenas `<Dominio>.Interop` privado quando estritamente de transporte):
   - **Proibido** referenciar submódulos irmãos de negócio (`Catalog` não conhece `Installer`; `Installer` não conhece `Bootstrap`).
   - **Proibido** referenciar qualquer projeto de outro `<OutroDominio>`.
5. `<Dominio>.Orchestrator` → referencia apenas seus próprios submódulos + `Contracts` / `Core` / `Engine.Base`.
6. `WinProvision.Orchestration` → referencia apenas os `*.Orchestrator` + camadas base.
7. `WinProvision.Cli` → referencia `WinProvision.Orchestration`, `Contracts` e `Core` (jamais UI/Avalonia/WindowsAppSDK).
