# Fase 4 — Histórico e operações concluídas

## Alterações

- Estado vazio único: `Describe.EmptyState(area)` resolve `empty.{area}.title` e, opcionalmente, `empty.{area}.subtitle` pelo `ICopyProvider`. Mantém fallback pt-BR e reage à troca de idioma pelo provider existente.
- Este gerador foi criado nesta fase, em commit separado antes da migração: `b146f4c`. O carregador inclui `history`; nesta fase só foram catalogadas as áreas `history` e `operations`.
- Chaves `empty.*` adicionadas: `empty.history.title`, `empty.history.subtitle`, `empty.operations.title`, `empty.operations.subtitle`. A tela de histórico usa o gerador em vez de mensagem própria; teste dirigido por dados exige título para toda área de estado vazio.
- `history.json` pt-BR acrescenta as chaves da migração: `history.action.{undo,repeat,details,remove,clear}`, `history.filter.{source.all,source.label,status.all,status.label,type.all,type.label}`, `history.column.{actions,date,operation,package,source,status,version}`, `history.confirm.{clear.title,clear.one,clear.other,package,uninstall.action,undoInstall.title,undoUpdate.title,undoUpdate,repeatUninstall.title}`, `history.status.{cleared,repeatFailed,repeatUnavailable,undoFailed,undoVersionUnavailable}`, `history.type.{download,install,uninstall,update}`, `history.time.{date,days.one,days.other,hours.one,hours.other,minutes.one,minutes.other,tooltip}`, `history.version.{from,to,range}`, `history.source.{named,unknown}`, `history.package.unknown`, `history.search.placeholder`, `history.tab.{history,technicalDetails}`, `history.technical.{copy,expand,export,reload,source}`, `history.output.title`, `history.details.summary`.
- Reaproveitadas da Fila: `OperationCopy` e mapa único de estados/falhas, `operations.menu.item.retry`, `operation.details` e chaves existentes de saída como `operations.output.copy` e `operations.output.close`. Não foi criado mecanismo novo de entrega.

## Antes e depois

| Papel/cenário | Antes | Depois (pt-BR) |
|---|---|---|
| Busca (placeholder) | “Pesquisar histórico de operações” (4 palavras) | “Pesquisar operações” (2 palavras) |
| Copiar registro | “Copiar para a área de transferência” (6 palavras) | “Copiar registro” (2 palavras) |
| Exportar registro | “Exportar para um arquivo” (4 palavras) | “Exportar registro” (2 palavras) |
| Confirmação longa | “Todos os registros e arquivos de saída das operações serão removidos.” (69 caracteres) | “Remover {count} registros e suas saídas?” (40 caracteres; plural via modelo) |
| Confirmação de desinstalação repetida | “Desinstalar {package}?” | “Continuar com {package}?” (ação “Desinstalar”) |

## Backend e detalhes técnicos

- Removido da apresentação comum do histórico o identificador do pacote e texto de saída bruto. Nome da origem (por exemplo, WinGet/Scoop) permanece porque identifica a origem do pacote.
- Saídas, logs, comandos, caminhos e STDERR ficam no Expander recolhido de Detalhes técnicos. Copiar/exportar usa o fluxo técnico existente e redige nome de usuário nos caminhos e credenciais. A saída bruta permanece bruta dentro dessa área.
- Tipo, estado, data e versão são montados por modelos com placeholders; plural de confirmação e unidades de tempo usam `Plural` do provider; datas usam formatação cultural do idioma. Não há lista localizada nova nesta migração.

## WMC1510 e validação

- WMC1510: **100 antes → 93 depois** no build; **0** nas duas telas XAML migradas (`OperationHistoryPage.xaml` e `ManagerLogViewer.xaml`). Os outros avisos permanecem fora do escopo.
- Debug x64: build passou, 0 erros. Release Native AOT: publish/build passou, 0 erros. O apphost Release abriu a janela principal. O executável isolado `native\WinProvision.Store.exe` não é o apphost e encerrou com código `-1073740791`; a pasta publicada não continha `publish\WinProvision.Store.exe`.
- Testes dirigidos por dados `PilotCopyTests`: 13 passaram. Teste completo: 1.161 passaram, 1 ignorado e a falha conhecida de arquitetura COM continuou falhando; nenhuma outra falha observada. Testes de integração COM ignorados conforme configuração.
- A troca de idioma sem reinício é coberta pelo provider e por smoke test atualizado, mas não foi confirmada visualmente no app completo: o runner de validação não compilou porque falta `tests/WinProvision.Store.Smoke/validation-harness.flag` (o repositório registra que não se deve criar marcador artificial), e a automação da janela nativa não conseguiu assumir a janela correta. O teste smoke atualizado não chegou a executar.
- Verificação manual pendente: iniciar o apphost Release, abrir Histórico, conferir lista/estado vazio/detalhes e Expander técnico, abrir Operações concluídas e alternar pt-BR ↔ en-US sem reiniciar. História ainda sem catálogo en-US próprio; strings dessa área devem cair para pt-BR pelo fallback.

## Textos restantes, cobertura e pendências

- Restam textos de sistema dentro de Detalhes técnicos: conteúdo bruto de `STDERR` em `src/WinProvision.Store/Controls/ManagerLogViewer.xaml.cs:315` e blocos/cauda de saída em `src/WinProvision.Store/ViewModels/OperationHistoryViewModel.cs:269` e `:318`. Permanecem deliberadamente isolados do texto comum.
- Cobertura de código: `OperationHistoryPage.xaml/.xaml.cs`, `OperationHistoryViewModel.cs`, `ManagerLogViewer.xaml/.xaml.cs`, `OperationOutputDialog.cs`, pontos de apresentação da Fila e busca do `MainWindow`, `OperationCopy`, catálogos e testes correspondentes. Não foi possível validar visualmente toda a navegação AOT nem executar o smoke harness ausente.
- Dependências de decisão: confirmar manualmente a experiência visual e a alternância de idioma no app AOT; decidir o catálogo inglês da área `history` em fase própria. NU1004 e IL2075 permanecem fora do escopo, sem alteração de lock files ou RID.
