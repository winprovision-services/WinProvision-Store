# CLAUDE.md — Guia Mestre de Execução do WinProvision.Next

Você está trabalhando na reconstrução modular do **WinProvision.Next** (licença **MIT**).
**Idioma obrigatório**: Responda **sempre** ao usuário em **Português do Brasil (pt-BR)**.
**Prioridade atual**: Foco **100% no código de motor, provedores, bootstrap, plataforma, LAN, ícones base e CLI**. **NÃO construa interface gráfica (GUI/aparência) nesta etapa** — a UI será decidida apenas após todos os blocos de motor e plataforma estarem completos e testados.

---

## 1. Ordem Obrigatória de Leitura Antes de Codificar

Os documentos foram divididos em arquivos curtos em `docs/` para leitura rápida e precisa:

1. `docs/01-VISAO-E-BENCHMARK.md` — Premissas, benchmark com GitHub (`UniGetUI`, `winget-cli`, `pinget`, `Scoop`) e mapa de reuso MIT vs. descarte.
2. `docs/02-ARQUITETURA-MODULAR.md` — Regras de isolamento 100% modular, camadas, submódulos especialistas e contratos de erro/progresso.
3. `docs/03-RECURSOS-E-PREVISIBILIDADE.md` — Orçamento estrito de CPU, RAM e SSD, NativeAOT, streaming e locks determinísticos.
4. `docs/04-MOTORES-BOOTSTRAP-E-TOOLS.md` — Auto-verificação e provisionamento dos motores (`WinGet`, `Store.exe`, `Chocolatey`), pasta `Tools/` e conformidade MIT.
5. `docs/05-ESPECIFICACAO-CLI.md` — Sintaxe estilo `winget` e `store.exe`, exit codes e modos `SetupComplete` / `FirstLogon`.
6. `docs/06-PLANO-DE-IMPLANTACAO-BLOCOS.md` — Roteiro inicial (`BLOCO-01` a `BLOCO-14`).
7. `docs/07-BLOCOS-REFINAMENTO.md` — Blocos especialistas de correção e hardening (`BLOCO-15` a `BLOCO-19`).
8. `docs/08-BLOCOS-PLATAFORMA.md` — **Módulos de plataforma estilo UniGetUI (`BLOCO-20` a `BLOCO-25`)**: Configurações Gerais + DPAPI, Logs, Notificações, Agendador/Segundo Plano (EcoQoS), Auto-Atualização e Backup via GitHub Gist.
9. `docs/09-BLOCOS-LAN-E-ICONS.md` — **Distribuição LAN e Ícones Base (`BLOCO-26` a `BLOCO-28`)**: Distribuição P2P em LAN baseada no protocolo **LocalSend v2 (Apache-2.0)** + integração na CLI (`winprovision lan`) e catálogo **Microsoft Fluent Icons (MIT)** (`Platform.Icons`).
10. `docs/10-BLOCO-FECHAMENTO-MOTOR.md` — **Fechamento do Motor (`BLOCO-29` e `BLOCO-30`)**: Auditoria NativeAOT pós-`BLOCO-28`, medição de footprint, empacotamento de `Tools/` no publish e ajustes de configuração para `SelfUpdate`/`CloudBackup`.
11. `docs/11-BLOCOS-GUI-AVALONIA.md` — **Interface Gráfica em Avalonia 12 (`BLOCO-31` a `BLOCO-36`)**: Visual inicial estilo `UniGetUI` (sem categorias), ícones `Microsoft Fluent Icons (MIT)` e branch exclusiva `feat/gui-avalonia`. Execute um bloco por vez na ordem definida.

---

## 2. Repositórios Locais de Referência (Somente Leitura)

Consulte diretamente no disco sempre que precisar portar algoritmos validados sob licença MIT:
- **UniGetUI (MIT — Referência Principal)**: `C:\Users\Gabriel\Documents\UniGetUI-main`
- **WinProvision Legado (MIT — Consulta de regras/tabelas)**: `C:\Users\Gabriel\Documents\WinProvision_Store\repo-cdn-perf`

> **Regra de Reuso MIT**: Sempre que portar ou adaptar código do `UniGetUI` ou `winget-cli`, preserve o aviso de copyright no topo do arquivo C# e registre em `THIRD-PARTY-NOTICES.md`. Nunca reescreva do zero ferramentas complexas (como o antigo *Viper*): utilize os utilitários padronizados em `Tools/`.

---

## 3. Regras Inegociáveis de Engenharia

1. **Isolamento Modular Absoluto**:
   - Submódulos especialistas (ex: `WinGet.Catalog`, `WinGet.Installer`, `WinGet.Bootstrap`) **são especialistas apenas na sua função** e **NUNCA** conhecem ou referenciam outros submódulos ou outros provedores.
   - Apenas o `<Motor>.Orchestrator` orquestra seus submódulos e recebe `OperationResult<T>`, `OperationProgress` e `OperationErrorCode`.
   - Funções comuns (processos, downloads/Aria2c, registro, locks MSI, elevação, hashing, logs) ficam em `WinProvision.Core` (ou classes base em `WinProvision.Engine.Base`) e são requisitadas via interface.
2. **Zero Violação de Fronteira**:
   - Rode `dotnet test WinProvision.Next.slnx` a cada alteração. `WinProvision.Architecture.Tests` deve passar com **0 falhas e 0 avisos de fronteira**.
3. **Baixo Consumo (CPU, RAM, SSD) e Compatibilidade NativeAOT**:
   - Proibido usar reflexão dinâmica (`JsonSerializer` sempre com `JsonSerializerContext` source-generated; `<IsAotCompatible>true</IsAotCompatible>` em todas as bibliotecas).
   - Processamento de saída de processos sempre em streaming linha a linha, nunca acumulando dezenas de MB na RAM.

---

## 4. Regra Obrigatória de Controle de Versão (Git Commit por Alteração/Bloco)

**APÓS CADA ALTERAÇÃO FUNCIONAL / BLOCO CONCLUÍDO E VALIDADO COM `dotnet test`:**

1. Verifique `git status` e `git diff` para garantir que nenhum lixo, binário temporário ou segredo entrou.
2. Faça **obrigatoriamente** um commit Git contendo o **ID do Bloco** no título e a **lista completa de tudo o que foi criado/alterado** no corpo da mensagem:

```text
[BLOCO-XX] <Título curto e objetivo da entrega>

Resumo das alterações:
- <Projeto/Arquivo 1>: <o que foi implementado ou alterado>
- <Projeto/Arquivo 2>: <o que foi implementado ou alterado>
- Testes: <quais testes foram adicionados e resultado da execução>
- Licenças/Tools: <se houve adição em Tools/ ou THIRD-PARTY-NOTICES.md>
```

Nunca avance para o próximo bloco sem commitar e testar o bloco atual.
