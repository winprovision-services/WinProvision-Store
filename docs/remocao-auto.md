# Remoção do fluxo de bootstrap legado

**Escopo:** remoção isolada do modo de instalação automatizada do antigo WinProvision Store. A padronização de ícones não foi tocada. O fluxo removido não foi substituído.

## Inventário antes da remoção

| Área | Evidência observada antes da remoção | Decisão |
| --- | --- | --- |
| Parsing de argumentos | `Store/Program.cs` só consultava argumentos quando `VALIDATION_HARNESS`; não havia parser de produção para o modo antigo. `App.xaml.cs` trata switches diferentes. | Sem parser a remover. |
| Endpoint remoto, janela/progresso, console nativo | Busca de classes de janela/serviço de instalação e funções de console nativo não encontrou implementação no checkout. | Nenhuma classe ou rota encontrada. |
| Publicador e script | `GitHubBackupService.PublishBootstrapAsync`, `FindBootstrapGistIdAsync` e `BuildBootstrapScript` geravam um Gist com perfil/script e, no script, montavam a chamada do executável da Store com opções antigas. A busca C# não encontrou chamador de `PublishBootstrapAsync`; era API sem consumidor no checkout. | Removidos método público, localizadores e gerador de script. |
| Serviço e modelos exclusivos | `CloudBootstrapPublishResult`, `BootstrapDisplayMode`, `BootstrapLogMode` e `BackupAccountInfo.BootstrapGistId` só eram usados na publicação antiga e em limpeza/reset do campo. | Removidos. |
| Código compartilhado | `ProfileManifest`, `ProfileAppRef`, `ProfileService`, `WingetBootstrapper`, `WingetExecutor` e `OperationRunner` têm outros usos ativos em Store, instalação de pacotes, Office/provisionamento e testes. `DeleteAllAppGistsAsync` usa `IsAppGist` para localizar/remover Gists da conta. | Mantidos; removidas apenas referências descritivas ao fluxo antigo. A detecção dos formatos antigos de Gist foi mantida para permitir limpeza de dados preexistentes. |
| Códigos de saída, textos, estilos, testes Smoke, README e publicação | Não havia handler do modo na Store nem textos/estilos/janela próprios em uso. Um teste genérico do parser de CLI usava o token antigo apenas como exemplo inválido. Não foi encontrado caller de publicação em Smoke/README/scripts de build. | Teste continua exercitando argumento inválido com um token neutro. Nenhum código de saída/UI/publicação exclusivo adicional foi encontrado. |
| Backup/Gist gerado | O script baixava o perfil, preparava/verificava o instalador da Store, validava hash, podia aguardar/repetir em rede indisponível, iniciava instalação validada, aplicava perfil e coletava log/resultado. O único emissor encontrado era o método de publicação sem chamador interno; Gists já criados podem existir remotamente. | Publicador removido; limpeza de Gists mantém o reconhecimento do formato legado. Não foi criado substituto. |

## Fluxo que não foi substituído

O script de bootstrap podia obter um `ProfileManifest` remoto, validar artefatos de instalação pela soma SHA-256, preparar a Store e aplicar apps e opções de Office/provisionamento, salvando log e interpretando o código de saída. No checkout, não foi encontrado quem acionasse `PublishBootstrapAsync`; o uso potencial restante é um link/comando de Gist criado anteriormente e compartilhado fora do repositório. Não há acesso a Gists remotos para verificar se existem ou quantas pessoas ainda os usam.

Proposta para decisão futura, sem implementação: o composition root da Store chama em processo um caso de uso de aplicação de perfil via Orchestration, que coordena Profiles, Packages, Office e Provisioning e reporta progresso/resultado às telas da Store. O host traduz cancelamento e apresentação; não inicia outro executável nem mantém protocolo de argumentos. A decisão de implementar esse caso de uso permanece com o proprietário.

## Auditoria de WPF e projetos antigos

Busca por `UseWPF`, `PresentationFramework`, `WPF-UI`, `Wpf.Ui`, pacotes e recursos WPF não encontrou framework ou pacote WPF ativo nos projetos examinados. Os `using System.Windows.Input` encontrados referem-se a `ICommand`, usado também pelo app WinUI; não provam dependência de WPF e não foram removidos. O helper `Tool/gsudo/WinProvision Elevator.exe` e seus recursos permanecem por serem usados na fronteira compartilhada de elevação. Itens antigos realmente candidatos a remoção continuam apenas marcados no inventário de `arquitetura-alvo.md`; não foram apagados nesta tarefa.

## Verificação

| Verificação | Resultado observado |
| --- | --- |
| Build da solução Debug x64 | `dotnet build WinProvision.Store.sln -c Debug -p:Platform=x64`: **sucesso**, 0 erros, 61 avisos (CA1416 de APIs Windows consumidas em projetos sem anotação de plataforma e CS8604 em `OfficeOfflineTests.cs:258`). Alvos Store/XAML e Core foram compilados. |
| Testes compiláveis na solução | Core.Tests e Viper.Tests compilaram como parte da solução. Build direto de Core.Tests Debug x64 também **sucesso**, 0 erros e 1 aviso CS8604 em `OfficeOfflineTests.cs:258`. |
| Harness Smoke | Tentativa com `EnableValidationHarness=true` falhou em `MSB3030`: `tests/WinProvision.Store.Smoke/validation-harness.flag` não existe. As fontes Smoke são incluídas condicionalmente no projeto Store; não há csproj independente nessa pasta. |
| Installation.Validation | Build falhou com `NETSDK1151`: referencia `WinProvision.Cli`, que é self-contained, a partir de projeto não self-contained. Não alterado nesta tarefa. |
| Busca em fontes, ignorados e artefatos | Busca case-insensitive com limites de token para o modo removido e os nomes de classes/endpoint solicitados terminou sem resultados em todo o checkout, incluindo bin/obj e arquivos ignorados. Cabeçalhos gerados com a expressão `auto-generated` e `AutoGenerateBindingRedirects` no patch histórico de gsudo são ocorrências lexicais não relacionadas, fora do token do modo. |
| Execução da Store | Não solicitada nesta etapa. Build Debug passou; não foi afirmado que o aplicativo abriu nem que o gate Release/AOT passou. |

Nenhum resultado acima deve ser interpretado como aprovação do gate Release/AOT anterior. As falhas de Smoke e Installation.Validation são independentes do código removido: uma é recurso de harness ausente; a outra é a fronteira executável/self-contained já descrita na arquitetura-alvo.
