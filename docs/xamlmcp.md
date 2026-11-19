# XamlMCP — tentativa de integração Debug

Data: 19/11/2026. Branch: `icones-padronizacao-wip`.

## Decisão

**PAREI antes de deixar a integração no código.** O NuGet declara compatibilidade do agente WinUI com `Microsoft.WindowsAppSDK >= 2.3.1`; portanto, a combinação 2.7.0 satisfaz o requisito de versão declarado. O aplicativo também satisfaz os requisitos documentados de WinUI unpackaged e self-contained.

Porém, o teste real de inicialização com `WinUiXamlMcp.Attach()` encerrou o processo dentro de `Microsoft.UI.Xaml.dll` antes de apresentar janela. Sem o attach, o mesmo Debug abriu normalmente. Isso confirma uma falha no caminho de inicialização do agente neste app/ambiente, mas não prova que o Windows App SDK 2.7.0 isoladamente seja a causa. Como a compatibilidade prática não foi demonstrada e as instruções pedem parar diante de incompatibilidade, a referência ao pacote e o attach foram removidos do working tree. Não há integração XamlMCP ativa no código e não foi criado commit de implementação.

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
