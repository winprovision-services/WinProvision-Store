# Fase 17 — diagnóstico de Configurações > Operações

Base da auditoria: `bec8524`, após `e84d6c8` (`Fix WIP package screen navigation crashes`). A abertura da página foi comparada em builds Debug x64 de `1dd4884`, `cbe6803`, `2efb684` e `e84d6c8`.

## 1. Crash em Configurações > Operações

O caminho reproduzido foi abrir Configurações e clicar no cartão **Armazenamento** (categoria `Operations`), sem alterar preferências. Em `1dd4884`, `cbe6803` e `e84d6c8`, a janela encerrou após o clique simulado por evento de mouse Win32. O último também foi reproduzido duas vezes. Os eventos do Windows registraram `0xc000027b`, com falha em `CoreMessagingXP.dll`; o relatório WER correlato aponta `combase.dll` e HRESULT `0x80070057` (`E_INVALIDARG`). O log do app não contém uma exceção gerenciada correspondente, e não havia depurador disponível para capturar a exceção XAML original. Portanto, a causa do encerramento nativo ao abrir a página continua indeterminada.

Esse resultado não identifica uma regressão entre `1dd4884` e `bec8524`: o mesmo clique já encerra o build do limite inicial `1dd4884`. Não foi possível localizar um primeiro commit ruim dentro desse intervalo. A verificação foi feita somente em pt-BR e não determina se o comportamento é intermitente no uso normal. A inspeção dos controles da página foi interrompida pelo encerramento.

| Build | Resultado |
|---|---|
| `1dd4884` | Inicia; o clique em Armazenamento encerra o processo com `0xc000027b`. |
| `cbe6803` | Mesmo resultado de `1dd4884`. |
| `2efb684` | Não chega à página: encerra durante a inicialização pela exceção gerenciada descrita abaixo. |
| `e84d6c8` | Inicia e abre Configurações; o clique em Armazenamento encerra o processo com `0xc000027b`. |
| `v1.0.18` | Não verificado por clique real: a tentativa de comparação não obteve coordenadas válidas para o cartão. A navegação anterior via `InvokePattern` não é evidência equivalente a um clique. O processo de comparação foi fechado após a indicação do usuário de que o EXE aberto era o errado. |

Há também uma falha gerenciada distinta, reproduzida no build `2efb684` durante a inicialização: `System.FormatException: {enabled}`. O stack vai de `CopyProvider.Format` a `ElevationSettingsCatalogService.ResolveText`, `SettingsCatalogSettingOption` e `SettingsViewModel.LoadOperationSettings`, durante a criação de `MainWindow`. O commit `2efb684` adicionou o template `settings.setting.enabledWithValue` com `{enabled}` e `{state}`, mas o resolveu sem argumentos. `e84d6c8` já corrige essa causa passando os placeholders para substituição tardia em ambos os idiomas. Isso não explica o encerramento nativo que continua reproduzível em `e84d6c8`.

Foi acrescentado um teste xUnit real, fora do smoke harness, que executa `ElevationSettingsCatalogService.ResolveText` em pt-BR e en-US e verifica que os dois placeholders sobrevivem à resolução. Os dois casos passaram. Nenhuma alteração de comportamento do produto foi feita, pois a causa do encerramento nativo não foi identificada; não se atribui a ele a correção de `e84d6c8`.

## 2. Troca de idioma e inspeção EN-US

`CopyProvider` inicia em `pt-BR`; `SetLanguage("en-US")` troca o catálogo e valores desconhecidos retornam a `pt-BR`. A cultura do Windows não seleciona globalmente o catálogo. Não há seletor global visível. O override temporário `WINPROVISION_LANGUAGE` foi proposto, mas não implementado sem aprovação. Assim, a inspeção visual EN-US e a verificação de Conta/backup e Provisionamento sob esse idioma não foram feitas.

## 3. Testes seriais e instabilidade

Comando: `dotnet test WinProvision.Store.slnx -c Debug -p:Platform=x64 --no-restore -m:1`.

| Rodada | Aprovados | Ignorados | Falhas | Total |
|---|---:|---:|---:|---:|
| 1 | 1.882 | 4 | 1 | 1.887 |
| 2 | 1.882 | 4 | 1 | 1.887 |
| 3 | 1.882 | 4 | 1 | 1.887 |

Única falha em cada rodada, conhecida da linha de base: `WinProvision.Core.Tests.WinGetComArchitectureTests.WinGetComProjectionTypesAreConfinedToProviderExceptStoreAotMetadata` (`Assert.Empty` encontrou tipos fora do provider). Os cinco testes indicados como instáveis não falharam em nenhuma das três rodadas:

- `ComActivationHasFiniteWaitAndDisablesComOnTimeout`
- `InstallerInspectionIntegrationTests.UnknownUsesInspectionAndLogsStructuredEvidence`
- `OperationHistoryLogTests.HistoryPersistsTheOperationSnapshotForFaithfulReplay`
- `InstallerElevationExecutionTests.ProhibitedElevationLogsRequiredIdentityOnlyWhenElevating`
- `ProtectedElevationTests.StagesOnlyVerifiedBytesAndCleansUp`

Há um risco de estado compartilhado nos dois testes de log de elevação: `InstallerInspectionIntegrationTests` e `InstallerElevationExecutionTests` configuram o singleton estático `CoreLog`; classes xUnit distintas podem executar em paralelo e substituir o logger uma da outra. Correção proposta, não aplicada: serializar esses testes na mesma collection ou injetar um logger por teste. `ComActivationHasFiniteWaitAndDisablesComOnTimeout` usa um timeout de 30 ms, sensível à carga; não foi encontrado diretório fixo ou variável de ambiente compartilhada. Os testes de histórico criam arquivos com GUIDs e diretórios exclusivos; os de preparo protegido usam `CreateTempSubdirectory()`. Para estes dois, não foi encontrado estado compartilhado óbvio; bloqueio transitório de I/O continua uma hipótese para falha fora destas rodadas.

## 4. Verificação manual e pendências

- Builds Debug temporários foram usados para o bisect; a inicialização e a página inicial de Configurações responderam, mas a abertura de Armazenamento encerrou o app nos builds indicados. O EXE WIP final/Release AOT não foi deixado aberto; a comparação `v1.0.18` foi encerrada após a correção do usuário.
- Não foram percorridos os controles da categoria após o crash, nem as demais páginas em EN-US.
- A exceção XAML original não foi capturada por depurador; os logs disponíveis só dão o código nativo/WER.
- Não foram criados `validation-harness.flag`, `scripts/smoke-test.ps1` ou `scripts/updates-smoke-test.ps1`, nem marcador artificial.
- Nenhum ativo foi republicado e nenhum workflow de publicação foi executado. Não é recomendável gerar novos ativos enquanto o encerramento nativo continuar sem causa/correção; após resolvê-lo e validar o EXE WIP correto, novos ativos fazem sentido para incluir as mudanças posteriores a `v1.0.15-icones-padronizacao-wip.1`, mediante confirmação.

## 5. Commits desta fase

- `4372ce5 test(settings): cover enabled state template resolution` — teste de regressão para a falha de template já corrigida em `e84d6c8`.
- Não há commit de correção para o encerramento nativo porque sua causa permanece desconhecida.
- O override de idioma e o commit `feat(copy)` correspondente foram omitidos por falta de aprovação.
