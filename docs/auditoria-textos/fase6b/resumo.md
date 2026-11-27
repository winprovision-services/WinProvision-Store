# Fase 6b — Instalados e Atualizações

## Contagem de textos migrados

Contagem comparada ao checkpoint `3496353` (número de entradas por catálogo; chaves espelhadas nos dois idiomas).

| Área | pt-BR e en-US antes | pt-BR e en-US depois | Entradas novas por idioma |
|---|---:|---:|---:|
| Instalados | 75 | 138 | 63 |
| Atualizações | 110 | 158 | 48 |

Os bindings migrados em `PackageScreen.xaml` passaram de 3 a 0 bindings clássicos nessa tela compartilhada. Os diálogos migrados não têm literais de interface no XAML/code-behind; dados de pacote continuam dinâmicos.

## Chaves

Novas em `installed.*`: `installed.confirm.uninstall`, `installed.confirm.uninstallOne.message/office/title`, `installed.confirm.uninstallSelected.message/office/title`, `installed.count.one/other`, `installed.dialog.uninstallOptions.description/title`, `installed.export.fileName/header`, `installed.status.addedCollection`, `addedSelected.one/other`, `autoIncluded`, `automationUnavailable`, `autoRemoved`, `collectionUnavailable`, `copiedContent`, `copiedId`, `copiedName`, `copyFailed`, `copyIdFailed`, `copyNameFailed`, `detailsFailed`, `downloadCanceled`, `downloaded.one/other`, `downloading`, `downloadPartial`, `exportCanceled`, `exported`, `exportFailed`, `ignored`, `ignoredSelected.one/other`, `initial`, `locationFailed`, `locationMissing`, `removalCanceled`, `removalPartial`, `removed.one/other`, `removing`, `removingOffice`, `restored`, `restoredAll`, `selectCollectionPackages`, `selectDownloadPackages`, `selectRemovable`, `selectToIgnore`, `uninstalled`, `uninstallUnavailable`, `unknownVersion`, `subtitle.checkedAt`, `subtitle.selected.one/other`, `subtitle.total.one/other`, `subtitle.visible.one/other`.

Novas em `updates.*`: `updates.confirm.sourceChanged.continue/message/skip/title`, `updates.dialog.apply/cancel/close`, `updates.dialog.day.friday/monday/saturday/sunday/thursday/tuesday/wednesday`, `updates.dialog.ignored.empty/ignoreVersion/restoreAll/subtitle/title`, `updates.dialog.manual.execute/failed/invalidId/offerGeneric/opened/packagePlaceholder/subtitle/title`, `updates.dialog.mode.install/notify`, `updates.dialog.options.actionTitle/autoDescription/autoTitle/intervalDescription/schedule/selectAllDescription/selectAllTitle/timeHint/timePlaceholder/title`, `updates.dialog.restore`, `updates.dialog.schedule.daily/interval/logon/weekly`, `updates.dialog.scope.all/selected`, `updates.export.fileName`, `updates.status.optionUnavailable`.

Reaproveitadas: `operation.failed`, `error.catalog`, `OperationCopy.Failure(...)`, `updates.dialog.ignored.*` e `updates.dialog.restore/close` nos dois fluxos de versões ignoradas; `installed.status.copiedId/copyIdFailed` na cópia de identificador em Atualizações.

## Backend removido da interface comum

- Saída descritiva de ofertas manuais do gerenciador: substituída por mensagem genérica em `UpdatesDialogs.xaml.cs`; não é apresentada em Detalhes técnicos.
- Mensagem bruta de falha de origem permanece no modelo interno (`UpdatesViewModel.cs:309–313`), mas a tela mostra estado genérico pelo provider (`UpdatesPackageScreenProvider.cs:89`). Falhas detalhadas são registradas no log.
- Exceções de abrir diálogos, carregar a tela e exportar não vão mais ao status visível; a tela usa `operation.failed` ou `updates.status.exportFailed`, e a exceção fica no log.
- A mensagem que mencionava hash foi trocada por `updates.status.optionUnavailable`. A confirmação de mudança de domínio não expõe os domínios; usa `updates.confirm.sourceChanged.*` com `{package}`.
- A descrição de opções de desinstalação não cita WinGet, API ou comandos; o caminho do backend não é exposto no diálogo comum.

## WMC1510 e validação

- WMC1510: 93 avisos únicos antes → 90 depois (180 ocorrências nos dois alvos do Store); nenhum novo aviso. Os três bindings alterados ficam em `Controls/PackageScreen.xaml`; outros avisos permanecem em telas fora do escopo.
- Debug x64: build concluído, 0 erros e 0 avisos.
- Testes dirigidos `PilotCopyTests`: 18/18 aprovados. Suíte serial: 1.853 aprovados, 4 ignorados e 1 falha conhecida, `WinGetComArchitectureTests.WinGetComProjectionTypesAreConfinedToProviderExceptStoreAotMetadata`; sem falha nova em relação ao baseline aceito.
- Release Native AOT `win-x64`: publicação concluída em `%TEMP%\WinProvisionStore-Phase6b-AOT\WinProvision.Store.exe` (48.452.096 bytes). O executável abriu, permaneceu ativo por 6 s e encerrou com código 0 após fechamento normal.
- Os seis catálogos de `installed`, `updates` e `discover` (pt-BR/en-US) foram validados como objetos JSON não vazios. `discover` não foi migrada nesta fase.

## Textos que permanecem e conferência manual

- Dados externos de pacote — nome, identificador, versão e origem exibidos como valores de linhas/cartões: `Controls/PackageScreenRowView.cs:128–145,183`; são dados do catálogo do gerenciador, não rótulos do sistema de textos.
- Identificador e versão das atualizações ignoradas: `Controls/UpdatesDialogs.xaml:50–51`; valores dinâmicos salvos para cada pacote.
- Nome sugerido do CSV de Instalados combina o nome localizado com sufixo de data numérico invariantemente formatado: `ViewModels/InstalledPackagesViewModel.cs:652–654`.
- Cabeçalho do CSV de Atualizações permanece dado do arquivo exportado, fora do texto da interface: `ViewModels/UpdatesViewModel.cs:174`.
- A execução AOT foi confirmada, mas não houve conferência visual automatizada. Conferir à mão: lista de Instalados e Atualizações; seleção em lote e plural; confirmação e opções de desinstalação; diálogos de automação, versões ignoradas e atualização manual; alternar pt-BR/en-US sem reiniciar e confirmar rótulos/status atualizados.
- Dependência do usuário: revisar as entradas en-US marcadas como `draft`; fazer a conferência visual acima. Não foi verificado o comportamento visual em cada variação de dados de catálogo.
