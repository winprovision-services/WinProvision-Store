# Núcleo de orquestração de operações de pacote

## Limites desta iteração

Esta iteração trata apenas Search, Show e Install, que são as operações COM hoje declaradas, além das funções do módulo CLI existentes. LAN, Updates, perfis, módulos de provisionamento, Store e substituição da CLI própria ficam fora. O núcleo fica sem dependência de host, módulo concreto, motor, Store, interface ou catálogo concreto.

## Projetos e pastas

```text
src/WinProvision.WinGet.Modular/
  Packages.Contracts/                 # pedidos, resultados, descritores neutros
  Orchestration.Packages/             # decisão pura sobre operações de pacote
    Selection/                        # capacidade + descritores + ordem configurada
    Privilege/                        # avaliação e decisão prévia
    Fallback/                         # única política de fallback
    Execution/                        # fluxo, cancelamento e progresso
    Translation/                      # categoria -> ação e chave neutra
  Modules/WinGet.Cli/                 # especialista em winget.exe
  Modules/WinGet.Com/                 # especialista na API COM
  Adapters/WinGet.Cli.Process/        # inicia processo, sem elevar
  Adapters/WinGet.Com/                # ativação e projeção COM
  Adapters.Elevation/                 # futuro: implementa porta do host de worker
  Adapters.PackageScope/              # futuro: implementa política com catálogo
  Hosts/Worker/                       # futuro: composição isolada/elevada
  tests/WinProvision.Orchestration.Packages.Tests/
```

`Orchestration.Packages` referencia apenas `Packages.Contracts` e `Kernel`. Seus ports são definidos dentro do projeto de orquestração; os adapters futuros referenciam o contrato do port e as APIs externas que implementam. Os módulos referenciam somente Packages.Contracts/Kernel e não citam núcleo, elevação, fallback ou outro motor. O composition root fornece a lista de módulos, uma ordem de prioridade e as implementações dos ports.

## Portas propostas

| Porta neutra | Chamador | Implementação separada |
|---|---|---|
| `IPackageDescriptorReader` | lê registros (`id` opaco) e descritores da capacidade antes de selecionar | composition root do host; devolve metadados, sem escolher |
| `IPackageScopePolicy` | quando o requisito é `Unknown` ou `DependsOnRequest`, consulta a política de escopo para aquela requisição | futuro adapter do catálogo; sem declaração, a composição deve responder sem elevação |
| `IPackageElevationPort` + `IPackageModuleInvoker` | solicita contexto privilegiado e invoca a chave opaca no processo adequado | futuro adapter/host Worker; a porta não contém nome de motor nem tipo do elevator |

O projeto legado `WinProvision.Elevation` já declara `IElevatedRunner.RunAsync(ElevatedCommand, progress, token)`, com statuses `Success`, `Failed`, `UacCancelled`, `InvalidCredentials`, `HelperError`, `Cancelled` e `Rejected`. O runner processa um comando/executável e argumentos; ele não oferece hoje uma operação abstrata para executar um `IPackageModule` em worker. Por isso a porta acima é implementável, mas o adapter real precisa ser composto junto ao futuro Worker; não adaptei o runner legado nem introduzi referência dele no núcleo.

## O que as fontes dizem sobre privilégio e escopo

| Fonte | Declaração documentada | Consequência neutra |
|---|---|---|
| WinGet manifest | `Installer.ElevationRequirement` pode declarar `elevationRequired`, `elevationProhibited` ou `elevatesSelf`; ausência é desconhecida | a avaliação dinâmica usa declaração do instalador quando o motor a expõe; `elevatesSelf` não significa que o host precise iniciar elevado |
| COM IDL | `PackageInstallerInfo` expõe `Scope` e, desde contract v6, `ElevationRequirement`; enum inclui Unknown, Required, Prohibited e ElevatesSelf | COM pode avaliar dinamicamente o instalador selecionado antes de iniciar Install |
| COM IDL `InstallOptions` | `PackageInstallScope` aceita Any, User ou System; requisito incompatível pode resultar em `NoApplicableInstallers` | escopo seleciona instalador aplicável; por si só, não prova exigência de elevação |
| CLI `winget install` | `--scope` escolhe escopo user/machine; comportamento varia conforme instalador; certos manifestos/instaladores exigem UAC | CLI sem prévia estruturada confiável informa `Unknown`; não inferimos privilégio do nome do comando |
| WinGet Configuration v3 | `securityContext: elevated` é exigido para manifesto `elevationRequired`, instalador de serviço ou escopo machine-wide; HKLM exige e HKCU não | confirma que a exigência pode depender do manifesto e do recurso, não apenas da operação |
| Catálogo local `package-screen-catalog.json` | declara ações/títulos de interface como “Instalar como administrador”; não contém regra geral de escopo por pacote | texto de UI não é fonte de política. Não é lido pelo núcleo |
| `operations-panel.json` | `scope` significa escopo visual de item/cabeçalho do painel | não é escopo de instalação nem elevação |
| catálogo WinGet V2 (`CatalogInstaller`) | contém `scope`, `elevationRequirement` e estado resolvido de elevação | é fonte candidata ao port de política, mas seu carregador atual está em Core legado |

Fontes oficiais: [manifest schema](https://learn.microsoft.com/windows/package-manager/package/manifest), [COM API e IDL](https://github.com/microsoft/winget-cli/blob/master/src/Microsoft.Management.Deployment/PackageManager.idl), [install](https://learn.microsoft.com/windows/package-manager/winget/install), [WinGet Configuration v3](https://learn.microsoft.com/en-us/windows/package-manager/configuration/create-v3), [considerações de administrador](https://learn.microsoft.com/en-us/windows/package-manager/winget/). O contrato COM e os métodos disponíveis são limitados pela versão de Windows Package Manager instalada.

## Tabelas de decisão

### Seleção antes de executar

1. Filtrar registros cuja capacidade corresponda e cujo descritor contenha a operação.
2. Filtrar descritores que não aceitam a ação ou as opções da requisição.
3. Ordenar pelos IDs opacos presentes na lista de prioridade configurada na composition root.
4. Tentar cada registro no máximo uma vez; sem suporte, não há chamada ao módulo.
5. Não há nome de motor no núcleo. Trocar a prioridade é configuração da composição.

### Privilégio antes de iniciar

| Requisito informado | Decisão |
|---|---|
| `RequiresElevation` | solicitar execução privilegiada antes de chamar a operação |
| `DoesNotRequireElevation` | executar normalmente |
| `MustNotBeElevated` | recusa explícita com categoria própria `PrivilegeContextProhibited` |
| `DependsOnRequest` | pedir avaliação dinâmica ao módulo; se continuar desconhecido, consultar `IPackageScopePolicy` |
| `Unknown` | consultar `IPackageScopePolicy`; sem declaração, executar sem elevação |

Decisão aprovada: só pode haver nova solicitação privilegiada quando o resultado informa `OperationStarted == No`. `Yes` ou `Unknown` não inicia nova tentativa. A elevação não é fallback; permanece decisão do núcleo/host.

### Fallback

| Resultado do módulo | Leitura | Alteração do sistema |
|---|---:|---:|
| `EngineFailure` | permite próximo descritor compatível | permite somente se `OperationStarted == No` |
| falha/resultado da operação | não | não |
| `OperationStarted == Unknown` | a política não dá prova para repetir | sem fallback |
| categoria de privilégio insuficiente | fluxo de elevação único; não é fallback | fluxo de elevação único; não é fallback |
| desconhecido sem falha de infraestrutura | não | não |

O fallback existe em um único `PackageFallbackPolicy`. Nenhum módulo chama ou conhece outro. A cada módulo alternativo a avaliação de privilégio é refeita. Sem um segundo registro compatível, o resultado de infraestrutura é devolvido. O código permite a nova solicitação elevada apenas quando `OperationStarted == No`.

## Tradução de resultado

`PackageResultTranslator` cobre as categorias nomeadas e retorna uma ação neutra (`PackageDecision`) e chave estável (`MessageKey`). O núcleo não contém texto localizado. Os testes percorrem todo o enum; C# também exige ramo para valores de enum não nomeados e o ramo de segurança falha fechado. Os dados brutos do motor (domínio, código, símbolo/HRESULT) são preservados em `PackageOperationResult`.

## Estado da implementação (2026-11-20)

Contratos de privilégio/efeito/início, portas do núcleo, seleção, avaliação de escopo, elevação, fallback, tradução, cancelamento/progresso e testes sintéticos estão implementados no projeto `Orchestration.Packages`. O protocolo serializável do pedido, progresso, resposta e cancelamento, mais o descritor neutro de instalador, ficam em `Packages.Contracts` e usam source generation. O adapter de execução privilegiada e o host executor permanecem por implementar. O adapter COM classifica `0x80073D54` como falha do motor; o teste reproduz `OperationStarted.No`. A ativação COM in-process exige que os assets nativos `win-x64` sejam copiados; o diagnóstico e a proposta estrutural estão no relatório.

## Concorrência

A documentação consultada da COM diz que cancelamento antes do estado Installing pode impedir a instalação; depois que a instalação começou, cancelar a chamada assíncrona não para a instalação nem faz rollback. Não há garantia geral documentada de serialização entre chamadas independentes. Decisão aprovada: o núcleo serializa globalmente as operações com efeito `ChangesState` por padrão; a política pode ser configurada pela composition root. O mutex fica no núcleo e não é por pacote.

## Decisões aprovadas

- Nova solicitação privilegiada somente quando `OperationStarted == No`.
- Serialização global padrão para operações `ChangesState`, configurável pela composição.
- Recusa explícita com categoria própria quando o contexto atual viola `MustNotBeElevated`.
- Portas reais usam `PackageExecutionRequest`, `PackageExecutionProgress`, `PackageExecutionResponse` e `PackageExecutionCancellation`; a política recebe `PackageInstallerDescriptor` neutro.

O formato usa `PackageJsonContext` com geração de metadados, sem serialização reflexiva. O teste de contrato faz round-trip de cada mensagem e do descritor. O adapter do Elevator e o Worker não fazem parte desta etapa.

## Windows Sandbox

Não se habilita o recurso automaticamente. A configuração `.wsb` é XML. Para um teste futuro, copiar somente os binários para uma pasta de entrada mapeada com `ReadOnly=true` e mapear uma pasta de resultado separada com escrita. Nunca mapear o repositório nem o perfil do usuário. A Microsoft documenta `Networking`, `MappedFolders`, `ReadOnly`, `LogonCommand` e o usuário padrão `WDAGUtilityAccount`; confirmar o usuário efetivo como administrador dentro da sessão antes de classificar os testes.

Fontes: [formato .wsb](https://learn.microsoft.com/en-us/windows/security/application-security/application-isolation/windows-sandbox/windows-sandbox-configure-using-wsb-file), [instalação e pré-requisitos](https://learn.microsoft.com/en-us/windows/security/application-security/application-isolation/windows-sandbox/windows-sandbox-install), [amostras](https://learn.microsoft.com/en-us/windows/security/application-security/application-isolation/windows-sandbox/windows-sandbox-sample-configuration). Nesta máquina a consulta de feature requer elevação; não foi habilitado nem iniciado Sandbox.

## Decisões de fechamento

- **D1** — A página oficial marca 1.29.380 como Latest. Tag `v1.29.380`, revisão `000f6b55151cb0f1afd2933bb54c62a4724b9ca8`, publicada em 21/09/2026 às 18:45:34 UTC, sem pré-lançamento. `winget --version` retornou `v1.29.380`. O snapshot existente já declara essa revisão. [Release oficial](https://github.com/microsoft/winget-cli/releases/tag/v1.29.380)
- **D2** — Versão e canal são parâmetros. A configuração de usuário para pré-lançamento fica fora desta rodada.
- **D3** — Funções, ações e opções declaram a versão de introdução com fonte oficial. A porta de versão informa o motor efetivo. Opção posterior à versão efetiva retorna categoria própria.
- **D4** — A avaliação dinâmica tem precedência sobre o requisito estático e a política de catálogo. Proibição tem categoria própria. Autoelevação inicia sem elevar o host. Conflitos registram chave de mensagem. Escopo pedido não prova privilégio. Sem requisito conhecido, uma nova solicitação elevada só é permitida após privilégio insuficiente com início comprovadamente negativo. Quando D6 permite passar ao próximo motor, ele herda a elevação anterior se seu requisito ainda for desconhecido. A primeira rota elevada WinGet é COM quando o registro selecionado é COM.
- **D5** — Cada classificação de início por código CLI cita arquivo e símbolo da revisão fixada. Validação, política, escopo e catálogo precedem o instalador. Falhas após lançar o instalador indicam início. Casos sem prova ficam desconhecidos.
- **D6** — Só o núcleo permite fallback por falha de infraestrutura da COM. Resultados da operação são finais. Mutação exige início comprovadamente negativo para fallback e é serializada por padrão. Cada motor tem uma tentativa, com a solicitação elevada excepcional de D4.
