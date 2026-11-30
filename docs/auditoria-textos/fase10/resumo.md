# Fase 10 — Sobre, janela e NoticeBar

Branch: `icones-padronizacao-wip`. Configurações e lock files/RID não foram alterados.

## Parte 1 — pendências

1. **Teste de inspeção instável.** Nas três execuções anteriores à migração, `InstallerInspectionIntegrationTests.RealPeManifestHasTypeSpecificSemantics` passou 3/3; `InstallerElevationInspectorTests.TimeoutReturnsUnknownAndLateReadIsObservedAndDisposed` não falhou (0/3). Na suíte após a migração, duas linhas parametrizadas do primeiro teste falharam uma vez, por cardinalidade de inspeção, e passaram ao rodar isoladas (7/7). Não é o teste de timeout. A falha recorrente nas três execuções é `WinGetComArchitectureTests.WinGetComProjectionTypesAreConfinedToProviderExceptStoreAotMetadata` (3/3).
2. **Ignorados (4).** `Windows_compatibility_is_declared_by_each_executable_in_the_inventory` depende de `WINPROVISION_HOST_MANIFEST_CASES`; `In_process_activation_searches_the_catalog_without_package_identity` e `Explicit_versions_with_cli_installer_also_have_a_com_installer` dependem de `WINPROVISION_COM_INTEGRATION=1` e RID `win-x64`; os três são condicionais. `EmbeddedManagerSvgAssetsResolveToSvgUris` tem skip fixo, sem condição.
3. **LAN.** O usuário digita a URI com protocolo: `Views/SettingsPage.xaml:503`; o validador exige URI absoluta e `http` (`LanTransportSecurity.cs:32–39`). Portanto, nenhum movimento para Detalhes técnicos foi feito. O status HTTP em `SettingsPage.xaml:469` permanece em Configurações, fora do escopo.
4. **Provisionamento.** A prévia/demonstração aparece ao usuário final (`ProvisioningPage.xaml:138,163,170,176,192`). Os itens Edge são produto/marca e continuam fora do catálogo. As chaves `provisioning.preview.calendarDate` e `provisioning.preview.weekdays` não existem mais; `ProvisioningViewModel` usa `CultureInfo.GetCultureInfo(_copy.Language)` para dias/datas; ver `6f4bbba` e teste `ProvisioningCalendarNamesUseTheActiveCulture`.
5. **Resíduos anteriores.** Office: dados externos de produto/pacote. LAN: protocolo digitável e dica `192.168.1.20:8080` em `SettingsPage.xaml:503`; status HTTP em `:469`. Provisionamento: nomes Edge/Microsoft Edge em `ProvisioningPage.xaml:138,163,170,192`. Conta: link fixo `github.com/login/device`, código/login dinâmicos (`AccountSyncPage.xaml:56,59,89`). Gerenciadores: marcas `Office`/`WinProvision API` e URL de exemplo (`PackageManagersPage.xaml`, `PackageManagersPage.xaml.cs`); nomes e conteúdo dos gerenciadores/logs são dados externos/técnicos. Evidências e classificação detalhadas em `docs/auditoria-textos/fase9b/resumo.md`.

## Parte 2 — migração

| Área | Antes | Depois | Evidência/contagem |
|---|---:|---:|---|
| NoticeBar | 10 mensagens no catálogo pt-BR legado | 10 chaves no provider comum em pt-BR/en-US | Chaves `notice.*` reutilizadas em `notifications.json`; ação e fechar também usam catálogo. |
| Janela/navegação | rótulos mistos em XAML/C# e JSON legado | 19 entradas `shell.*` por idioma | Títulos de seções reutilizam títulos de telas; título da marca permanece. Toast usa bindings compilados. |
| Sobre | 14 entradas pt-BR dedicadas, incluindo explicação legal/produto | 14 entradas `about.*` por idioma; descrição/subtítulo/aviso longo removidos | Ex.: “Relatar problema ou solicitar recurso” (37 caracteres) → “Relatar problema” (16); título “Sobre o WinProvision Store” → “Sobre” (4). Nome, versão, links e licenças permanecem. |

- **Termos.** Marcas e nomes de produtos permanecem apenas onde identificam o aplicativo/licença; não foi exibido detalhe de backend novo. Não ficou termo sem classificação nas três áreas migradas.
- **Chaves.** Reaproveitadas: `discover.title`, `updates.title`, `installed.title`, `history.search.placeholder`, `notification.close` e as `notice.*` existentes. Novas: 19 `shell.*` e 14 `about.*`; removidos os recursos pt-BR legados exclusivos de About/Notice.
- **NoticeBar — limite de integração.** Mensagens de NoticeCatalogService agora resolvem via ICopyProvider. Avisos de risco vindos de Settings continuam fornecidos pelo catálogo de Configurações, que não foi alterado.
- **Teste de literais/mutação.** `ShellAboutAndNoticeBarDoNotRenderVisibleLiterals` cobre Janela/navegação, Sobre e NoticeBar. Mutações temporárias em `MainWindow.xaml`, `Controls/NoticeBar.xaml` e `Views/AboutDialogRenderer.cs` falharam identificando arquivo e literal; alterações revertidas. Guarda de igualdade/roles dos catálogos passou; todos os 32 JSON de locale são objetos não vazios.
- **WMC1510.** Baseline 15 avisos únicos por arquivo/linha; publish limpo da Fase 10: 5, todos em `Controls/SettingsNavigationCard.xaml` (Configurações). Restantes nas áreas migradas: 0; nenhuma linha de Configurações alterada.

## Validação e limites

- Debug x64: build passou, 0 erros; o build da solução reportou avisos CA1416 existentes.
- Suíte: execução final após migração: 1.858 aprovados, 1 falha e 4 ignorados. A falha é a arquitetura COM conhecida. Uma execução anterior após a migração teve também duas falhas parametrizadas em RealPeManifestHasTypeSpecificSemantics; isolado, o teste passou 7/7. Nas três execuções anteriores à migração, só a falha COM ocorreu. O total final supera o baseline informado de 1.855 aprovados em 3.
- Release Native AOT `win-x64`: publish concluído. `WinProvision.Store.exe` publicado iniciou e permaneceu aberto (PID 10236 no momento da checagem); a interface não foi conferida visualmente.
- Conferir manualmente: navegação Mais e busca global, atalhos/dicas, alternância pt-BR/en-US, abertura do Sobre e links/licenças, avisos de NoticeBar e toast de ação/fechar.
- Não verificado visualmente: todos os estados em máquina limpa, diálogos/avisos acionados por falhas reais, os caminhos condicionais de integração ignorados e a mudança de idioma com cada NoticeBar de Settings.

