# Fase 16 — auditoria visual de textos

Base da auditoria: `520c31e` (`docs(auditoria): registrar Fase 15`), após `113da0c` (`feat(copy): translate operations empty state`) e `e84d6c8` (`Fix WIP package screen navigation crashes`).

## 1. Seleção de idioma

`CopyProvider.DefaultLanguage` inicia em `pt-BR`. `CopyProvider.SetLanguage("en-US")` troca os catálogos; qualquer outro valor volta para `pt-BR`. O serviço é registrado como singleton em `App.Services.cs`, mas não há chamada global de `SetLanguage` durante a inicialização. A cultura do Windows é usada em algumas formatações, mas não escolhe os catálogos da interface.

O seletor em `OperationsQueuePanel` altera apenas os textos da fila, por meio de `OperationsViewModel.SetLanguage`; não troca o idioma do restante do app. Assim, não há caminho prático na interface para inspecionar globalmente EN-US. Foi proposta, mas não implementada, a menor alternativa: um override de depuração `WINPROVISION_LANGUAGE=en-US` lido na composição do `CopyProvider`. Nenhuma variável de ambiente foi adicionada sem aprovação.

## 2. Inspeção visual

O EXE Release Native AOT foi aberto e permaneceu responsivo. A inspeção visual registrada é parcial e em pt-BR; EN-US foi validado por catálogos e testes, não visualmente.

| Tela | Resultado em pt-BR |
|---|---|
| Descobrir | Inspecionada; nenhum defeito textual observado. |
| Atualizações | Inspecionada; nenhum defeito textual observado. Não foi iniciada instalação ou atualização. |
| Instalados | Inspecionada; nenhum defeito textual observado. |
| Coleções | Defeito: com zero itens, o subtítulo mostrava “1 aplicativo na coleção” junto do estado vazio e “0 itens”. Corrigido para selecionar a forma plural de zero. |
| Office | Inspecionada; nenhum defeito textual observado. |
| Operações / Histórico | O selo “Instalação concluída” era cortado na coluna de 120 px. Os quatro estados concluídos foram encurtados nos dois idiomas: “Instalação concluída” → “Instalado”, “Atualização concluída” → “Atualizado”, “Remoção concluída” → “Removido” e “Download concluído” → “Baixado”; em EN-US: “Installed”, “Updated”, “Uninstalled” e “Downloaded”. |
| Configurações — Geral | Inspecionada; nenhum defeito textual observado. |
| Configurações — Operações | Não inspecionada: abrir a área encerrou o app duas vezes. O evento do Windows indicou `CoreMessagingXP.dll`, exceção `0xc000027b`; causa não determinada e comportamento não alterado nesta auditoria. |
| Configurações — Desenvolvedor / LAN | Inspecionada; nenhum defeito textual observado. O servidor LAN não foi iniciado. |
| Gerenciadores de pacotes | Inspecionada; nenhum defeito textual observado. |
| Sobre | Inspecionada; nenhum defeito textual observado. |
| Conta e backup | Rota existe no código, mas não aparece na navegação principal; não inspecionada. |
| Provisionamento | Rota existe no código, mas não aparece na navegação principal; não inspecionada. |

Não foram confirmados outros problemas de texto, datas, plurais ou estados vazios nas telas examinadas em pt-BR. A troca global com a janela aberta e a leitura visual em EN-US continuam sem verificação. A confirmação de restauração de padrões havia sido aberta e cancelada na auditoria anterior; não foi repetida nesta fase. A inspeção de todos os diálogos acessíveis não foi concluída.

## 3. Correções de catálogo

- `CopyProvider.GetPluralForm` agora seleciona `Other` para zero em pt-BR, preservando a forma singular apenas para exatamente um.
- `en-US/history.json` e `en-US/packages.json` foram traduzidos sem alterar chaves nem placeholders. Os catálogos mantêm paridade de chaves: 64 entradas de histórico e 132 de pacotes. As entradas que continuam iguais entre idiomas são valores compartilhados, como datas, unidades, placeholders e termos comuns.
- Os quatro estados de operação concluída foram encurtados em pt-BR e EN-US para caber no selo do Histórico.
- Não foram adicionadas exceções a `VisibleTextExceptions.json`.

## 4. Bindings e harness

`UseViperOfficeDownload` existe em preferências e é consumida por `OfficeViewModel`, mas não há binding/controle XAML para ela. As propriedades/comandos de Portabilidade também existem em `SettingsViewModel`, sem binding XAML para `ExportSettingsCommand` ou `ImportSettingsCommand`. São caminhos não expostos na interface atual; não foram removidos.

Continuam ausentes `tests/WinProvision.Store.Smoke/validation-harness.flag`, `scripts/smoke-test.ps1` e `scripts/updates-smoke-test.ps1`. Nenhum marcador artificial foi criado.

## 5. Testes e builds

Os testes focados `PilotCopyTests` passaram: 44 aprovados, 0 ignorados, 0 falhas. A suíte serial completa foi executada três vezes. O total atual é 1.885 casos, oito a mais que a linha de base da Fase 15 devido aos novos casos de localização.

| Rodada | Aprovados | Ignorados | Falhas |
|---|---:|---:|---:|
| 1 | 1.879 | 4 | 2 |
| 2 | 1.879 | 4 | 2 |
| 3 | 1.880 | 4 | 1 |

Falhas observadas:

- Todas as rodadas: `WinProvision.Core.Tests.WinGetComArchitectureTests.WinGetComProjectionTypesAreConfinedToProviderExceptStoreAotMetadata` — falha conhecida da linha de base, ao encontrar tipos WinGet fora do provider.
- Rodada 1: `InstallerElevationExecutionTests.ProhibitedElevationLogsRequiredIdentityOnlyWhenElevating` — o log observado continha `Vendor.App` em vez de `demo.id`; passou quando executado isoladamente. Isso sugere interferência no logger estático compartilhado entre testes; correção possível, não aplicada: isolar os testes que configuram `CoreLog` ou injetar logger por teste.
- Rodada 2: `ProtectedElevationTests.StagesOnlyVerifiedBytesAndCleansUp` (`scenario: "downstream-error"`) — houve `IOException` porque o arquivo temporário estava em uso; passou isoladamente. Indício de bloqueio transitório de I/O; nenhuma correção foi aplicada.

Os três testes instáveis indicados para acompanhamento passaram nas três rodadas: `ComActivationHasFiniteWaitAndDisablesComOnTimeout`, `InstallerInspectionIntegrationTests.UnknownUsesInspectionAndLogsStructuredEvidence` e `OperationHistoryLogTests.HistoryPersistsTheOperationSnapshotForFaithfulReplay`.

Os quatro ignorados em todas as rodadas foram:

- `WinProvision.Modules.WinGet.Com.Tests.WinGetComEnvironmentTests.In_process_activation_searches_the_catalog_without_package_identity`
- `WinProvision.Modules.WinGet.Com.Tests.WinGetHostManifestTests.Windows_compatibility_is_declared_by_each_executable_in_the_inventory`
- `WinProvision.Modules.WinGet.Com.Tests.WinGetComEnvironmentTests.Explicit_versions_with_cli_installer_also_have_a_com_installer`
- `WinProvision.Core.Tests.PackageManagerCatalogTests.EmbeddedManagerSvgAssetsResolveToSvgUris`

`scripts/build.ps1 -Configuration Debug -RuntimeIdentifier win-x64`: 0 avisos, 0 erros, 0 ocorrências de WMC1510. Publicação `Release`, `win-x64`, Native AOT: 0 avisos e 0 erros. O EXE publicado permaneceu responsivo após ser aberto.

## 6. Não verificado

- Inspeção visual global em EN-US e troca de idioma com a janela aberta.
- Configurações > Operações, interrompida pelos dois encerramentos do app.
- Conta/backup, Provisionamento e todos os diálogos acessíveis.
- Inicialização real do servidor LAN e instalações/atualizações reais.
- Harness de smoke, ausente conforme registrado acima.

## 7. Pré-release

`v1.0.15-icones-padronizacao-wip.1` foi montado em `e84d6c8`; seus ativos não incluem `113da0c`, `520c31e` nem as alterações desta fase, e não passaram pelo workflow oficial nem têm assinatura. As correções de texto e plural justificam gerar novos ativos para controle, mas o encerramento do app em Configurações > Operações permanece uma ressalva para a publicação. Nenhum ativo foi republicado nesta fase.
