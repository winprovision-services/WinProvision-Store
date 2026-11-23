# Relatório de fechamento WinGet e COM

Worktree `C:\Projetos\WinProvision-WinGet-Modular`, branch `icones-padronizacao-wip-modular-clean`. Revisão de produção validada `a9963d2b68fb76f78ae23994279399d4827343c2`.

## Contagens medidas

| Critério | CLI | COM |
|---|---:|---:|
| N1(a) Funções representadas ou com exclusão oficial | 53/53 | 80/80 métodos dos IDLs com vínculo explicitamente conferido |
| N1(b) Opções ou propriedades presentes no descritor | 948/948 | 74/74 propriedades de classes de entrada; 101/101 valores de opção/filtro |
| N1(c) Opções com versão de introdução | 180/924 | 74/74 propriedades com revisão de contrato gravada |
| N1(d) Códigos oficiais com categoria específica | 199/202; 6/202 com estágio; 2/202 com função e estágio | HRESULTs sem inventário completo |
| N1(e) Status com categoria tabelada | — | 77/77 |
| N2 Fluxos definidos cobertos por teoria | 16/16 | Núcleo compartilhado |

O [script de medição](../src/WinProvision.WinGet.Modular/scripts/Measure-ModularCoverage.ps1) cruza os descritores Release com a revisão D1. Funções COM usam nomes distintos por tipo no IDL. Sobrecargas do mesmo nome compartilham uma entrada. Os numeradores de funções e propriedades COM contam os vínculos explicitamente conferidos no script. Não medem paridade de eventos, de propriedades de saída nem de todas as variantes. InstallOptions tem 18/18 propriedades e 18/18 revisões registradas.

Os 263 valores dos dois IDLs incluem 77 status, 101 valores de entrada e 85 auxiliares. A classificação de categoria dos status não prova estágio por função. Para o HRESULT de privilégio 0x8A150019, 3/3 pontos de preflight de catálogo conferidos estão mapeados e testados. Outros HRESULTs e estados por função seguem sem contagem completa. [Implementação oficial de Add, Remove e Edit](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/Microsoft.Management.Deployment/PackageManager.cpp#L1353-L1472)


D1 fixa a versão **1.29.380**, tag `v1.29.380`, commit `000f6b55151cb0f1afd2933bb54c62a4724b9ca8`, publicada em 21/09/2026 às 18:45:34 UTC como release estável. A página Latest e a CLI local concordaram. A API de configuração entra pelo IDL público e pelo uso do processador em `configure`. `dscv3` também fornece recursos nativos próprios. [Release](https://github.com/microsoft/winget-cli/releases/tag/v1.29.380) · [RootCommand](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Commands/RootCommand.cpp) · [Deployment IDL](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/Microsoft.Management.Deployment/PackageManager.idl) · [Configuration IDL](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/Microsoft.Management.Configuration/Microsoft.Management.Configuration.idl) · [ConfigureCommand](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Commands/ConfigureCommand.cpp) · [DscCommand](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Commands/DscCommand.cpp)

## Matriz função × motor

| Função | winget.exe | COM |
|---|---|---|
| Versão e canal | PENDENTE — versão estruturada verificada, datas de opções globais incompletas | PENDENTE — `PackageManager.Version` ligado, sem verificação real da função |
| Info, Help, Error, Complete | PENDENTE — comandos presentes, opções históricas incompletas | NÃO SUPORTADO — superfícies da CLI, ausentes nos dois IDLs |
| Search, Show, List | PENDENTE — consulta CLI verificada, opções e estágios ainda sob revisão | PENDENTE — consulta real in-process verificada, propriedades de entrada e revisões medidas |
| Informações do instalador e status instalado | PENDENTE — Show informa instalador, sem equivalente próprio a `CheckInstalledStatusAsync` | PENDENTE — ações de Show e filtros ligados, execução real de todas as variantes não verificada |
| Catálogos: list, add, remove, edit, update | PENDENTE — ações e privilégios representados, datas incompletas | PENDENTE — ações ligadas, edit in-process, ativação out-of-process do edit ausente no manifesto local |
| Catálogos: reset, export | PENDENTE — respectivas ações e opções, datas incompletas | PENDENTE — remoção preservando dados cobre reset de uma fonte, sem equivalência comprovada para reset global ou exportação |
| Hash, Validate, Features, Experimental, Font | PENDENTE — comandos presentes, datas e códigos por função incompletos | NÃO SUPORTADO — sem equivalentes de Deployment nos IDLs; validação de configuração é independente |
| Settings | PENDENTE — set/reset posicionais, administração e export presentes | PENDENTE — `PackageManagerSettings` in-process, datas e condições de inicialização sob revisão |
| Export e Import de pacotes | PENDENTE — arquivo estruturado para Export e entrada obrigatória para Import | NÃO SUPORTADO — sem importação/exportação de pacotes no Deployment IDL |
| Pin list/add/remove/reset | PENDENTE — ações e efeitos presentes, datas e códigos incompletos | NÃO SUPORTADO — nenhum método público de pin no Deployment IDL |
| Install, Upgrade, Uninstall, Repair, Download | PENDENTE — descritores e porta falsa, datas e estágios incompletos | PENDENTE — chamadas, progresso e opções ligados, HRESULTs incompletos |
| Progresso de instalação, desinstalação, download | NÃO SUPORTADO — comandos CLI não expõem consulta independente de operação existente | PENDENTE — três observadores ligados, sem validação de contrato por versão |
| Resume e MCP | PENDENTE — descritores, opções e datas sob revisão | NÃO SUPORTADO — ausentes nos IDLs |
| Configure: abrir, histórico, detalhes, conflitos, descoberta, teste, validação, aplicar, unidades, configurações | PENDENTE — subcomandos e aplicação raiz presentes, opções e metadados incompletos | PENDENTE — ações ligadas e testadas com porta falsa, execução real de todas as variantes não verificada |
| DSC v3: package, source, user-settings-file, admin-settings; get/set/test/export/schema/manifest | PENDENTE — entrada e saída JSON ligadas, sem execução real | NÃO SUPORTADO — recursos nativos registrados em DscCommand, sem API correspondente no Deployment IDL |
| Debug, Test, DscTestFileResource e DscTestJsonResource | NÃO SUPORTADO quando compilado com `AICLI_DISABLE_TEST_HOOKS` — guardas nos comandos oficiais | NÃO SUPORTADO — superfícies internas de teste, ausentes nos IDLs públicos |

## Gate C1/C2

Clean Debug e Release e restore concluídos com código 0. Builds Debug e Release emitiram `0 Aviso(s)` e `0 Erro(s)`. Cada configuração aprovou 471 testes (arquitetura 7, contratos 3, núcleo 36, CLI 254 e COM 171), sem falhas ou ignorados. O gate excluiu as categorias dependentes do ambiente. As provas e integrações de C6 abaixo são históricos da rodada anterior.

## Gate final C6

Clean em Debug e Release e restore retornaram código 0. Os dois builds registraram `0 Aviso(s)` e `0 Erro(s)`. Cada configuração aprovou 573 testes (arquitetura 7, contratos 3, núcleo 44, CLI 269 e COM 250), sem falhas. As categorias dependentes do ambiente ficaram fora do gate. As provas e integrações abaixo são da rodada anterior.

## Provas e integração anteriores

| Verificação | Saída observada |
|---|---|
| Clean Debug e Release, restore | `cleanDebug exit=0`, `cleanRelease exit=0`, `restore exit=0` |
| Build Debug e Release | `buildDebug exit=0`, `buildRelease exit=0`, ambos `0 Aviso(s)` e `0 Erro(s)` |
| Testes Debug e Release | `testDebug exit=0`, `testRelease exit=0`. 395 aprovados por configuração. Contratos 3, arquitetura 7, núcleo 36, CLI 254, COM 95. |
| Prova 1 — retirar entrada CLI e status COM | `cliTotality exit=1`, `Actual:   RawResultCode { Domain = ProcessExitCode, Value = -1978335212, Symbol =  }`. `comTotality exit=1`, `Missing classification for FindPackagesResult.AccessDenied`. |
| Prova 2 — literal não documentado | `literal exit=1`, `error WPL001: Text literal must be moved to a type marked with DocumentedTable and an official source` |
| Prova 3 — categoria sem decisão | `decision exit=1`, `error WPL004: Decision table does not cover enum member 'DecisionAuditProbe'` |
| CLI leitura | `CLI version: v1.29.380` · `CLI category=PackageNotFound raw=-1978335212 symbol=APPINSTALLER_CLI_ERROR_NO_APPLICATIONS_FOUND` · `cli exit=0` |
| COM in-process win-x64 | `INPROC status=Ok value=0x00000000 category=Success data=[]` · `com exit=0` |

As alterações temporárias das provas foram restauradas byte a byte. Nenhuma operação real de mutação, Sandbox ou DSC foi executada.

## Lacunas e fontes

| Unidade | Evidência faltante |
|---|---|
| C1 | Nenhum item faltante nas quatro contagens. O recorte mede métodos por nome em cada tipo, propriedades de entrada, valores de entrada e revisões. Eventos, propriedades de saída e variantes de sobrecarga ficam fora dessas quatro métricas. |
| C2 | HIPÓTESE para versão de introdução COM. O IDL declara revisões por contrato. ApiInformation.IsApiContractPresent confirma metadados disponíveis ao processo, sem garantia documentada de que sejam os da instância ativada. PackageManager.Version só devolve GetClientVersion. Falta uma fonte que comprove a revisão efetivamente suportada pelo servidor, então o núcleo não pressupõe uma revisão. [ApiInformation](https://learn.microsoft.com/en-us/uwp/api/windows.foundation.metadata.apiinformation?view=winrt-28000) · [PackageManager::Version](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/Microsoft.Management.Deployment/PackageManager.cpp) |
| C3 | HIPÓTESE para estágio e infraestrutura dos resultados restantes. Categoria ou AccessDenied por si só não comprova em que estágio ocorreu. |
| C4 | COMMAND_REQUIRES_ADMIN indica operação não iniciada apenas em install e upgrade com alvo único. A verificação precede a instalação de dependências e a execução do instalador, inclusive a remoção da versão anterior. O núcleo admite um novo pedido elevado se o contexto de privilégio era indeterminado. Desinstalação, operações de fonte e lotes mantêm início desconhecido. A contagem de estágio global continua com a classificação genérica desconhecida para esse símbolo. [DependenciesFlow.cpp:138](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Workflows/DependenciesFlow.cpp#L138) · [InstallFlow.cpp:620–651](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Workflows/InstallFlow.cpp#L620-L651) · [FontFlow.cpp:321](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Workflows/FontFlow.cpp#L321) |
| C5 | 744/924 versões CLI congeladas como HIPÓTESE. As 180 preenchidas usam notas de release ou ocorrência histórica confirmada no comando ou nos argumentos comuns. O levantamento central percorreu 143 tags e reconheceu duas formas sintáticas. Faltam evidências de primeira inclusão por comando para as restantes. Os testes confirmam envio da opção sem data e preservação do código bruto ao classificar a rejeição de argumentos como opção não suportada. |
| COM elevado | Ativação manual no worker console validada por busca de leitura. A CLI permanece como fallback de infraestrutura (D4). |

A [fila](progresso-modularizacao.md) registra as unidades e os limites de evidência.

### C4 · Demais códigos da CLI usados em decisões

| Código | Estágio do pedido e evidência |
|---|---|
| MSSTORE_BLOCKED_BY_POLICY e MSSTORE_APP_BLOCKED_BY_POLICY | Desconhecido. A checagem precede a chamada Store do pacote atual. A instalação comum pode instalar dependências antes de entrar nessa checagem. [MSStoreInstallerHandler.cpp:47–53](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Workflows/MSStoreInstallerHandler.cpp#L47-L53) · [MSStoreInstallerHandler.cpp:423](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Workflows/MSStoreInstallerHandler.cpp#L423) · [InstallFlow.cpp:449–450](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Workflows/InstallFlow.cpp#L449-L450) · [InstallFlow.cpp:641–651](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Workflows/InstallFlow.cpp#L641-L651) |
| BLOCKED_BY_POLICY | Desconhecido. A CLI retorna o código na validação inicial e também o propaga no tratamento de exceções do fluxo. [Core.cpp:197](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Core.cpp#L197) · [WorkflowBase.cpp:626](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Workflows/WorkflowBase.cpp#L626) · [DscAdminSettingsResource.cpp:193](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Commands/DscAdminSettingsResource.cpp#L193) |
| ADMIN_CONTEXT_ACTION_PROHIBITED | Desconhecido. Bloqueia a desinstalação ou o reparo do pacote atual. Na atualização, GetUninstallInfo também roda na execução do instalador, após o fluxo de dependências. [UninstallFlow.cpp:242](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Workflows/UninstallFlow.cpp#L242) · [ShellExecuteInstallerHandler.cpp:389](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Workflows/ShellExecuteInstallerHandler.cpp#L389) · [InstallFlow.cpp:431](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Workflows/InstallFlow.cpp#L431) · [InstallFlow.cpp:641–651](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Workflows/InstallFlow.cpp#L641-L651) |
| INSTALLER_PROHIBITS_ELEVATION | Não iniciada. EnsureApplicableInstaller chama a validação de suporte que emite o código, antes de invocar o instalador. [InstallFlow.cpp:323–325](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Workflows/InstallFlow.cpp#L323-L325) · [InstallFlow.cpp:685](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Workflows/InstallFlow.cpp#L685) |
| INSTALL_BLOCKED_BY_POLICY | Iniciada. ReportInstallerResult classifica o retorno de um instalador já executado. [InstallFlow.cpp:140](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Workflows/InstallFlow.cpp#L140) · [InstallFlow.cpp:493–569](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Workflows/InstallFlow.cpp#L493-L569) |

Política bloqueada e contexto proibido encerram o pedido, sem fallback ou novo pedido elevado.

O novo pedido elevado repete o subcomando original. O carregamento de checkpoint exige o subcomando resume e um identificador. O fluxo normal cria um novo identificador caso precise de checkpoint. COMMAND_REQUIRES_ADMIN segue o caminho padrão de limpeza no destrutor do contexto. Essa verificação foi feita no código da tag. [ResumeCommand.cpp:80–87](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Commands/ResumeCommand.cpp#L80-L87) · [CheckpointManager.cpp:41–55](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/CheckpointManager.cpp#L41-L55) · [ExecutionContext.cpp:23–44](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/ExecutionContext.cpp#L23-L44)

## Inventário complementar da superfície COM

Medição sem filtro com os dois IDLs da tag v1.29.380, fixados por hash. Os numeradores exigem vínculo explícito, tipo e enum compatíveis com o IDL.

| Vínculos | Antes | Depois |
|---|---:|---:|
| Eventos | 0/4 | 4/4 |
| Propriedades de saída | 0/246 | 246/246 |
| Assinaturas de sobrecarga | 0/6 | 6/6 |

As três listas de faltantes estão vazias. Os incrementos por classe constam na fila. Os testes verificaram inscrição e cancelamento com fontes falsas, metadados gerados e rotas de sobrecarga. A hipótese C2 e os oito casos de independência do núcleo foram preservados.

Clean e restore concluídos. Builds Debug e Release com zero avisos e zero erros. Em Debug, a checagem de identidade sinalizou Windows.Foundation.DateTime como identificador de app. O teste de arquitetura passou após reconhecer seis tipos WinRT exatos nos descritores gerados. Os demais projetos Debug e a suíte Release passaram, totalizando 556 testes aprovados por configuração. As categorias dependentes do ambiente ficaram fora do gate.

### Prova da ativação elevada em App Installer 1.29.380

| Ativação de leitura | HRESULT de CreatePackageManager | Connect / busca | Saída | Travou |
| --- | --- | --- | --- | --- |
| Padrão, token normal | `0x00000000` | `Ok / Ok, matches=1` | `0` | Não |
| `CLSCTX_ALL`, elevado | `0x80040154` | Classe não registrada em CreatePackageManager | `1` | Não |
| `LOCAL_SERVER \| ALLOW_LOWER_TRUST_REGISTRATION`, elevado | `0x00000000` | `Ok / Ok, matches=1` | `0` | Não |
| Ativação manual `winrtact`, elevado | `0x00000000` | `Ok / Ok, matches=1` | `0` | Não |

A Store inicia o worker console autocontido via Elevator quando o coordenador autoriza a elevação. O worker injeta a ativação manual no adaptador COM. O executável da Store mantém sua ativação in-process. Uma falha de infraestrutura com início comprovadamente negativo permite fallback registrado para CLI. A CLI reavalia sua política de privilégio e herda a decisão elevada quando seu requisito é desconhecido. Se o worker encerrar sem resposta, o início fica indeterminado e a mutação não é reenviada.

`ALLOW_LOWER_TRUST_REGISTRATION` permite que um processo privilegiado aceite registros COM de um nível de confiança inferior. O flag só foi usado na sonda isolada. A ativação manual upstream procura a família do App Installer e resolve seu caminho de pacote ao iniciar o servidor. A aplicação não consegue atestar de forma independente a família ou o caminho do processo que respondeu pela interface COM. [ComUtils.cs:48](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/Microsoft.Management.Deployment.Projection/Utils/ComUtils.cs#L48) · [WinGetServerManualActivation_Client.cpp:61](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/WinGetServer/WinGetServerManualActivation_Client.cpp#L61)

## Limite de observabilidade na seleção em escopo máquina

Em WinGet v1.29.380, no caso de 1Password em escopo máquina, a COM retornou tipo `Msi`, tipo aninhado `Unknown`, arquitetura `X64` e escopo `System`. Restringindo o tipo explicitamente a `Msix`, a COM também encontrou uma variante, com escopo `Unknown`. A CLI retornou tipo atribuído `msix`, URL de um `.msixbundle` e SHA-256 `732ade3a8b2db27d8ea339c7f9fc46de37da54de84b1625ed09452153ab67d53`. A captura confirmou os tipos e a presença das duas variantes. A projeção pública `PackageInstallerInfo` não expõe a URL nem o hash da variante retornada. A razão exata do desempate e a identidade binária da seleção COM seguem sem prova.

O comparador de escopo é um caminho para investigar o desempate. A projeção COM atribui `RequestedInstallerScope` e `AllowUnknownScope`. A CLI compõe suas opções pela execução corrente. A evidência reunida sustenta o registro de observabilidade, sem introduzir uma causa adicional no denominador do catálogo. [PackageVersionInfo.cpp](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/Microsoft.Management.Deployment/PackageVersionInfo.cpp#L32) · [WorkflowBase.cpp](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Workflows/WorkflowBase.cpp#L660) · [ManifestComparator.cpp](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCommonCore/Manifest/ManifestComparator.cpp#L448)

## Remoção e escopo instalado

A desinstalação usa `CatalogPackage.InstalledVersion.GetMetadata(InstalledScope)`. `User` executa no contexto normal, `System` exige elevação, e metadado ausente mantém a decisão desconhecida e segue a política da Store para o Elevator. O tipo MSI/WiX instalado identifica separadamente o motivo de elevação de máquina. Uma proibição encontrada no manifesto correlacionado com a versão instalada impede o roteamento elevado. O contrato público retorna string vazia quando o metadado falta e normaliza `Machine` para `System`. [PackageVersionInfo.cpp:71](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/Microsoft.Management.Deployment/PackageVersionInfo.cpp#L71-L90)

Na COM, o filtro de ProductCode isolado selecionou a versão de máquina solicitada. A inclusão do filtro de ID do catálogo na mesma consulta projetou a versão instalada mais recente. A CLI em leitura isolou a versão solicitada com o ProductCode como consulta exata. A correção proposta para a seleção explícita é pesquisar pelo ProductCode isolado, conferir separadamente ID, versão e identidade instalada e interromper antes de enviar a operação em caso de divergência. O WinGet usa `CatalogPackage.InstalledVersion` quando monta a desinstalação. `UninstallOptions.PackageVersionId` não seleciona o alvo. [PackageManager.cpp:899](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/Microsoft.Management.Deployment/PackageManager.cpp#L899-L911) · [PackageManager.idl:1195](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/Microsoft.Management.Deployment/PackageManager.idl#L1195)

Para uma instalação portable sem escopo declarado, a proposta é oferecer a opção sem elevação quando a requisição puder fixar explicitamente o escopo usuário e não houver exigência de máquina ou de elevação. Sem escopo explícito, WinGet usa a exigência das configurações ou a preferência, cujo padrão é usuário. A operação de atualização usa o escopo instalado. [PortableFlow.cpp:121](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Workflows/PortableFlow.cpp#L121-L152) · [UserSettings.h:203](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCommonCore/Public/winget/UserSettings.h#L203)

## Plano de validação da inicialização InProc

Serializar entre processos somente o bootstrap do shim InProc com mutex nomeado, compartilhado pelos hosts do mesmo diretório de diagnóstico, com espera limitada. O `Lazy` da Store impede inicializações duplicadas no próprio processo e deve usar o mutex no bootstrap. O Worker com ativação manual fica fora desse mecanismo. Permitir no máximo uma nova tentativa para `0x8007045A` com `OperationStarted.No`. Para `Yes` e `Unknown`, encerrar sem repetir.

O aceite usa o mesmo estresse real em duas rodadas de 24 processos com partida sincronizada e diretório de diagnóstico compartilhado. A linha de base observada foi 29/48 falhas em paralelo e 0/24 em série. A meta da mitigação é 0/48. A injeção de falhas verifica somente o limite de tentativas e a regra de `OperationStarted`.

### Resultado da remoção e da inicialização

A recusa histórica foi produzida pelo roteiro que enviou a requisição diretamente ao Worker pelo Elevator. A Store não participou e não houve leitura de `InstalledScope` para decidir a rota. O Worker elevado recebeu um pacote cujo escopo instalado o próprio motor identificou como usuário. O caminho da Store consulta o catálogo composto antes de decidir. A política conservadora de elevação agora vale para o escopo desconhecido e deixa de produzir `PrivilegeRequirementConflict` quando a leitura comprova a rota normal.

No WinGet v1.29.380, `GetUninstallInfo` retorna `0x8A15007D` antes de `ExecuteUninstaller` e de `RecordUninstall`. Para um resultado autêntico do Worker principalmente quando a consulta inicial devolveu escopo vazio, propõe-se reavaliar e reenviar uma única vez em rota normal, preservando a identidade do alvo. O reenvio deve exigir prova de fase anterior ao início e a mesma versão do motor à qual se aplica a classificação. A proposta não foi implementada. [UninstallFlow.cpp:159](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Workflows/UninstallFlow.cpp#L159-L172) · [UninstallFlow.cpp:234](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Workflows/UninstallFlow.cpp#L234-L244)

A remoção explícita pesquisa apenas pelo ProductCode e confere o ID correlacionado, a versão com o comparador público e o ProductCode na identidade ARP instalada. Se a consulta não comprovar o alvo, retorna o código sintético `0xA0040001` antes de enviar. A Store mantém o alvo explícito na COM, sem fallback CLI, e relê o ProductCode após a operação.

A ativação InProc ganhou mutex nomeado por diretório de diagnóstico e sessão, espera de até 30 segundos e uma nova tentativa limitada à inicialização que retorna `0x8007045A`. O estresse real da implementação retornou 0/48 em duas rodadas de 24 processos. Os processos usaram a mesma integridade. O tratamento de acesso negado entre integridades distintas foi implementado como contenção com limite de espera e ainda não foi exercitado em estresse real. O Worker de ativação manual não carrega o shim InProc.

### Validação com instalações reais

O catálogo composto da COM expõe uma única propriedade `InstalledVersion` e pode projetar uma versão irmã. A Store agora consulta a cardinalidade com `winget list --id … --exact` antes da remoção sem alvo explícito. Duas entradas para o mesmo ID retornam `0xA0040002` e **Alvo de remoção ambíguo** antes do envio. Inventário inconclusivo também bloqueia a operação. A consulta serve à leitura. A remoção por versão continua pela COM.

O ensaio de remoção explícita usou o adaptador compilado da Store, hospedado em um console de validação. O motor devolveu sucesso. Uma conexão nova ao catálogo composto confirmou a remoção da versão pedida e a presença da versão irmã. A releitura inicial da Store apontou para a irmã através da correlação e exibiu **Estado divergente**. A correção relê o ProductCode no catálogo local da COM, onde as duas identidades foram verificadas separadamente. A mutação não foi repetida. A instalação e a remoção autorizadas do portátil também passaram pelo adaptador da Store, com token normal e zero UAC. O registro de instalação confirmou escopo User.

O ensaio misto iniciou dois processos InProc por rodada, um com token elevado e outro com token normal, usando diretório compartilhado e partida sincronizada. Uma sessão elevada serviu às quatro rodadas. Houve 0/8 falhas de ativação. O ensaio não instrumentou se o ramo de acesso negado ou abandono de mutex foi alcançado.
