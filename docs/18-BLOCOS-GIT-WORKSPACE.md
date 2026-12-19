# Blocos do Ambiente Git Modular (`BLOCO-222` a `BLOCO-227`)

> Referência visual: `C:\Users\Gabriel\Documents\Imagens\Git\` (`git-repositorios.jpg`, `git-clonar-url-ssh.jpg`, `git-clonar-github.jpg`).
> Objetivo: oferecer um ambiente Git **modular, desacoplado, seguro e enxuto** (clonar por URL/SSH ou GitHub, acompanhar alterações, stage, commit, commit+push, fetch, pull `--ff-only` e limpeza segura de branches), sem tentar substituir clientes Git dedicados.

---

## Princípios de Arquitetura e Segurança

- **Isolamento modular**: separar contratos, serviço/execução do `git` e UI em pastas e interfaces distintas (`WinProvision.Contracts`, módulo/serviço Git e `WinProvision.Gui/Features/Git`).
- **NativeAOT-safe**: zero reflexão dinâmica; qualquer JSON (ex.: API do GitHub) usa `JsonSerializerContext` source-generated; saída do processo `git` sempre lida em streaming linha a linha.
- **Segurança por padrão**:
  - Argumentos passados via `ProcessStartInfo.ArgumentList` (nunca interpolar string em shell).
  - `pull --ff-only` por padrão para evitar merges silenciosos; exibir erro amigável se divergir.
  - Nunca expor tokens GitHub em logs, mensagens de erro ou UI (reusar armazenamento seguro DPAPI já existente no app, se disponível).
  - Ações destrutivas (`Limpar branches`, eventual descarte) exigem prévia/confirmação explícita.
  - Validar pasta de destino antes de `git clone` (avisar se existir e não estiver vazia).

---

## Estrutura Modular Sugerida

```text
Git/ (ou extensão equivalente já existente no repo)
├── Contracts/
│   ├── IGitWorkspaceService.cs     # Fachada usada pela GUI/CLI
│   ├── IGitProcessRunner.cs        # Execução streaming do binário git
│   └── IGitHubRepoProvider.cs      # Listagem/filtro de repositórios da conta
├── Models/
│   ├── GitModels.cs                # GitRepositorySummary, GitFileChange, GitCloneRequest, etc.
│   └── GitJsonContext.cs           # Source-gen JSON para API do GitHub
├── Operations/
│   ├── GitStatusReader.cs          # status --porcelain=v2, branch, ahead/behind
│   ├── GitCloneOperation.cs        # clone (URL/SSH, submódulos, progresso, cancelamento)
│   ├── GitCommitOperation.cs       # add (arquivos selecionados), commit, push
│   ├── GitSyncOperation.cs         # fetch, pull --ff-only, push
│   └── GitBranchCleanup.cs         # listagem e limpeza segura de branches já mescladas
└── Services/
    ├── GitProcessRunner.cs         # wrapper seguro com ArgumentList + cancellation
    ├── GitHubRepoProvider.cs       # integração com conta GitHub (somente leitura)
    └── GitWorkspaceService.cs      # orquestra as operações acima
```

Na GUI (`WinProvision.Gui/Features/Git/`):
- **Mestre-detalhe**: lista de repositórios + filtros (`Todos`, `Alterados`, `Desatualizados`, `Limpeza`) + painel direito (`Fetch`, `Pull ff-only`, `Push`, `Alterações` com checkboxes + `Marcar todos`, `Resumo do commit`, `Commit` e `Commit e Push`).
- **Modal `Clonar repositório`**: abas `URL / SSH` e `GitHub`, destino final exibido dinamicamente, aviso se pasta já existir, `Clonar submódulos`, `Abrir pasta ao concluir` e botão `Cancelar` real.

---

## Roteiro de Execução (1 bloco por commit)

### `BLOCO-222` — Contratos, modelos e runner seguro do `git`
- Definir/reaproveitar os contratos e modelos (`GitRepositorySummary`, `GitFileChange`, `GitCloneRequest`, `GitCommitRequest`, `OperationResult<T>`, `OperationProgress`).
- Implementar `GitProcessRunner` com `ArgumentList`, streaming linha a linha, timeout e `CancellationToken`.
- Critério de aceite: testes unitários cobrindo parsing de argumentos e cancelamento; `dotnet test WinProvision.Next.slnx` verde.

### `BLOCO-223` — Leitura de status, sincronização e commit seguro
- Implementar `GitStatusReader` (`git status --porcelain=v2 --branch`) com contagem de alterações e `ahead`/`behind`.
- Implementar `GitSyncOperation` (`fetch`, `pull --ff-only`, `push`) e `GitCommitOperation` (stage apenas dos arquivos selecionados, `commit`, e `commit + push` opcional).
- Implementar `GitBranchCleanup` com **prévia** (listar branches elegíveis antes de apagar).
- Critério de aceite: testes unitários para parsing de status e validação de commit/mensagens vazias.

### `BLOCO-224` — Clonagem por URL/SSH + progresso em streaming
- Implementar `GitCloneOperation`: validar URL (`https://`, `http://`, `ssh://`, `git@`), validar pasta de destino (destino final = `PastaLocal/<nome-repo>`), suportar `--recurse-submodules`, progresso em tempo real e cancelamento limpo.
- Critério de aceite: testes de validação de URL, cálculo de destino e detecção de pasta existente.

### `BLOCO-225` — Integração somente leitura com GitHub (lista de repositórios)
- Implementar `IGitHubRepoProvider` / `GitHubRepoProvider` usando `HttpClient` + `GitJsonContext` (NativeAOT-safe).
- Reusar token seguro já salvo no app (DPAPI), sem vazar segredo em logs/UI; permitir atualizar (refresh) e filtrar por nome/visibilidade (`Público` / `Privado`).
- Critério de aceite: testes com resposta JSON mockada (sem depender de rede).

### `BLOCO-226` — Tela mestre-detalhe `Repositórios Git` (GUI Avalonia)
- Montar/atualizar a view conforme `git-repositorios.jpg`:
  - Barra de filtros (`Todos`, `Alterados`, `Desatualizados`, `Limpeza`), `Limpar branches` (com confirmação) e `+ Clonar repositório`.
  - Painel direito com `Fetch`, `Pull` (`ff-only`), `Push`, `Alterações` com checkboxes + `Marcar todos`, campo `Resumo do commit`, botão secundário `Commit` e principal `Commit e Push`.
- Consumir apenas `IGitWorkspaceService` (zero execução de `git` na ViewModel/View).

### `BLOCO-227` — Modal `Clonar repositório` (GUI Avalonia) e verificação final
- Implementar modal com abas `URL / SSH` e `GitHub`, destino final dinâmico, ícone de refresh na conta GitHub, toggles `Clonar submódulos` e `Abrir pasta ao concluir`, progresso e cancelamento.
- Rodar `dotnet test WinProvision.Next.slnx` (0 falhas e 0 avisos de fronteira) e revisar se não há segredos/logs indevidos.
