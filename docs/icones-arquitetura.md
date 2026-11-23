# Proposta de arquitetura modular de ícones

**Estado:** proposta para revisão do proprietário. Não implementada. A migração preserva a aparência funcional atual e não cria seletor de biblioteca nem equivalências entre funções.

## Direção proposta

Separar a descrição semântica (função, tamanho e papel de cor) da forma do desenho. Um módulo compartilhado converte SVG para um modelo neutro validado durante build e testes. O runtime não inclui nem executa o parser SVG: os SVGs não são publicados; ele consome o modelo/tipos gerados a partir da validação e cria uma instância WinUI nova por `PathIcon` através de uma única fábrica.

O processo de build valida e gera os artefatos em uma etapa coordenada. A implementação continua compatível com Windows App SDK 1.8 / Windows 10 mínimo já declarado; qualquer troca de API de runtime deve passar por builds e execução em Debug, Release/AOT e Windows 10/11 antes da adoção.

## Decisões e pontos para aprovação

| Tema | Proposta | Deixa de existir |
| --- | --- | --- |
| Conversão SVG e fronteira de runtime | Um módulo compartilhado e sem WinUI converte SVG → modelo neutro (viewBox, fill rule, paths normalizados). Gerador, validador e testes usam esse parser comum. O runtime usa o modelo/tipos gerados, sem SVG nem parser no pacote. | Parser duplicado em `scripts/Sync-Icons.ps1` e conversão independente no runtime; cópia de SVGs no pacote. |
| Gerador (decisão pendente do proprietário) | **(a) PowerShell 7 fino:** orquestra a biblioteca C#; exige `pwsh` disponível no build; diagnósticos precisos dependem da biblioteca devolver arquivo/linha e o script preservá-los; baixa exposição a XamlCompiler/AOT se só gerar arquivos; arquivos gerados podem ser commitados conforme v4. **(b) Biblioteca C# neutra + console:** conversor, modelo e validação em biblioteca compartilhada; console gera arquivos no repositório. Não exige `pwsh` no build; diagnósticos arquivo/linha são naturais se o parser preservar spans; sem integração de parser com XamlCompiler ou runtime AOT, reduz riscos dessas etapas; atende diretamente ao requisito v4 de arquivos gerados versionados. **(c) Roslyn incremental source generator:** evita `pwsh` e pode emitir diagnósticos com localização; SVGs externos exigem configuração como AdditionalFiles; acopla a geração ao host/analyzers do compilador e aumenta risco de compatibilidade com XamlCompiler/AOT; geração em memória não atende, por si, ao requisito v4 de arquivos gerados no repositório. | (a) dependência de PowerShell no build; (b) etapas de parsing duplicadas; (c) acoplamento do processamento dos assets ao compilador e artefatos sem revisão/commit. **Recomendação técnica: (b)**, alinhada à inclinação informada pelo proprietário. A decisão final é do proprietário. |
| Artefato de dados | Gerar um único modelo de dados de desenho. Manter identificadores/chaves semânticas em uma tabela de símbolos separada, sem embutir uma segunda cópia dos paths. | `AppIcons.g.cs` e `Geometries.fluent.g.cs` duplicando responsabilidade/dados do desenho. |
| Geometry WinUI | Manter `XamlBindingHelper.ConvertValue` como mecanismo e usá-lo em uma fábrica única. O teste de cobertura total instancia cada uma das 56 chaves em cada papel de cor e tamanho definido no schema (56 × 8 × 3 = 1.344 combinações por configuração), pela fábrica em harness sem navegação de páginas, em Debug e Release/AOT; também verifica Geometry distinta por criação. Só se esse teste falhar em AOT deve-se experimentar `PathGeometry` construído em código. O gate Release/AOT atual não passou no Histórico por binding reflexivo. Windows 10 está **NÃO VERIFICADO** (não havia máquina/VM disponível); Windows 11 foi exercitado. | Cache de instâncias `Geometry`, parsing runtime de SVG e caminhos alternativos de construção antes de evidência do teste AOT. |
| Provedor de biblioteca | Interface estável de provedor com `Fluent` como única implementação. A interface permite adicionar outra biblioteca no futuro, mas nesta entrega não há seletor de biblioteca nem troca durante a execução. Reiniciar o app seria pré-condição de uma futura troca. | Dependência do runtime de detalhes específicos do JSON/gerador Fluent e qualquer seletor fora do escopo. |
| Schema de ícones | `icons.json` é fonte única dos valores de tamanho e papéis de cor; schemas, gerador/validador e runtime usam o mesmo contrato/modelo gerado, sem listas paralelas. `icons.json` e `library.json` podem estar no publish como dados de autoria/auditoria, mas o runtime atual não os lê; a arquitetura não deve depender deles em execução. | Listas paralelas de tamanhos/papéis e leitura runtime desnecessária de JSON de autoria. |
| Validação integrada de referências | Uma única etapa ligada ao build valida schemas e semântica chave → desenho → arquivo, e verifica todos os locais que transportam chaves: XAML, C#, JSON de asset/embutido, catálogo/localização e registries. C# consome constantes semânticas geradas, nunca literais de chave. Diagnósticos identificam arquivo e linha/caminho JSON. Inventário inicial dos JSONs de origem com campos de ícone: `src/WinProvision.Store/Assets/main-shell.json` (`icon`); `elevation-settings.json` (`icon`); `about-content.json` (`icon`); `operations-panel.json` (`iconId`); `Assets/Icons/icons.json` (`icons`); `Assets/Icons/fluent/library.json` (`icons`, `key` → `file`); `src/WinProvision.Core/Models/office-catalog.json`; `package-managers.json`; `package-screen-catalog.json`; `package-screens/collections.json`, `discover.json`, `installed.json`, `office.json`, `updates.json`. Fixtures com campos equivalentes: `tests/WinProvision.Core.Tests/Fixtures/operations-menu-golden.json`, `operations-panel.schema.json`, `operations-states-golden.json`; fixtures do catálogo v2 também têm metadados de mídia `icon`. A busca por campos `icon`/`iconId` não encontrou ocorrências nos JSONs de localização atualmente rastreados; o validador ainda deve percorrer esses arquivos para evitar pontos cegos. Registries como `OperationActionIconRegistry` validam contra as mesmas constantes, sem mapas paralelos não verificados. | Validação limitada a XAML literal; chaves C# em string literal; JSONs e registries fora do grafo do validador; alvos dependentes do diretório de trabalho. |
| Bindings próprios e AOT | Mecanismo único: `x:Bind` com `x:DataType` para todos os dados próprios consumidos em XAML. `[GeneratedBindableCustomProperty]` só é permitido se um `Binding` clássico for inevitável, com justificativa registrada caso a caso. Sem exceção por página. O binding reflexivo em `HistoryFilterOption.Value` deve desaparecer junto com a classe inteira de bindings próprios sem tipo. | `DisplayMemberPath`/`SelectedValuePath` e bindings reflexivos de modelos próprios; exceções por página/tipo e atributos usados só para contornar essas ocorrências. |
| Atribuição de chave | Setter e construtor não lançam durante `InitializeComponent`. Em Debug, chave inválida reporta erro claro por diagnóstico controlado; em Release renderiza vazio. Build valida existência de todas as chaves XAML, C# (constantes geradas), JSONs e registries. | Lançamento síncrono durante construção da árvore XAML e fallbacks opacos por chave. |
| Assets no projeto | Centralizar os itens do catálogo de assets em um único include com metadados de publish por classe: embutido (não copiado), fonte do gerador (excluída do pacote) e asset de runtime (copiado uma única vez). Primeiro remover duplicatas de Content por origem de inclusão e demonstrar uma contagem de item única em bin/publish. | 117 inclusões duplicadas de `Content` indicadas pelo inventário da tarefa e regras de cópia espalhadas. |

### Modelo neutro sugerido

O modelo de desenho contém somente campos necessários à renderização e à validação: `viewBox`, `fillRule` e uma lista ordenada de segmentos/path strings normalizados. O modelo funcional referencia `drawingId`, tamanho e papel de cor. O catálogo de símbolos contém a chave semântica e metadados, mas não repete os dados geométricos.

O contrato deve permitir que duas funções apontem ao mesmo SVG quando isso for realmente escolhido no catálogo. Não há tabela de equivalência, inferência de função, alias automático ou substituição de desenho por proximidade semântica.

O parser SVG pertence apenas ao módulo compartilhado usado por build/geração/validação/testes. O runtime recebe o modelo neutro já compilado/gerado (tipos compartilhados e payload de desenho); não recebe SVGs nem instancia parser. Assim, “código compartilhado” significa tipos e contrato do modelo em runtime, não executar a biblioteca de conversão SVG no app.

## Migração das telas e dos 103 aliases

`AppIconCatalog.cs` contém a tabela pontual `Aliases` com 103 entradas legadas. A migração deve ocorrer junto da atualização dos consumidores para chaves semânticas; cada uso é convertido no próprio consumidor e então o alias sai. Consumidores encontrados por busca em `src/WinProvision.Store`:

- XAML: `MainWindow.xaml`, `PackageScreen.xaml`, `SettingsPage.xaml`, `OperationHistoryPage.xaml`, `AccountSyncPage.xaml`, `OfficePreferencesPage.xaml`, `PackageManagersPage.xaml`, `ProvisioningPage.xaml`, `AppDetailsOverlay.xaml`, `DiscoverShowcase.xaml`, `NoticeBar.xaml`, `OperationsQueuePanel.xaml`, `SettingsNavigationCard.xaml`, `UpdatesDialogs.xaml` e estilos `AppDetails.xaml`, `InstalledPackages.xaml`, `Shell.xaml`, `Updates.xaml`.
- C#: `MainWindow.xaml.cs`, `PackageScreen.xaml.cs`, `PackageScreenRowView.cs`, `DiscoverShowcase.xaml.cs`, `InstallAction.cs`, `OperationActionIconRegistry.cs`, `AboutDialogRenderer.cs` e `AppIconCatalog.cs`.
- Dados e contratos: busca recursiva por usos de `AppIconFactory` e `AppIconCatalog.ResolveKey`; validar os valores dinâmicos de catálogo, operação, módulos, ações e configurações contra as chaves do schema. O app ainda não foi publicado, portanto não há contrato de compatibilidade com valores persistidos.

Quando todas as referências forem semanticamente explícitas e validadas, removem-se `Aliases`, os caminhos de fallback que tratam texto como nome legado, e os testes que só asseguram compatibilidade com os nomes antigos. A camada não pode ser removida antes dessa migração; a lista acima é a lista inicial de arquivos consumidores, não declaração de que todos já foram migrados.

### Política de bindings AOT durante a migração

Migrar de forma uniforme todos os bindings de dados próprios para `x:Bind` tipado com `x:DataType`, incluindo itens de controles, templates e telas. Binding clássico só pode permanecer quando uma limitação concreta impedir `x:Bind`; cada caso deve explicar a necessidade e o uso de `[GeneratedBindableCustomProperty]`, sem exceção baseada em página ou tipo específico. O gate não pode ser aprovado enquanto houver dependência reflexiva de propriedade própria no caminho de inicialização.

## 24 SVGs remanescentes da UniGetUI

Há 24 arquivos em `src/WinProvision.Store/Assets/UniGetUI/Symbols`. A busca recursiva no código, XAML, JSON e csproj por `Assets/UniGetUI`, `Symbols/` e usos de nomes `.svg` não encontrou referências nem montagem de URI/nome para esse diretório. O app trata SVG remoto de catálogo por URI de rede (`SvgImageSource`), e os SVGs `Assets/FigmaTaskbar` têm referências diretas separadas; eles não apontam para esse conjunto UniGetUI.

Proposta: classificá-los como sem consumidor e removê-los somente numa mudança futura aprovada, após validação de uma busca automatizada por referências literais e por combinações de segmento (`UniGetUI`, `Symbols`, nome do arquivo, extensão). Nesta proposta não se apagam arquivos.

## Plano de migração

1. Aprovar linguagem/orquestração, modelo neutro, formato do artefato e mecanismo de Geometry. Provar conversão e atribuição em Debug, Release/AOT e Windows 10/11 antes de remover a implementação atual.
2. Criar módulo compartilhado e fixtures de parser para os comandos presentes nos SVGs da biblioteca. Gerador, validação e testes usam o mesmo conversor; validar deterministicamente entrada, saída e erros.
3. Gerar o novo artefato único em diretório temporário e comparar contagem de chaves/desenhos e geometria com o catálogo atual. A comparação valida identidade de entrada; não estabelece equivalência de funções.
4. Migrar consumidores e chaves, integrar schema + validação semântica como uma etapa do build e provar builds limpos com diretórios de trabalho diferentes.
5. Unificar inclusão dos assets e política de publicação. Confirmar a ausência de chaves/arquivos órfãos, duplicatas no item graph e referências dinâmicas aos SVGs UniGetUI.
6. Só então remover geradores, artefatos, aliases, fontes e testes que perderam função. Manter rastreio explícito de licença e origem da Fluent.

## Critérios de aceite para implementação posterior

- Um único parser SVG compartilhado e uma única representação de dados de desenho gerada.
- Nenhum path duplicado em classes geradas; chaves semânticas independentes dos dados geométricos.
- Cache sem objetos WinUI mutáveis e uma só fábrica produzindo geometria nova.
- Build valida schema, semântica e referências XAML sem depender do CWD; arquivos gerados são determinísticos e ficam sincronizados.
- Nenhuma chave inválida lança durante `InitializeComponent`; comportamento Debug/Release descrito pelo contrato e todas as chaves XAML validadas.
- Assets entram uma vez no item graph; publish copia só os tipos que o runtime lê como arquivo.
- Testes de UIA/smoke cobrem telas e ícones em Debug e Release/AOT; execução Windows 10/11 documentada.
- Sem seletor de biblioteca, tabela de equivalência ou exceções pontuais por ícone/tela/chave.
