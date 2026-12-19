# 19 — Blocos: Login GitHub (OAuth Device Flow) e Backup em Gist Secreto

Objetivo: criar um sistema de autenticação **modular, desacoplado, seguro e persistente** via **GitHub OAuth Device Flow** (sem PAT e sem `client_secret` embutido no app), reutilizável por qualquer módulo do WinProvision (backup, coleções, área Git e futuras funções). Os dados gerais do app e coleções são salvos em **Gists secretos** do usuário, com limite de **até 3 Gists independentes** que **não se sobrescrevem**.

## Princípios de Arquitetura e Segurança

- **OAuth Device Flow** (`https://github.com/login/device/code` e `https://github.com/login/oauth/access_token`): fluxo oficial e seguro para apps desktop/CLI sem backend próprio e sem pedir PAT.
- **Escopo mínimo por padrão:** `read:user gist`.
- **Sem `client_secret` no binário:** usa apenas `client_id` de um GitHub OAuth App público configurado para Device Flow.
- **Persistência segura:** token salvo com **Windows DPAPI** (`CurrentUser`) em `%LOCALAPPDATA%\WinProvision\auth\`, nunca em texto puro, nunca em logs.
- **Sessão persistente:** ao fechar, reiniciar ou reabrir o app, o login permanece ativo até o usuário desconectar ou o token ser revogado no GitHub.
- **Até 3 Gists secretos independentes:** cada backup cria/atualiza seu próprio Gist secreto (`"public": false`), sem misturar nem sobrescrever os outros slots, evitando Gists gigantes.
- **Compatível com NativeAOT:** `JsonSerializerContext` source-generated, sem reflexão dinâmica, `<IsAotCompatible>true</IsAotCompatible>`.
- **Isolamento modular:** contratos em `WinProvision.Contracts`, implementação em projeto/pasta própria, GUI desacoplada via DI.

---

## BLOCO-229 — Contratos de Autenticação GitHub e Backup em Gist

**Escopo:**
- Criar contratos em `src/WinProvision.Contracts/Auth/` (e modelos de backup em `Gist/` ou no mesmo namespace coeso):
  - `IGitHubAuthService`: estado da sessão, iniciar Device Flow, aguardar conclusão (com `CancellationToken`), obter token válido, desconectar, consultar perfil.
  - `IGitHubSessionStore`: `LoadAsync`, `SaveAsync`, `ClearAsync`.
  - `IGistBackupService`: `ListSlotsAsync`, `CreateBackupAsync`, `UpdateSlotAsync`, `RestoreSlotAsync`, `DeleteSlotAsync`.
  - Modelos imutáveis: `GitHubUserProfile`, `GitHubAuthSession`, `GitHubDeviceCode`, `GitHubAuthState`, `GistBackupSlot` (`SlotNumber` 1..3, `GistId`, `Name`, `Kind`, `UpdatedAt`, `AppVersion`, `SizeBytes`, `Sha256`), `GistBackupPayload`.
- Constante de limite explícita: `MaxGistBackupSlots = 3`.

**Critério de aceite:**
- Zero dependência de GUI ou HTTP nos contratos.
- Build e `WinProvision.Architecture.Tests` passam sem violações.

---

## BLOCO-230 — OAuth Device Flow e Persistência DPAPI

**Escopo:**
- Implementar `GitHubDeviceAuthService`:
  - Inicia fluxo em `POST https://github.com/login/device/code` com `client_id` e `scope=read:user gist`.
  - Faz polling respeitando `interval`, `slow_down`, `authorization_pending`, `access_denied`, `expired_token` e `CancellationToken`.
  - Consulta `GET https://api.github.com/user` após autenticar para preencher `GitHubUserProfile`.
  - Trata HTTP `401` em chamadas futuras como sessão expirada/revogada (limpa sessão local com segurança).
- Implementar `DpapiGitHubSessionStore`:
  - Criptografa payload JSON com DPAPI (`ProtectedData.Protect` / `Unprotect`, `DataProtectionScope.CurrentUser`).
  - Grava de forma atômica (arquivo temporário + replace).
  - Garante que o token nunca apareça em logs, exceções ou arquivos em texto puro.
- Registrar `JsonSerializerContext` source-generated para todas as respostas da API do GitHub.

**Critério de aceite:**
- Testes unitários com `HttpMessageHandler` fake cobrindo sucesso, `slow_down`, `expired_token`, `access_denied`, cancelamento e revogação (`401`).
- Teste de round-trip da sessão (criptografar, reiniciar instância, carregar, limpar).

---

## BLOCO-231 — Backup em Gist Secreto (até 3 slots independentes)

**Escopo:**
- Implementar `GitHubGistBackupService`:
  - Cria sempre **Gist secreto** (`"public": false`).
  - Identifica os Gists do app por convenção estável na descrição/nome de arquivo (ex.: `winprovision-backup-manifest.json` + payload JSON).
  - Impõe o limite máximo de **3 Gists** independentes:
    - Enquanto houver `< 3` slots, permite criar um novo Gist secreto sem tocar nos existentes.
    - Ao atingir `3/3`, bloqueia criação de um 4º slot até o usuário excluir um slot ou escolher atualizar explicitamente um dos 3.
  - Valida integridade via SHA-256 e versão do schema antes de restaurar.
  - Antes de aplicar restauração em configurações locais, cria snapshot local de rollback em caso de erro.
  - Não sobrescreve silenciosamente outros slots.

**Critério de aceite:**
- Testes unitários cobrindo: criação de 1º/2º/3º slot (todos secretos e independentes), bloqueio do 4º slot, atualização explícita de um slot sem alterar os outros, exclusão, restauração e rejeição de payload corrompido.

---

## BLOCO-232 — Integração Modular com o App e Área Git

**Escopo:**
- Registrar `IGitHubAuthService`, `IGitHubSessionStore` e `IGistBackupService` na composição de DI do app.
- Carregar sessão salva automaticamente na inicialização (sem travar abertura da janela e sem chamadas de rede obrigatórias no startup).
- Conectar `IGitHubAuthService` ao consumo opcional do módulo `Extensions.GitRepositories` (`IGitHubRepoProvider`) sem quebrar o comportamento atual nem acoplar o módulo Git ao sistema de backup.

**Critério de aceite:**
- App inicia normalmente offline e com sessão salva.
- `dotnet test WinProvision.Next.slnx` passa 100%.

---

## BLOCO-233 — Interface GUI: Login GitHub e Gerenciador de 3 Backups

**Escopo:**
- Card/seção **Conta GitHub** nas Configurações (ou painel dedicado):
  - Estado desconectado: botão **Entrar com GitHub** que inicia Device Flow e exibe `user_code`, botão **Copiar código**, botão **Abrir GitHub** (`https://github.com/login/device`), status de espera e botão **Cancelar**.
  - Estado conectado: nome/login do usuário, status **Conectado** e botão **Sair** (limpa sessão DPAPI).
- Seção **Backup em Gist Secreto** (visível quando conectado):
  - Indicador `X / 3 slots usados`.
  - Lista dos até 3 backups com nome, tipo (Configurações / Coleções / Completo), data e tamanho.
  - Ações: **Novo backup** (desabilitado se `3/3`), **Atualizar este slot**, **Restaurar** (com confirmação) e **Excluir** (com confirmação).
- Internacionalização: chaves de texto adicionadas nos arquivos de idioma sem strings hardcoded.

**Critério de aceite:**
- UI responsiva, clara e sem exibir tokens em nenhum momento.
- `dotnet test WinProvision.Next.slnx` passa e build Release/NativeAOT permanece limpo.
