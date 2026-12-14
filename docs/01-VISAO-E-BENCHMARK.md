# 01 — Visão, Premissas e Benchmark com Projetos de Referência

## 1. Premissas Fundamentais

1. **Código e Motor em Primeiro Plano**: toda energia inicial concentra-se no núcleo, nos provedores modulares, no auto-provisionamento dos motores e na CLI. **A interface gráfica (aparência) fica adiada** para depois que o motor e a CLI estiverem 100% maduros.
2. **Consonância com `UniGetUI` e `WinGet`**: contratos, códigos de retorno, tratamento de falhas, formatos de exportação/bundles e semântica de comandos seguem os padrões oficiais do `microsoft/winget-cli` e do `Devolutions/UniGetUI`.
3. **Completude Igual ou Superior ao UniGetUI**:
   - Igual ao UniGetUI: suporte multi-gerenciador, detecção inteligente de updates, reconciliação com o Registro (`ARP`), locks de instaladores MSI, cache de metadados, suporte a feeds NuGet V2/V3/locais e compatibilidade com bundles `.ubundle`.
   - Superior ao UniGetUI: **execução nativa em `SetupComplete.cmd` (`NT AUTHORITY\SYSTEM`) e `FirstLogon`**, **auto-bootstrap de motores ausentes** em instalações limpas do Windows (incluindo LTSC/Sandbox) e **isolamento interno estrito em submódulos curtos**.
4. **Baixo Consumo e Previsibilidade**: uso mínimo e previsível de CPU, RAM e escrita em SSD (detalhado no doc `03`).
5. **Licença MIT e Reuso Inteligente**: não construir do zero o que a comunidade já resolveu com excelência sob licenças compatíveis (ex: substituir o antigo motor *Viper* por `aria2c` em `Tools/aria2/`).

---

## 2. Benchmark com os Melhores Projetos do GitHub

A arquitetura do **WinProvision.Next** foi desenhada comparando os cinco melhores projetos open-source do ecossistema Windows:

| Projeto GitHub | Licença | O que ele faz melhor no mercado | O que adotamos / Como evoluímos no WinProvision.Next |
| :--- | :--- | :--- | :--- |
| **`Devolutions/UniGetUI`** | MIT | Melhor orquestração multi-manager em C#/.NET 10, `WindowsInstallerLock`, `ArpRegistryHelper`, `NuGetV3Client`, integração `store.exe` e `System.GC.ConserveMemory`. | Adotamos a divisão `Core` + `Engine.Base` + `Providers` + `Operations` e reusamos seus parsers/helpers sob MIT. **Evolução**: quebramos classes monolíticas (como `MicrosoftStore.cs` de 1.560 linhas) em submódulos especialistas isolados (`Catalog`, `Inventory`, `Installer`, `Bootstrap`). |
| **`microsoft/winget-cli`** | MIT | Taxonomia oficial de erros `HRESULT` (`0x8A1500XX`), API COM `Microsoft.Management.Deployment`, verbos de CLI padronizados e validação de hash/manifesto. | Adotamos os mesmos verbos de CLI, tabela oficial de `HRESULT` e contratos COM com fallback controlado. |
| **`Devolutions/pinget`** | MIT | Implementação portátil em Rust do catálogo/cliente WinGet **sem exigir registro MSIX de usuário**. | Embutido em `Tools/pinget/`: resolve a limitação oficial da Microsoft onde o `winget.exe` falha sob `NT AUTHORITY\SYSTEM` durante o `SetupComplete.cmd`. |
| **`ScoopInstaller/Scoop`** | MIT | Simplicidade extrema de manifesto JSON, delegação automática de downloads pesados ao `aria2c` e extração limpa via `7z`. | Adotamos o padrão de acelerar downloads multi-conexão via `Tools/aria2/aria2c.exe` com fallback transparente para `SocketsHttpHandler` nativo. |
| **`spectreconsole` / CLI NativeAOT** | MIT | CLIs em .NET com inicialização instantânea (< 30 ms), zero reflexão e saída dupla (humana + `--json`). | `WinProvision.Cli` compilada com `PublishAot=true`, zero dependência de UI/WindowsAppSDK e códigos de saída determinísticos. |

---

## 3. Mapa de Reuso vs. Descarte (Em Relação ao Legado `repo-cdn-perf`)

### O que DESCARTAMOS definitivamente
- **Motor `WinProvision.Viper`**: custo alto de manutenção; substituído por `Core.Download` (HTTP nativo + `Tools/aria2/aria2c.exe`).
- **5 Crates Rust duplicadas em `native/`**: substituídas por C# .NET 10 NativeAOT + `CsWin32` + `Tools/pinget/` (mantendo uma única linguagem principal no repositório).
- **Dependência de `Microsoft.WindowsAppSDK` na CLI e no Core**: causa de peso excessivo e falhas em `Session 0` (`SYSTEM`).
- **Projetos duplicados de WinGet**: unificados em um único domínio limpo `src/Providers/WinGet/`.

### O que REAPROVEITAMOS (com atribuição MIT)
- De `UniGetUI-main`: lógica de `WindowsInstallerLock` (`Global\_MSIExecute`), `MicrosoftStoreOutput` / `store.exe` wrapper (incluindo tratamento de `0xC000013A`), `ArpRegistryHelper`, `ProgressLineCollapser`, `NuGetV3` para Chocolatey e esquema de `.ubundle`.
- De `repo-cdn-perf`: tabelas auditadas de códigos de retorno do WinGet (`OfficialReturnCodes.tsv`), binários verificados `Tools/winget-interop/winrtact.dll` e `Tools/gsudo/`, e regras validadas de tweaks/Office para o módulo `Provisioning`.
