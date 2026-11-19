# CLI na arquitetura-alvo

**Estado:** análise subordinada a [`arquitetura-alvo.md`](arquitetura-alvo.md). Não implementada. A decisão do proprietário é modularizar primeiro; desativar a CLI não é a primeira migração.

## Situação atual

`WinProvision.Cli` mistura terminal de usuário e workers privados no mesmo processo. `Program.Main` inicializa COM e elevação e encaminha opções para worker COM, instalação LAN, atualização em segundo plano, atualização deferred, probes e CLI interativa. A Store publica `cli/winprovision.exe` como worker COM. `scripts/build.ps1` também publica esse executável e verifica os arquivos auxiliares. Portanto, removê-lo agora quebra o worker; desligar só a publicação interativa também não resolve a mistura de responsabilidades.

**Decisão arquitetural:** `CliApplication` interativa é descartada e reformulada do zero, não migrada. Migrar apenas workers COM, LAN e Updates (incluindo deferred update/probes conforme necessários ao contrato) para módulos C# e um host Worker fino. Se o produto CLI de usuário continuar, será um novo host fino; não se reaproveita o loop atual como camada de negócio.

Referências confirmadas: Store e CLI dependem de `WinProvision.Core`/`WinProvision.PackageManagement`; CLI referencia provider COM; Core.Tests referencia CLI; Installation.Validation referencia o projeto CLI self-contained; `Core.Tests.csproj` também inclui `ViperTestServer.cs` do projeto Viper. `WinProvision.Providers.WinGet.Cli` é um adaptador/biblioteca e não deve ser confundido com o executável de usuário `WinProvision.Cli`.

## Dispatch existente de `Program.Main`

| Entrada/comando | Consumidor identificado | Elevação | Contrato observado | Destino arquitetural |
| --- | --- | --- | --- | --- |
| CLI interativa atual: sem args, `--help`, `-h`, comandos e opções | Usuário terminal; nenhum chamador de script confirmado neste checkout | Não por padrão; operação pode solicitar elevador | argv/stdin; texto em stdout, diagnóstico em stderr, código de saída | **Descartar `CliApplication` atual**; se CLI continuar, reformular o parser/UX desde o início como host fino → Orchestration → módulos |
| `--deferred-update-worker` + 8 args | `DeferredAppUpdate` inicia processo worker | Não é requisito explícito do dispatch; atualização pode requerer elevação internamente | Args incluem caminhos, SHA-256, estado/IDs e flag de instalação; arquivos de sincronização e exit code | Módulo Updates; host worker traduz o contrato de processo |
| `--background-update` / `--background-update-now` | Tarefa/agendamento de atualização; call site exato ainda deve ser enumerado antes de migração | Não inerente à forma do argumento | Sem payload; executa fluxo agendado e retorna status | Módulo Updates, chamado pelo host apropriado |
| `--lan-install-worker <requestPath>` | Serviço de instalação LAN via WinProvision Elevator | Sim, caminho elevado | Pedido em arquivo; progresso codificado em stderr e exit code | Módulo LAN; worker só valida/transfere protocolo e chama módulo |
| comando `ElevatedComProtocol.Command` + request codificado | WinGet COM elevado via Store/Elevator | Sim; `Program.cs` verifica grupo Administrators | Request em argv; ready/progress/result em stdout, logs em stderr | Módulo COM; worker elevado só faz bridge de IPC |
| `ElevatedComProtocol.ProbeCommand` | Probe do worker COM | O caller determina contexto; valida processo/protocolo | Sem payload; ready marker em stdout | Módulo COM fornece operação de probe; host só traduz |
| `ElevatedComProtocol.LoadProbeCommand` | Probe de ativação COM WinGet | O caller determina contexto | Ativa COM, retorna marker ou erro/código | Módulo COM e adapter COM |
| `--selftest` | Probe de build/worker LAN | Não | Sem payload; marcador em stdout | Teste do contrato/processo do host worker; sem regra de produção no `Main` |

Argumentos não reconhecidos seguem para `CliApplication` interativa. A análise externa no checkout encontrou `scripts/build.ps1` e integração de build/publish como chamadores de worker; README apresenta o executável. Não encontrou invocation confirmada de `winprovision` em Bootstrap, Gist/perfil local, Unattend, FirstLogonCommands, workflows ou instalador. `.github` e fonte do instalador não existem neste checkout; Gists remotos e PATH da máquina não são observáveis daqui. O fluxo legado de bootstrap do backup foi removido; os detalhes e a proposta para uma futura chamada em processo estão em `remocao-auto.md`.

## Responsabilidade dos hosts e escolha de fronteira

Alvo: separar a nova CLI de usuário dos workers. Nenhum worker é hospedado pela aplicação CLI interativa nem ganha regras de negócio próprias. COM, LAN e Updates são módulos C# independentes de host. Store, nova CLI e worker elevado apenas recebem e traduzem protocolo, compõem dependências e chamam Orchestration.

O atual “WinProvision Elevator” é helper externo de elevação/processo (`Tool/gsudo/WinProvision Elevator.exe`), não biblioteca de módulos. Não presumir que ele pode hospedar COM/LAN/Updates: seu papel de segurança é iniciar ou autorizar processo elevado. Se worker separado continuar necessário, ele é casca fina que invoca módulos via Orchestration; regra da capacidade fica nos módulos. A composição reduz executáveis sem transferir negócio para o helper.

## `NETSDK1151` e testes

`tests/WinProvision.Installation.Validation` referencia `WinProvision.Cli`, publicado self-contained, causando `NETSDK1151`. Contratos reutilizáveis ficam em biblioteca referenciável (`Contracts`/módulo); teste de integração inicia CLI/worker como processo real e verifica entrada, protocolo, stdout/stderr, arquivos, exit code e encerramento. Nenhum projeto de teste deve tratar executável self-contained como biblioteca.

## Chamadores fora do C# e impacto

| Origem | Chamada encontrada | Impacto da desativação prematura |
| --- | --- | --- |
| `scripts/build.ps1` | Publica `winprovision.exe` em `cli/` e valida payload de worker | Worker COM ausente e publish inválido |
| `WinProvision.Store.csproj` | Build condicional/cópia de CLI para worker COM | Build de desenvolvimento ou pacote sem worker |
| README | Documenta CLI como executável | Instrução de produto inválida |
| Bootstrap, Gist, Unattend/FirstLogon, workflows, PATH, instalador | Sem consumidor confirmado no checkout; fontes externas não disponíveis | Impacto não verificado; inventariar artefatos remotos/máquina/pacote antes de retirar CLI pública |
| Publicação de bootstrap pelo backup | Removida nesta etapa; veja `remocao-auto.md` | Não há substituto; decisão de caso de uso em processo pendente |

## Sequência

Não alterar dispatch, publicação ou dependências do CLI antes da fatia vertical 1 (Downloads/aria2 e remoção de Viper), conforme `arquitetura-alvo.md`. Depois migrar capacidades para módulos C#, extrair composição para Orchestration e só então deixar CLI/Store/Worker como hosts finos. Nenhuma responsabilidade COM, LAN ou background update pode ser removida junto com um executável: deve continuar disponível como módulo e ser invocada por um host apropriado.

## Fluxo legado de backup

A publicação do script de instalação inicial foi removida nesta etapa. O fluxo que ainda pode ser desejado deverá ser modelado como chamada em processo ao caso de uso de aplicação de perfil no composition root do host Store, conforme proposta em `remocao-auto.md`; nenhum substituto foi criado.
