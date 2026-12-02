# Fase 14b — recontagem e saldo de Configurações

## 1. Suíte serial

Comando em três execuções: `dotnet test WinProvision.Store.slnx -c Debug -p:Platform=x64 --no-restore -m:1 --logger 'console;verbosity=minimal'`.

| Execução | Aprovados | Ignorados | Falhas | Resultado |
|---|---:|---:|---:|---|
| 1 | 1.862 | 4 | 1 | terminou |
| 2 | 1.862 | 4 | 1 | terminou |
| 3 | 1.862 | 4 | 1 | terminou |

A única falha em cada execução foi a conhecida `WinGetComArchitectureTests.WinGetComProjectionTypesAreConfinedToProviderExceptStoreAotMetadata`; comparação com 1.861: +1 aprovado. Nenhuma execução travou; o teste novo e o diálogo de atualização não causaram travamento. Após a migração, nova suíte serial: 1.863 aprovados, 4 ignorados e a mesma falha conhecida.

## 2. Teste instável

A falha transitória anterior foi `WinGetReadinessServiceTests.ComActivationHasFiniteWaitAndDisablesComOnTimeout` (`WinGetReadinessServiceTests.cs:87`): passou isolado, mas falhou 1 vez na execução não serial anterior. Nas três execuções seriais desta fase: 0/3 falhas. `TimeoutReturnsUnknownAndLateReadIsObservedAndDisposed` (`InstallerElevationInspectorTests.cs:198`) não é o teste que falhou; 0 falhas nas execuções seriais. Ignorados: `WinGetComEnvironmentTests.In_process_activation_searches_the_catalog_without_package_identity`, `WinGetHostManifestTests.Windows_compatibility_is_declared_by_each_executable_in_the_inventory` e `WinGetComEnvironmentTests.Explicit_versions_with_cli_installer_also_have_a_com_installer` são condicionais a variáveis de ambiente (`WINPROVISION_COM_INTEGRATION` ou `WINPROVISION_HOST_MANIFEST_CASES`); `PackageManagerCatalogTests.EmbeddedManagerSvgAssetsResolveToSvgUris` é skip fixo por SVG empacotado. Nenhum teste existente foi alterado.

## 3. Pendências da Fase 14

**a. Elevator:** rótulos antigos → atuais, conforme `fase13/resumo.md`: “Como as operações pedem administrador” → “Acesso administrativo”; “Restrições nas operações de instalação” → “Restrições de instalação”; “Permitir pedidos de administrador pelo Elevator” → “Permitir acesso administrativo”; “Permitir argumentos silenciosos informados manualmente” → “Permitir opções manuais”; “Aceitar argumentos silenciosos de fontes externas” → “Aceitar opções externas”. As chaves `settings.*` das áreas migradas não contêm Elevator, COM, hash, ACL ou PID; a guarda de termos verifica o catálogo. Isso não abrange os detalhes técnicos recolhidos nem todas as telas ainda não migradas.

**b. Seletores:** o inventário anterior (Fase 13) encontrou 7 ComboBox, 11 ToggleSwitch e 0 RadioButtons nas seções migradas. Testes: `SettingsSelectionLabelsChangeWithoutChangingStoredValues` cobre a troca de rótulo mantendo `Weekly`; `SettingsSelectorsUseStableSelectionValuesAndTechnicalDialogsAreRedacted` cobre IDs/valores estáveis, toggles e redação. No código a seleção/persistência usa `Id`, enum, `Tag`, `Value` ou bool, não o rótulo. Os testes cobrem os seletores inventariados; a troca na janela aberta não foi automatizada, pois não há seletor de idioma visível.

**c. Quatro bindings da varredura anterior:** `Controls/AppDetailsOverlay.xaml:143` — tags vêm de `snapshot.Package.Tags` (dado externo); `PackageManagersPage.xaml:132` — campo deriva do modelo de configuração do gerenciador; `PackageManagersPage.xaml:322` — notas são resolvidas por `Copy("managers.note.{descriptor.Id}.{index}")`; `SettingsPage.xaml:406` — endereços vêm dos adaptadores de rede locais (`SettingsViewModel.Lan.cs:428-432`). Todos tiveram a origem rastreada no código.

**d. Smoke:** `.gitignore:12` ignora `tests/WinProvision.Store.Smoke/validation-harness.flag`; `WinProvision.Store.csproj:42,45-54` inclui recursos do harness apenas com `EnableValidationHarness`. `docs/icones-fase0.md:61` registra a ausência de fixture e proíbe marcador artificial: um arquivo vazio habilitaria uma cópia sem fornecer fixture válida. O harness não pode ser executado legitimamente neste checkout; os scripts `scripts/smoke-test.ps1` e `scripts/updates-smoke-test.ps1` não existem. Para abrir o app manualmente, iniciar `WinProvision.Store.slnx` no Visual Studio em `Debug | x64`, perfil “WinProvision Store”. A janela AOT abriu e respondeu, mas a automação não conseguiu vinculá-la para inspeção visual; portanto não é só limitação de janela.

## 4. Recontagem objetiva

`configuracoes.json` registra a fotografia imediatamente anterior à migração: 52 ocorrências literais fora do catálogo em 23/23 arquivos `Settings*.xaml`/`Settings*.cs` e `Settings.xaml`, com leitura dos sinks C#; Geral 31, Operações 17, Desenvolvedor 4. Um binding adicional foi marcado não confirmado. Após a alteração deste recorte, saldo fixo fora do catálogo: 2 (HTTP, só em detalhes técnicos recolhidos, e o exemplo `192.168.1.20:8080`, mantido como dica); mais um valor externo dinâmico de assinatura (`SettingsPage.xaml:567`). Separador/espaços de formatação não são textos catalogáveis.

O mapa F11 mede slots/textos de seção (213 originalmente; F13 dizia Desenvolvedor 89); os 52 medem ocorrências literais não catalogadas no snapshot. São denominadores diferentes e não comparáveis por subtração. A lista do JSON é lexical, limitada aos 23 arquivos de Settings e aos sinks examinados, não uma varredura de todo o app. Linhas citadas são as do snapshot pré-migração; os dois resíduos têm as linhas atuais indicadas no JSON.

**Fatia feita após a suíte estar verde:** status, confirmação e versão da área Geral/atualização e status de Operações (52 ocorrências no snapshot). 49 entradas `settings.*` e uma `lan.*` foram adicionadas em cada locale; plural do catálogo usa modelo com plural. Reaproveitada `settings.developer.engine.saved`; fallback de assinatura usa chave existente `lan.details.signatureUnverified`. Não houve alteração de outras telas.

**Validação:** Debug x64 rebuild limpo passou, 0 avisos/erros; WMC1510 único por arquivo/linha: 0 antes → 0 depois. Publish Release Native AOT passou; `src/WinProvision.Store/bin/x64/Release/net10.0-windows10.0.26100.0/win-x64/publish/WinProvision.Store.exe` abriu, permaneceu ativo e responsivo. Conferir manualmente os estados de atualização, confirmação de atualização/restauração e troca pt-BR/en-US; troca com a janela aberta e revisão visual completa não foram verificadas.

**Não confirmado:** `UseViperOfficeDownload` não tem referência de binding visível encontrada na página; catálogos incluem status, mas o alcance à interface não foi confirmado. Portabilidade não aparece ligada à página consultada. Os quatro ignorados foram contados pela suíte; a busca estática encontrou uma declaração explícita de skip (`PackageManagerCatalogTests`, motivo: SVG empacotado), não foi possível atribuir com segurança os outros três a skips condicionais sem uma lista detalhada do runner.

