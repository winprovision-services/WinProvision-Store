# Atualização do Windows App SDK 1.8 → 2.7.0

Data da verificação: 19/11/2026. Branch: `icones-padronizacao-wip`.

## Resultado

A versão estável mais recente confirmada no NuGet e na lista oficial da Microsoft é **2.7.0**, publicada em 17/11/2026. O projeto agora declara a versão uma única vez em `Directory.Build.props` (`WindowsAppSdkPackageVersion`) e Store/CLI usam essa propriedade. Não usei preview/experimental nem condições por projeto ou RID. O sistema de ícones não foi alterado nesta atualização.

Fontes: [NuGet — Microsoft.WindowsAppSDK 2.7.0](https://www.nuget.org/packages/Microsoft.WindowsAppSDK/2.7.0), [Microsoft — release channels](https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/release-channels).

## Inventário antes/depois

| Item | Antes | Depois / observação |
|---|---|---|
| Windows App SDK direto | Store e CLI: `1.8.260921001` | Store e CLI: `2.7.0`, ambos leem `$(WindowsAppSdkPackageVersion)` em `Directory.Build.props` |
| Pacotes irmãos | BuildTools `10.0.28000.2705`; CsWinRT `2.3.1`; WebView2 `1.0.4258.31` | Mantidos: não são a versão do Windows App SDK e não houve evidência de incompatibilidade que justificasse atualizá-los |
| Windows ML | Dependência transitiva da SDK | Grafo restaurado inclui `Microsoft.Windows.AI.MachineLearning 2.5.96` e `Microsoft.WindowsAppSDK.ML 2.7.0`; o pacote ML foi refatorado a partir da 2.0 |
| Declaração central | Não havia `Directory.Packages.props`; a versão estava duplicada nos dois `.csproj` | Propriedade central em `Directory.Build.props`; lockfiles atualizados pelo restore |
| Lockfiles | `packages.lock.json` e lockfiles AOT por projeto | Atualizados para o grafo novo. Os lockfiles do SDK são gerados por projeto/RID, não declarações independentes da versão direta |
| Implantação Store/CLI | WinUI 3 unpackaged (`WindowsPackageType=None`), self-contained e `WindowsAppSDKSelfContained=true`; `WindowsAppSdkDeploymentManagerInitialize=false` | Mesmo modelo. Não depende de bootstrapper ou runtime redistributable instalado separadamente |
| Store e CLI | `net10.0-windows10.0.26100.0`; RID padrão `win-x64`, RIDs `win-x64;win-arm64`; Release AOT, Debug sem AOT | Mantidos. Publish testado em `win-x64` com Native AOT |
| Core | Multi-target `net10.0-windows` / `net10.0`; ReadyToRun ligado em Release e desligado em Debug | Sem mudança solicitada nesta atualização; o projeto também recompilou na solução |
| Instalador/runtime scripts | Busca no repositório não encontrou `.iss`, projeto/artefato de instalador Inno Setup nem scripts dedicados para provisionar runtime do Windows App SDK | Não havia alvo identificável a atualizar nem tamanho do instalador para comparar. Inventário e tamanhos estão limitados ao publish da Store |
| Runtime checker | Não encontrei verificação própria de versão do Windows App SDK/bootstrapper na inicialização; há verificação de pacotes AppX do Windows App Runtime em funcionalidades de gerenciamento | Mantida, sem alterar lógica não relacionada ao SDK |

## Mudanças oficiais relevantes de 2.0 a 2.7

A tabela abaixo separa mudanças no contrato/empacotamento de mudanças de compatibilidade registradas pela Microsoft. Não encontrei, nas notas **estáveis**, APIs públicas removidas ou movidas entre 2.0 e 2.7 que sejam usadas pelo WinProvision. As notas de preview/experimental não são tratadas aqui como remoções da versão estável.

| Versão | Mudança relevante / compatibilidade |
|---|---|
| 2.0 | Primeira versão principal SemVer desde 1.0: pacotes NuGet passam a alinhar-se à versão SemVer e o nome de família de pacote alinha major/minor. A Microsoft permite breaking changes entre majors. Pacote ML foi dividido/refatorado com `Microsoft.Windows.AI.MachineLearning` como base; Windows 10 1809 continua usando `Microsoft.WindowsAppSDK.ML`. A documentação registra limitação de `AICapabilities` em 2.0.1. |
| 2.1.3 | `RuntimeCompatibilityChange: TitleBar_ContentDragRegions`: a área de arraste de título passa a percorrer a árvore visual; áreas vazias/não interativas podem virar regiões arrastáveis por padrão. |
| 2.2 | APIs e mudanças de compatibilidade da linha 2.2; `ApplicationData.GetForUnpackaged()` passa a estar disponível para cenários unpackaged. |
| 2.3.1 | Adições para saída estruturada de LanguageModel, mudanças opcionais de XAML e outras APIs. Mudança de ferramenta: `DISABLE_XAML_GENERATED_MAIN` renomeia o main gerado em vez de removê-lo, permitindo que um main customizado invoque o padrão. |
| 2.4 | APIs de háptica/entrada, Storage Pickers, recursos e LanguageModel; IDs registrados incluem `InputPointerSource_OSHaptics`, `InputPointerSource_DepartingScrollInputCrashFix`, `StoragePickers_RestoreFocusAfterDialogCloses`, `ResourceManager_RestoreDefaultFallbackPath`, `WindowsAppRuntime_BaseDirectoryIsolation` e `LanguageModel_LanguageDetectionStatus`. |
| 2.5.1 | APIs estáveis para AppContentSearch e correções WinUI/WebView/entrada. IDs registrados incluem `AppContentSearchNewAPI_LafCheck`, `PointerInputProcessor_ReleaseCaptureOnDisposedIsland`, `NavigationView_UpdatePaneLayoutNegativeMaxHeight`, `PointerPositionPropertySet_UpdateWhilePressed`, `NavigationViewItem_DeferredFlyoutShowStaleState`, `KeyboardAccelerator_OemKeyNoFailFast`, `WindowsXamlManager_ActivationFactoryCacheResetRace`, `CommandBar_SpuriousOverflowButtonAtFractionalScale` e `CompositionEngine_SwitcherSeptemberFixes`. |
| 2.6.4 | Correções de runtime registradas para encerramento de entrada, ciclo de vida, notificações, recursos, DispatcherQueue, Composition, ItemsView/WebView2 e APIs de AI. IDs incluem `CCoreServices_InputServicesTeardownOrder`, `AppLifecycle_GetInstancesProcessHandleFix`, `AppNotification_AppInstance_FixStackOverflowCrash`, `VersionInfo_MissingInsightsResourceDll`, `DispatcherQueue_CaptureCallbackErrorContext`, `DispatcherQueueTimer_CaptureTickErrorContext`, `ContentIsland_InitializationFailureCleanup`, `SwitcherSystemBackdropBrushSupport`, `SwitcherColdWrappingWUCToMUC`, `ItemsView_InvalidBringIntoViewAnchor`, `WebView2_HandleMoveFocusInvalidArgument` e `AIFabric_Tip_APIClassName_ReasonName`. |
| 2.6.5 | Correções de renderização/composição, janelas transparentes em Windows 10 e registro de extensões AppX; sem API removida indicada nas notas. |
| 2.7.0 | IDs registrados incluem `LanguageModel_LowRankAdapterCompatibility`, `LanguageModel_ResourceContentionErrors`, `LanguageModelGpuSupport`, `InputPointerSource_SystemEngineDPIOffset`, `WinUI_TextCursorIndicatorForEmptyTextControl`, `Xaml_OptimizeApplyStylesApplyTemplate`, `Window_DispatcherQueueAfterXamlShutdown` e `LanguageModel_StreamingAndHostExitRecovery`. As notas marcam como `N/A` mudança de import ARM64EC e valor padrão XAML de ScrollBar. |

As notas de cada versão estão na [página oficial de release notes do Windows App SDK 2.0](https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/release-notes/windows-app-sdk-2-0), que reúne também as notas das versões posteriores. A mudança de SemVer e o ML estão nas seções 2.0; a mudança de TitleBar está nas notas de 2.1.3; o comportamento de `DISABLE_XAML_GENERATED_MAIN` está nas notas de 2.3.1; e os IDs de compatibilidade estão nos blocos `RuntimeCompatibilityChange` de cada release. IDs específicos de funcionalidades não usadas pelo app são registrados como mudanças do SDK, não como defeitos observados no WinProvision.

## Compilação e testes

Build inicial após trocar o pacote sem limpar intermediários falhou com `CS0759` em `src/WinProvision.Store/obj/.../App.g.cs`: declaração gerada de método parcial sem definição correspondente. O XAML compiler também emitiu `WMC1509` e erros de tipos XAML não resolvidos em cascata porque a assembly local não foi produzida. Classe do problema: intermediários gerados obsoletos/inconsistentes após atualização major do compilador XAML. A limpeza dos outputs gerados e rebuild resolveu o grupo de erros sem mudança de código-fonte, supressão ou condição por RID.

Resumo literal das quatro compilações de solução (a saída completa está nos logs locais da execução):

```text
BASELINE Debug x64:   61 Aviso(s) | 0 Erro(s) | Tempo Decorrido 00:01:25.78
ATUALIZADO Debug x64: 61 Aviso(s) | 0 Erro(s) | Tempo Decorrido 00:01:11.60
BASELINE Release x64:   163 Aviso(s) | 0 Erro(s) | Tempo Decorrido 00:01:05.70
ATUALIZADO Release x64: 163 Aviso(s) | 0 Erro(s) | Tempo Decorrido 00:01:04.75
```

Comandos usados: `dotnet clean WinProvision.Store.sln -c <Debug|Release> -p:Platform=x64 -v:q` e `dotnet build WinProvision.Store.sln -c <Debug|Release> -p:Platform=x64 -v:minimal`. O baseline de Debug confere com 0 erros/61 avisos informado; Release já tinha 163 avisos, não 61. Os projetos de teste que integram a solução compilaram junto com os builds. Não executei os testes. Não alterei nem tentei corrigir `NETSDK1151` ou o harness Smoke, conforme solicitado.

## Publish e abertura do EXE

Publish AOT Release x64 executado em `artifacts/publish/win-x64` após garantir que a pasta não existia. O EXE foi criado em 19/11/2026 e aberto: `WaitForInputIdle=True`, `HasExited=False` após 12 segundos, janela principal `WinProvision Store` (handle não zero). A instância foi fechada normalmente ao terminar a verificação.

| Medida | Baseline SDK 1.8 | SDK 2.7.0 | Diferença |
|---|---:|---:|---:|
| EXE | 41.906.176 bytes | 41.915.904 bytes | +9.728 bytes |
| Arquivos no publish | 520 | 528 | +8 |
| Tamanho total do publish | 183.751.235 bytes | 202.365.659 bytes | +18.614.424 bytes (+10,13%) |
| Timestamp UTC do EXE | 2026-11-19 23:18:03.4310099Z | 2026-11-19 23:32:12.6643525Z | Novo publish confirmado |

Os artefatos do baseline foram publicados sob `%TEMP%\WinProvision-WindowsAppSDK-Upgrade\baseline-publish`; o resultado atual está em `artifacts/publish/win-x64`. Não existe instalador encontrado no repositório, então o tamanho do instalador antes/depois **não foi verificável**.

## Não verificado / limites

- Não medi um instalador: não encontrei fonte nem artefato Inno Setup.
- Não testei a arquitetura `win-arm64` nem Windows 10 em máquina/VM distinta.
- Não naveguei por todas as páginas, não executei a suíte de testes e não testei os projetos independentes fora dos builds da solução.
- A lista de mudanças de runtime resume os IDs registrados nas notas oficiais; não implica que todas as funcionalidades correspondentes sejam usadas pelo app.
- Os logs completos de build ficaram no diretório temporário da máquina durante a validação; este relatório preserva os resumos literais de resultado e as evidências relevantes.
