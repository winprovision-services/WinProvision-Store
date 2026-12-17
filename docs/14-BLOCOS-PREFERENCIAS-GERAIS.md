# Preferências gerais — ativação (BLOCO-103 a BLOCO-109)

Referência: `UniGetUI.Avalonia` (`Views/Pages/SettingsPages/General.*`, `Infrastructure/AvaloniaAutoUpdater`).
Cada bloco: `dotnet test WinProvision.Next.slnx` com 0 falhas e commit próprio. Porte de código MIT registra em `THIRD-PARTY-NOTICES.md`.

## Diagnóstico (por leitura do código)

| Item | Problema |
|---|---|
| Autoatualizar o app | `AppSelfUpdater.RunAsync` exige `AutoUpdate.Enabled`, ligado só pela atualização de **pacotes** (`SettingsViewModel.FollowTaskState` não trata `SelfUpdate`). |
| O que é atualizado | `CmdSelfUpdateSwapper` move um único arquivo sobre o `winprovision.exe`. O publish da GUI leva GUI, CLI e `Tools/`. |
| URL de releases | Vazia por padrão: atualização desabilitada. |
| Limites de log | Salvos e validados, nunca lidos. A GUI (`LogHub`) e a CLI criam os logs com limites fixos. |
| Importar/exportar/redefinir | Só `settings.json`. |

## BLOCO-103 — Chave própria da autoatualização
- `AppSettings`: `AutoUpdate.SelfUpdateEnabled` (padrão `false`), com chave no `SettingCatalog` (`update.selfEnabled`).
- `AppSelfUpdater.RunAsync` passa a consultar essa chave; `FollowTaskState` passa a ligá-la e desligá-la.
- Testes: pacotes ligado e app desligado (não atualiza); o inverso (atualiza).

## BLOCO-104 — Instalador WiX e atualização do aplicativo inteiro
Formato decidido: instalador **MSI com WiX Toolset**, com interface personalizada do WinProvision.
- **104a, instalador:** projeto em `installer/`, a partir do publish (GUI, CLI e `Tools/`), com identidade visual, atalhos, atualização sobre a versão anterior (`MajorUpgrade`) e desinstalação que remove as tarefas agendadas. Script local de build que gera o `.msi` e o `.sha256`.
- **104b, atualizador:** `GitHubReleaseFeed` baixa o `.msi` (SHA-256 obrigatório), com URL padrão do repositório oficial; o `msiexec` substitui o `CmdSelfUpdateSwapper`, depois de encerrar GUI e CLI.
- Cartão com **Verificar agora** (versão atual, nova e erro). O campo de URL sai da tela e continua na CLI.
- Testes com feed e instalador falsos; teste manual de instalar e atualizar em uma máquina ou VM.
- Versão do WiX: 5.x, salvo decisão em contrário (6 em diante tem taxa de manutenção/EULA próprios).
- Pendente: instalação por usuário ou por máquina.

## BLOCO-105 — Registros
- CLI e GUI criam o `BoundedFileLogger` com `Logs.MaxMegabytes` e `Logs.BackupCount`.
- A GUI já grava em arquivo pelo `LogHub` (BLOCO-52); só faltavam os limites.
- Nova opção **Ocultar meu nome de usuário**: aplicada na escrita (`Core`), substituindo o nome e a pasta do perfil por `****`.
- Testes: rotação com limites configurados; ocultação na linha gravada.

## BLOCO-106 — Importar, exportar e redefinir completos
- Um único JSON versionado com `settings.json`, `managers.json`, `install-options.json`, `ignored-updates.json`, `schedule.json` e `git-repositories.json`.
- Nunca incluir `secure.dat` (tokens), históricos ou caches.
- Importação valida tudo antes de gravar e continua aceitando o formato antigo.
- A importação nunca liga `AllowCustomArguments` / `AllowPrePostCommands`; o usuário os liga na página Administrador.
- Depois de importar ou redefinir: registrar de novo as tarefas agendadas e recarregar a tela.

## BLOCO-107 — Pré-lançamento e notas de versão (após o 104)
- Pré-lançamento: consultar a lista de releases em vez de `releases/latest` quando ligado.
- Notas: guardar o corpo do release e mostrá-lo na primeira abertura da nova versão.

## BLOCO-108 — Instalar quando ocioso (após o 104)
- Portar o critério de ociosidade do `AvaloniaAutoUpdater`: baixar antes, aplicar com a janela oculta e sem operações em curso.

## BLOCO-109 — Limpeza da tela
- Remover a seção Telemetria (o WinProvision não coleta nada).
- Manter o idioma como indisponível; tradução vira um projeto à parte.

## Decisões pendentes
1. **Escopo da instalação** (BLOCO-104): por usuário ou por máquina.
2. **Publicação:** o repositório não tem CI de release. Os anexos serão gerados por script local ou GitHub Actions.

## Ordem
103 → 105 → 106 → 109 → 104 → 107 → 108. Os quatro primeiros não dependem das decisões pendentes.
