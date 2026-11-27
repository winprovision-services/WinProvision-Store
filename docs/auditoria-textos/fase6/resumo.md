# Fase 5b e Fase 6 — estado da execução

**Status: Fase 6 incompleta; nenhum commit foi criado.** A auditoria identificou texto visível remanescente nas áreas do escopo, portanto não registro a migração como concluída.

## Parte 1 — pendências da Fase 5

| Item | Resultado confirmado |
|---|---|
| WMC1510 em Detalhes | A captura tinha binding clássico em `Controls/AppDetailsOverlay.xaml:642–646`; o commit `40628e9` o trocou por `x:Bind` tipado `OneTime` (`PackageScreenshot.Url` e `AccessibleName`). O total global permaneceu 93 porque as outras telas mantiveram avisos. |
| Teste de timeout | `tests/WinProvision.Core.Tests/InstallerElevationInspectorTests.cs:198`, `TimeoutReturnsUnknownAndLateReadIsObservedAndDisposed`. Usa `SlowStream` e inspector locais; não compartilha provider, cultura ou catálogo. O limite é 30 ms e o teste passou isolado na execução registrada da Fase 5 e na suíte serial atual. A falha concorrente é compatível com contenção de agendamento, sem evidência de causa na migração. Não alterado. |
| Validação dos catálogos | Os arquivos pt-BR/en-US de `installed`, `updates` e `discover` foram validados imediatamente após cada gravação como objetos não vazios. `PilotCopyTests.EveryLocaleCatalogIsANonEmptyJsonObject` passou. |
| Texto remanescente em Detalhes | Metadados externos em `ViewModels/AppDetailsViewModel.cs:552–559`, apresentados em `Controls/AppDetailsOverlay.xaml:121–234` e `:766–797`; o painel de wallpaper também permanece nesse XAML. São dados externos/painel fora da migração de Fase 5, conforme o resumo anterior. |

## Fase 6 — alterações e verificação parcial

| Área | Resultado parcial |
|---|---|
| Instalados | Catálogo pt-BR/en-US e apresentação compartilhada migrada em `Controls/PackageScreen.xaml(.cs)` e `ViewModels/InstalledPackageScreenProvider.cs`; ações/status legados em `InstalledPackagesViewModel.cs` ainda contêm texto literal. |
| Atualizações | Catálogo pt-BR/en-US e estados da lista em `UpdatesViewModel.cs` migrados parcialmente. `Controls/UpdatesDialogs.xaml(.cs)` ainda contém rótulos literais e conteúdo manual. |
| Descobrir | Catálogo pt-BR/en-US e apresentação compartilhada em `PackageScreen`/`DiscoverPackageScreenProvider` migrados parcialmente. `Controls/DiscoverShowcase.xaml(.cs)` ainda contém texto literal e status do fluxo de instalação. |
| Chaves novas | Novas entradas de apresentação para `installed.*`, `updates.*`, `discover.*` e `empty.*` nas áreas correspondentes. Reaproveitadas as áreas/chaves de `operations.*`, `errors.*` e os geradores já existentes. Novas entradas en-US estão marcadas `draft: true`. |
| Backend | O status de varredura em `UpdatesViewModel` passou a mensagens genéricas do catálogo. Ainda há conteúdo manual e status em outros caminhos das áreas que pode expor detalhes de execução; migração incompleta. |
| WMC1510 | Fase 5: 93 únicos antes/depois. Build Release com rebuild atual: 186 ocorrências nos dois alvos do Store, equivalentes a 93 avisos únicos. A migração de bindings das três áreas não foi concluída; não afirmo queda de avisos. Nenhum arquivo fora do escopo foi alterado para isso. |
| Build e testes | Debug x64: sucesso (0 erros; aviso CS0168 preexistente em `UpdatesViewModel.cs:753`). Testes dirigidos `PilotCopyTests`: 18/18. Suíte serial completa: 1.853 aprovados, 4 ignorados e a falha conhecida `WinGetComArchitectureTests.WinGetComProjectionTypesAreConfinedToProviderExceptStoreAotMetadata`; igual ao baseline de 1.853 aprovados. O teste de timeout passou. |
| Native AOT | `dotnet publish` Release `win-x64` concluiu; executável publicado em `%TEMP%\WinProvisionStore-Phase6-AOT\WinProvision.Store.exe` (48.414.208 bytes) iniciou e permaneceu ativo por 5 s. Não houve validação visual/navegação nas três áreas. |

## Textos ainda visíveis no escopo

- Instalados: strings de status, confirmação, seleção, download, cópia, exportação e erro em `src/WinProvision.Store/ViewModels/InstalledPackagesViewModel.cs` (por exemplo, linhas 118–121, 302–310, 337–366 e 603–640).
- Atualizações: diálogos e opções em `src/WinProvision.Store/Controls/UpdatesDialogs.xaml:30–158`; texto manual/status em `Controls/UpdatesDialogs.xaml.cs:35–69`.
- Descobrir: status “Instalado” e “Não confirmado” em `src/WinProvision.Store/Controls/DiscoverShowcase.xaml:34–35`; menus e status de instalação/download em `Controls/DiscoverShowcase.xaml.cs:148–306`; busca, sincronização, erro e instalação em `ViewModels/StorefrontViewModel.cs:386–411`, `:1213–1234`, `:1378–1472`, `:1576`, `:1705–1778`.

## Cobertura e não verificado

- Catálogos editados: 6/6 validados como objeto JSON não vazio após gravação; teste da guarda passou.
- Compilação, suíte e inicialização do AOT foram verificadas. A tela publicada não foi navegada visualmente; não foi confirmado fallback/transição pt-BR/en-US nesses três fluxos.
- A cobertura funcional da migração não está completa: diálogos, estados de ação legados e vitrines continuam com literais, por isso o resumo não certifica requisitos de plural em todos os estados, catálogo sem chaves órfãs, remoção total de termos técnicos ou contagem final de textos restantes.
- Nenhum lock file ou RID foi alterado. Não foram criados commits nesta execução.
- Decisões pendentes: revisão linguística das entradas en-US marcadas como rascunho.

### Conferência manual necessária

- Instalados: abrir a lista, trocar pt-BR/en-US sem reiniciar, validar título/contador, plural, filtros, seleção em lote, estado vazio, erro e confirmação de desinstalação.
- Atualizações: validar contagem e plural, seleção, estado vazio/erro, opções de automação, versões ignoradas e atualização manual; verificar que a mensagem comum não exibe saída bruta.
- Descobrir: validar título/contador, filtros, estado vazio/erro, banners e prateleiras, estado instalado e confirmação/status após instalar; trocar idioma sem reiniciar.
