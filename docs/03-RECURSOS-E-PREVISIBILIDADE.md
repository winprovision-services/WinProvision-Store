# 03 — Engenharia de Baixo Consumo (CPU, RAM, SSD) e Previsibilidade

O aplicativo deve ser notavelmente mais leve que o legado e manter comportamento 100% previsível tanto em máquinas modestas quanto durante o `SetupComplete`.

---

## 1. Orçamento e Metas de Recursos

| Recurso | Meta em Execução CLI | Meta em Motor Ocioso (Background/Futuro Daemon) | Estratégia Principal |
| :--- | :--- | :--- | :--- |
| **RAM (Working Set)** | **< 25 MB** | **< 30 MB** | NativeAOT, zero reflexão, streaming de stdout, `System.GC.ConserveMemory=5`. |
| **CPU** | **0% em espera**; picos restritos ao instalador filho | **0,0%** (zero timers de polling contínuo) | Eventos do SO / espera por `WaitForExitAsync` e mutex; paralelismo limitado. |
| **SSD (Escrita/I/O)** | Mínima (apenas payload + log rotacionado) | **Zero escrita em idle** | Cache com TTL explícito, logs com teto de tamanho, limpeza garantida de temporários. |
| **Startup Time** | **< 30 ms** (`winprovision --version` / `help`) | N/A | `PublishAot=true`, inicialização lazy somente do provider requisitado. |

---

## 2. Regras Práticas no Código para Economia de RAM e CPU

1. **Inicialização Lazy por Comando**:
   - Se o usuário rodar `winprovision install 7zip.7zip --source winget`, o orquestrador **não** inicializa nem escaneia `Chocolatey` ou `MicrosoftStore`. Apenas o motor necessário é ativado.
2. **Streaming de Processos (Proibido `ReadToEnd()` em saídas grandes)**:
   - Listagens de pacotes (`winget list`, `store installed`, `choco list`) são processadas linha a linha via callbacks do `IProcessRunner` e `ProgressLineCollapser` (padrão UniGetUI que descarta frames repetidos de spinners ASCII `-\|/` antes de alocar strings).
3. **JSON Source Generation Exclusivo**:
   - `<JsonSerializerIsReflectionEnabledByDefault>false</JsonSerializerIsReflectionEnabledByDefault>` em todos os projetos. Todo contrato JSON usa `[JsonSerializable]` em `System.Text.Json` para zero overhead de metadados e compatibilidade total com `PublishAot`.
4. **Snapshot Cache em Memória Curta com TTL**:
   - Igual ao `InstalledSnapshotLifetime` (5 minutos) do `MicrosoftStore.cs` no UniGetUI: uma operação composta (`apply` ou `upgrade --all`) reutiliza o inventário recém-lido sem disparar múltiplos processos repetidos.
5. **Controle Determinístico de Concorrência**:
   - **Downloads** podem ocorrer em paralelo controlado (máx. 2–3 pacotes simultâneos ou delegados ao `aria2c -x 8 -s 8`).
   - **Instalações/Desinstalações** são **estritamente serializadas (1 por vez)** e aguardam o mutex global do Windows Installer (`Global\_MSIExecute` — portado de `WindowsInstallerLock.cs` do UniGetUI) antes de iniciar ou retentar erro `1618` (`ERROR_INSTALL_ALREADY_RUNNING`).

---

## 3. Proteção do SSD (Escrita Previsível e Limpa)

1. **Diretórios Padronizados**:
   - Contexto Máquina / `SYSTEM` (`SetupComplete`): `C:\ProgramData\WinProvision\`
   - Contexto Usuário padrão (quando sem elevação): `%LOCALAPPDATA%\WinProvision\`
2. **Teto Rígido de Logs (`BoundedFileLogger`)**:
   - Rotação automática em 2 arquivos de no máximo **5 MB** cada (`winprovision.log` e `winprovision.1.log`). Nunca acumula centenas de megabytes de logs antigos no SSD.
3. **Staging Transacional de Downloads**:
   - Instaladores baixados via `Core.Download` / `aria2c` vão para `<BaseDir>\Cache\Downloads\<sha256-ou-id>.partial`, são renomeados atomicamente após verificação `SHA-256` e **removidos imediatamente após a instalação bem-sucedida** (exceto quando `--keep-cache` for explicitamente solicitado para uso offline).
4. **Limpeza de Lixo Órfão**:
   - No início de `winprovision doctor` ou `bootstrap`, arquivos `.partial` com mais de 24 horas são removidos automaticamente.

---

## 4. Previsibilidade Operacional

- **Idempotência**: pedir `install` de um pacote já instalado em versão igual ou superior retorna `OperationStatus.Success` (`AlreadyInstalled`) sem reexecutar o instalador (a menos que `--force` seja passado).
- **Timeouts Explícitos**: toda chamada externa tem timeout configurável e previsível (ex: `30s` para busca/detalhes, `5m` para bootstrap, `30m` para instalação pesada como Office/Visual Studio), matando a árvore inteira de processos (`Kill(entireProcessTree: true)`) em caso de travamento.
- **Códigos Determinísticos**: mesma causa de falha sempre produz o mesmo `OperationErrorCode` interno e o mesmo Exit Code na CLI.
