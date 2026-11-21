# Migração dos ícones para arquivos Fluent SVG

**Branch:** `icones-padronizacao-wip`  
**Workspace:** `C:\Projetos\WinProvision Store-v2`  
**Fonte fornecida:** `C:\Users\GABRIEL\Downloads\Nova pasta`  
**Estado:** integração implementada no workspace; Debug, Release e publish AOT concluídos. O EXE AOT abre e registra inicialização sem erro de ícone. A verificação visual foi feita no app publicado anterior à última correção genérica de cor; a última publicação foi aberta e permaneceu ativa, mas a tela não foi recapturada após essa correção.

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

Usar um componente especialista único que lê o manifesto com `System.Text.Json` source generation, resolve uma raiz única sob `AppContext.BaseDirectory` e lê o arquivo SVG pelo caminho relativo. O componente usa `SvgImageSource.SetSourceAsync`; SVGs `regular`/`original` recebem a cor efetiva por transformação XML genérica em memória. SVGs com estilo `color` preservam a paleta própria. A fonte renderizada é cacheada por caminho e cor efetiva quando recolorida. Cada arquivo continua como conteúdo; nenhum dado de path vai para C#, XAML ou recursos compilados. A raiz fica encapsulada em um único resolvedor, preparado para futura troca da pasta ativa após reiniciar o app.

`ImageIcon` mantém os atuais contratos que esperam `IconElement`; o protótipo confirmou a renderização em 2.7.0/AOT. A documentação enumera formatos raster, então esse suporte a SVG permanece dependência testada, sem garantia explícita. `Foreground` não é usado para tintura: o carregador lê a brush efetiva e transforma as propriedades de cor do XML quando o estilo do SVG permite.

Alternativas rejeitadas: embutir paths/gerar geometria (contraria o requisito de arquivo), gerar raster (perde escalabilidade e aumenta variantes), ou deixar cada consumidor transformar SVG (duplica política e impede consistência). Risco de AOT: XML e `SvgImageSource` foram exercitados em publicação AOT; serialização do manifesto ainda precisa ser implementada/testada via source generation no app. Não há necessidade de reflexão na proposta.

- [SvgImageSource — Windows App SDK](https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.media.imaging.svgimagesource)
- [ImageIcon — Windows App SDK](https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.controls.imageicon)
- [SVG suportado pelo Direct2D](https://learn.microsoft.com/en-us/windows/win32/direct2d/svg-support)
- [Image.Source e URIs de conteúdo local](https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.controls.image.source)
- [Release channels do Windows App SDK: estável 2.7.0](https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/release-channels)

## Etapa 2 — conciliação das fontes

Os SVGs funcionais foram copiados byte a byte da pasta fornecida para `Assets/Icons/fluent/owner/`; validação de hash confirmou 56/56 idênticos e 56/56 arquivos parseados como XML. Os sete logos de produto foram excluídos da biblioteca funcional. A pasta do proprietário não informa versão/commit do pacote, então cada origem está marcada como `not provided by supplied folder`.

O MCP forneceu os desenhos sem equivalência adequada na pasta: 22 chaves, todas `regular`, em tamanhos 16 ou 20 conforme o catálogo atual. Os arquivos vieram de `@fluentui/svg-icons` versão `1.1.341`; validação SHA-256 confirmou 22/22. O manifesto de origem [icon-sources.json](../src/WinProvision.Store/Assets/Icons/icon-sources.json) registra chave → caminho, estilo, tamanho, fonte e versão. [source-manifest.json](../src/WinProvision.Store/Assets/Icons/fluent/mcp/source-manifest.json) registra nome Fluent oficial, URL retornada por `get_icon` e SHA-256 por arquivo. As 22 URLs são versionadas no CDN jsDelivr; nenhum código foi solicitado nem baixado.

| Fonte | Quantidade de chaves | Estilos registrados |
|---|---:|---|
| Pasta do proprietário | 34 | 13 `color` identificados por IDs oficiais no SVG; 21 `original` sem variante nomeada. |
| MCP Fluent Icons | 22 | 22 `regular`. |
| SVGs do proprietário declarados não usados | 22 | Não entram no catálogo runtime. |
| Logos excluídos da biblioteca funcional | 7 | Preservados como arte de produto, fora desta migração. |

Em 13 arquivos do proprietário, os IDs internos identificam uma variante oficial `24_color`. O MCP confirmou o mesmo nome Fluent e ofereceu `24_color` e `24_regular` na versão `1.1.341`; a seleção registrada mantém o arquivo do proprietário e seu estilo `color`. Nomes confirmados: `Alert`, `Apps`, `AppsList`, `AppsListDetail`, `ArrowSync`, `CheckmarkCircle`, `Document`, `ErrorCircle`, `History`, `Library`, `PaintBrush`, `Person` e `Settings`. Não há duas fontes para a mesma chave no manifesto. Os arquivos do proprietário sem nome interno foram escolhidos apenas quando o nome do arquivo corresponde diretamente à função atual; os demais ficam no grupo `unused` com origem registrada.

## Etapas 3–5 — resultado atualizado em 20/11/2026

As etapas 3–5 foram implementadas. O histórico desta página acima registra o estado da auditoria anterior à implementação; este resultado atualizado prevalece onde os textos divergirem. O manifesto runtime e `IconKeys.g.cs` são gerados por `scripts/Sync-IconManifest.ps1`; os SVGs são conteúdo copiado para build e publish. O runtime desserializa o manifesto com `System.Text.Json` source generation e resolve todos os caminhos em `IconAssetRoot`. O carregador lê o SVG do arquivo e recolore de forma genérica estilos monocromáticos. Os 56 usos funcionais têm um mapeamento; os 22 SVGs não usados ficam explicitamente declarados.

### Resultado das verificações

Validação do catálogo:

```text
Manifesto gerado: 56 chaves, 78 SVGs (inclui unused), 99 aliases.
Manifesto validado: 56 chaves, 78 SVGs (inclui unused), 99 aliases.
```

Build Debug x64, `dotnet build src/WinProvision.Store/WinProvision.Store.csproj -c Debug -p:Platform=x64 -p:RuntimeIdentifier=win-x64 --no-restore`:

```text
Compilação com êxito.
    0 Aviso(s)
    0 Erro(s)
Tempo Decorrido 00:00:54.38
```

Build Release x64, mesmo comando com `-c Release`:

```text
Compilação com êxito.
    102 Aviso(s)
    0 Erro(s)
Tempo Decorrido 00:00:49.99
```

Os 102 avisos são `WMC1510` de bindings reflexivos/AOT em XAML; não foram suprimidos nem corrigidos nesta tarefa. A build Debug não produziu esses avisos.

Publish executado com `dotnet publish src/WinProvision.Store/WinProvision.Store.csproj -c Release -p:Platform=x64 -p:RuntimeIdentifier=win-x64 -p:PublishAot=true -p:PublishDir=C:\Users\GABRIEL\AppData\Local\Temp\WinProvisionStoreIconsPublishFinal\ --no-restore`. O EXE novo é `C:\Users\GABRIEL\AppData\Local\Temp\WinProvisionStoreIconsPublishFinal\WinProvision.Store.exe`, timestamp `2026-11-20 22:19:51`, 42.165.760 bytes. A pasta tem 674 arquivos e 203.240.366 bytes; `Assets/Icons/icon-manifest.json` e 78 SVGs em `Assets/Icons/fluent` estão presentes. O processo `16164` ficou ativo com janela `WinProvision Store`. O log `app-2026-11-21.jsonl` registra `APP version=1.0.15.0 path=...WinProvision.Store.exe elevator=True` e `APP NOTIFICATIONS registered=true`; não há aviso de carga de ícones para esse processo.

Uma publicação AOT anterior, imediatamente antes do ajuste genérico de cor, tinha 203.241.338 bytes. A atual tem 203.240.366 bytes (diferença de -972 bytes). A antiga pasta de publicação não AOT de 292.615.247 bytes não continha EXE e não serve como comparação válida com AOT.

O app AOT foi inspecionado visualmente em tema escuro e claro, com ícones coloridos visíveis e ação desabilitada visível. Isso ocorreu no publish `WinProvisionStoreIconsPublishFixed`, antes do último ajuste na cor padrão herdada dos SVGs regulares. A publicação final foi iniciada e permaneceu aberta, e seu log não contém falha de ícone; uma captura visual posterior ao último ajuste não foi feita.

### Causas encontradas e corrigidas durante a integração

Na primeira abertura AOT, o log registrou literalmente: `The JSON value could not be converted to System.Collections.Generic.Dictionary\`2[System.String,WinProvision.Store.Icons.RuntimeIcon]. Path: $.icons | LineNumber: 2 | BytePositionInLine: 12.` A causa foi incompatibilidade de formato: o gerador grava `icons` como array, mas o modelo inicial esperava um dicionário. O modelo agora desserializa a lista e cria um índice em memória separado. O publish seguinte abriu e não registrou esse erro.

Uma varredura dos SVGs `regular`/`original` encontrou 22 desenhos cuja cor de preenchimento é implícita pelo padrão SVG. Alterar apenas atributos existentes deixaria esses desenhos na cor preta padrão, independente do papel de cor do tema. A correção estrutural define `fill` herdável na raiz quando ausente e transforma os atributos explícitos existentes, preservando `none` e referências `url(...)`. Não foram incluídas exceções por arquivo ou chave.

O publish inicial com `--no-restore` terminou sem criar EXE porque o restore anterior não incluía `Microsoft.DotNet.ILCompiler` para Release/AOT. Após restore com `Configuration=Release`, `Platform=x64`, `RuntimeIdentifier=win-x64` e `PublishAot=true`, o pacote ILCompiler apareceu em `project.assets.json` e a publicação AOT gerou o executável.

### Testes e varreduras

`dotnet test tests/WinProvision.Core.Tests/WinProvision.Core.Tests.csproj -c Debug -p:Platform=x64 --no-restore` compilou o projeto de testes. Resultado observado: 1.079 aprovados, 2 falharam, 1 ignorado (1.082 total). As falhas são `MsiInstallerElevationReaderTests.DecisionTableUsesRealAuthoredDefaults(...)`, linha 64, nos casos `null/perUser=1` e `null/perUser=bogus`; a falha de ambos foi `Assert.True`. `PackageManagerCatalogTests.EmbeddedManagerSvgAssetsResolveToSvgUris` foi ignorado. Essas falhas não exercitam o sistema de ícones.

`Sync-IconManifest.ps1 -Validate` verifica duplicidade/cobertura entre catálogo e manifesto, alias órfão, caminho fora da raiz, arquivo ausente, XML/SVG sem `viewBox` e SVG sem declaração. A busca por `Geometry.Parse`, `PathIcon`, `FluentIcons.WinUI`, `FluentIcon`, `FontIcon`, `SymbolIcon` e `<PathIcon` em C#/XAML/csproj da Store não encontrou consumidor restante. A busca por chaves `action.*`/`status.*` em C# encontrou apenas constantes geradas e textos de localização `status.disabled`, não uma chave de ícone embutida em lógica. Os valores estáticos XAML são tokens `IconKey` resolvidos contra as constantes geradas.

### Estado e limites ainda não verificados

- A captura de tela da publicação final após a correção de preenchimento herdado não foi feita. A captura anterior demonstrou claro, escuro e estado desabilitado; a final abriu e não registrou erros de ícone.
- Não existe publish AOT executável de base registrado antes da integração; por isso a comparação base→final de tamanho permanece sem verificação. Só a comparação entre as duas saídas AOT acima é válida.
- O teste em Windows 10 não foi feito; validação visual e build foram neste ambiente Windows.
- `ImageIcon` com `SvgImageSource` em stream funcionou no protótipo AOT e no app publicado; a documentação WinUI consultada não dá garantia explícita para essa combinação.
- O log da execução corrigida inicial e a execução final confirmam abertura sem erro do carregador. Não foi executado teste de cobertura automatizada que instancie cada uma das 56 chaves em cada tela.
- A versão/origem individual dos 56 SVGs fornecidos pelo proprietário não foi incluída na pasta fonte. A licença local MIT foi mantida, mas a procedência individual desses arquivos não pode ser provada pelos dados fornecidos.

### Commits desta integração

- Etapa 2, catálogo Fluent SVG e proveniência: `e89309cbddf96362dcac43b70307ab8596b4669d` (`Add Fluent SVG source catalog`).
- As etapas de runtime/migração e este relatório ainda precisam ser gravadas em commits isolados após a verificação do estado Git final.

## Não verificado / decisão do proprietário

- A documentação não garante explicitamente `ImageIcon` com `SvgImageSource`, embora o protótipo 2.7.0/AOT tenha funcionado; confirmar se a migração aceita o risco ou converte os pontos de uso a `Image`.
- O contrato uniforme para estado desabilitado ainda depende da integração com todos os consumidores e precisa ser verificado no app real.
- O teste em mais de um tema foi prototipado de forma limitada; faltam testes sistemáticos no app em tema claro, escuro e estados dos controles.
- A fonte individual/licença dos sete logotipos listados acima não foi verificada.
- Não foi possível medir um publish executável de base no diretório atual; a etapa 5 precisa gerar uma saída de base reproduzível antes da migração.
- Os 34 mapeamentos para arquivos do proprietário ainda precisam de inspeção visual integrada no app. Os 22 mapeamentos MCP usam os nomes retornados pelo servidor e foram obtidos por significado, sem substitutos desenhados à mão.
- Os 22 arquivos do proprietário marcados `unused` precisam continuar declarados no manifesto gerado para que a cobertura de arquivos seja verificável.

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

## Substituição de ícones coloridos — auditoria e verificação (20/11/2026)

Esta seção registra a tarefa de substituir ícones funcionais coloridos por Fluent monocromáticos e **atualiza o estado histórico descrito nas seções anteriores**. Foi feita no workspace principal, na branch `icones-padronizacao-wip`. Nenhum consumidor XAML/C# foi editado para trocar chave; as chaves semânticas foram mantidas. O WIP anterior fora desta tarefa foi preservado e não entrou nos commits desta etapa.

### Inventário integral dos SVGs

A varredura atual encontra 85 SVGs no diretório de ícones: 56 desenhos ativos com chaves lógicas (todos `INTERFACE`), 22 fontes legadas declaradas `unused` sem chave ativa e 7 recursos de marca classificados `MARCA`. O apêndice gerado ao final desta seção lista cada arquivo com chave/status, cores literais, paints fixos, número de gradientes e opacidade fixa. Entre os ativos, os 13 SVGs anteriormente coloridos tinham múltiplas cores/gradientes; os outros 43 ativos já eram monocromáticos/herdados. Dos 43, 21 arquivos de origem do proprietário continham `#212121` explícito e foram normalizados para `currentColor`, sem mudar a geometria. Os 22 itens `unused` não entram no manifesto de runtime; ficam catalogados como fontes não selecionadas e ainda podem conter tintas fixas. Os 7 logos são marca e, portanto, não se submetem à regra de monocromia de ícones de interface.

### Causa e pontos de uso

Os 13 ícones substituídos usavam SVGs de cor fixa e gradientes. O carregador de ícones transforma SVGs de estilo `regular`/`original` para usar `currentColor` e os colore pelo brush semântico do controle. A antiga variante `style=color` tomava o caminho que preservava as tintas internas; assim, o `Foreground` do consumidor não conseguia harmonizar o desenho com o tema. A causa raiz era o conteúdo multicolorido mais a classificação de estilo que bypassava recoloração, não uma cor específica em cada tela.

| Chave semântica | Usos observados | Mudança |
|---|---|---|
| `action.apps` | navegação Descobrir, cabeçalho/placeholder de catálogo e fallback de ícone | Apps regular 20 |
| `action.sync` | navegação Atualizações e ações de sincronização | ArrowSync regular 20 |
| `action.collections` | navegação Coleções | Collections regular 20 |
| `action.apps` | navegação Office | compartilha Apps com Descobrir, sem equivalência adicional |
| `action.list` | botão de modo Lista | List regular 20 |
| `action.apps-list` | botão de modo Lista detalhada | ListBar regular 20 |
| `action.alert` | configurações/notificações e protótipo de configurações rápidas | ServiceBell regular 20 |
| `action.document` | ações e dados de documento | Document regular 20 |
| `action.history` | histórico | History regular 20 |
| `action.paint` | personalização | PaintBrush regular 20 |
| `action.person` | conta/perfil | Person regular 20 |
| `action.settings` | configurações | Settings regular 20 |
| `status.error` | estado de erro | ErrorCircle regular 20 |
| `status.success` | estado de sucesso | CheckmarkCircle regular 20 |

Não houve edição dos pontos de uso. A chave `action.apps` já é consumida em mais de um local semântico (incluindo Office); mantive a associação existente sem criar equivalência nem uma chave especial para a tela.

### Pesquisa MCP, candidatos e procedência

A consulta a `https://fluenticons.co/mcp` respondeu HTTP 200; `initialize` informou `fluent-icons 1.0.0`, instruções com `@fluentui/svg-icons` `1.1.341`. Foram usados `search_icons`, `recommend_icons`, `get_icon` e `find_similar_icons`. `get_icon_code` não foi chamado. Foram baixados somente SVGs crus das URLs retornadas. Todos os escolhidos são estilo `regular`, tamanho 20, pacote `@fluentui/svg-icons` versão `1.1.341`.

| Chave | Escolhido | Alternativas MCP avaliadas | Motivo |
|---|---|---|---|
| `action.alert` | ServiceBell | Alert, AlertBadge, AlertOn | associa-se ao papel de notificações sem a arte colorida anterior |
| `action.apps` | Apps | AppsList, Briefcase | grade de aplicativos; também corresponde ao símbolo Office já compartilhado |
| `action.apps-list` | ListBar | ListBarTree, AppsList | lista detalhada com estrutura, mantendo tamanho 20 |
| `action.collections` | Collections | Library, Stack | semântica direta de coleção |
| `action.document` | Document | DocumentSearch, DocumentAdd | mantém o conceito genérico de documento |
| `action.history` | History | ChatHistory, HistoryDismiss | símbolo direto de histórico |
| `action.list` | List | TextBulletList, AppsList | modo de lista simples; tamanho 20 consistente com `action.apps-list` |
| `action.paint` | PaintBrush | PaintBucket, PaintBrushSparkle | ação de personalização/pincel |
| `action.person` | Person | PersonAccounts, PersonEdit | identidade/perfil genérico |
| `action.settings` | Settings | SettingsCogMultiple, TableSettings | configuração genérica |
| `action.sync` | ArrowSync | ArrowSyncCircle, ArrowSyncCheckmark | atualização/sincronização sem adornos de estado |
| `status.error` | ErrorCircle | ErrorCircleHint, ErrorCircleSettings | status de erro explícito |
| `status.success` | CheckmarkCircle | CheckmarkWarning, CheckmarkUnderlineCircle | estado de sucesso explícito |

O `source-manifest.json` registra nome MCP, versão, URL de origem e SHA-256 de cada SVG. `NOTICE.md` registra MIT e a procedência. A licença MIT foi adicionada/associada somente aos novos arquivos da biblioteca Fluent, não aos logos.

### Categorias no manifesto

`icons.json` declara categoria `INTERFACE` nas 56 chaves semânticas. `icon-sources.json` declara os recursos de marca como `MARCA`: `chocolatey.svg`, `microsoft-office-black.svg`, `microsoft-office-white.svg`, `microsoft-office.svg`, `microsoft-store.svg`, `winget.svg` e `winprovision-store.svg`. A geração inclui categoria nos registros runtime e nos assets. Os sete arquivos foram comparados por hash com `HEAD`; todos permaneceram idênticos. WinGet, Microsoft Store e Chocolatey continuam coloridos como marcas. Pergunta pendente do proprietário: **os logos de WinGet, Microsoft Store e Chocolatey devem permanecer coloridos?**

### Gate de recorrência

`Sync-IconManifest.ps1` lê os SVGs declarados como dado XML, verifica categoria, e falha para uma chave `INTERFACE` se encontrar mais de uma cor, paint fixo, gradiente ou opacidade fixa. Também exige categoria e verifica que cada SVG sob a raiz esteja declarado como ícone, asset ou `unused`. A geração/validação do manifesto continua integrada ao target de build.

Validação real do catálogo:

```text
pwsh -NoProfile -File scripts/Sync-IconManifest.ps1 -Generate
Manifesto gerado: 56 chaves, 85 SVGs (inclui unused), 99 aliases.

pwsh -NoProfile -File scripts/Sync-IconManifest.ps1 -Validate
Manifesto validado: 56 chaves, 85 SVGs (inclui unused), 99 aliases.
```

Testes negativos foram feitos em uma cópia descartável em `%TEMP%`, sem corromper os arquivos do workspace. Cada caso de violação terminou com exit 1 e a mensagem correspondente: paint fixo (`SVG INTERFACE não monocromático ... fixedPaint=#ff0000`), múltiplas cores (`colors=#ff0000,#0000ff`), gradiente (`gradients=1`), opacidade fixa (`fixedOpacity=True`) e categoria ausente (`Categoria ausente: action.alert`). A tabela completa é por amostra sintética, e não modifica os arquivos reais.

### Build, publish e abertura

Comandos executados no workspace após regenerar o manifesto:

```text
dotnet build src/WinProvision.Store/WinProvision.Store.csproj -c Debug -p:Platform=x64 -p:RuntimeIdentifier=win-x64 --no-restore
Compilação com êxito.
    0 Aviso(s)
    0 Erro(s)
Tempo Decorrido 00:01:48.92
EXIT=0

dotnet build src/WinProvision.Store/WinProvision.Store.csproj -c Release -p:Platform=x64 -p:RuntimeIdentifier=win-x64 --no-restore
Compilação com êxito.
    102 Aviso(s)
    0 Erro(s)
Tempo Decorrido 00:00:57.39
EXIT=0

dotnet publish src/WinProvision.Store/WinProvision.Store.csproj -c Release -p:Platform=x64 -p:RuntimeIdentifier=win-x64 -p:PublishAot=true -p:PublishDir=C:\Users\GABRIEL\AppData\Local\Temp\WinProvisionStoreMonochromePublish\ --no-restore
EXIT=0
```

O Release manteve os 102 avisos `WMC1510` de binding AOT vistos na linha-base desta integração; nenhum novo aviso foi atribuído ao catálogo monocromático. O publish novo contém 674 arquivos e 203.282.464 bytes. O publish-base comparável tinha 674 arquivos e 203.240.366 bytes: delta de +42.098 bytes. O EXE AOT novo mede 42.206.720 bytes; o anterior media 42.165.760 bytes. Timestamp do EXE novo: `2026-11-20 23:05:19`.

EXE validado: `C:\Users\GABRIEL\AppData\Local\Temp\WinProvisionStoreMonochromePublish\WinProvision.Store.exe`. A janela ficou aberta com PID 7660 e título `WinProvision Store`. Log do app em `%LOCALAPPDATA%\WinProvisionStore\Logs\app-2026-11-21.jsonl`:

```text
APP version=1.0.15.0 path=C:\Users\GABRIEL\AppData\Local\Temp\WinProvisionStoreMonochromePublish\WinProvision.Store.exe elevator=True
APP NOTIFICATIONS registered=true
```

Não apareceu erro de ícone no log desse processo.

### Conferência visual no app publicado

A interface foi inspecionada no app AOT em execução, sem depender de comparação de screenshots geradas por automação. Tema claro e escuro foram alternados pela página Interface e inicialização. Nos dois temas, Descobrir, Atualizações, Coleções, Office e os dois modos de visualização ficaram monocromáticos, com contraste legível contra o fundo; o item selecionado manteve o indicador/fundo de seleção do tema e o glyph continuou legível. Os logos WinGet, Microsoft Store, Chocolatey e Microsoft 365 permaneceram coloridos.

Limite observado: nenhum item da barra lateral estava desabilitado; a árvore de acessibilidade marcou todos como `selectable`. Portanto o estado desabilitado **da barra lateral não pôde ser verificado**. A tela exibiu botões de ação desabilitados (por exemplo, Instalar sem resultados), mas isso não prova estilo desabilitado de um item de navegação.

### Apêndice — resultado por arquivo

A tabela abaixo foi derivada de todos os SVGs presentes na raiz de ícones e das declarações dos dois JSONs. `cores` são valores de paint literais encontrados, incluindo valores de parada de gradiente; `paint fixo` conta qualquer fill/stroke/color/stop-color/flood-color literal diferente de `currentColor`, `inherit`, `none`, `transparent` ou referência URL. `opacidade fixa` sinaliza valor diferente de 1.

| Chave/status | Categoria | Arquivo | Cores literais | Paint fixo | Gradientes | Opacidade fixa |
|---|---|---|---|---|---:|---|
| `recurso de marca` | MARCA | `chocolatey.svg` | #80B5E3 | #80B5E3 | 0 | False |
| `action.apps` | INTERFACE | `fluent/mcp/apps_20_regular.svg` | — | — | 0 | False |
| `action.import` | INTERFACE | `fluent/mcp/arrow_import_20_regular.svg` | — | — | 0 | False |
| `action.repeat` | INTERFACE | `fluent/mcp/arrow_repeat_all_16_regular.svg` | — | — | 0 | False |
| `action.sync` | INTERFACE | `fluent/mcp/arrow_sync_20_regular.svg` | — | — | 0 | False |
| `status.sync` | INTERFACE | `fluent/mcp/arrow_sync_circle_20_regular.svg` | — | — | 0 | False |
| `action.undo` | INTERFACE | `fluent/mcp/arrow_undo_16_regular.svg` | — | — | 0 | False |
| `status.success` | INTERFACE | `fluent/mcp/checkmark_circle_20_regular.svg` | — | — | 0 | False |
| `status.neutral` | INTERFACE | `fluent/mcp/circle_20_regular.svg` | — | — | 0 | False |
| `action.clock` | INTERFACE | `fluent/mcp/clock_20_regular.svg` | — | — | 0 | False |
| `action.cloud` | INTERFACE | `fluent/mcp/cloud_20_regular.svg` | — | — | 0 | False |
| `action.code` | INTERFACE | `fluent/mcp/code_20_regular.svg` | — | — | 0 | False |
| `action.collections` | INTERFACE | `fluent/mcp/collections_20_regular.svg` | — | — | 0 | False |
| `action.dismiss` | INTERFACE | `fluent/mcp/dismiss_16_regular.svg` | — | — | 0 | False |
| `action.document` | INTERFACE | `fluent/mcp/document_20_regular.svg` | — | — | 0 | False |
| `action.document-search` | INTERFACE | `fluent/mcp/document_search_20_regular.svg` | — | — | 0 | False |
| `status.error` | INTERFACE | `fluent/mcp/error_circle_20_regular.svg` | — | — | 0 | False |
| `action.ignore` | INTERFACE | `fluent/mcp/eye_off_20_regular.svg` | — | — | 0 | False |
| `action.open-folder` | INTERFACE | `fluent/mcp/folder_open_16_regular.svg` | — | — | 0 | False |
| `action.other` | INTERFACE | `fluent/mcp/globe_20_regular.svg` | — | — | 0 | False |
| `action.history` | INTERFACE | `fluent/mcp/history_20_regular.svg` | — | — | 0 | False |
| `action.info` | INTERFACE | `fluent/mcp/info_20_regular.svg` | — | — | 0 | False |
| `action.link` | INTERFACE | `fluent/mcp/link_20_regular.svg` | — | — | 0 | False |
| `action.list` | INTERFACE | `fluent/mcp/list_20_regular.svg` | — | — | 0 | False |
| `action.apps-list` | INTERFACE | `fluent/mcp/list_bar_20_regular.svg` | — | — | 0 | False |
| `action.paint` | INTERFACE | `fluent/mcp/paint_brush_20_regular.svg` | — | — | 0 | False |
| `action.pause` | INTERFACE | `fluent/mcp/pause_20_regular.svg` | — | — | 0 | False |
| `action.person` | INTERFACE | `fluent/mcp/person_20_regular.svg` | — | — | 0 | False |
| `status.play` | INTERFACE | `fluent/mcp/play_20_regular.svg` | — | — | 0 | False |
| `status.prohibited` | INTERFACE | `fluent/mcp/prohibited_20_regular.svg` | — | — | 0 | False |
| `action.select-all` | INTERFACE | `fluent/mcp/select_all_on_20_regular.svg` | — | — | 0 | False |
| `action.alert` | INTERFACE | `fluent/mcp/service_bell_20_regular.svg` | — | — | 0 | False |
| `action.settings` | INTERFACE | `fluent/mcp/settings_20_regular.svg` | — | — | 0 | False |
| `action.shield` | INTERFACE | `fluent/mcp/shield_20_regular.svg` | — | — | 0 | False |
| `action.tag` | INTERFACE | `fluent/mcp/tag_20_regular.svg` | — | — | 0 | False |
| `status.warning` | INTERFACE | `fluent/mcp/warning_20_regular.svg` | — | — | 0 | False |
| `action.add` | INTERFACE | `fluent/owner/Adicionar.svg` | — | — | 0 | False |
| `UNUSED (sem chave ativa)` | fonte não usada | `fluent/owner/Agendar.svg` | #0094f0, #1ec8b0, #2764e7, #4a43cb, #8cd0ff, #b3e0ff, #d1d1ff, #dcf8ff, #fdfdfd, #ff6ce8 | #0094f0, #1ec8b0, #2764e7, #4a43cb, #8cd0ff, #b3e0ff, #d1d1ff, #dcf8ff, #fdfdfd, #ff6ce8 | 6 | True |
| `UNUSED (sem chave ativa)` | fonte não usada | `fluent/owner/Agulha.svg` | #102784, #1384b1, #43e5ca, #7b7bff, #96f, #e362f8 | #102784, #1384b1, #43e5ca, #7b7bff, #96f, #e362f8 | 3 | True |
| `UNUSED (sem chave ativa)` | fonte não usada | `fluent/owner/Alerta UAC.svg` | #212121 | #212121 | 0 | False |
| `UNUSED (sem chave ativa)` | fonte não usada | `fluent/owner/Baixar na nuvem.svg` | #212121 | #212121 | 0 | False |
| `action.database` | INTERFACE | `fluent/owner/Banco de Dados.svg` | — | — | 0 | False |
| `UNUSED (sem chave ativa)` | fonte não usada | `fluent/owner/CD.svg` | #212121 | #212121 | 0 | False |
| `UNUSED (sem chave ativa)` | fonte não usada | `fluent/owner/Compartilhar.svg` | #212121 | #212121 | 0 | False |
| `UNUSED (sem chave ativa)` | fonte não usada | `fluent/owner/Configurações Apps.svg` | #212121 | #212121 | 0 | False |
| `UNUSED (sem chave ativa)` | fonte não usada | `fluent/owner/Configurações UAC.svg` | #212121 | #212121 | 0 | False |
| `action.copy` | INTERFACE | `fluent/owner/Copiar.svg` | — | — | 0 | False |
| `UNUSED (sem chave ativa)` | fonte não usada | `fluent/owner/Documento CSV.svg` | #212121 | #212121 | 0 | False |
| `action.download` | INTERFACE | `fluent/owner/Download.svg` | — | — | 0 | False |
| `UNUSED (sem chave ativa)` | fonte não usada | `fluent/owner/Editar PC.svg` | #212121 | #212121 | 0 | False |
| `UNUSED (sem chave ativa)` | fonte não usada | `fluent/owner/Estrela.svg` | #ff6f47, #ffcd0f | #ff6f47, #ffcd0f | 1 | False |
| `action.export` | INTERFACE | `fluent/owner/Exportar máquina.svg` | — | — | 0 | False |
| `UNUSED (sem chave ativa)` | fonte não usada | `fluent/owner/Falha.svg` | #ca2134, #f83f54, #fdfdfd, #fecbe6 | #ca2134, #f83f54, #fdfdfd, #fecbe6 | 2 | False |
| `action.filter` | INTERFACE | `fluent/owner/Filtro.svg` | — | — | 0 | False |
| `UNUSED (sem chave ativa)` | fonte não usada | `fluent/owner/Home.svg` | #944600, #cd8e02, #eb4824, #ff921f, #ffb357, #ffd394 | #944600, #cd8e02, #eb4824, #ff921f, #ffb357, #ffd394 | 4 | False |
| `UNUSED (sem chave ativa)` | fonte não usada | `fluent/owner/Jogos.svg` | #212121 | #212121 | 0 | False |
| `action.delete` | INTERFACE | `fluent/owner/Lixeira.svg` | — | — | 0 | False |
| `action.more` | INTERFACE | `fluent/owner/Mais.svg` | — | — | 0 | False |
| `UNUSED (sem chave ativa)` | fonte não usada | `fluent/owner/Pacote Nuvem.svg` | #212121 | #212121 | 0 | False |
| `action.box` | INTERFACE | `fluent/owner/Pacote.svg` | — | — | 0 | False |
| `action.folder` | INTERFACE | `fluent/owner/Pasta.svg` | — | — | 0 | False |
| `action.desktop` | INTERFACE | `fluent/owner/PC.svg` | — | — | 0 | False |
| `UNUSED (sem chave ativa)` | fonte não usada | `fluent/owner/Pesquisa de Pacote.svg` | #212121 | #212121 | 0 | False |
| `action.search` | INTERFACE | `fluent/owner/Pesquisar.svg` | — | — | 0 | False |
| `action.clipboard` | INTERFACE | `fluent/owner/Prancheta.svg` | — | — | 0 | False |
| `action.refresh` | INTERFACE | `fluent/owner/Recarregar.svg` | — | — | 0 | False |
| `UNUSED (sem chave ativa)` | fonte não usada | `fluent/owner/Salvar na nuvem.svg` | #212121 | #212121 | 0 | False |
| `UNUSED (sem chave ativa)` | fonte não usada | `fluent/owner/Saúde.svg` | #d7257d, #f97dbd | #d7257d, #f97dbd | 1 | False |
| `action.save` | INTERFACE | `fluent/owner/Save.svg` | — | — | 0 | False |
| `action.chevron-down` | INTERFACE | `fluent/owner/Seta abaixo.svg` | — | — | 0 | False |
| `action.chevron-up` | INTERFACE | `fluent/owner/Seta acima.svg` | — | — | 0 | False |
| `action.chevron-right` | INTERFACE | `fluent/owner/Seta direita.svg` | — | — | 0 | False |
| `action.chevron-left` | INTERFACE | `fluent/owner/Seta esquerda.svg` | — | — | 0 | False |
| `action.terminal` | INTERFACE | `fluent/owner/Terminal.svg` | — | — | 0 | False |
| `UNUSED (sem chave ativa)` | fonte não usada | `fluent/owner/UAC.svg` | #212121 | #212121 | 0 | False |
| `UNUSED (sem chave ativa)` | fonte não usada | `fluent/owner/Vassoura.svg` | #212121 | #212121 | 0 | False |
| `action.grid` | INTERFACE | `fluent/owner/Visualização card.svg` | — | — | 0 | False |
| `UNUSED (sem chave ativa)` | fonte não usada | `fluent/owner/Wallpaper.svg` | #212121 | #212121 | 0 | False |
| `UNUSED (sem chave ativa)` | fonte não usada | `fluent/owner/Wifi.svg` | #212121 | #212121 | 0 | False |
| `recurso de marca` | MARCA | `microsoft-office-black.svg` | #000000 | #000000 | 0 | False |
| `recurso de marca` | MARCA | `microsoft-office-white.svg` | #FFFFFF | #FFFFFF | 0 | False |
| `recurso de marca` | MARCA | `microsoft-office.svg` | #800600, #a4070a, #b85ba2, #b95799, #bc4b81, #c13959, #c72127, #d83b01, #db4401, #e25c01, #ef8400, #f32b44, #ffb900 | #800600, #a4070a, #b85ba2, #b95799, #bc4b81, #c13959, #c72127, #d83b01, #db4401, #e25c01, #ef8400, #f32b44, #ffb900 | 6 | True |
| `recurso de marca` | MARCA | `microsoft-store.svg` | #0088f0, #0094d4, #00a4ef, #0669bc, #11a2f8, #15528e, #18b7ea, #22bcff, #243a5f, #30daff, #7fba00, #f25022, #ffb900 | #0088f0, #0094d4, #00a4ef, #0669bc, #11a2f8, #15528e, #18b7ea, #22bcff, #243a5f, #30daff, #7fba00, #f25022, #ffb900 | 3 | False |
| `recurso de marca` | MARCA | `winget.svg` | #000, #9c640a, #9f680f, #a9731e, #ba8636, #bc822a, #dcb374, #f0f0f0, #f8f8f8, #fefefe | #000, #9c640a, #9f680f, #a9731e, #ba8636, #bc822a, #dcb374, #f0f0f0, #f8f8f8, #fefefe | 4 | True |
| `recurso de marca` | MARCA | `winprovision-store.svg` | #06020D, #0D0817, #140729, #18053B, #280B52, #4311A8, #4A0D9E, #4A178C, #6B12E8, #761CEB, #8F14E8, #9B4DFF, #A838FF, #B114FF, #B94DFF, #D484FF, #E09EFF, #E5B8FF, #E7B5FF, #F2D4FF, #F6E5FF, #F8E8FF, #FFFFFF | #06020D, #0D0817, #140729, #18053B, #280B52, #4311A8, #4A0D9E, #4A178C, #6B12E8, #761CEB, #8F14E8, #9B4DFF, #A838FF, #B114FF, #B94DFF, #D484FF, #E09EFF, #E5B8FF, #E7B5FF, #F2D4FF, #F6E5FF, #F8E8FF, #FFFFFF | 9 | True |

Commit da substituição de assets, catálogo e gate: `80cac104b1210418c5ef220e8b707fcd4e8d08c2`.

## Nitidez dos ícones em 20/11/2026

### Medições da base

Base de código `af4dbd5`, branch `icones-padronizacao-wip`, workspace principal. A Store abriu no monitor de 1920 × 1080 px. A captura inicial foi feita a 96 DPI, com janela de 1226 × 753 px. Os recortes em [antes](icones-hd/antes/) mostram a tela Descobrir no tema escuro, ampliados a 400% por vizinho mais próximo. Também foram capturadas amostras da base a 120 e 144 DPI com o processo aberto.

O [inventário de 56 chaves](icones-hd/antes/catalogo.csv) registra tamanho lógico, SVG, viewBox e tamanho físico calculado até 200%. Os tamanhos de 16 DIP correspondem a 16, 20, 24 e 32 px. Os de 20 DIP correspondem a 20, 25, 30 e 40 px. Há 4 chaves de 16 DIP com grade 16, 11 de 16 DIP com grade 24, 34 de 20 DIP com grade 20 e 7 de 20 DIP com grade 24. O tamanho configurado no catálogo descreve as chaves do carregador comum. Controles nativos do WinUI e imagens de marcas têm caminhos de exibição próprios.

| Fonte em Descobrir | Lógico | Arquivo | Resolução ou grade |
|---|---:|---|---|
| WinGet | 16 DIP | `winget.png` | 684 × 684 px |
| Microsoft Store | 16 DIP | `microsoft-store.svg` | viewBox 512 × 512, sem imagem raster incorporada |
| Chocolatey | 16 DIP | `chocolatey.svg` | viewBox 24 × 24, sem imagem raster incorporada |

### Diagnóstico

| Hipótese | Resultado | Evidência |
|---|---|---|
| H1. Rasterização no tamanho intrínseco | Parcial | O contrato publicado descreve propriedades em pixels lógicos e, por padrão, tamanho decidido pelo layout. A medição mostra que deixar as propriedades vazias muda a cobertura de borda neste caminho de `ImageIcon`. A textura interna e sua dimensão não foram instrumentadas. |
| H2. Diferença entre tamanho lógico e grade | Parcial | 18 chaves têm diferença, listadas pelo filtro `grade_viewBox = 0 0 24 24` no inventário. O teste H1 conservou o mesmo SVG de 24 e a mesma exibição de 16 DIP. A comparação com desenho nativo equivalente de 16 ou 20 está pendente. |
| H3. Posição ou tamanho fracionário | Parcial | Os tamanhos do catálogo são inteiros. A busca encontrou arredondamento explícito em Configurações e Sincronização de conta. O ajuste ativa `UseLayoutRounding` no próprio ícone. O isolamento de posição, margens e transformações dos contêineres ainda está pendente. |
| H4. Bitmap de baixa resolução nas fontes | Refutada para os arquivos exibidos | WinGet tem 684 px para 16 DIP nos filtros e atende mesmo ao limite de 64 DIP do painel de operações. Microsoft Store e Chocolatey usam SVG. |
| H5. DPI do processo | Refutada nas escalas medidas | `PerMonitorV2` consta no manifesto e foi confirmado para o HWND com `AreDpiAwarenessContextsEqual`. `GetDpiForWindow` retornou 96, 120 e 144 sem reiniciar a Store. |

O projeto referencia o SDK 2.7.0, que a Microsoft lista dentro da família 2.0. A referência descreve `RasterizePixelWidth` e `RasterizePixelHeight` em pixels lógicos e os valores padrão como NaN. `XamlRoot.RasterizationScale` informa a razão entre pixels físicos e pixels da vista. A escolha de passar o alvo físico em `ImageIcon` com `SetSourceAsync` é empírica para o caminho medido. Ela não comprova a unidade efetiva da textura interna. [Versões do SDK](https://learn.microsoft.com/windows/apps/windows-app-sdk/release-channels) · [SvgImageSource](https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.media.imaging.svgimagesource?view=windows-app-sdk-2.0) · [RasterizePixelHeight](https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.media.imaging.svgimagesource.rasterizepixelheight?view=windows-app-sdk-2.0) · [XamlRoot](https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.xamlroot?view=windows-app-sdk-2.0)

### Protótipo e solução

Em um projeto temporário fora do repositório, três `ImageIcon` de 16 DIP exibiram o mesmo `Recarregar.svg` de grade 24. A única diferença entre as colunas foi deixar os campos de rasterização vazios, usar 16, ou usar 16 × escala. O fundo era preto e o ícone branco. A tabela conta tons intermediários de cinza sobre todos os pixels não pretos no recorte isolado. [Recortes do protótipo](icones-hd/diagnostico/)

| Escala | Padrão | Explícito com 16 | Explícito com alvo físico |
|---|---:|---:|---:|
| 100% | 0/34 | 69/70 | 69/70 |
| 125% | 0/55 | 175/175 | 100/114 |
| 150% | 12/89 | 259/259 | 113/126 |

A rasterização explícita no tamanho lógico deu bordas com poucos ou nenhum pixel branco nas escalas fracionárias. O alvo físico recuperou um núcleo branco e manteve transições nas bordas. A contagem é uma medida de cobertura, sujeita ao desenho, alinhamento e contraste. Ela não estabelece nitidez ótima para todos os ícones.

O carregador agora calcula o alvo com `Size × XamlRoot.RasterizationScale` e arredonda ao inteiro físico mais próximo. Ele volta a carregar quando a escala muda, encerra a assinatura ao sair da árvore visual e descarta respostas assíncronas ultrapassadas. O catálogo continua fornecendo o tamanho lógico. Nenhuma grade nova entrou, pois o resultado de H1 foi obtido com os arquivos existentes e ainda não há comparação controlada de H2 com variantes equivalentes. A validação estrita de grades fica pendente. Ativá-la agora invalidaria 18 chaves. A pasta do proprietário contém 63 SVGs. A busca pelos 18 nomes encontrou os desenhos existentes somente na grade 24.

Nos três filtros, as artes existentes foram preservadas. O repositório atribui o PNG de WinGet a uma renderização local de arte registrada como MIT. Essa atribuição não comprova autorização de marca da Microsoft. O projeto oficial registra uma discussão sobre um logo oficial. A Microsoft Store já usa SVG, e o material oficial de badges tem uma finalidade diferente. O Chocolatey publica arte vetorial e condições de uso nominativo e de autorização em seu design system. O SVG local já é vetorial. Sua identidade com o arquivo oficial não foi demonstrada. [WinGet](https://github.com/microsoft/winget-cli/issues/2074) · [Marcas Microsoft](https://www.microsoft.com/en-us/legal/intellectualproperty/trademarks) · [Badge da Microsoft Store](https://download.microsoft.com/download/0/7/D/07DF43D4-B1A8-4D38-BC02-4903BB36CEE8/Microsoft_Store_Badge_Guidelines.pdf) · [Marca Chocolatey](https://design.chocolatey.org/foundations/logos)

### Comparação no aplicativo

Amostra de Recarregar na barra de comandos. Em cada escala, o recorte foi centrado no ícone e excluiu o texto. A contagem considera luminância de 55 a 224 como meio-tom e luminância a partir de 55 como cobertura. [Recortes depois](icones-hd/depois/)

| Escala | Antes | Depois |
|---|---:|---:|
| 100% | 0/34 | 54/65 |
| 125% | 0/55 | 69/101 |
| 150% | 4/89 | 77/123 |

Na Store atualizada, PID 5388 e HWND 657374 permaneceram os mesmos na mudança de 96 para 120 e 144 DPI, com os ícones desenhados após cada mudança. A escala do monitor voltou a 100%. A lista de escalas ofereceu até 175%. 200%, troca física de monitor e medição dedicada de traço de um pixel ficaram pendentes.

O tema claro também foi capturado a 100%, 125% e 150%, com os dois executáveis AOT. Em Recarregar, os pixels no mesmo recorte ficaram entre luminância 251 e 255 nas duas versões. O contraste insuficiente aparece na base e impediu uma comparação de contorno nesse tema. A preferência de tema original foi restaurada após as capturas.

O Chrome em modo headless rasterizou o mesmo SVG a 16, 20, 24 e 32 px. Pelo critério do protótipo, resultaram 63/68, 103/113, 116/128 e 151/218 pixels intermediários por cobertura. As três primeiras razões ficaram próximas às do protótipo WinUI com alvo físico. A quarta mede apenas a referência externa de 200%. [Render externo](icones-hd/diagnostico/render-externo-400.png)

### Memória

Ensaio sintético fora do repositório a 100%, com 400 instâncias de `ImageIcon` carregando o mesmo SVG em streams separados, em processos novos para cada amostra. Memória coletada após o último carregamento e uma espera de um segundo. O modo padrão pode usar dimensões maiores quando a imagem ainda não informou sua demanda de layout. Estes valores são do protótipo e não representam o uso da Store com 400 itens.

| Alvo | Bytes privados, rodadas 1 e 2 | Working set, rodadas 1 e 2 |
|---|---:|---:|
| Padrão | 3.324.436.480 / 3.325.026.304 | 3.401.957.376 / 3.402.571.776 |
| Explícito físico | 51.916.800 / 52.211.712 | 135.467.008 / 136.245.248 |

### Builds e garantias

- Debug x64 final retornou literalmente `Compilação com êxito.`, `0 Aviso(s)` e `0 Erro(s)`. A execução comparativa de Debug da base encontrou `MSB3027` e `MSB3021` devido a DLLs bloqueadas pelo processo aberto para a captura.
- Release x64 da base e do carregador novo retornaram `102 Aviso(s)` e `0 Erro(s)`. Os dois publishes concluíram `Generating native code` e os dois EXEs abriram uma janela WinProvision Store. O publish novo registrou também `CS1697` durante a recompilação incremental de `ProvisioningPage.xaml`.
- A pasta AOT da base tem 674 arquivos e 203.281.906 bytes. A atual tem 674 arquivos e 203.286.147 bytes, diferença de 4.241 bytes.
- O script ativo desta branch chama-se `Sync-IconManifest.ps1`. Geração e validação concluíram com 56 chaves, 85 SVGs e 99 aliases. Em uma cópia temporária, trocar o PNG de 684 px por um de 127 px causou a falha esperada `Bitmap abaixo de 2x: winget.png (127 x 127 px, mínimo 128 x 128 px)`.
- Três dimensões redundantes em `ProvisioningPage.xaml` foram removidas. A busca por escrita de `RasterizePixelWidth` e `RasterizePixelHeight` nos consumidores dos ícones funcionais ficou vazia.
- A verificação geral de todos os bitmaps e a rejeição de tamanhos sem grade ainda estão pendentes. A comparação quantitativa principal usou Descobrir no tema escuro. A comparação em tema claro registrou o problema de contraste preexistente.

### Perguntas pendentes

- Para as 18 chaves com desenho de grade 24, há versões dos mesmos desenhos nas grades 16 e 20 que possam ser usadas sem mudar a escolha visual?
- Há SVGs oficiais autorizados dos desenhos atuais de WinGet e Microsoft Store, ou algum registro de permissão de uso dessas artes no seletor? Para Chocolatey, o arquivo existente veio do kit oficial?

## Navegação principal — oito escolhas do proprietário

Data da consulta Office Apps: 2026-11-21.

| Área | Chave | Nome Fluent | Arquivo ativo | Grade | Origem / versão |
|---|---|---|---|---|---|
| Descobrir | `action.search` | Search | `fluent/mcp/search_20_regular.svg` | 20 | Fluent Icons MCP, `@fluentui/svg-icons` 1.1.341 |
| Atualizações | `action.sync` | Arrow Sync | `fluent/mcp/arrow_sync_20_regular.svg` | 20 | Fluent Icons MCP, `@fluentui/svg-icons` 1.1.341 |
| Instalados | `action.box` | Archive | `fluent/mcp/archive_20_regular.svg` | 20 | Fluent Icons MCP, `@fluentui/svg-icons` 1.1.341 |
| Coleções | `action.collections` | Collections Add | `fluent/mcp/collections_add_20_regular.svg` | 20 | Fluent Icons MCP, `@fluentui/svg-icons` 1.1.341 |
| Office | `action.office-apps` | Office Apps | `fluent/owner/OfficeApps.svg` | 24 | Pasta do proprietário; versão do pacote não informada |
| Configurações | `action.settings` | Settings | `fluent/mcp/settings_20_regular.svg` | 20 | Fluent Icons MCP, `@fluentui/svg-icons` 1.1.341 |
| Gerenciadores de pacotes | `action.archive-multiple` | Archive Multiple | `fluent/mcp/archive_multiple_20_regular.svg` | 20 | Fluent Icons MCP, `@fluentui/svg-icons` 1.1.341 |
| Mais | `action.more` | More Horizontal | `fluent/mcp/more_horizontal_16_regular.svg` | 16 | Fluent Icons MCP, `@fluentui/svg-icons` 1.1.341 |

Os sete arquivos MCP vieram de URLs oficiais do pacote na versão registrada; cada chave tem uma única entrada de origem em `icon-sources.json`. Office Apps foi copiado sem transformação de `C:\Users\GABRIEL\Downloads\Nova pasta\OfficeApps.svg`; grade `viewBox=0 0 24 24`, `width=24`, `height=24`; traço monocromático `#212121`, sem gradiente e sem opacidade fixa. Licença MIT, copyright Microsoft, desenho Fluent UI. SHA-256: `0ed19e63db24c7f652d32845be7ca571c6cbc607a89d1364bf66ebbbbfb47459`.

### Investigação da divergência Office Apps

- **Pasta do proprietário:** candidato exato `C:\Users\GABRIEL\Downloads\Nova pasta\OfficeApps.svg`; SVG 24×24 e monocromático. `Aplicativos.svg`, `Visualização detalhada.svg` e `Visualização em lista.svg` são desenhos distintos, coloridos; não foram escolhidos.
- **Site fluenticons.co:** página `https://fluenticons.co/icon/office-apps/` existe e apresenta Office Apps como ícone Microsoft Fluent UI retirado dos pacotes oficiais. Mostra variantes Regular/Filled e grade escalável 24×24, com nomes de download `ic_fluent_office_apps_24_regular.svg` e `_filled.svg`; informa licença MIT © Microsoft.
- **Repositório oficial `microsoft/fluentui-system-icons`:** histórico de `assets/Office Apps/SVG/ic_fluent_office_apps_24_regular.svg` registra remoção/obsolescência no commit `6475d6a30eff52dbd31644b7658628bc250f45e1` (2021-10-08, “Deprecate old files that have been renamed (#331)”). O commit remove Office Apps 20, 24 e 28, Regular e Filled. O caminho legado de 24px está registrado acima; o repositório atual não fornece esses arquivos nesse caminho. O histórico também contém renomeação em `1e972c733752f97c52a193556b4c81227dc67c15` (2021-01-07). Consulta ao clone oficial, HEAD `6c2c9075cf8952ef48369b2475233b6e9761efed`.
- **MCP Fluent Icons em 2026-11-21:** `get_icon("Office Apps")` retorna literalmente `deprecated: true`; nota `Retired from Microsoft's packages: not available in @fluentui/react-icons. Use a related icon.`; `styles: []`, `sizes: {}`, `svgUrls: {}`. Nomes relacionados: `Apps`, `AppsAddIn`, `AppsAddInOff`, `AppsBulletList`, `AppsList`, `AppsListDetail`, `AppsSettings`, `AppsShield`. `search_icons("Office Apps")` retorna `Apps` como primeiro relacionado (score 0.59), seguido de itens próximos; nenhum substituto foi aplicado. A página ainda apresenta variantes regular e filled para download, divergindo do MCP.

O ícone é marcado como descontinuado pelo MCP nesta data. O desenho armazenado localmente não depende da disponibilidade do ícone em atualizações do pacote. Uma futura verificação pode comparar hashes e nomes dos arquivos locais de navegação com os arquivos do pacote Fluent e listar ausências, renomes e diferenças, sem atualizar automaticamente. Essa verificação futura não foi implementada.

### Verificação

- Manifesto/catálogo: `Sync-IconManifest.ps1 -Generate` e `-Validate` passaram com 58 chaves, 91 SVGs e 100 aliases.
- Office Apps: o ativo local corresponde ao arquivo do proprietário; monocromático e grade 24 confirmados.
- Build Debug x64: êxito, 0 avisos e 0 erros. Build Release x64: êxito, 102 avisos XAML `WMC1510` e 0 erros. Publish AOT `win-x64`: concluído, EXE iniciado e janela principal aberta. Capturas da navegação em tema escuro e claro confirmaram os oito glifos; árvore de acessibilidade confirmou a lista completa. Estados selecionados observados em Descobrir e Configurações. Alinhamento óptico comparativo detalhado dos oito itens e estados adicionais não foram medidos. Pasta de referência AOT: 674 arquivos / 203.281.906 bytes. Publish atual: 680 arquivos / 203.294.570 bytes; diferença +6 arquivos / +12.664 bytes.
- Não executar o gate modular de WinGet neste workspace.

Pergunta exata caso a decisão precise ser confirmada: **“O Office Apps exato está marcado como descontinuado pelo MCP; o site ainda o oferece em Regular e Filled 24×24, enquanto o histórico do repositório oficial registra a remoção. Você confirma manter `OfficeApps.svg` da pasta do proprietário, com grade 24 e desenho monocromático?”** A cópia atual da pasta do proprietário corresponde à decisão fixa já fornecida e foi integrada.

## Ícones durante a troca de tema

| Item | Evidência anterior | Verificação na versão corrigida |
|---|---|---|
| Office em Descobrir | Na captura anterior, os nove pontos aparecem em escuro e não são distinguíveis em claro. Nenhuma amostragem de pixels. | Pendente |
| Barra de comandos, PC Local e botões da janela | Sintomas relatados pelo proprietário em Instalados. Sem medição independente desta etapa. | Pendente |

| Hipótese | Resultado da inspeção |
|---|---|
| H1 | Parcial. O carregador original observava escala e troca de Foreground, sem ouvir ActualThemeChanged. |
| H2 | Parcial. O pincel já vem de ThemeResource, mas o SVG recebe um valor de cor por renderização. A mudança de Color no mesmo pincel não era observada. |
| H3 | Não apareceu cache de SVG rasterizado no carregador. Cada chamada cria uma instância de SvgImageSource. |
| H4 | Contraste por estado não medido. |
| H5 | Parcial. A inicialização configurava a barra personalizada sem atualizar a cor dos botões nativos no evento de tema. |
| H6 | PC Local permanece sem alteração. Não foi comprovado se o consumidor tinha ícone no tema escuro. |
| H7 | Confirmada por inspeção estática. ProvisioningPage.xaml tem cinco declarações Foreground="White" em AppIconElement. |
| H8 | Ausência do arquivo e da chave refutadas no catálogo. Office usa action.office-apps e o SVG local 24×24. |

O componente agora observa mudanças de tema, escala e cor efetiva do pincel. As notificações entram na mesma fila e uma carga superada perde a permissão de publicar o resultado. Unloaded remove a observação de Color e de tema. A barra personalizada usa a cor de um ThemeResource para atualizar o primeiro plano normal dos botões nativos. Variantes de SVG por tema duplicariam os ativos. A inspeção não encontrou cache que exigisse invalidação.

Fontes: [ThemeResource](https://learn.microsoft.com/en-us/windows/apps/develop/platform/xaml/xaml-theme-resources) e [AppWindowTitleBar](https://learn.microsoft.com/en-us/windows/apps/develop/title-bar).

Lacunas: protótipos isolados, matriz completa e capturas, razão de contraste, inventário de consumidores, logs de transição, harness gráfico, alto contraste, 50 trocas com memória e publish AOT após a correção. O aviso de carga existente aparece na automação e no tooltip, ainda sem marcador persistente no lugar do ícone.

Pergunta condicionada à confirmação da lacuna: “Se PC Local nunca teve ícone nessa lista, qual desenho Fluent você quer para essa fonte?”

## Auditoria de causa da troca de tema

**NÃO RESOLVIDO.** O relato de ícones ausentes em várias telas é a premissa da auditoria. O publish abre a janela, mas isso não demonstra correção de nenhuma célula de renderização.

O [inventário estático](icones-tema/inventario.md) reúne XAML e pontos de uso encontrados por busca. A cobertura ainda não foi validada na árvore visual. A página principal troca PageHost.Content diretamente. O inventário distingue referências diretas de chaves ainda sem consumidor direto identificado.

A base anterior a 862e602 é 149c8da0afa661bf548058b970414a87f13df420. Foi criado o worktree descartável em TEMP nesse commit e iniciada a reconstrução AOT. O artefato anterior já disponível WinProvisionIconsAot tem 680 arquivos e 203.294.570 bytes. A saída literal da publicação com a hipótese de correção inclui “Generating native code” e “WinProvision.Store -> C:\Users\GABRIEL\AppData\Local\Temp\WinProvisionThemeAot\”. Essa pasta tem 680 arquivos e 203.299.840 bytes, diferença de 5.270 bytes. WinProvision.Store.exe abriu uma janela WinProvision Store, observada no processo 2648.

Office consta no manifesto e a navegação aponta para action.office-apps. A cor efetiva por pixel nos dois temas continua sem medição. O histórico de capturas não basta para atribuir a causa ao pincel, ao carregamento ou ao contraste. Também falta determinar se PC Local já tinha um ícone no fluxo afetado.

Continuam sem prova a matriz de estados e escalas, a reprodução automatizada no publish anterior, a comparação após correção, as reversões cirúrgicas, o contraste, o ensaio de 50 trocas e a explicação dos avisos com builds limpos. Nenhuma célula foi marcada como aprovada. Os commits de implementação continuam como hipótese até a etapa de prova. O gate modular de WinGet não foi executado.

## Conserto da cor do SVG ao trocar tema

Na captura Debug em tema claro, Office, Filtros e Recarregar estavam sem glifo. A sonda registrou Office com `theme=Light brush=#E4000000` e `loaded=True source=True contrast=?`. O pincel de Office já era escuro. O formato antigo, executado com cultura pt-BR, produziu `rgba(0,0,0,0,894)`. O novo produz `rgba(0,0,0,0.894)`. A mudança no carregador central corrige a sintaxe da cor sem alterar os arquivos SVG.

A sonda Debug é acionada com Ctrl+Shift+F8 e grava em %TEMP%\WinProvision.IconThemeProbe.txt. Ela marca como indeterminado o contraste sobre fundos que não consegue resolver pela árvore visual. Antes da correção, a primeira execução registrou também `FALHA key=action.search theme=Light brush=#E4000000 background= state=normal loaded=True source=False contrast=?` no cabeçalho de Descobrir. Essa linha indica ausência de Source. A sua causa ainda não foi estabelecida.

Manifesto validado com 58 chaves, 91 SVGs e 100 aliases. O worktree descartável de 149c8da foi removido. A execução de todas as telas, as dez trocas de tema e a prova no novo publish permanecem pendentes até o registro da verificação.

O Debug com a primeira mudança continuou mostrando os mesmos glifos ausentes no tema claro, apesar de compilar com 0 avisos e 0 erros. A revisão 51d572c passou a emitir RGB hexadecimal e, quando necessário, um grupo com o atributo SVG opacity. A captura dessa revisão é necessária para confirmar a hipótese do formato de pintura. Referência: [atributos SVG suportados pelo Direct2D](https://learn.microsoft.com/en-us/windows/win32/direct2d/svg-support).
