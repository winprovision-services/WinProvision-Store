# Fase 18 — crash de Armazenamento e validação de idiomas

Base da auditoria: `3642271` (`docs(auditoria): registrar Fase 17`). O EXE WIP usado foi compilado desta branch; nenhum ativo de release foi publicado.

## 1. Crash em Configurações

Há duas páginas distintas:

| Tela | Identificação no app | Resultado |
|---|---|---|
| Armazenamento | `CardOperations` / `PanelOperations`, categoria `settings.category.operations` | Era a tela do crash. |
| Operações | `CardExecution`, categoria `settings.category.execution` | Página separada; não é a tela de armazenamento. |

O clique físico em **Armazenamento** abriu normalmente no `v1.0.18`. O bisect encontrou `bdd0a07` como último commit bom e `cb96f19` como primeiro ruim. A falha precede as migrações de texto: entrar em Armazenamento inicia a medição do cache; `CopyProvider.Plural` já acrescenta o argumento `count`, mas `DescribeUsage` e `DescribeMemory` também o passavam explicitamente. A conversão dos argumentos em dicionário gerava uma `ArgumentException` por chave `count` duplicada durante a atualização do texto de uso. Isso explica o crash gerenciado da página, sem atribuir a falha a um recurso XAML ou a uma chave de catálogo.

A correção removeu os dois argumentos duplicados. `SettingsCachePluralTests` verifica a renderização das descrições em pt-BR e en-US e impede que os call sites voltem a fornecer o `count` implícito. O Debug x64 abriu a tela após a correção. No Release AOT WIP atual, Armazenamento e Operações abriram e permaneceram responsivos; não foram acionados controles que limpam cache, liberam memória ou salvam preferências. Não foi feita uma sessão do Visual Studio com depuração de código nativo; a causa foi isolada no caminho gerenciado e coberta por teste.

Os ícones usados pela página foram conferidos no manifesto e nos arquivos gerados. Chaves estáticas: `action.alert`, `action.chevron-left`, `action.chevron-right`, `action.clock`, `action.code`, `action.database`, `action.paint`, `action.refresh`, `action.save`, `action.settings` e `action.shield`. Chaves dinâmicas de configurações: `action.apps`, `action.delete`, `action.refresh` e `action.settings`. Não foi encontrada chave ausente, geometria vazia ou tamanho inválido. A validação do manifesto passou com 58 chaves, 91 SVGs e 101 aliases.

## 2. Idioma de validação

`CopyProvider` lê `WINPROVISION_LANGUAGE` na inicialização. `pt-BR` e `en-US` são aceitos sem diferenciar maiúsculas/minúsculas; valor ausente, vazio ou inválido resulta em `pt-BR`. A configuração não altera a cultura do Windows, não persiste preferência, não adiciona seletor e não muda o seletor da fila de operações. Testes cobrem `pt-BR`, `PT-br`, `en-US`, `EN-us`, ausência, vazio e `fr-FR`; outro teste garante a paridade das chaves dos catálogos.

O override funciona em todas as configurações de build e deve ser tratado/documentado como recurso de validação, não como preferência ou contrato de idioma selecionável pelo usuário. Foi usado para executar o Release AOT em ambos os idiomas.

## 3. Inspeção EN-US e comparação pt-BR

As telas principais, as duas páginas de configurações, Configurações > Geral e Sobre foram percorridas em EN-US e pt-BR. A inspeção combinou a árvore de acessibilidade do Windows UI Automation com capturas das páginas Operações e Armazenamento nos dois idiomas. Nenhum texto de catálogo bruto, plural inadequado ou texto do app ainda em português foi encontrado depois das correções. Os textos que chegam ao limite inferior da janela pertencem a conteúdo rolável; não foi observado texto sobreposto ou truncado dentro dos cartões.

| Tela | Achado em EN-US | Correção/resultado |
|---|---|---|
| Discover | Estado vazio em inglês (“No items found”, “Adjust the search or filters.”). | Nenhum defeito. |
| Updates | Uma atualização do WinRAR; rótulos e estado em inglês. | Nenhum defeito; a atualização não foi acionada. |
| Installed | Estado vazio/carregamento durante a inspeção. | Nenhum defeito de catálogo confirmado; a carga não foi aguardada até a lista terminar. |
| Collections | O nome exibido da coleção padrão permanecia “Coleção padrão”. | Adicionada `collections.default.name`; o nome mostrado agora acompanha o idioma sem sobrescrever o nome persistido. O estado vazio está traduzido. |
| Office | Resumo `0 of 8 apps · Installed` e estados dos produtos em inglês. | Nenhum defeito observado; instalação não foi acionada. |
| Package managers | Rótulos em inglês. Data/hora segue o formato en-US; em pt-BR aparece no formato local correspondente. | Nenhum formato de data estranho observado. Toggles não foram alterados. |
| Configurações > Geral | O título de restauração recorria ao fallback em português. | Adicionada `settings.search.reset.title` (“Restore defaults” / “Restaurar padrões”); a restauração não foi acionada. |
| Configurações > Operações (`CardExecution`) | Títulos, descrições, opções, pasta e aviso de domínio ainda eram exibidos em português. | Adicionadas as chaves `settings.group.*`, `settings.operations.*` e suas equivalentes pt-BR; textos conferidos nos dois idiomas. |
| Configurações > Armazenamento (`CardOperations`) | Ações “Limpar cache” e “Liberar memória” apareciam em inglês. | Adicionadas `settings.cache.images.clear.button`, `settings.cache.images.memory.button` e `settings.cache.installers.clear.button` com entradas nos dois idiomas. Uso, memória e plurais foram conferidos. |
| Sobre | Rótulos e links em inglês. | Nenhum defeito observado. |

O nome “Alternar Navegação” do botão acessível do `NavigationView` e os nomes do menu de sistema vêm dos recursos do WinUI/Windows, que permanece em pt-BR; não são texto de catálogo do app. “Ocupado” apareceu como estado de acessibilidade transitório durante carregamento, não como texto visível do app. A página Acesso administrativo foi percorrida; mostra autorização, restrições e opções externas, sem seção LAN. Conta/backup não consta na navegação principal; Provisionamento tem `ProvisioningMenuVisibility => Collapsed` em `MainWindow.xaml.cs` (há rotas internas, mas não acessíveis pela navegação normal). Não foi encontrado um cartão Desenvolvedor ou uma rota LAN na navegação de Configurações desta build. Essas áreas não foram inspecionadas por uma rota/flag visível.

## 4. Harness e validação

Os itens pedidos continuam ausentes: `tests/WinProvision.Store.Smoke/validation-harness.flag`, `scripts/smoke-test.ps1` e `scripts/updates-smoke-test.ps1`. Nenhum marcador artificial foi criado.

Comando serial executado três vezes: `dotnet test WinProvision.Store.slnx -c Debug -p:Platform=x64 --no-restore -m:1`.

| Rodada | Aprovados | Ignorados | Falhas | Total |
|---|---:|---:|---:|---:|
| 1 | 1.901 | 4 | 1 | 1.906 |
| 2 | 1.901 | 4 | 1 | 1.906 |
| 3 | 1.901 | 4 | 1 | 1.906 |

A única falha em todas as rodadas foi a falha conhecida `WinProvision.Core.Tests.WinGetComArchitectureTests.WinGetComProjectionTypesAreConfinedToProviderExceptStoreAotMetadata`. Nenhuma destas falhou: `ComActivationHasFiniteWaitAndDisablesComOnTimeout`, `UnknownUsesInspectionAndLogsStructuredEvidence`, `HistoryPersistsTheOperationSnapshotForFaithfulReplay`, `ProhibitedElevationLogsRequiredIdentityOnlyWhenElevating` e `StagesOnlyVerifiedBytesAndCleansUp`. O risco de estado compartilhado já identificado permanece: os testes de inspeção/elevação usam o singleton estático `CoreLog`; serializá-los na mesma collection ou injetar logger por teste continua sendo uma correção proposta, não aplicada. Não foi observada falha intermitente nestas rodadas.

Build Debug x64 do projeto Store: 0 avisos, 0 erros e nenhum WMC1510. O build limpo da solução inteira também não teve erros nem WMC1510, mas reportou 65 avisos CA1416 ao compilar o alvo `net10.0` de `WinProvision.Core`; por isso não se afirma que a solução inteira tenha zero avisos. O publish local Release Native AOT (`win-x64`) concluiu com sucesso. O EXE resultante foi aberto em EN-US e pt-BR; a instância WIP Release AOT continua aberta e responsiva.

## 5. Pré-release e commits

Como o crash foi corrigido e as mudanças de idioma não estão no ativo `v1.0.15-icones-padronizacao-wip.1`, vale gerar novos ativos de pré-release depois de confirmação explícita. Nenhum workflow de publicação foi executado e nenhum ativo foi republicado.

- `85c967e fix(settings): prevent cache usage crash`
- `4fa19f0 feat(copy): support language environment override`
- `4d69ac4 fix(copy): localize settings and default collection`

Permanecem não verificados: carregamento completo da lista de Instalados, Conta/backup e Provisionamento por qualquer rota interna, e confirmação de atualização/restauração/limpeza — ações deliberadamente não executadas para preservar o estado do usuário.
