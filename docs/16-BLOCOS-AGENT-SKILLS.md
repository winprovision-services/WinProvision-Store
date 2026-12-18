# 16 — Agent Skills: controle por agente, presets, projetos e fontes locais

**Status:** aprovado com a proposta A (grupo "Compartilhada"). BLOCO-199 concluído; BLOCO-200 implementado, conferido no app no tema escuro (ligar e desligar); falta o tema claro e o contorno do botão desligado. BLOCOS 201 e 202 conferidos no tema escuro (filtro, Adotar, salvar e excluir preset); falta o tema claro e aplicar/importar preset de verdade.
**Inspiração:** [skills-manager](https://github.com/xingkongliang/skills-manager) (MIT, Tianliang Zhang).
Reaproveitamos as ideias; o código dele é Rust + React e não será portado. Se algum algoritmo for adaptado,
registrar o aviso MIT no arquivo C# e em `THIRD-PARTY-NOTICES.md`.

**Branch:** `feat/agent-skills`, criada a partir da `main`.

## Objetivo

Deixar a página Agent Skills dizer onde cada skill está e permitir mudar isso, sem perder a
compatibilidade com `~/.agents/skills` e com os lock files usados por outras ferramentas.

## O que o código faz hoje

| Ponto | Situação | Onde |
|---|---|---|
| Cópia central | `~/.agents/skills/<skill>`; os demais agentes recebem junção (ou cópia, se a junção falhar) | `Installer.cs` |
| Agentes "universais" (pasta de projeto `.agents/skills`, ex.: Codex, Cursor, Cline, Amp) | Na instalação global **não** recebem junção: ficam só com a cópia central | `Installer.cs`, `Agents.cs` |
| Escolha de agentes | `AgentSkillsService.TargetAgents` existe; nenhuma tela usa | `AgentSkillsService.cs` |
| Remoção | Sempre de todos os agentes | `AgentSkillsBackend.Remove` |
| Remoção parcial na biblioteca | Apaga a cópia central se nenhum outro agente detectado tiver a skill | `Removal.RemoveSkill` |
| Skills instaladas por fora | A listagem já varre as pastas dos agentes | `Installer.ListInstalledSkills` |
| Projeto | A biblioteca suporta `SkillScope.Project`; a extensão usa só `Global` | `AgentSkillsBackend.cs` |
| Fonte local | A biblioteca entende caminho local; a tela só pede repositório, URL git, índice HTTPS ou Notion | `SkillSourceLocator.cs` |

## Decisão central: agentes universais

Enquanto a cópia central ficar em `~/.agents/skills`, quem lê essa pasta vê a skill. Não há como
desligá-la só para um deles.

- **Proposta (A):** um único controle **"Compartilhada"** para o grupo universal (sempre ligado enquanto a
  skill estiver instalada, com os nomes dos agentes na dica) e um controle individual para cada agente com pasta própria.
- **Alternativa (B):** mover a biblioteca para uma pasta do WinProvision e criar junção para todos, como faz o
  skills-manager. Dá controle total, mas exige migrar as skills existentes e quebra a compatibilidade com
  os lock files compartilhados. Não recomendada.

A classificação "universal" vem da tabela da biblioteca. Antes do BLOCO-199, conferir nos agentes
instalados se eles de fato leem a pasta global `~/.agents/skills`.

## Regras de segurança (valem para todos os blocos)

1. Desligar um agente **nunca** apaga a cópia central. Só "Remover" apaga. Por isso o desligamento não pode usar
   `Removal.RemoveSkill`.
2. Ligar um agente nunca sobrescreve uma pasta que não seja nossa: recusar e mostrar o caminho.
3. Se o destino for cópia (junção falhou) e o conteúdo divergir do central, não apagar sem confirmação.
4. Remover junção apaga o link, nunca o conteúdo do destino. Cobrir com teste.
5. Testes usam `HomeDirectory` temporário; nunca tocam o perfil real.

## Blocos

Um por vez, cada um com `dotnet test WinProvision.Next.slnx` e commit próprio.
Textos novos entram em `src/Languages` (pt-BR e en).

### BLOCO-199 — Ligar e desligar agente (motor)
- Na biblioteca: operações `Link(skill, agente)` e `Unlink(skill, agente)` sobre uma skill já instalada, sem rede.
- Na extensão: expor em `ISkillsBackend` e `AgentSkillsService`, sob o mesmo `OperationGate`.
- **Pronto quando:** testes cobrem as regras 1 a 4, agente universal e junção indisponível.

### BLOCO-200 — Agentes no cartão (tela)
- Um controle por agente detectado, mais o grupo "Compartilhada".
- Na instalação, escolher os agentes (usa `TargetAgents` como padrão lembrado).
- **Pronto quando:** testes do ViewModel passam e a tela é conferida no app em tema claro e escuro.

### BLOCO-201 — Visão por agente
- Filtro por agente, contagem por agente e marca "instalada por fora" para skills sem lock.
- Ação "Adotar" (mover para a cópia central e criar a junção), com confirmação; nunca automática.
- **Pronto quando:** adotar preserva o conteúdo byte a byte e, se falhar no meio, o original continua no lugar.

### BLOCO-202 — Presets
- Preset = nome + lista de (skill, fonte), salvo nas configurações.
- Criar a partir das instaladas; aplicar instala o que falta nos agentes escolhidos. Aplicar não remove nada.
- A confirmação lista cada skill e os avisos de scripts, como na instalação individual.
- Exportar e importar em JSON (com `JsonSerializerContext`) para levar a outra máquina.
- **Pronto quando:** falha em uma skill não interrompe as outras e o resumo mostra o resultado de cada uma.

### BLOCO-203 — Fontes locais (pasta e `.zip`)
- Aceitar caminho de pasta e arquivo compactado como fonte.
- Extração com a validação de arquivos da biblioteca (sem caminhos fora do destino).
- **Pronto quando:** testes cobrem pasta inexistente, `.zip` sem `SKILL.md` e `.zip` com caminho malicioso.
- **Feito:** caminho digitado ou pelos botões "Pasta…" e "Arquivo .zip…"; caminhos de rede são recusados; presets não levam skills de fonte local. Fonte de pasta conferida no app; .zip não.

### BLOCO-204 — Skills por projeto
- Escolher uma pasta de projeto e listar, instalar e remover no escopo `Project`.
- **Pronto quando:** nenhuma operação de projeto altera o escopo global.
- **Feito:** engrenagem → "Projeto": escolher pasta, instalar das fontes configuradas e remover. Pasta pessoal e pastas com junção nas pastas de skills são recusadas. Sem atualização por projeto. Conferido no app (tema escuro): listar, instalar, remover; fonte .zip não conferida na tela.

## Fora deste plano

Marketplace próprio, sincronização por git entre máquinas, etiquetas, agentes personalizados e
comandos na CLI `winprovision`. Podem virar blocos depois.

## Notas do BLOCO-199

- Motor em `Api/AgentLinks.cs` (`SkillsManager.SetAgentLink`) e `AgentSkillsService.SetAgentAsync`.
- Atualizar uma skill desligada de todos os agentes não volta a ligá-la.
- Agentes que compartilham a mesma pasta global ligam e desligam juntos: a tela do BLOCO-200 deve agrupá-los.
- Falta conferir nos agentes instalados se os "universais" leem a pasta global `~/.agents/skills`.
