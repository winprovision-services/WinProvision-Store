# Migração dos ícones para arquivos Fluent SVG

**Branch:** `icones-padronizacao-wip`  
**Workspace:** `C:\Projetos\WinProvision Store-v2`  
**Fonte fornecida:** `C:\Users\GABRIEL\Downloads\Nova pasta`  
**Estado:** auditoria concluída; servidor Fluent conectado e lacunas de desenhos cobertas por resultados oficiais. Implementação ainda não iniciada.

## Preservação do workspace

Antes desta tarefa já havia alterações locais em `docs/icones-fase0.md`, `docs/xamlmcp.md`, `src/WinProvision.Store/Icons/AppIconCatalog.cs`, além dos novos documentos `docs/downloads-arquitetura.md`, `docs/icones-arquitetura.md` e `docs/modularizacao-winget.md`. Nenhum desses arquivos foi incluído nesta etapa. A alteração local existente em `AppIconCatalog.cs` (cache de texto de geometria e uso de `XamlBindingHelper.ConvertValue`) foi mantida intacta.

## Etapa 0 — auditoria do estado atual

Estado observado em 20/11/2026, branch `icones-padronizacao-wip`:

| Item | Estado | Evidência |
|---|---|---|
| Pasta SVG funcional dentro do projeto | PARCIAL | Existe `Assets/Icons/fluent/_shared` com 56 SVGs da biblioteca anterior. Os SVGs do proprietário ainda não foram copiados. |
| Manifesto runtime chave → caminho, estilo e tamanho | NÃO FEITO | `icons.json` tem chave/tamanho/papel de cor; `fluent/library.json` aponta para a biblioteca antiga. O app não lê nenhum deles em runtime. |
| Componente que carrega SVG do arquivo | NÃO FEITO | `AppIconCatalog` cria `Geometry` a partir de dados gerados; não há carregador `SvgImageSource`. |
| Migração dos pontos de uso | NÃO FEITO | 135 ocorrências diretas em 38 arquivos usam `AppIconElement`, `AppIconFactory` ou `{AppIcon}`; `OperationsQueuePanel.xaml` ainda tem dois `PathIcon.Data` desenhados diretamente. |
| Testes de manifesto/arquivo/SVG | NÃO FEITO | Há teste de resolução de fallback do catálogo, mas nenhum teste de carregamento de SVG ou cobertura do manifesto. |
| `docs/icones-fluent.md` | FEITO | Contém inventário da fonte e pesquisa/protótipo; agora recebe esta auditoria. |
| Licença e aviso | PARCIAL | `Assets/Icons/fluent/LICENSE` existe para a biblioteca anterior; a origem/licença de cada SVG fornecido e os arquivos novos ainda precisam ser registrados. |
| Build Debug | FEITO como evidência de base | Executado antes da migração: 0 erros e 0 avisos. Não valida os novos SVGs. |
| Release/AOT, tema e estado desabilitado no app | NÃO FEITO | Só o protótipo temporário foi publicado/testado; o app não foi migrado. |

### Estado Git e defeito reportado

`git status --short` mostra como WIP anterior `docs/icones-fase0.md`, `docs/xamlmcp.md`, `src/WinProvision.Store/Icons/AppIconCatalog.cs` e três documentos novos sem rastreamento (`downloads-arquitetura.md`, `icones-arquitetura.md`, `modularizacao-winget.md`). Nenhum SVG/manifesto da nova integração estava alterado. `git diff --stat` para `AppIconCatalog.cs` é 22 adições e 4 remoções: cache de texto de path e `XamlBindingHelper.ConvertValue` no lugar de `Geometry.Parse`.

`CS0117` não foi reproduzido no build Debug anterior: `Compilação com êxito; 0 Aviso(s); 0 Erro(s)`. O diff atual de `AppIconCatalog.cs` não contém referência `CS0117`; sua causa não está demonstrada. Não foi aplicado remendo. A classe de risco que a migração elimina é converter dados de path em geometria C# e atribuí-los a `PathIcon`.

`Icons/Generated/AppIcons.g.cs` e `Geometries.fluent.g.cs` contêm paths SVG como literais C#. Também há paths XAML para dois chevrons em `Controls/OperationsQueuePanel.xaml`. A busca não encontrou dados de path em JSON/RESX. As ocorrências encontradas são dados C# gerados e XAML.

O diff de ícones do workspace antes da implementação era o WIP de `AppIconCatalog.cs`; os commits `4ee625e`, `fd899db` e `cb419fe` deste trabalho alteraram somente `docs/icones-fluent.md`. O restante do WIP não foi incluído nesses commits.

## Etapa 1 — servidor MCP Fluent Icons

O servidor indicado foi consultado diretamente em `https://fluenticons.co/mcp` via Streamable HTTP, sem autenticação. `initialize` respondeu HTTP 200 e anunciou `fluent-icons` versão `1.0.0`. `tools/list` expôs exatamente:

| Ferramenta | Uso permitido nesta tarefa |
|---|---|
| `search_icons` | Buscar nomes reais por significado. |
| `recommend_icons` | Recomendar ícones para itens de interface. |
| `get_icon` | Consultar variantes e URLs oficiais de SVG. |
| `get_icon_code` | Disponível, mas não chamado; proibido aproveitar código. |
| `find_similar_icons` | Encontrar alternativas semelhantes. |

O servidor informa o pacote `@fluentui/svg-icons` na versão `1.1.341`. A resposta de `get_icon` confirmou `source.package=@fluentui/svg-icons`, `source.version=1.1.341` e URLs versionadas no CDN jsDelivr. Buscas enviaram somente termos semânticos curtos (como “dismiss close cancel icon”); nenhum código ou nome de projeto foi enviado.

A configuração foi acrescentada a `C:\Users\GABRIEL\.codex\config.toml`:

```toml
[mcp_servers.fluent-icons]
url = "https://fluenticons.co/mcp"
```

`codex mcp list` exibiu `fluent-icons https://fluenticons.co/mcp ... enabled`. O formato URL em `[mcp_servers.<nome>]` está documentado pela OpenAI no [guia de conexão do Docs MCP](https://developers.openai.com/learn/docs-mcp/). O servidor está registrado no perfil global do Codex, fora do repositório.

## Etapa 1 — inventário

### Pasta de origem

| Propriedade | Resultado observado |
|---|---|
| Arquivos | 63 SVGs, todos na raiz da pasta e com nomes únicos; não há subpastas nem arquivo de licença/atribuição na origem |
| Tamanho total | 112.842 bytes |
| XML | Os 63 arquivos abriram como XML e têm elemento raiz `svg` e `viewBox` |
| Dimensões | 1 SVG `16×16`, 6 SVGs `20×20`, 49 SVGs `24×24`; 7 arquivos têm outras dimensões ou não declaram width/height |
| Convenção de nome | Nomes por função em português, com espaços/acentos, e marcas de produto; não seguem o nome de pacote Fluent `ic_fluent_<name>_<size>_<style>.svg` |
| Estilos | Nenhum nome de arquivo declara `regular` ou `filled`. 19 SVGs funcionais incluem identificadores internos `ic_fluent_*_color`; os outros 37 não declaram variante de estilo no nome ou em identificador equivalente |
| Paleta | 19 SVGs funcionais contêm mais de uma cor literal e/ou gradiente; os restantes têm desenho monocromático ou cor herdada. Portanto, a cor não vem do `Foreground` de um controle XAML |

Os 56 arquivos funcionais são: `Adicionar.svg`, `Agendar.svg`, `Agulha.svg`, `Alerta UAC.svg`, `Alerta.svg`, `Aplicativos.svg`, `Baixar na nuvem.svg`, `Banco de Dados.svg`, `Catálogo.svg`, `CD.svg`, `Compartilhar.svg`, `Configurações Apps.svg`, `Configurações UAC.svg`, `Configurações.svg`, `Conta.svg`, `Copiar.svg`, `Documento CSV.svg`, `Documento.svg`, `Download.svg`, `Editar PC.svg`, `Estrela.svg`, `Exportar máquina.svg`, `Falha.svg`, `Filtro.svg`, `Histórico.svg`, `Home.svg`, `Jogos.svg`, `Lixeira.svg`, `Mais.svg`, `Pacote Nuvem.svg`, `Pacote.svg`, `Pasta.svg`, `PC.svg`, `Pesquisa de Pacote.svg`, `Pesquisar.svg`, `Pincel.svg`, `Prancheta.svg`, `Recarregar.svg`, `Salvar na nuvem.svg`, `Saúde.svg`, `Save.svg`, `Seta abaixo.svg`, `Seta acima.svg`, `Seta direita.svg`, `Seta esquerda.svg`, `Sincronização.svg`, `Sino.svg`, `Sucesso.svg`, `Terminal.svg`, `UAC.svg`, `Vassoura.svg`, `Visualização card.svg`, `Visualização detalhada.svg`, `Visualização em lista.svg`, `Wallpaper.svg` e `Wifi.svg`.

Os outros sete arquivos são arte de marca/produto: `Access.svg`, `Chocolatey.svg`, `Excel.svg`, `OneNote.svg`, `Outlook.svg`, `WinGet.svg` e `Word.svg`. Eles não são substitutos de ícones funcionais. Seus nomes e conteúdos indicam marcas, e `Word.svg` contém o título `Microsoft Word 2025 logo - Brandlogos.net`; a origem/licença individual dos sete ainda precisa ser confirmada. A licença MIT dos Fluent System Icons não deve ser aplicada a esses logotipos sem prova de origem.

Anomalias e compatibilidade observadas:

- `Access.svg` e `Excel.svg` declaram dimensões com sufixo `px`; são marcas/logotipos, não parte do conjunto funcional.
- `Chocolatey.svg`, `OneNote.svg`, `WinGet.svg` e `Word.svg` não declaram `width` e `height`; dependem do `viewBox` e do tamanho do consumidor.
- `Outlook.svg` usa `filter`, `feFlood`, `feGaussianBlur`, `feOffset` e `feComposite`; `WinGet.svg` também usa filtros e elemento `<style>`. A lista oficial de Direct2D não inclui esses elementos, e conteúdo SVG não suportado é ignorado. Ambos são marcas, não SVGs funcionais.
- Os SVGs funcionais usam `path`, `defs` e gradientes declarados pela lista de suporte Direct2D; a varredura não encontrou elemento SVG desconhecido no subconjunto funcional.
- A maioria dos arquivos funcionais define uma dimensão fixa de 16, 20 ou 24 unidades e usa `viewBox` com a mesma dimensão. Essa propriedade será preservada como dado de catálogo, não inferida de tamanho arbitrário do arquivo.
- Os 19 arquivos funcionais com múltiplas cores/gradientes são `Agendar.svg`, `Agulha.svg`, `Alerta.svg`, `Aplicativos.svg`, `Catálogo.svg`, `Configurações.svg`, `Conta.svg`, `Documento.svg`, `Estrela.svg`, `Falha.svg`, `Histórico.svg`, `Home.svg`, `Pincel.svg`, `Saúde.svg`, `Sincronização.svg`, `Sino.svg`, `Sucesso.svg`, `Visualização detalhada.svg` e `Visualização em lista.svg`. A lista inclui `none`/referências `url(#...)` e valores de parada de gradiente; esses desenhos precisam ser normalizados para o papel de cor do ícone sem levar path data para código.

### Sistema atual, geração e consumidores

- `Assets/Icons/icons.json`: 56 chaves semânticas, tamanho e papel de cor.
- `Assets/Icons/fluent/library.json`: 56 associações chave → SVG; o catálogo atual aponta para arquivos `24_regular`.
- `Assets/Icons/fluent/`: 56 SVGs da biblioteca atualmente ativa e `LICENSE`; o versionamento e a origem estão no JSON da biblioteca.
- `scripts/Sync-Icons.ps1`: valida a associação e o perfil SVG, extrai `path/@d` e gera dados C#.
- `Icons/Generated/AppIcons.g.cs` e `Geometries.fluent.g.cs`: dois arquivos gerados que contêm path data; há duplicação do desenho gerado.
- `Icons/AppIconCatalog.cs`: tabela local de 103 aliases, resolução de chaves, cache de texto de geometria, criação/atribuição de `Geometry` a `PathIcon` e escolha de estilo/brush.
- `AppIconElement` é um `PathIcon` customizado; `{AppIcon Key=...}` é uma `MarkupExtension`. XAML e consumidores C# também usam `AppIconFactory.Create`.
- A busca encontrou 135 usos diretos de `AppIconElement`, `{AppIcon ...}`, `AppIconFactory.Create` ou construção do elemento em 38 arquivos. A lista exata de correspondências `arquivo:linha` está no apêndice desta etapa.
- Arquivos de definição, geração e runtime são substituíveis como uma unidade; ao final não deve restar consumidor de `AppIconGeometryData`, `AppIconPath` ou de outro renderizador do catálogo antigo.

#### Causa raiz dos defeitos observados

O relatório anterior registrou `0x80070057` em `PathIcon.Data` para `action.settings`; a conversão de dados via `XamlBindingHelper.ConvertValue` passou depois. A causa interna não foi demonstrada. Essa família de falhas vem do desenho atual, que converte path SVG em texto de geometria gerado em C# e o atribui a `PathIcon`; a solução por SVG elimina essa conversão e o cache de `Geometry`, em vez de alterar a expressão para uma chave específica.

O `CS0117` citado no pedido não aparece no diff atual nem foi reproduzido no build Debug executado nesta auditoria. Assim, não há evidência para atribuir sua causa a uma chave, classe ou arquivo gerado. Build literal, sem restore:

```text
dotnet build src/WinProvision.Store/WinProvision.Store.csproj -c Debug -p:Platform=x64 --no-restore --verbosity minimal
Ícones validados: 56 funções, 56 desenhos, arquivos gerados atualizados.
Compilação com êxito.
    0 Aviso(s)
    0 Erro(s)
Tempo Decorrido 00:00:46.42
```

Essa saída confirma apenas o estado atual; não declara corrigido um erro que não foi reproduzido. O sistema atual ainda compila path data para C# e não carrega os SVGs fornecidos.

### Licença

O repositório oficial `microsoft/fluentui-system-icons` identifica a licença como MIT. O texto MIT exige que o aviso de copyright e o texto da licença acompanhem cópias substanciais do software. O arquivo de origem fornecido não traz licença; a implementação deverá copiar o `LICENSE` oficial e manter a notificação junto aos SVGs que forem confirmados como Fluent. Os sete logotipos permanecem fora dessa licença até confirmar suas fontes.

Fontes consultadas:

- [Fluent System Icons — repositório oficial](https://github.com/microsoft/fluentui-system-icons)
- [LICENSE no repositório oficial](https://github.com/microsoft/fluentui-system-icons/blob/main/LICENSE)
- [Pacote oficial de SVGs](https://github.com/microsoft/fluentui-system-icons/tree/main/packages/svg-icons)

### Empacotamento e conteúdo

`WinProvision.Store.csproj` configura `WindowsPackageType=None`, `SelfContained=true`, `WindowsAppSDKSelfContained=true`, `RuntimeIdentifier=win-x64` por padrão e `PublishAot=true` em Release. `Assets\**\*` é incluído como `Content` e copiado para build e publish; atualmente há uma remoção explícita de `Assets\Icons\fluent\**\*.svg`, pois os desenhos são compilados em C#. Uma pasta distinta de SVGs de origem será publicada como conteúdo se essa regra permanecer; a migração deverá ajustar a inclusão para garantir caminho relativo e conferir o resultado no publish AOT.

O caminho de publish encontrado no checkout contém arquivos SVG antigos, mas não contém `WinProvision.Store.exe` no diretório pesquisado, então não é uma base válida para comparar o tamanho de um publish executável. A medida observada para todo o diretório é 292.615.247 bytes, incluindo subpastas geradas recursivamente; ela não será tratada como tamanho final de publish funcional. Antes/depois será medido em saídas limpas e comparáveis na etapa 5.

## Etapa 2 — pesquisa documental e protótipo

### O que a documentação garante

- `SvgImageSource` aceita URI ou stream, carrega assincronamente, e expõe `Opened`/`OpenFailed`. A documentação permite URI local, mas não detalha de modo inequívoco o cenário unpackaged com uma raiz arbitrária de arquivo. O teste abaixo confirma essa forma no ambiente observado.
- `ImageIcon.Foreground` não recolore o bitmap. A lista documentada de formatos de imagem é raster e não garante explicitamente `SvgImageSource` como fonte. A atribuição funcionou nos testes em 2.7.0, mas é uma dependência observada, não uma garantia documental.
- `SvgImageSource` não oferece uma propriedade de paleta/brush para reescrever cores internas do SVG. Há duas opções gerais: preservar a arte original ou transformar o XML do arquivo carregado e passá-lo como stream. A segunda foi prototipada sem copiar paths para código.
- A documentação de SVG Direct2D cobre paths e gradientes encontrados nos 56 arquivos funcionais; os sete logos ficam fora do conjunto funcional. Filtros não suportados de logos não são critério de migração de ícones.

### Protótipo descartável

Foi criado fora do repositório em `%TEMP%\SvgIconPrototype`, com Windows App SDK 2.7.0, WinUI 3, unpackaged, self-contained, `win-x64` e publicação AOT. Não houve alteração no app nesta etapa.

| Teste | Resultado observado |
|---|---|
| Caminho local | `new SvgImageSource(new Uri(path))`, com URI `file:///.../Assets/Icons/Agendar.svg`, abriu e renderizou no app unpackaged; evento `Opened` foi observado. |
| `Image` e `ImageIcon` | Ambos renderizaram `SvgImageSource` no Windows App SDK 2.7.0. A documentação de `ImageIcon` não garante SVG; `Image` + `SvgImageSource` fica como opção com suporte explícito mais claro. |
| Cor original | O SVG multicolorido carregado por URI manteve suas cores. Definir `ImageIcon.Foreground=Red` não alterou o desenho. |
| Recolorir | Transformar genericamente atributos `fill`/`stroke` não-none do XML lido do arquivo e entregar o resultado via `SetSourceAsync(InMemoryRandomAccessStream)` produziu cor sólida no protótipo. Nenhum `path/@d` foi extraído. Essa transformação destrói a paleta multicolorida original, por isso deve depender do papel de cor do manifesto, não de identidade do arquivo. |
| Estado desabilitado | O ícone ficou com a mesma cor quando o controle pai foi desabilitado. A camada genérica precisa projetar o estado/brush efetivo do controle consumidor para o carregador; estilos de estado do controle não alcançam automaticamente as cores dentro do SVG. |
| AOT | A publicação AOT exibiu os SVGs por URI local e via stream recolorido. Os arquivos estavam presentes na pasta publicada. |
| Recursos XAML publicados | Duas primeiras publicações fecharam ao abrir com `0xc000027b`, porque o protótipo não copiava `.pri` e `.xbf` ao publish. Ao copiar esses recursos com um target equivalente ao já existente no Store, a publicação AOT abriu. Causa específica comprovada do protótipo; não é defeito demonstrado no app. |
| Carga em escala | Em processo AOT, 56 SVGs distintos foram transformados/carregados, com 200 `ImageIcon`s compartilhando as 56 fontes. Resultado observado: `elapsedMs=3501`, aumento de memória privada de `93117232` bytes, aumento de heap gerenciado de `3493848` bytes, `svgOpened=56`, `svgFailed=0`. A medição de memória inclui o processo WinUI e seus objetos nativos; não isola o custo SVG. É uma amostra, não uma garantia de desempenho em todos os equipamentos. |

### Decisão proposta para implementação

Usar um componente especialista único que lê o manifesto com `System.Text.Json` source generation, resolve uma raiz única sob `AppContext.BaseDirectory` e lê o arquivo SVG pelo caminho relativo. O componente transforma o XML genericamente segundo o papel de cor e estado recebido, usa `SvgImageSource.SetSourceAsync` e mantém cache por caminho relativo + cor efetiva. Cada arquivo continua como conteúdo; nenhum dado de path vai para C#, XAML ou recursos compilados. A raiz fica encapsulada em um único resolvedor, preparado para que futuramente a configuração selecione outra raiz e reinicie o app.

`Image` + `SvgImageSource` é a alternativa de menor risco documental; para manter compatibilidade com todos os atuais pontos que esperam `IconElement`, o protótipo usou `ImageIcon` e confirmou o cenário em 2.7.0. A decisão final entre trocar os consumidores para `Image` ou manter `ImageIcon` deve considerar essa diferença entre teste positivo e documentação não explícita. Não usar `Foreground` como mecanismo de tintura.

Alternativas rejeitadas: embutir paths/gerar geometria (contraria o requisito de arquivo), gerar raster (perde escalabilidade e aumenta variantes), ou deixar cada consumidor transformar SVG (duplica política e impede consistência). Risco de AOT: XML e `SvgImageSource` foram exercitados em publicação AOT; serialização do manifesto ainda precisa ser implementada/testada via source generation no app. Não há necessidade de reflexão na proposta.

- [SvgImageSource — Windows App SDK](https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.media.imaging.svgimagesource)
- [ImageIcon — Windows App SDK](https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.controls.imageicon)
- [SVG suportado pelo Direct2D](https://learn.microsoft.com/en-us/windows/win32/direct2d/svg-support)
- [Image.Source e URIs de conteúdo local](https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.controls.image.source)
- [Release channels do Windows App SDK: estável 2.7.0](https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/release-channels)

## Etapas 3–5 — pendentes

Nenhuma cópia de SVG, alteração de código/XAML/JSON/csproj, migração, teste de tema, publicação ou remoção do sistema atual foi feita nesta etapa de inventário. Próximos passos: protótipo documental/experimental, estrutura de conteúdo e manifesto, migração dos usos confirmados, remoção dos dados C# de paths e validação Debug/Release/AOT, tema, desabilitado e captura do app.

## Gate de correspondência antes da migração

A quantidade de arquivos (56) igual à quantidade de chaves (56) não prova equivalência semântica. O conjunto fornecido nomeia desenhos como `Adicionar`, `Agendar`, `Aplicativos`, `Baixar na nuvem`, `Banco de Dados`, `Compartilhar`, `Documento CSV`, `Exportar máquina`, `Pesquisa de Pacote`, `Salvar na nuvem`, `UAC`, `Vassoura`, `Wallpaper` e `Wifi`; o catálogo atual também exige funções distintas como dispensar, pausar, selecionar tudo, ignorar, neutro, reproduzir, etiquetar, proibir, repetir, pesquisar documento e tipo “outro”. Não há correspondência semântica inequívoca para as seguintes chaves, sem reinterpretar o desenho ou usar substituto:

| Chave atual | Correspondência no material fornecido | Decisão necessária |
|---|---|---|
| `action.dismiss` | Nenhuma ação de fechar/dispensar identificada | Fornecer o SVG correspondente ou autorizar retirar/substituir o uso funcional. |
| `action.link` | `Compartilhar.svg` não é semanticamente equivalente a link | Informar se existe um SVG de link ou se a função deve ser retirada. |
| `action.pause` | Nenhum desenho de pausa identificado | Fornecer o SVG correspondente ou autorizar retirar/substituir o uso. |
| `action.select-all` | Nenhum desenho de seleção total identificado | Fornecer o SVG correspondente ou autorizar retirar/substituir o uso. |
| `action.ignore` | Nenhum desenho de ignorar/ocultar identificado | Fornecer o SVG correspondente ou autorizar retirar/substituir o uso. |
| `status.neutral` | Nenhum estado neutro/círculo identificado | Fornecer o SVG correspondente ou autorizar retirar/substituir o uso. |
| `status.play` | Nenhum desenho de reprodução identificado | Fornecer o SVG correspondente ou autorizar retirar/substituir o uso. |
| `action.tag` | Nenhum desenho de etiqueta/tag identificado | Fornecer o SVG correspondente ou autorizar retirar/substituir o uso. |
| `status.prohibited` | `Alerta UAC.svg` não foi comprovado como símbolo de proibição | Confirmar equivalência visual/documental ou fornecer o SVG correspondente. |
| `action.repeat` | `Recarregar.svg` é atualização, não repetição de ação | Fornecer o SVG correspondente ou autorizar retirar/substituir o uso. |
| `action.document-search` | `Pesquisa de Pacote.svg` limita a busca a pacote, não documento | Fornecer o SVG correspondente ou autorizar retirar/substituir o uso. |
| `action.other` | `Wifi.svg` não foi comprovado como representação de “outro” | Fornecer o SVG correspondente ou autorizar retirar/substituir o uso. |
| `action.import` | Não há desenho de importação identificado; `Exportar máquina.svg` é exportação | Fornecer o SVG correspondente ou autorizar retirar/substituir o uso. |

Também há SVGs fornecidos sem consumidor atual claramente correspondente, incluindo desenhos de CD, jogos, wallpaper, Wi-Fi, compartilhamento, CSV, agulha, estrela e saúde. Eles podem ficar declarados como não usados no manifesto, mas a lista definitiva depende de aprovação da tabela de correspondência. Não foi criado o manifesto runtime, copiado nenhum SVG nem removido nenhum dado antigo: fazê-lo antes de resolver as chaves acima exigiria omitir chaves, escolher substitutos ou produzir erros deliberados nos pontos de uso, contra o contrato solicitado.

**Pergunta ao proprietário:** para cada chave da tabela, você fornecerá um SVG correspondente, autorizará remover a função/uso que requer a chave, ou autorizará formalmente um mapeamento sem equivalência literal? A migração integral aguarda essa decisão.

## Não verificado / decisão do proprietário

- A documentação não garante explicitamente `ImageIcon` com `SvgImageSource`, embora o protótipo 2.7.0/AOT tenha funcionado; confirmar se a migração aceita o risco ou converte os pontos de uso a `Image`.
- O contrato uniforme para estado desabilitado ainda depende da integração com todos os consumidores e precisa ser verificado no app real.
- O teste em mais de um tema foi prototipado de forma limitada; faltam testes sistemáticos no app em tema claro, escuro e estados dos controles.
- A fonte individual/licença dos sete logotipos listados acima não foi verificada.
- Não foi possível medir um publish executável de base no diretório atual; a etapa 5 precisa gerar uma saída de base reproduzível antes da migração.
- A correspondência semântica entre as 56 chaves atuais e os 56 SVGs ainda não foi aprovada item a item; ver o gate acima. A migração não foi iniciada.

## Apêndice A — ocorrências de ícones no XAML e C#

Extraído por busca literal no código Store para usos diretos do elemento/markup extension/factory. Essa lista é o inventário inicial de pontos estáticos; valores dinâmicos vindos de JSON/catálogo e aliases estão listados separadamente na tabela de consumidores acima e serão rastreados durante a validação das chaves.

```text
src/WinProvision.Store\Views\AboutDialogRenderer.cs:100:            Content = AppIconFactory.Create("action.dismiss"),
src/WinProvision.Store\Views\AboutDialogRenderer.cs:198:            row.Children.Add(AppIconFactory.Create(iconKey));
src/WinProvision.Store\MainWindow.xaml.cs:319:    private static IconElement CreateNavigationIcon(string iconKey) => AppIconFactory.Create(iconKey);
src/WinProvision.Store\MainWindow.xaml.cs:364:                    infoRow.Children.Add(AppIconFactory.Create(PackageScreenCatalog.Default.ResolveIcon(definition.Icon)));
src/WinProvision.Store\MainWindow.xaml.cs:386:                    if (!string.IsNullOrWhiteSpace(iconKey)) row.Children.Add(AppIconFactory.Create(iconKey));
src/WinProvision.Store\MainWindow.xaml:11:     <icons:AppIconElement Grid.Column="1" Margin="12,12,6,0" VerticalAlignment="Top" Key="{Binding IconKey}" />
src/WinProvision.Store\MainWindow.xaml:18:      <icons:AppIconElement Key="action.dismiss" />
src/WinProvision.Store\MainWindow.xaml:47:       <icons:AppIconElement Key="action.search" />
src/WinProvision.Store\Views\AccountSyncPage.xaml:19:          <icons:AppIconElement Key="action.person" />
src/WinProvision.Store\Views\AccountSyncPage.xaml:37:                  <icons:AppIconElement HorizontalAlignment="Center" VerticalAlignment="Center" Key="action.person" />
src/WinProvision.Store\Views\AccountSyncPage.xaml:49:                      <icons:AppIconElement Margin="0,0,8,0" Key="action.link" />
src/WinProvision.Store\Views\AccountSyncPage.xaml:61:                        <icons:AppIconElement Key="action.clipboard" />
src/WinProvision.Store\Views\AccountSyncPage.xaml:68:                      <icons:AppIconElement Margin="0,0,8,0" Key="action.dismiss" />
src/WinProvision.Store\Views\AccountSyncPage.xaml:84:                      <icons:AppIconElement HorizontalAlignment="Center" VerticalAlignment="Center" Visibility="{Binding (services:AsyncImage.HasContent), ElementName=AvatarImage, Converter={StaticResource BoolToVisibilityConverter}, ConverterParameter=Invert}" Key="action.person" />
src/WinProvision.Store\Views\AccountSyncPage.xaml:94:                      <icons:AppIconElement Margin="0,0,8,0" Key="action.dismiss" />
src/WinProvision.Store\Views\AccountSyncPage.xaml:110:                    <icons:AppIconElement Margin="0,0,8,0" Key="action.sync" />
src/WinProvision.Store\Views\AccountSyncPage.xaml:115:                    <icons:AppIconElement Margin="0,0,8,0" Key="action.history" />
src/WinProvision.Store\Views\AccountSyncPage.xaml:132:                  <icons:AppIconElement HorizontalAlignment="Center" VerticalAlignment="Center" Key="action.cloud" />
src/WinProvision.Store\Views\AccountSyncPage.xaml:142:                    <icons:AppIconElement Margin="0,0,8,0" Key="action.cloud" />
src/WinProvision.Store\Views\OperationHistoryPage.xaml:30:            <icons:AppIconElement Key="action.history" />
src/WinProvision.Store\Views\OperationHistoryPage.xaml:48:                    <Grid VerticalAlignment="Center" ColumnDefinitions="20,*" ColumnSpacing="6"><icons:AppIconElement VerticalAlignment="Center" Key="{x:Bind TypeIconKey, Mode=OneWay}" /><TextBlock Grid.Column="1" Text="{x:Bind TypeLabel, Mode=OneWay}" VerticalAlignment="Center" HorizontalAlignment="Left"/></Grid>
src/WinProvision.Store\Views\OperationHistoryPage.xaml:57:                        <icons:AppIconElement Visibility="{x:Bind HasStatusIconKey, Mode=OneWay, Converter={StaticResource BoolToVisibilityConverter}}" Key="{x:Bind StatusIconKey, Mode=OneWay}" />
src/WinProvision.Store\Views\OperationHistoryPage.xaml:63:                      <Button Style="{StaticResource HistoryFlatIconButtonStyle}" ToolTipService.ToolTip="{x:Bind UndoTooltip, Mode=OneWay}" AutomationProperties.Name="Desfazer operação" IsEnabled="{x:Bind CanUndo, Mode=OneWay}" Tag="{x:Bind Record, Mode=OneWay}" Click="Undo_Click"><icons:AppIconElement Key="action.undo" /></Button>
src/WinProvision.Store\Views\OperationHistoryPage.xaml:64:                      <Button Style="{StaticResource HistoryFlatIconButtonStyle}" ToolTipService.ToolTip="{x:Bind RepeatTooltip, Mode=OneWay}" AutomationProperties.Name="Repetir operação" IsEnabled="{x:Bind CanRepeat, Mode=OneWay}" Tag="{x:Bind Record, Mode=OneWay}" Click="Repeat_Click"><icons:AppIconElement Key="action.refresh" /></Button>
src/WinProvision.Store\Views\OperationHistoryPage.xaml:65:                      <Button Style="{StaticResource HistoryFlatIconButtonStyle}" ToolTipService.ToolTip="Ver saída completa" AutomationProperties.Name="Ver saída" IsEnabled="{x:Bind HasOutput, Mode=OneWay}" Tag="{x:Bind Record, Mode=OneWay}" Click="ViewOutput_Click"><icons:AppIconElement Key="action.document-search" /></Button>
src/WinProvision.Store\Views\OperationHistoryPage.xaml:66:                      <Button Style="{StaticResource HistoryFlatIconButtonStyle}" ToolTipService.ToolTip="Remover do histórico" AutomationProperties.Name="Remover do histórico" Tag="{x:Bind Record, Mode=OneWay}" Click="Remove_Click"><icons:AppIconElement Key="action.dismiss" /></Button>
src/WinProvision.Store\Views\OperationHistoryPage.xaml:73:              <icons:AppIconElement HorizontalAlignment="Center" Key="action.history" />
src/WinProvision.Store\Views\OperationHistoryPage.xaml:79:              <StackPanel Orientation="Horizontal" Spacing="8"><icons:AppIconElement Key="action.delete" /><TextBlock Text="Limpar histórico" VerticalAlignment="Center"/></StackPanel>
src/WinProvision.Store\Views\OperationHistoryPage.xaml:91:          <StackPanel Orientation="Horizontal" Spacing="8"><icons:AppIconElement Key="action.document-search" /><TextBlock Text="Registro" VerticalAlignment="Center"/></StackPanel>
src/WinProvision.Store\Views\OfficePreferencesPage.xaml:33:                <icons:AppIconElement Key="action.settings" />
src/WinProvision.Store\Views\SettingsPage.xaml:23:        <icons:AppIconElement Key="action.chevron-left" />
src/WinProvision.Store\Views\SettingsPage.xaml:40:                <icons:AppIconElement VerticalAlignment="Center" Key="action.settings" />
src/WinProvision.Store\Views\SettingsPage.xaml:45:                <icons:AppIconElement Grid.Column="3" VerticalAlignment="Center" Key="action.chevron-right" />
src/WinProvision.Store\Views\SettingsPage.xaml:52:                <icons:AppIconElement VerticalAlignment="Center" Key="action.paint" />
src/WinProvision.Store\Views\SettingsPage.xaml:57:                <icons:AppIconElement Grid.Column="3" VerticalAlignment="Center" Key="action.chevron-right" />
src/WinProvision.Store\Views\SettingsPage.xaml:63:                <icons:AppIconElement VerticalAlignment="Center" Key="action.alert" />
src/WinProvision.Store\Views\SettingsPage.xaml:68:                <icons:AppIconElement Grid.Column="3" VerticalAlignment="Center" Key="action.chevron-right" />
src/WinProvision.Store\Views\SettingsPage.xaml:75:                <icons:AppIconElement VerticalAlignment="Center" Key="action.shield" />
src/WinProvision.Store\Views\SettingsPage.xaml:80:                <icons:AppIconElement Grid.Column="3" VerticalAlignment="Center" Key="action.chevron-right" />
src/WinProvision.Store\Views\SettingsPage.xaml:87:                <icons:AppIconElement VerticalAlignment="Center" Key="action.refresh" />
src/WinProvision.Store\Views\SettingsPage.xaml:92:                <icons:AppIconElement Grid.Column="3" VerticalAlignment="Center" Key="action.chevron-right" />
src/WinProvision.Store\Views\SettingsPage.xaml:98:                <icons:AppIconElement VerticalAlignment="Center" Key="action.clock" />
src/WinProvision.Store\Views\SettingsPage.xaml:103:                <icons:AppIconElement Grid.Column="3" VerticalAlignment="Center" Key="action.chevron-right" />
src/WinProvision.Store\Views\SettingsPage.xaml:109:                <icons:AppIconElement VerticalAlignment="Center" Key="action.database" />
src/WinProvision.Store\Views\SettingsPage.xaml:114:                <icons:AppIconElement Grid.Column="3" VerticalAlignment="Center" Key="action.chevron-right" />
src/WinProvision.Store\Views\SettingsPage.xaml:121:                <icons:AppIconElement VerticalAlignment="Center" Key="action.code" />
src/WinProvision.Store\Views\SettingsPage.xaml:126:                <icons:AppIconElement Grid.Column="3" VerticalAlignment="Center" Key="action.chevron-right" />
src/WinProvision.Store\Views\SettingsPage.xaml:143:                      <icons:AppIconElement VerticalAlignment="Center" Key="action.settings" />
src/WinProvision.Store\Views\SettingsPage.xaml:165:                      <icons:AppIconElement VerticalAlignment="Center" AutomationProperties.AccessibilityView="Raw" Visibility="{Binding HasIcon, Converter={StaticResource BoolToVisibilityConverter}}" Key="{Binding Icon}" />
src/WinProvision.Store\Views\SettingsPage.xaml:189:                                <icons:AppIconElement VerticalAlignment="Center" AutomationProperties.AccessibilityView="Raw" Visibility="{Binding HasIcon, Converter={StaticResource BoolToVisibilityConverter}}" Key="{Binding Icon}" />
src/WinProvision.Store\Views\SettingsPage.xaml:347:                <icons:AppIconElement Grid.Column="1" VerticalAlignment="Center" Key="action.save" />
src/WinProvision.Store\Views\SettingsPage.xaml:361:                <icons:AppIconElement Grid.Column="1" VerticalAlignment="Center" Key="action.save" />
src/WinProvision.Store\Views\SettingsPage.xaml:595:                      <icons:AppIconElement VerticalAlignment="Center" AutomationProperties.AccessibilityView="Raw" Key="{Binding Icon}" />
src/WinProvision.Store\Views\SettingsPage.xaml:602:                          <icons:AppIconElement VerticalAlignment="Center" AutomationProperties.AccessibilityView="Raw" Key="{Binding PrimarySetting.Icon}" />
src/WinProvision.Store\Views\SettingsPage.xaml:780:                        <icons:AppIconElement VerticalAlignment="Center" AutomationProperties.AccessibilityView="Raw" Visibility="{Binding HasIcon, Converter={StaticResource BoolToVisibilityConverter}}" Key="{Binding Icon}" />
src/WinProvision.Store\Views\PackageManagersPage.xaml:30:              <icons:AppIconElement Key="action.list" />
src/WinProvision.Store\Views\PackageManagersPage.xaml:32:              <icons:AppIconElement Grid.Column="2" Key="action.chevron-right" />
src/WinProvision.Store\Views\PackageManagersPage.xaml:166:                      <icons:AppIconElement VerticalAlignment="Center" Visibility="{x:Bind HasIconUri, Mode=OneWay, Converter={StaticResource BoolToVisibilityConverter}, ConverterParameter=Invert}" Key="{x:Bind IconKey, Mode=OneWay}" />
src/WinProvision.Store\Views\PackageManagersPage.xaml:195:                      <icons:AppIconElement Key="action.chevron-right" />
src/WinProvision.Store\Views\PackageManagersPage.xaml:236:                  <icons:AppIconElement Key="action.chevron-right" />
src/WinProvision.Store\Views\PackageManagersPage.xaml:260:          <icons:AppIconElement Key="action.chevron-left" />
src/WinProvision.Store\Views\PackageManagersPage.xaml:319:                      <icons:AppIconElement Key="action.clipboard" />
src/WinProvision.Store\Views\PackageManagersPage.xaml:400:                      <icons:AppIconElement Key="action.refresh" />
src/WinProvision.Store\Views\PackageManagersPage.xaml:424:                          <icons:AppIconElement Key="action.delete" />
src/WinProvision.Store\Icons\AppIconCatalog.cs:123:        var icon = new AppIconElement();
src/WinProvision.Store\Views\ProvisioningPage.xaml:31:        <icons:AppIconElement Key="action.settings" />
src/WinProvision.Store\Views\ProvisioningPage.xaml:91:                                <Border Width="44" Height="44" CornerRadius="22" Background="{ThemeResource AccentFillColorDefaultBrush}"><icons:AppIconElement Key="action.add" Foreground="White" HorizontalAlignment="Center" VerticalAlignment="Center" /></Border>
src/WinProvision.Store\Views\ProvisioningPage.xaml:94:                              <Border HorizontalAlignment="Right" VerticalAlignment="Top" Width="26" Height="26" CornerRadius="13" Background="{ThemeResource AccentFillColorDefaultBrush}" Visibility="{Binding IsSelected, Converter={StaticResource BoolToVisibilityConverter}}" Margin="8"><icons:AppIconElement Key="status.success" Foreground="White" HorizontalAlignment="Center" VerticalAlignment="Center" /></Border>
src/WinProvision.Store\Views\ProvisioningPage.xaml:165:                  <Grid Grid.Row="3"><StackPanel Orientation="Horizontal" Spacing="6"><icons:AppIconElement Key="action.person"/><TextBlock Text="Usuário" VerticalAlignment="Center"/></StackPanel><icons:AppIconElement HorizontalAlignment="Right" Key="action.pause"/></Grid>
src/WinProvision.Store\Views\ProvisioningPage.xaml:169:                <StackPanel Spacing="12"><TextBox PlaceholderText="Pesquisar aplicativos, configurações e documentos"/><TextBlock Text="Principal     Aplicativos     Documentos     Web" FontSize="11"/><TextBlock Text="Principais aplicativos" FontWeight="SemiBold"/><StackPanel Orientation="Horizontal" Spacing="6"><icons:AppIconElement Key="action.cloud"/><TextBlock Text="Microsoft Edge"/></StackPanel><StackPanel Orientation="Horizontal" Spacing="6"><icons:AppIconElement Key="action.folder"/><TextBlock Text="Explorador de Arquivos"/></StackPanel><StackPanel Orientation="Horizontal" Spacing="6"><icons:AppIconElement Key="action.settings"/><TextBlock Text="Configurações"/></StackPanel></StackPanel>
src/WinProvision.Store\Views\ProvisioningPage.xaml:172:                <StackPanel Spacing="12"><TextBlock Text="Configurações rápidas" FontWeight="SemiBold"/><StackPanel Orientation="Horizontal" Spacing="12"><icons:AppIconElement Key="action.cloud"/><icons:AppIconElement Key="action.link"/><icons:AppIconElement Key="action.export"/></StackPanel><TextBlock Text="Wi-Fi       Bluetooth       Avião" FontSize="10"/><StackPanel Orientation="Horizontal" Spacing="6"><icons:AppIconElement Key="action.paint"/><TextBlock Text="Brilho"/></StackPanel><Slider Value="70"/><StackPanel Orientation="Horizontal" Spacing="6"><icons:AppIconElement Key="action.alert"/><TextBlock Text="Volume"/></StackPanel><Slider Value="60"/><StackPanel Orientation="Horizontal" Spacing="6"><icons:AppIconElement Key="status.neutral"/><TextBlock Text="Energia"/><icons:AppIconElement Key="action.settings"/></StackPanel></StackPanel>
src/WinProvision.Store\Views\ProvisioningPage.xaml:178:                <StackPanel Spacing="12"><TextBlock Text="Widgets" FontWeight="SemiBold" FontSize="17"/><StackPanel Orientation="Horizontal" Spacing="6"><icons:AppIconElement Key="action.paint"/><TextBlock Text="23°  Ensolarado"/></StackPanel><TextBlock Text="São Paulo"/><TextBlock Text="──────────────"/><StackPanel Orientation="Horizontal" Spacing="6"><icons:AppIconElement Key="action.clock"/><TextBlock Text="Agenda"/></StackPanel><TextBlock Text="Nenhum evento para hoje"/><TextBlock Text="──────────────"/><TextBlock Text="Notícias e interesses"/></StackPanel>
src/WinProvision.Store\Views\ProvisioningPage.xaml:186:                    <Button x:Name="PreviewSearchIcon" Command="{Binding PreviewSearchCommand}" Width="40" Height="40" Padding="0" Background="Transparent" BorderThickness="0" AutomationProperties.Name="Abrir Pesquisa"><icons:AppIconElement x:Name="PreviewSearchIconKey" Key="action.search"/></Button>
src/WinProvision.Store\Views\ProvisioningPage.xaml:187:                    <Button x:Name="PreviewSearchBox" Command="{Binding PreviewSearchCommand}" Width="218" Height="30" Padding="11,0,2,0" CornerRadius="15" BorderThickness="1" HorizontalContentAlignment="Stretch" Visibility="Collapsed" AutomationProperties.Name="Abrir Pesquisa"><Grid><icons:AppIconElement x:Name="PreviewSearchBoxGlyph" Key="action.search" HorizontalAlignment="Left" VerticalAlignment="Center"/><Image x:Name="PreviewSearchGleam" Width="66" Height="30" HorizontalAlignment="Right" VerticalAlignment="Center" IsHitTestVisible="False"/><TextBlock x:Name="PreviewSearchLabel" Text="Pesquisar" FontSize="13" Margin="25,0,0,0" VerticalAlignment="Center" IsHitTestVisible="False"/></Grid></Button>
src/WinProvision.Store\Views\ProvisioningPage.xaml:198:                    <Button Command="{Binding PreviewQuickSettingsCommand}" Width="80" Height="40" Padding="0" Background="Transparent" BorderThickness="0" AutomationProperties.Name="Abrir Configurações Rápidas"><StackPanel Orientation="Horizontal" Spacing="4"><icons:AppIconElement Key="action.cloud"/><icons:AppIconElement Key="action.alert"/><icons:AppIconElement Key="status.neutral"/></StackPanel></Button>
src/WinProvision.Store\Views\ProvisioningPage.xaml:212:                    <icons:AppIconElement Key="action.cloud" Width="20" Height="20" VerticalAlignment="Center" Foreground="White" />
src/WinProvision.Store\Views\ProvisioningPage.xaml:213:                    <icons:AppIconElement Key="action.alert" Width="20" Height="20" VerticalAlignment="Center" Foreground="White" />
src/WinProvision.Store\Views\ProvisioningPage.xaml:214:                    <icons:AppIconElement Key="status.neutral" Width="20" Height="20" VerticalAlignment="Center" Foreground="White" />
src/WinProvision.Store\Controls\DiscoverShowcase.xaml:21:                        <icons:AppIconElement HorizontalAlignment="Center" VerticalAlignment="Center" Visibility="{Binding (conv:AsyncImage.HasContent), ElementName=DiscoverAppIcon1, Converter={StaticResource BoolToVisibilityConverter}, ConverterParameter=Invert}" Key="action.apps" />
src/WinProvision.Store\Controls\DiscoverShowcase.xaml:85:                                <icons:AppIconElement Opacity="0.2" HorizontalAlignment="Right" VerticalAlignment="Center" Margin="0,0,56,0" Visibility="{Binding (conv:AsyncImage.HasContent), ElementName=HeroBannerImage, Converter={StaticResource BoolToVisibilityConverter}, ConverterParameter=Invert}" IsHitTestVisible="False" Key="action.apps" />
src/WinProvision.Store\Controls\DiscoverShowcase.xaml:95:                                        <icons:AppIconElement Key="action.chevron-left" />
src/WinProvision.Store\Controls\DiscoverShowcase.xaml:107:                                        <icons:AppIconElement Key="action.chevron-right" />
src/WinProvision.Store\Controls\DiscoverShowcase.xaml:110:                                        <icons:AppIconElement x:Name="HeroRotationIcon" Key="action.pause" />
src/WinProvision.Store\Controls\DiscoverShowcase.xaml:143:                                        <icons:AppIconElement x:Name="PopularMoreIcon" Key="action.chevron-right" />
src/WinProvision.Store\Controls\DiscoverShowcase.xaml:166:                                        <icons:AppIconElement x:Name="StoreMoreIcon" Key="action.chevron-right" />
src/WinProvision.Store\Controls\AppDetailsOverlay.xaml:66:                        <icons:AppIconElement Key="action.dismiss" />
src/WinProvision.Store\Controls\AppDetailsOverlay.xaml:111:                                        <icons:AppIconElement HorizontalAlignment="Center" VerticalAlignment="Center" Visibility="{Binding (conv:AsyncImage.HasContent), ElementName=AppIcon, Converter={StaticResource BoolToVisibilityConverter}, ConverterParameter=Invert}" Key="action.box" />
src/WinProvision.Store\Controls\AppDetailsOverlay.xaml:177:                                    <icons:AppIconElement Grid.Column="1" VerticalAlignment="Center" Margin="{StaticResource AppDetailsSpacing12_0}" Key="action.chevron-right" />
src/WinProvision.Store\Controls\AppDetailsOverlay.xaml:286:                                            <icons:AppIconElement Key="action.chevron-down" />
src/WinProvision.Store\Controls\AppDetailsOverlay.xaml:311:                                                <icons:AppIconElement Key="action.delete" />
src/WinProvision.Store\Controls\AppDetailsOverlay.xaml:326:                                            <icons:AppIconElement Key="action.chevron-down" />
src/WinProvision.Store\Controls\AppDetailsOverlay.xaml:358:                                        <icons:AppIconElement Grid.Column="0" Margin="{StaticResource AppDetailsSpacing0_0_12_0}" VerticalAlignment="Center" Key="action.settings" />
src/WinProvision.Store\Controls\AppDetailsOverlay.xaml:375:                                        <Button Grid.Column="3" Padding="0" Background="Transparent" BorderThickness="0" AutomationProperties.Name="Expandir ou recolher opções de instalação" Click="OptionsToggle_Click"><icons:AppIconElement x:Name="OptionsChevronIcon" VerticalAlignment="Center" Key="action.chevron-down" /></Button>
src/WinProvision.Store\Controls\AppDetailsOverlay.xaml:423:                                                            <icons:AppIconElement Key="action.settings" />
src/WinProvision.Store\Controls\AppDetailsOverlay.xaml:460:                                                            <icons:AppIconElement Key="action.folder" />
src/WinProvision.Store\Controls\AppDetailsOverlay.xaml:493:                                                            <icons:AppIconElement Key="action.code" />
src/WinProvision.Store\Controls\AppDetailsOverlay.xaml:515:                                                            <icons:AppIconElement Key="action.code" />
src/WinProvision.Store\Controls\AppDetailsOverlay.xaml:557:                                                            <icons:AppIconElement Key="action.apps" />
src/WinProvision.Store\Controls\AppDetailsOverlay.xaml:660:                                        <icons:AppIconElement Key="action.chevron-left" />
src/WinProvision.Store\Controls\AppDetailsOverlay.xaml:673:                                        <icons:AppIconElement Key="action.chevron-right" />
src/WinProvision.Store\Controls\AppDetailsOverlay.xaml:729:                                            <icons:AppIconElement Key="action.copy" />
src/WinProvision.Store\Controls\AppDetailsOverlay.xaml:865:                <icons:AppIconElement Key="action.dismiss" />
src/WinProvision.Store\Controls\AppDetailsOverlay.xaml:876:                <icons:AppIconElement Key="action.chevron-left" />
src/WinProvision.Store\Controls\AppDetailsOverlay.xaml:887:                <icons:AppIconElement Key="action.chevron-right" />
src/WinProvision.Store\Controls\InstallAction.cs:51:            content.Children.Add(AppIconFactory.Create(_app.IsInstalled ? "status.success" : "action.download"));
src/WinProvision.Store\Controls\DiscoverShowcase.xaml.cs:190:        var item = new MenuFlyoutItem { Text = text, Tag = (app, action), Icon = AppIconFactory.Create(iconKey) };
src/WinProvision.Store\Controls\NoticeBar.xaml:19:      <icons:AppIconElement VerticalAlignment="Top" Key="{Binding IconKey}" />
src/WinProvision.Store\Styles\Updates.xaml:320:                                <icons:AppIconElement HorizontalAlignment="Center" VerticalAlignment="Center" Key="action.chevron-down" />
src/WinProvision.Store\Controls\PackageScreen.xaml.cs:496:            content.Children.Add(AppIconFactory.Create(Catalog.ResolveIcon(option.Icon)));
src/WinProvision.Store\Controls\PackageScreen.xaml.cs:520:            item.Icon = AppIconFactory.Create(Catalog.ResolveIcon(iconKey));
src/WinProvision.Store\Styles\Shell.xaml:14: <Style x:Key="ShellNavigationIconStyle" TargetType="icons:AppIconElement">
src/WinProvision.Store\Styles\Shell.xaml:18: <Style x:Key="ShellTitleActionIconStyle" TargetType="icons:AppIconElement" BasedOn="{StaticResource ShellNavigationIconStyle}"/>
src/WinProvision.Store\Controls\PackageScreen.xaml:43:            <Border x:Name="TitleIconContainer" Style="{StaticResource PageHeaderIconTileStyle}"><icons:AppIconElement x:Name="TitleIcon" Key="" /></Border>
src/WinProvision.Store\Controls\PackageScreen.xaml:54:                        <StackPanel Orientation="Horizontal" Spacing="6"><icons:AppIconElement Key="action.filter" /><TextBlock x:Name="FiltersText" Text="Filtros" /></StackPanel>
src/WinProvision.Store\Controls\PackageScreen.xaml:57:                        <StackPanel Orientation="Horizontal" Spacing="6"><icons:AppIconElement x:Name="PrimaryActionIcon" Key="" /><TextBlock x:Name="PrimaryActionText" /></StackPanel>
src/WinProvision.Store\Controls\PackageScreen.xaml:61:                        <StackPanel Orientation="Horizontal" Spacing="6"><icons:AppIconElement Key="action.refresh" /><TextBlock x:Name="ReloadText" Text="Recarregar" /></StackPanel>
src/WinProvision.Store\Controls\PackageScreen.xaml:64:                        <StackPanel Orientation="Horizontal" Spacing="6"><icons:AppIconElement Key="action.more" /><TextBlock x:Name="MoreText" Text="Mais" /></StackPanel>
src/WinProvision.Store\Controls\PackageScreen.xaml:75:                    <StackPanel Orientation="Horizontal" Spacing="6"><icons:AppIconElement Key="action.refresh" /><TextBlock x:Name="StatusRefreshText" Text="Verificar novamente" /></StackPanel>
src/WinProvision.Store\Controls\PackageScreen.xaml:112:                    <ToggleButton x:Name="ListModeButton" Tag="list" Click="ViewMode_Click" Style="{StaticResource PageViewModeToggleStyle}" AutomationProperties.Name="Visualização em lista"><icons:AppIconElement Key="action.list" /></ToggleButton>
src/WinProvision.Store\Controls\PackageScreen.xaml:113:                    <ToggleButton x:Name="DetailsModeButton" Tag="details" Click="ViewMode_Click" Style="{StaticResource PageViewModeToggleStyle}" AutomationProperties.Name="Visualização detalhada"><icons:AppIconElement Key="action.apps-list" /></ToggleButton>
src/WinProvision.Store\Controls\PackageScreen.xaml:114:                    <ToggleButton x:Name="GridModeButton" Tag="grid" Click="ViewMode_Click" Style="{StaticResource PageViewModeToggleStyle}" AutomationProperties.Name="Visualização em grade"><icons:AppIconElement Key="action.grid" /></ToggleButton>
src/WinProvision.Store\Controls\UpdatesDialogs.xaml:34:                            <icons:AppIconElement Key="action.dismiss" />
src/WinProvision.Store\Controls\UpdatesDialogs.xaml:55:                                                        <icons:AppIconElement Margin="0,0,6,0" Key="action.undo" />
src/WinProvision.Store\Controls\UpdatesDialogs.xaml:69:                                <icons:AppIconElement Margin="0,0,6,0" Key="action.undo" />
src/WinProvision.Store\Controls\OperationsQueuePanel.xaml:50:                                    <icons:AppIconElement x:Name="IconFallback" HorizontalAlignment="Center" VerticalAlignment="Center" Key="action.apps" />
src/WinProvision.Store\Controls\SettingsNavigationCard.xaml:23:      <icons:AppIconElement Grid.Column="1" VerticalAlignment="Center" AutomationProperties.AccessibilityView="Raw" Key="action.chevron-right" />
src/WinProvision.Store\Controls\PackageScreenRowView.cs:244:            glyph = AppIconFactory.Create(key);
src/WinProvision.Store\Controls\PackageScreenRowView.cs:257:        var fallback = AppIconFactory.Create(Catalog.ResolveIcon("packageFallback"));
src/WinProvision.Store\Controls\PackageScreenRowView.cs:310:                    _sourceIcon.Content = AppIconFactory.Create(string.IsNullOrWhiteSpace(row.SourceIconKey) ? "action.apps" : row.SourceIconKey);
src/WinProvision.Store\Controls\PackageScreenRowView.cs:368:            if (!string.IsNullOrWhiteSpace(icon)) item.Icon = AppIconFactory.Create(icon);
src/WinProvision.Store\Styles\InstalledPackages.xaml:75:    <Style x:Key="InstalledSystemIconStyle" TargetType="icons:AppIconElement">
src/WinProvision.Store\Styles\AppDetails.xaml:170:<Style x:Key="AppDetailsIconStyle" TargetType="icons:AppIconElement">
src/WinProvision.Store\Styles\AppDetails.xaml:172:<Style x:Key="AppDetailsSmallIconStyle" TargetType="icons:AppIconElement" BasedOn="{StaticResource AppDetailsIconStyle}">
src/WinProvision.Store\Styles\AppDetails.xaml:174:<Style x:Key="AppDetailsFallbackIconStyle" TargetType="icons:AppIconElement" BasedOn="{StaticResource AppDetailsIconStyle}">
src/WinProvision.Store\Services\OperationActionIconRegistry.cs:32:    public static AppIconElement CreateIcon(string iconId) => AppIconFactory.Create(GetIconKey(iconId)) as AppIconElement
```
