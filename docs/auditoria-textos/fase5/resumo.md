# Fase 5 — Detalhes do pacote

## Parte 1 — pendências da Fase 4b

| Item | Resultado |
|---|---|
| Suíte completa vs. Fase 3 (1.844 aprovados) | 1.853 aprovados, 4 ignorados e 1 falha conhecida (`WinGetComArchitectureTests...`); +9 aprovados, sem falha nova na execução serial. Uma execução concorrente também teve timeout em `InstallerElevationInspectorTests.TimeoutReturnsUnknownAndLateReadIsObservedAndDisposed`; o teste passou isolado (1/1). |
| Executável Native AOT | `WinProvision.Store.exe` no diretório de publicação Release Native AOT é o executável correto; abriu e permaneceu em execução. `native\WinProvision.Store.exe` era artefato de compilação/intermediário incompleto e encerrou com `-1073740791` (`0xC0000409`) por falta de `Microsoft.WindowsAppRuntime.dll`; não é o apphost publicável. |
| Confirmação de desinstalação | Repetir desinstalação mostra `Desinstalar {package}?`, com ação `Desinstalar`; outras confirmações foram mantidas. |
| Redação na cópia/exportação técnica | `SensitiveDataRedactor.RedactForExport` remove segmento de nome de usuário e credenciais; cópia da saída e exportação de logs chamam o redator. `SecurityTests.TechnicalExportRedactsUserNamesAndCredentials` passou (1/1). |
| `validation-harness.flag` | Não criado. |

## Catálogo `packages.json` inválido

O histórico Git confirma que `pt-BR/packages.json` não tinha conteúdo anterior: entrou no checkpoint `c9c5092` como o literal JSON `null`. Portanto não há commit anterior no qual recuperar um catálogo válido. A causa provável é uma gravação por script de limpeza após falha de parse/reconstrução, cujo valor nulo foi serializado; isso é hipótese, não algo provado pelo histórico. A correção recompôs as chaves confirmadas no XAML/C# da tela e adicionou validação no `CopyProvider`: JSON malformado, `null`, não objeto, objeto vazio e entradas inválidas geram erro explícito com o nome do recurso. Testes dirigidos por dados verificam esses casos e todos os catálogos de idioma.

Na inspeção do checkpoint, `en-US/packages.json` era `{}` e `en-US/history.json` também estava vazio; ambos foram preenchidos com entradas de fallback em português. São rascunhos, não tradução en-US. Os demais catálogos foram validados como objetos JSON não vazios. A validação automatizada atual passou.

## Textos migrados

Contagens incluem caracteres, com espaços e pontuação; placeholders contam literalmente.

| Papel/tela | Antes | Depois | Contagem depois |
|---|---|---|---|
| Título do painel | `Detalhes do pacote` | `Detalhes do pacote` | 19 caracteres; 3 palavras |
| Ação para adicionar coleção | `Adicionar aos Pacotes` | `Adicionar` | 9 caracteres; 1 palavra |
| Ação ampliar imagem | `Abrir captura de tela ampliada` | `Ampliar captura` | 15 caracteres; 2 palavras |
| Ação salvar preferência | `Salvar como padrão global` | `Salvar padrão` | 13 caracteres; 2 palavras |
| Ação navegar a atualizações | `Atualizações do aplicativo` | `Ver atualizações` | 16 caracteres; 2 palavras |
| Status variável | textos diretos/concatenação em C# | modelos `packages.status.*` | conforme placeholder do catálogo |
| Estado vazio | mensagens locais/ausência | `empty.packages.title` e `.subtitle` | título/subtítulo via gerador comum |

O rótulo curto “Copiar hash” passou a “Copiar código” (13 caracteres, 2 palavras) para não expor jargão na ação comum. O conteúdo técnico fica recolhido no Expander “Detalhes técnicos”. Datas e tamanhos passam por argumentos tipados de data/número; versões e demais valores variáveis usam placeholders. Capturas acessíveis recebem nome localizado.

## Chaves

- Novas: catálogo da área `packages.*` e `empty.packages.title`, `empty.packages.subtitle` em pt-BR e en-US.
- Reaproveitadas: ações e estados `operations.*`, detalhe técnico `operation.details` e padrões já existentes de argumentos do `WinProvision.Copy`.
- `packages.*` en-US e `history.*` en-US permanecem como fallback em português; precisam de revisão linguística antes de serem considerados tradução final.

## Backend, escopo e limites

ID, versão do pacote, tipo/hash/URL/tamanho do instalador, comandos e outras propriedades técnicas estão no Expander recolhido “Detalhes técnicos” (XAML, linhas 686–765). A descrição, notas, desenvolvedor, autor, licença, URLs e identificadores do pacote são metadados vindos do catálogo do gerenciador, portanto continuam externos ao sistema de textos, como definido no escopo. A origem visível é o nome do gerenciador, exibido como fonte do pacote.

| Limite de papel | Resultado |
|---|---|
| Título > 4 palavras | 0 textos do catálogo da tela |
| Subtítulo > 60 caracteres | 0 textos do catálogo da tela |
| Ação > 2 palavras | 0 textos do catálogo da tela |
| Status > 30 caracteres | 0 textos do catálogo da tela |
| Dica > 50 caracteres | 0 textos do catálogo da tela |
| WMC1510 | 93 antes / 93 depois no Store (mesmo total); os bindings de captura desta tela agora usam `x:Bind` tipado `OneTime`, sem novo WMC1510. O rebuild emite o total duplicado porque compila o Store em dois alvos. |

## Validação

- Debug x64: `dotnet build src/WinProvision.Store/WinProvision.Store.csproj -c Debug -p:Platform=x64 --no-restore` — sucesso, 0 avisos e 0 erros.
- Testes: `dotnet test WinProvision.Store.slnx -c Debug -p:Platform=x64 --no-restore -m:1` — 1.853 aprovados, 4 ignorados, 1 falha conhecida de arquitetura COM; nenhuma falha nova. O teste de timeout que falhou na execução concorrente passou isolado.
- Release Native AOT: publicação explícita concluída com sucesso; o executável publicado abriu. A tela “Detalhes do pacote” foi aberta no AOT com resultado e campos renderizados. A publicação exclui XBFs dentro de subpastas `publish` para evitar recursão em repetições de publish.
- Troca de idioma ao vivo não foi exercitada nesta verificação visual; a atualização de propriedades ao evento do provedor foi confirmada no código.
- NU1004 e IL2075 permanecem fora do escopo, conforme decisão anterior; não foram alterados lock files nem RID.

## Textos ainda fora do catálogo

Os dados externos (descrição, notas de versão, nome do produto, desenvolvedor/autor, licença e URLs) são atribuídos ao modelo em `AppDetailsViewModel.cs:552–559` e exibidos no XAML em `AppDetailsOverlay.xaml:121–234` e `:766–797`. O nome/versão/origem também aparecem nas mesmas regiões como dados do pacote; a origem é a exceção permitida para nome do gerenciador. A tela de detalhes de itens “Wallpaper” é outro painel no mesmo controle e não foi migrada como tela de pacote.

## Cobertura e pendências

Arquivos alterados na Fase 5: `AppDetailsOverlay.xaml`, `AppDetailsOverlay.xaml.cs`, `AppDetailsViewModel.cs`, `WinProvision.Store.csproj`, `PilotCopyTests.cs` e os catálogos `pt-BR/packages.json`, `en-US/packages.json`, `en-US/history.json` (os três últimos no commit da guarda). Todos foram lidos/revistos; os catálogos foram validados pelo teste. Pendem revisão humana das traduções en-US, conferência visual da mudança de idioma sem reiniciar e decisão sobre valores técnicos externos que o catálogo de gerenciadores fornece para a descrição/notas. Não foi possível comprovar a causa histórica exata do `null`; o Git só fixa que ele já estava presente no checkpoint.
