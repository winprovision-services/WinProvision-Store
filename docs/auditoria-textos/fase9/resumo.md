# Fase 9 — ponto de parada

Execução parcial na branch `icones-padronizacao-wip`. Commit ao final registra Conta/backup e a data de demonstração de Provisionamento. Gerenciadores/logs não foram migrados; Configurações foi somente mapeada.

## Parte 1 — pendências

- WMC1510 após rebuild limpo em `cb13a2e` e `1206153`: ambos têm 35 únicos por arquivo+linha e 39 por arquivo+linha+coluna. Os quatro excedentes (NoticeBar.xaml:23; OfficePreferencesPage.xaml:56, :59, :62) são colunas distintas nas mesmas quatro linhas e aparecem nos dois commits. A Fase 7c não introduziu os quatro.
- Fase 8 removeu 20 avisos únicos; os 20 eram de `OfficePreferencesPage.xaml`. No rebuild limpo atual: 15 únicos (32 ocorrências), todos em `Controls/NoticeBar.xaml` (7), `Controls/SettingsNavigationCard.xaml` (5) e `MainWindow.xaml` (3). Nenhum em Conta ou Provisionamento.
- Ignorados: `WinGetComEnvironmentTests.In_process_activation_searches_the_catalog_without_package_identity` e `Explicit_versions_with_cli_installer_also_have_a_com_installer` (condicionais a `WINPROVISION_COM_INTEGRATION=1` e `win-x64`); `WinGetHostManifestTests.Windows_compatibility_is_declared_by_each_executable_in_the_inventory` (condicional a `WINPROVISION_HOST_MANIFEST_CASES`); `PackageManagerCatalogTests.EmbeddedManagerSvgAssetsResolveToSvgUris` (skip explícito preexistente, não condicional).
- LAN: o usuário informa o protocolo. `SettingsPage.xaml:503` recebe o endereço; `LanTransportSecurity.cs:32` valida uma URI absoluta cujo esquema é `http`. Portanto, o caso “se não digitar o protocolo” não se aplica. O exemplo `192.168.1.20:8080` continua como dica não traduzida (`SettingsPage.xaml:503`).
- Provisionamento: a prévia do Windows é parte da página visível, não apenas dado de teste. Seus rótulos textuais já vinham do catálogo `provisioning`; marcas como “Edge” e “Microsoft Edge” continuam como marcas. Os dias de exemplo `18–31` eram literais visíveis em `ProvisioningPage.xaml:176`; agora são formatados por cultura em `ProvisioningViewModel` e ligados à tela. Não foi necessário criar texto de catálogo para números de calendário.
- Office: não localizei literal comum restante na página migrada. Nomes de plano/aplicativos são fornecidos por `OfficePlan.DisplayName` e `OfficeAppCatalog` (`src/WinProvision.Core/Models/Office/OfficePlan.cs:23` e `OfficeCatalogRuntime.Current.Apps`, `OfficeViewModel.cs:215–235`); são dados externos/marcas.

## Parte 2 — migração executada

| Área/texto | Antes | Depois |
|---|---:|---:|
| Conta e backup: atributos de texto estáticos em `AccountSyncPage.xaml` | 29 literais | 1 URL fixa (`github.com/login/device`); rótulos e ações via `ICopyProvider` |
| Conta e backup: estados, confirmações, erros, contagens e datas | mensagens montadas/literais no ViewModel e code-behind | 101 entradas pt-BR e 101 en-US (`account.*` e `empty.account.backups.*`); datas/números formatados pelo idioma |
| Prévia de calendário de Provisionamento | 2 linhas numéricas literais | 2 propriedades formatadas pela cultura ativa |

- `AccountSyncViewModel`, `AccountSyncPage.xaml(.cs)` e `CloudBackupFileRow` usam o `ICopyProvider` e `Describe.EmptyState("account.backups")` já existentes. Estados de rede reutilizam `OperationCopy.NetworkFailure()`; falha genérica reutiliza `OperationCopy.Failure(Unknown)`. Sem novo mecanismo de entrega.
- Mensagens brutas de exceção e erros de resposta da nuvem não vão mais ao texto comum. O identificador Gist e os detalhes de ID/origem de aplicativo não são mostrados na linha comum. O nome do arquivo e a descrição fornecida pelo backup continuam sendo dados de backup; o caminho local da exportação mostra só o nome do arquivo.
- Catálogos: 101 chaves por idioma, com 99 `account.*` e duas `empty.account.backups.*`. Reuso de `error.network`, `operation.failed`, `ICopyProvider` e `Describe.EmptyState`. A troca de idioma notifica a tela e recompõe as linhas.
- Termos visíveis mantidos: nome/URL do GitHub e nome de usuário conectado, por identificarem a conta/serviço; não são credenciais. Token de acesso e caminho completo não são exibidos. Nomes de marcas do preview do Windows ficam fora do catálogo.
- Não iniciada: migração de Gerenciadores e logs. Nenhum texto dessas telas foi alterado. A área `managers` não foi adicionada ao carregador.

## Parte 3 — mapa de Configurações (somente leitura)

Contagem de slots visíveis por painel em `SettingsPage.xaml`; cada binding/template foi contado uma vez, sem multiplicar linhas repetidas. São slots, não textos únicos.

| Seção | Slots | Arquivos principais | Termos técnicos visíveis (exemplos) |
|---|---:|---|---|
| Geral | 14 | `SettingsPage.xaml`; `SettingsViewModel.General.cs`; `Assets/elevation-settings.json`; `Assets/Localization/elevation-settings.pt-BR.json` | CLI, cache, atualização automática |
| Interface | 23 | `SettingsPage.xaml`; `SettingsViewModel.cs` | material da janela, tema, página inicial |
| Provisionamento | 4 | `SettingsPage.xaml`; `ProvisioningViewModel.cs` | perfil do Windows, plano de energia |
| Elevator | 23 | `SettingsPage.xaml`; `SettingsViewModel.Elevation.cs`; catálogo de configuração e avisos | Elevator, UAC, SHA-256, worker, argumentos |
| Desenvolvedor | 89 | `SettingsPage.xaml`; `SettingsViewModel.Lan.cs`; `Assets/notices.json`; `Assets/Localization/notices.pt-BR.json` | HTTP, IP, porta, token, servidor, URI, SHA-256, `Zone.Identifier`, comandos e registros |
| Manutenção | 16 | `SettingsPage.xaml`; `SettingsViewModel.Maintenance.cs`; catálogo de configuração | tarefa em segundo plano, intervalo, horário, cache |
| Notificações | 16 | `SettingsPage.xaml`; `SettingsViewModel.cs`; catálogo de configuração | notificações do Windows, Não incomodar, gravidade |
| Execução | 13 | `SettingsPage.xaml`; `SettingsViewModel.Execution.cs`; catálogo de configuração | WinGet CLI/COM, escopo, argumentos, instalador |
| Operações | 15 | `SettingsPage.xaml`; `SettingsViewModel.Operations.cs`; `SettingsViewModel.Portability.cs` | lote, downloads, instalação, atualização, cache |

- Divisão de fases por slots observados: Geral + Interface + Provisionamento + Elevator = 64; Manutenção + Notificações + Execução + Operações = 60; Desenvolvedor = 89. O último fica isolado por concentrar configuração de rede, dados de autenticação e informação de execução.
- Rótulos/títulos acima de quatro palavras confirmados no XAML ou catálogo: navegação “Autorizações, elevação de operações e integridade do WinProvision Elevator”; Elevator “Permitir pedidos de administrador pelo Elevator”, “Permitir argumentos silenciosos informados manualmente”, “Aceitar argumentos silenciosos de fontes externas” e “Caminho, versão e última verificação”; Geral “Atualizar o WinProvision Store automaticamente”; Manutenção/Cache “Limite de espaço para imagens baixadas”; Operações “Avisar se o domínio do instalador mudar”. A busca também expõe descrições longas de categorias em `SettingsPage.xaml:77–124`.
- Confirmações/avisos longos confirmados: limpeza de instaladores com tamanho e quantidade (`SettingsViewModel.Cache.cs:232`); ativação de preferências de risco com aviso do catálogo (`SettingsViewModel.Elevation.cs:190–193`); instalação LAN com contagem e itens sem assinatura (`SettingsViewModel.Lan.cs:876–882`); aplicação da atualização do app (`SettingsViewModel.Operations.cs:222–225`); importação de configurações portáteis (`SettingsViewModel.Portability.cs:61–65`). Há ainda avisos dinâmicos de risco do catálogo em `SettingsPage.xaml:278–298, 378–419, 729`.

## Validação, cobertura e pendências

- Debug x64: build concluído, 0 avisos/erros. Release Native AOT: publicação concluída em `%TEMP%\WinProvision-Fase9-AOT\WinProvision.Store.exe`; processo publicado iniciou e permaneceu ativo. Conferência visual não automatizada.
- Testes da solução: 1.855 aprovados, 4 ignorados, 1 falha conhecida de arquitetura COM (`WinGetComArchitectureTests.WinGetComProjectionTypesAreConfinedToProviderExceptStoreAotMetadata`). Baseline informado: 1.854 aprovados; acréscimo líquido: um teste dirigido da tela Conta. O teste de literal detectou mutação temporária e identificou arquivo/texto; XAML restaurado.
- Catálogos pt-BR/en-US foram lidos e validados como JSON objeto não vazio; cópia/exportação de detalhes técnicos mantém a redação de dados sensíveis coberta pelos testes existentes. Nenhum lock file ou RID foi alterado.
- Conferir manualmente: conexão e desconexão da conta; códigos de autorização; estado vazio e lista de backups; importação/exclusão e confirmações; datas/plurais; troca pt-BR/en-US sem reiniciar; prévia de calendário do Provisionamento.
- Ponto limpo: falta migrar Gerenciadores/logs, executar mutações nessas áreas e validar manualmente a interface AOT. Configurações não foi alterada. Não verifiquei operações reais de rede/backup em conta GitHub.

