# XamlMCP — tentativa de integração Debug

Data: 19/11/2026. Branch: `icones-padronizacao-wip`.

## Decisão

**PAREI antes de deixar a integração no código.** O NuGet declara compatibilidade do agente WinUI com `Microsoft.WindowsAppSDK >= 2.3.1`; portanto, a combinação 2.7.0 satisfaz o requisito de versão declarado. O aplicativo também satisfaz os requisitos documentados de WinUI unpackaged e self-contained.

O teste inicial no Store encerrou o processo dentro de `Microsoft.UI.Xaml.dll` antes de apresentar janela. A investigação posterior mostrou que o attach documentado funciona em apps vazios nas versões 2.3.1 e 2.7.0; no Store, janela vazia com a inicialização global e serviços também funciona, enquanto a janela `MainWindow` reproduz o crash. Isso aponta para uma interação na janela customizada do Store, mas a exceção stowed não pôde ser decodificada e a causa interna permanece desconhecida. A referência ao pacote e o attach foram removidos do working tree anterior; não há integração XamlMCP ativa no código e não foi criado commit de implementação.

## Documentação e compatibilidade

Consultei as páginas NuGet de [XamlMcp.WinUI 1.0.0-preview.3](https://www.nuget.org/packages/XamlMcp.WinUI/1.0.0-preview.3) e [XamlMcp.Server 1.0.0-preview.3](https://www.nuget.org/packages/XamlMcp.Server/1.0.0-preview.3), incluindo o README do pacote WinUI antes de escrever a integração.

- Ambos são versões **preview**, conforme solicitadas.
- O pacote WinUI é compatível com `net8.0-windows10.0.19041` e superiores. A dependência NuGet declarada é `Microsoft.WindowsAppSDK (>= 2.3.1)`; o projeto usa 2.7.0. Compatibilidade de restore/compilação não garante que o attach funcione em runtime.
- A documentação exige unpackaged (`WindowsPackageType=None`), self-contained e `WindowsAppSDKSelfContained=true`; os três valores já existem em `src/WinProvision.Store/WinProvision.Store.csproj`.
- A documentação exige anexar no thread WinUI, registrar cada `Window` com `RegisterWindow` e descartar o registro/sessão no fechamento. O protótipo seguiu esse padrão no único `MainWindow`.
- Uma sessão suporta um `DispatcherQueue` e janelas explicitamente registradas nesse dispatcher. A documentação não dá suporte a múltiplos UI threads, XAML Islands ou MSIX.
- `XamlMcp.Server` é uma ferramenta MCP .NET 10, sem dependências NuGet adicionais. A documentação dá suporte ao comando global `xamlmcp` e ao registro Codex `codex mcp add xamlmcp -- xamlmcp`.

## Instalação e registro realizados

O .NET 10 SDK já estava instalado (`10.0.403`, `10.0.404` e `11.0.100`). Executei o comando documentado:

```text
dotnet tool install --global XamlMcp.Server --version 1.0.0-preview.3
Você pode invocar a ferramenta usando o comando a seguir: xamlmcp
A ferramenta 'xamlmcp.server' (versão '1.0.0-preview.3') foi instalada com êxito.
```

E registrei o servidor no cliente Codex usado nesta tarefa:

```text
codex mcp add xamlmcp -- xamlmcp
Added global MCP server 'xamlmcp'.
codex mcp get xamlmcp
xamlmcp
  enabled: true
  transport: stdio
  command: xamlmcp
```

O processo do Codex desta conversa já estava ativo antes do registro; o servidor consta na configuração e estará disponível a uma nova sessão do cliente. Não alterei configuração do repositório para registrar o MCP.

## Testes e evidências

O protótipo foi feito apenas em Debug: versão do pacote em propriedade central condicionada a Debug; `PackageReference` condicionado a Debug; `Attach`, registro de janela e descarte no evento `Closed`, todos dentro de `#if DEBUG`.

Build do protótipo:

```text
Compilação com êxito.
    0 Aviso(s)
    0 Erro(s)
Tempo Decorrido 00:01:31.45
```

Primeira execução do EXE Debug com `Attach()`:

```text
Pid              : 18020
WaitForInputIdle : True
HasExited        : True
ExitCode         : -1073741189
WindowTitle      :
WindowHandle     : 0
```

O código de saída assinado corresponde a `0xC000027B`. Event Viewer, `Application Error`, evento 1000:

```text
Nome do aplicativo com falha: WinProvision.Store.exe, versão: 1.0.15.0
Nome do módulo com falha: Microsoft.UI.Xaml.dll, versão: 3.3.0.0
Código de exceção: 0xc000027b
Deslocamento de falha: 0x00000000003d1a49
ID do processo com falha: 0x4664
Caminho do aplicativo com falha: C:\Projetos\WinProvision Store-v2\src\WinProvision.Store\bin\x64\Debug\net10.0-windows10.0.26100.0\win-x64\WinProvision.Store.exe
```

O PID `18020` corresponde ao PID `0x4664` do evento. Não foi criado arquivo de descoberta em `%LOCALAPPDATA%\XamlMcp\instances`, e não apareceu janela. O Event Viewer não identifica por si só qual chamada interna da biblioteca disparou a falha.

Para isolar a chamada, removi temporariamente apenas o bloco de attach, mantendo a referência do pacote durante o teste, reconstruí Debug e abri novamente:

```text
Compilação com êxito.
    0 Aviso(s)
    0 Erro(s)
Tempo Decorrido 00:00:39.55

WaitForInputIdle : True
HasExited        : False
Title            : WinProvision Store
Handle           : 2491748
```

Esse controle confirma que o build e o app Debug podem abrir sem executar `Attach()`; a falha reproduzida acompanha o caminho do attach. Ao final, removi as alterações temporárias de fonte, referência e lockfiles. Permanecem apenas alterações WIP anteriores à tentativa, fora deste relatório. O servidor global e a entrada Codex permanecem instalados/registrados por solicitação.

## Não verificado

- A árvore visual, leitura de propriedade e captura de tela via XamlMCP não foram possíveis: o agente encerrou o app antes de criar a janela/registro descobrível.
- Não foi feito build Release nem publish AOT do protótipo. A referência e o attach foram retirados antes de prosseguir; portanto não alego que a exclusão Release/AOT tenha sido validada por build.
- Não consegui identificar uma causa interna mais específica que o attach no caminho WinUI/XAML. Não tentei outro momento de attach, tratamento de exceção, workaround, versão alternativa ou condição por janela.
- A documentação NuGet permite Windows App SDK 2.3.1 ou superior, mas não declara explicitamente teste com a versão 2.7.0. A execução é evidência de falha observada com 2.7.0 neste ambiente, não prova de incompatibilidade universal do pacote.

## Diagnóstico de attach — investigação de 19/11/2026

### Comparação do attach com o exemplo documentado

A documentação do [XamlMcp.WinUI 1.0.0-preview.3](https://www.nuget.org/packages/XamlMcp.WinUI/1.0.0-preview.3) mostra o attach em `App.OnLaunched`, na UI thread, nesta ordem:

1. `new MainWindow()`;
2. `WinUiXamlMcp.Attach()`;
3. `session.RegisterWindow(window)`;
4. subscrever `window.Closed`, descartar o registro e a sessão;
5. `window.Activate()`.

O protótipo anterior no Store manteve a UI thread e a ordem de criação → attach → registro → descarte em `Closed` → ativação. As diferenças concretas foram: passou `IServiceProvider` ao construtor (`new MainWindow(_services)`), guardou a janela e sessão em campos de `App`, criou a janela depois de inicialização e configuração de serviços e executou resolução/assinatura de serviços e configuração de validação entre o registro e `Activate()`. A ordem relativa entre attach, registro e ativação não foi invertida. O experimento abaixo separou o conteúdo/tipo da janela das etapas anteriores.

### App WinUI vazio — SDK 2.7.0 e 2.3.1

Criei dois projetos temporários, fora do repositório, a partir do template WinUI 3. Ambos foram configurados como unpackaged, self-contained, RID `win-x64`, TFM .NET 10 e XamlMcp.WinUI 1.0.0-preview.3. Cada teste usou a sequência documentada sem alteração, inclusive descarte ao fechar.

| Windows App SDK | Build | Execução/attach | Evidência |
|---|---|---|---|
| 2.7.0 | Sucesso, 0 avisos e 0 erros | Abriu e conectou ao agente | `DevTools connected to process 18272: 20 nodes.`; janela `XamlMcpBlankProbe`; descoberta `%LOCALAPPDATA%\XamlMcp\instances\18272.json` (330 bytes) |
| 2.3.1 | Sucesso, 0 avisos e 0 erros | Abriu e conectou ao agente | `DevTools connected to process 460: 20 nodes.`; janela `XamlMcpBlankProbe`; descoberta `%LOCALAPPDATA%\XamlMcp\instances\460.json` (326 bytes) |

Assim, o app vazio passou nas duas versões. A condição “falha somente em 2.7.0 no app vazio” não ocorreu; não preparei issue ao repositório XamlMcp.

### Bissecção isolada do Store

Para não alterar o app do repositório, usei um worktree temporário em `%TEMP%\WinProvision-XamlMcp-Diag`, com as alterações de integração apenas nesse worktree. O pacote 1.0.0-preview.3 foi habilitado apenas em Debug. `winapp run ... -c Debug --arch x64 --debug-output --devtools off` construiu o Store antes de cada execução.

Resultados:

1. **Janela WinUI vazia, attach no início de `OnLaunched`:** compilou e permaneceu aberta, PID 12008, título `WinUI Desktop`.
2. **Mesma janela vazia, attach após `BuildServiceProvider`, publicação dos recursos do painel e `OperationsPanelReloadService.Start()`:** compilou e permaneceu aberta, PID 2684, título `WinUI Desktop`.
3. **`MainWindow(_services)` customizada, attach imediatamente após sua construção, seguindo a ordem do exemplo:** reproduziu a falha nativa `0xC000027B` dentro de `Microsoft.UI.Xaml.dll` antes da janela. Uma execução equivalente anterior também falhou com `--devtools off`, então o DevTools do WinApp CLI não é condição necessária.

A primeira diferença que reproduziu a falha nesta bissecção é a janela customizada/construída pelo `MainWindow`, não o attach em si, o bootstrap do processo, o construtor de `App`, o `App.xaml` isoladamente, nem o provedor de serviços/painel de operações antes da janela vazia. Isso delimita a área de investigação, mas ainda não distingue conteúdo XAML, recursos, controles, bindings ou a lógica do construtor de `MainWindow`.

### Captura do crash e triagem stowed

Confirmei na documentação da Microsoft [WinApp CLI — debugging](https://learn.microsoft.com/en-us/windows/apps/dev-tools/winapp-cli/debugging) o comando usado para reproduzir e obter logs/dump analisado pelo CLI:

```text
winapp run <project-or-build-output> --debug-output --symbols
```

A CLI capturou o dump e executou automaticamente a triagem de exceção stowed do WinUI. Para ter um **full dump** adicional, usei ProcDump conforme a opção `-ma` documentada em [Sysinternals ProcDump](https://learn.microsoft.com/sysinternals/downloads/procdump):

```text
procdump64.exe -accepteula -ma -e -x <diretório-do-dump> <WinProvision.Store.exe-do-worktree-temporário>
```

Saída literal do ProcDump:

```text
Exception monitor: Unhandled
Unhandled: C000027B
Dump 1 writing: Estimated dump file size is 486 MB.
Dump 1 complete: 487 MB written in 0.9 seconds
```

O full dump está em `%TEMP%\WinProvision-XamlMcp-Diag\full-dump\WinProvision.Store.exe_261119_211351.dmp` (487 MB). A captura da CLI está em `%TEMP%\winapp-dumps\crash-12840-20261119-210722.dmp` (495.275.350 bytes). A repetição da bissecção gerou `%TEMP%\winapp-dumps\crash-7648-20261119-212146.dmp` (498.026.010 bytes). Os logs correspondentes ficam junto aos dumps, com prefixo `debug-`.

A triagem `!xamlstowed` da CLI não terminou. O log registrou:

```text
Note: the triage pass stopped early — the triage child process timed out after 5 minutes while running '!xamlstowed'. The output below is incomplete.
Unable to determine if this is WinUI2 or WinUI3: TypeError: Unable to get property 'VersionInfo' of undefined or null reference
    Assuming WinUI3.
```

O debugger carregou `winui-dbgext.js`, mas a extensão não concluiu a decodificação. A rotina procura símbolos privados de `Microsoft.UI.Xaml.dll`; esses símbolos não estavam disponíveis localmente, e as execuções de triagem/WinDbg expiraram antes de retornar o registro stowed decodificado. Portanto **não foi possível confirmar o tipo e a mensagem da exceção interna stowed**. Não infiro esse conteúdo a partir do código nativo.

Mensagens/HRESULTs observados no log do processo, antes do fail-fast (não equivalem à exceção interna decodificada):

```text
Microsoft.UI.Xaml.dll! ... 80040111 - ClassFactory não pode fornecer a classe solicitada
Microsoft.UI.Xaml.dll! ... 80131509 -
Second-chance exception (crash): Exception (0xC000027B) at ...
```

O Event Viewer registrou `Application Error` 1000 e WER 1001. No evento 1000: módulo com falha `Microsoft.UI.Xaml.dll` 3.3.0.0, exceção `0xc000027b`, offset `0x00000000003d1a49`; o evento identifica a imagem do Store no worktree temporário. A CLI, com `--devtools off`, terminou com o processo após o mesmo crash. O código Win32 assinado correspondente é `-1073741189`.

### Estado do repositório e conclusão limitada

Nenhum código, JSON, `.csproj` ou workflow do app foi alterado nesta investigação. As variações de bissecção e as referências temporárias do pacote existem somente no worktree de `%TEMP%`. Os dois aplicativos vazios demonstram que a chamada documentada funciona no ambiente em 2.3.1 e 2.7.0; o Store reproduz a falha apenas no caminho que constrói/registra a `MainWindow` customizada. A causa interna exata continua sem demonstração. **Não declaro o problema resolvido.**

## Não verificado nesta investigação

- O tipo/mensagem exatos da exceção interna stowed, por timeout do decoder da extensão WinUI e ausência dos símbolos privados exigidos.
- A subdivisão interna da `MainWindow` (conteúdo, recursos, controles, bindings e trabalho de construtor), porque a primeira fronteira reproduzível foi a própria janela customizada e a instrução era parar nessa primeira diferença.
- Árvore visual/propriedade/captura via XamlMCP no Store: o attach nele falha antes do registro útil. Os apps em branco conectaram, mas não foram usados para registrar evidência de cada operação de inspeção solicitada no task de integração anterior.
- Release/AOT, Windows 10 e outras versões/arquiteturas do Windows App SDK.
