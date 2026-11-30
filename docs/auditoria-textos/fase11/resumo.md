# Fase 11 — varredura e textos comuns

## Parte 1 — medições

- Suíte completa, três execuções: em cada uma, 1.858 aprovados, 1 falha e 4 ignorados. Única falha em todas: `WinGetComArchitectureTests.WinGetComProjectionTypesAreConfinedToProviderExceptStoreAotMetadata`.
- Inspeção parametrizada `InstallerInspectionIntegrationTests.RealPeManifestHasTypeSpecificSemantics`: 0 falhas nas três execuções. Não é `TimeoutReturnsUnknownAndLateReadIsObservedAndDisposed` (0/3). Na medição anterior da Fase 10, a primeira falhou uma vez e o teste isolado passou.
- Ignorados: `Windows_compatibility_is_declared_by_each_executable_in_the_inventory` (condicional a `WINPROVISION_HOST_MANIFEST_CASES`); `In_process_activation_searches_the_catalog_without_package_identity` e `Explicit_versions_with_cli_installer_also_have_a_com_installer` (condicionais a `WINPROVISION_COM_INTEGRATION=1` e win-x64); `EmbeddedManagerSvgAssetsResolveToSvgUris` (skip fixo).
- Resíduos: LAN pede URI com protocolo e mostra exemplo `192.168.1.20:8080` (`Views/SettingsPage.xaml:503`); atividade menciona HTTP (`:469`). Provisionamento mostra Edge/Microsoft Edge (`Views/ProvisioningPage.xaml:138,163,170,192`). Conta mostra link/código/login (`Views/AccountSyncPage.xaml:56,59,89`). Gerenciadores mostra marcas Office/WinProvision API (`Views/PackageManagersPage.xaml:227,229,463,465`) e exemplo de URL (`Views/PackageManagersPage.xaml.cs:109`). Conteúdo de Office permanece dado externo do catálogo (`ViewModels/OfficeViewModel.cs`). Configurações não foram migradas.

## Parte 2 — varredura

- 576/576 arquivos-fonte C#/XAML de `src` lidos; 1.401 achados, 0 erros de leitura; 885 achados fora do inventário original (comparação exata de caminho e valor após remoção das aspas externas de literal C#). O scanner é lexical: propriedades/elementos XAML de texto e sinks/argumentos de apresentação em C#; bindings sem origem demonstrada ficam não confirmados.
- Categorias (denominador: 1.401 achados): visível 676; técnico interno 4; log/saída bruta 10; marca/produto 34; dado externo 49; não confirmado 628.
- Por área: Configurações 388; Detalhes 211; Provisionamento 155; Gerenciadores 137; Coleções 94; Fila/Histórico 75; Atualizações 72; Conta/backup 58; Descobrir 51; Office 52; Serviços/apresentação 35; LAN 24; Janela/navegação 22; Instalados 20; Sobre 9; componentes compartilhados 10; NoticeBar 7; app/infraestrutura 5.
- Exceções permanentes candidatas (propostas, não aplicadas): nomes de marcas/produtos; conteúdo de logs e saída bruta; valores externos de catálogo/curadoria, conta e dados fornecidos pelo usuário. A classificação lexical deve ser revisada nos 628 não confirmados antes de tornar exceções automáticas.

## Parte 3 — textos comuns

- Reunidos em `common.*` rótulos repetidos de Cancelar (6 variantes de chave) e Fechar (4); removidas 10 variantes antigas em cada idioma (20 entradas de catálogo). `common.json` tem 11 textos por idioma e `common` foi registrado no carregador. Diálogos padrão, tipos de arquivo e ações comuns agora consultam `ICopyProvider`.
- A guarda de literais foi ampliada para componentes compartilhados; mutação temporária em `PresentationService.cs` falhou nomeando arquivo e literal e foi revertida. Os demais testes dirigidos por dados continuam no escopo.
- WMC1510: 5 antes e 5 depois (aviso único por arquivo/linha), todos em `Controls/SettingsNavigationCard.xaml:10,11,18,19,21`; não migrados.

## Validação

- Debug x64: compilação aprovada, 0 avisos e 0 erros.
- Testes finais: 1.858 aprovados, 1 falha conhecida de arquitetura COM e 4 ignorados; mesmos 1.858 aprovados do baseline informado. Nenhuma nova falha.
- Release Native AOT: publish limpo concluído; 5 WMC1510 únicos, todos em `SettingsNavigationCard.xaml`. `WinProvision.Store.exe` foi iniciado, permaneceu ativo por 8 s e encerrou normalmente. A interface não foi conferida visualmente.
- Decisões/limites: revisar os achados `nao_confirmado` e aprovar a lista de exceções; interface não foi conferida visualmente. O relatório lexical pode não capturar textos construídos por fluxos indiretos, recursos fora de `src` ou dados runtime.

