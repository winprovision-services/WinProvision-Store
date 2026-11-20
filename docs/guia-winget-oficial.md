# Guia oficial WinGet CLI e API COM

**Referência fixada:** winget-cli v1.29.380, commit 000f6b55151cb0f1afd2933bb54c62a4724b9ca8 (21/09/2026). A documentação Microsoft Learn pode avançar independentemente dessa tag; opções de página só entram em implementação quando confirmadas na release. Divergência de versão fica como HIPÓTESE até verificação no binário/tag.

Fontes: [release/tag](https://github.com/microsoft/winget-cli/releases/tag/v1.29.380), [commit SHA](https://github.com/microsoft/winget-cli/commit/000f6b55151cb0f1afd2933bb54c62a4724b9ca8), [lista de comandos](https://learn.microsoft.com/en-us/windows/package-manager/winget/), [retornos CLI v1.29.380](https://github.com/microsoft/winget-cli/blob/v1.29.380/doc/windows/package-manager/winget/returnCodes.md), [IDL COM v1.29.380](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/Microsoft.Management.Deployment/PackageManager.idl), [especificação COM](https://github.com/microsoft/winget-cli/blob/v1.29.380/doc/specs/%23888%20-%20Com%20Api.md).

## WinGet CLI

Opções globais publicadas: --version, --info, --help/-?, --wait, --logs/--open-logs, --verbose/--verbose-logs, --nowarn/--ignore-warnings, --disable-interactivity, --proxy, --no-proxy. As páginas de comando repetem opções globais aceitas. Argumentos devem ser transmitidos como tokens; não concatenar strings. A documentação consultada não declara JSON universal para todas as saídas; texto localizado não será interpretado como contrato.

Links por função: [install](https://learn.microsoft.com/en-us/windows/package-manager/winget/install), [show](https://learn.microsoft.com/en-us/windows/package-manager/winget/show), [source](https://learn.microsoft.com/en-us/windows/package-manager/winget/source), [search](https://learn.microsoft.com/en-us/windows/package-manager/winget/search), [list](https://learn.microsoft.com/en-us/windows/package-manager/winget/list), [upgrade](https://learn.microsoft.com/en-us/windows/package-manager/winget/upgrade), [uninstall](https://learn.microsoft.com/en-us/windows/package-manager/winget/uninstall), [hash](https://learn.microsoft.com/en-us/windows/package-manager/winget/hash), [validate](https://learn.microsoft.com/en-us/windows/package-manager/winget/validate), [settings](https://learn.microsoft.com/en-us/windows/package-manager/winget/settings), [features](https://learn.microsoft.com/en-us/windows/package-manager/winget/features), [export](https://learn.microsoft.com/en-us/windows/package-manager/winget/export), [import](https://learn.microsoft.com/en-us/windows/package-manager/winget/import), [pin](https://learn.microsoft.com/en-us/windows/package-manager/winget/pinning), [configure](https://learn.microsoft.com/en-us/windows/package-manager/winget/configure), [download](https://learn.microsoft.com/en-us/windows/package-manager/winget/download), [repair](https://learn.microsoft.com/en-us/windows/package-manager/winget/repair).

| Função | Comando/argumentos | Opções funcionais publicadas | Resultado e estado |
|---|---|---|---|
| Search | search [query] | id, name, moniker, tag, command, source, count, exact, header, autenticação, versions, acordos. | SUPORTADO; saída tabelada. JSON universal não documentado. |
| Show | show [query] | Identidade, versão, fonte, exato, locale, autenticação/header e acordos da página oficial. | SUPORTADO; texto; cotejar flags exatas com tag antes de implementar. |
| List | list [query] | ID/name/moniker, source, versão, scope, arquitetura, upgrades/unknown, exact/count e autenticação da página. | SUPORTADO; tabela textual. |
| Install | install [query] ou manifesto local | ID/name/moniker/version/source/exact; arquitetura/scope/local; tipo instalador; interactive/silent; custom/override/log; hash; reboot/dependencies; acordos; locale/header/auth; force/uninstall-previous. | SUPORTADO; processo pode retornar código WinGet ou código do instalador. |
| Upgrade/descoberta | upgrade [query], ou sem query para listar; --all/recurse para executar em lote | Manifesto; identidade/version/source/exact; interactive/silent; purge/log/custom/override/location/scope/architecture/type/locale; hash/reboot/dependencies; acordos/header/auth; unknown/pinned/uninstall-previous/force. | SUPORTADO; códigos sem partição completa por operação na fonte global. |
| Uninstall | uninstall [query] | Manifesto; ID/name/moniker/product-code/version/source/exact; interactive/silent; log/force/purge; header/auth e acordos listados pela página. | SUPORTADO; código do processo e eventualmente do desinstalador. |
| Source | source add/edit/list/update/remove/reset/export | Subcomandos separados; name, arg, type, trust-level, explicit, force, header, accept-source-agreements. Add/remove/reset podem requerer administrador. | SUPORTADO; export grava JSON, list é texto. |
| Hash | hash [caminho] | Modo de hash/submissão conforme página. | SUPORTADO; SHA-256 e saída textual. Caminho é entrada variável. |
| Validate | validate --manifest [caminho] | Arquivo/manifesto e parâmetros descritos na página. | SUPORTADO; diagnósticos textuais. |
| Settings | settings | Ações documentadas para abrir/editar arquivo e habilitar/desabilitar opções. | SUPORTADO como administração do cliente; não equivale a API COM settings. |
| Features | features | List/help conforme página. | SUPORTADO; status textual. |
| Export | export --output [arquivo] | include-versions e demais flags da página. | SUPORTADO; manifesto JSON. |
| Import | import --import-file [arquivo] | ignore-versions, ignore-unavailable, accept-source/package-agreements e flags da página. | SUPORTADO; pacotes processados em sequência. |
| Pin | pin add/list/remove | identidade e modos version/range/exclude descritos pela página. | SUPORTADO; saída textual. |
| Configure | configure [arquivo] | arquivo, acordos de configuração e force/policy conforme página. | SUPORTADO; fluxo DSC. |
| Download | download [query] | ID/name/version/source/exact, architecture/platform, download-directory, skip-license, dependências, locale/header/auth/agreement conforme página. | SUPORTADO; baixa installer/dependências/licença conforme caso. Relação posterior com install não confirmada. |
| Repair | repair [query] | Manifesto, ID/name/moniker/product-code/version/architecture/scope/source; interactive/silent/log; malware scan, acordos, locale/header conforme página. | SUPORTADO; erro pode vir do reparador. |
| DSC v3 | dscv3 e recursos/subcomandos | HIPÓTESE: página geral atual lista o comando, mas a presença e opções no binário v1.29.380 não foram confirmadas. | Não implementar até confirmação para tag fixada. |

Esses resumos identificam cada família de parâmetros. A tabela completa vinculada em cada página é normativa: opções entram no descritor somente após comparação com v1.29.380. Todas as opções globais aplicáveis também devem ser representadas. Exemplos reais das páginas Microsoft não são fixtures.

## Códigos CLI

A fonte versionada returnCodes.md contém o catálogo global de HRESULTs; ela própria informa ser gerada por winget error --output. Não fornece uma lista exaustiva de códigos por função. O processo também pode devolver código próprio de instalador, cujo domínio é externo e não pode ser enumerado universalmente.

| Domínio/operação | Conjunto e categoria neutra | Fonte |
|---|---|---|
| HRESULT WinGet, todas as operações | Conjunto global integral da tag; categoria conforme símbolo/descrição oficial; preservar símbolo, inteiro e domínio. Sem atribuição por comando quando fonte não atribui. | [returnCodes.md v1.29.380](https://github.com/microsoft/winget-cli/blob/v1.29.380/doc/windows/package-manager/winget/returnCodes.md). |
| Resultado de instalador/desinstalador/reparador | Código bruto no domínio do instalador; categoria InstallerFailure, sem inventar nomes/códigos WinGet. | Mesma tabela e observação de códigos dependentes de tecnologia; IDL COM expõe esses valores como InstallerErrorCode etc. |
| Processo não iniciado/cancelado | Resultado do adapter de processo, não HRESULT WinGet; preservar código/erro do processo. | .NET Process API. |
| Valor fora das tabelas aprovadas | Unknown explícito com domínio e inteiro preservados; nunca sucesso ou categoria default. | Regra de contrato deste projeto. |

O snapshot integral versionado da tabela deve ser consumido pelos testes e falhar quando faltar mapeamento. A fonte não permite falsamente declarar código específico de cada comando; essa limitação fica explícita.

## API COM — IDL v1.29.380

Fonte: [PackageManager.idl, tag fixa](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/Microsoft.Management.Deployment/PackageManager.idl). A página Microsoft Learn legada de Windows Package Manager COM descreve outra superfície; não substitui o IDL de WinGet.

| Função | Método/entrada | Resultado completo documentado e comportamento |
|---|---|---|
| Catálogo/conexão | PackageManager.GetPackageCatalogs, GetPredefinedPackageCatalog, GetLocalPackageCatalog, GetPackageCatalogByName, CreateCompositePackageCatalog; PackageCatalog.Connect/ConnectAsync. | ConnectResultStatus: Ok, CatalogError, SourceAgreementsNotAccepted. |
| Busca | PackageCatalog.FindPackages/FindPackagesAsync(FindPackagesOptions), selectors/filters/result limit. | FindPackagesResultStatus: Ok, BlockedByPolicy, CatalogError, InternalError, InvalidOptions, AuthenticationError, AccessDenied. Retorna Matches, WasLimitExceeded e, em contrato posterior, ExtendedErrorCode. |
| Detalhes/versões | CatalogPackage Id/Name/InstalledVersion/AvailableVersions/DefaultInstallVersion/GetPackageVersionInfo/IsUpdateAvailable; PackageVersionInfo metadados e GetApplicableInstaller. | Não há método COM chamado show; getters e erros HRESULT compõem a consulta. |
| Estado instalado | CatalogPackage.InstalledVersion; CheckInstalledStatus/Async e InstalledStatusType. | CheckInstalledStatusResultStatus: Ok, InternalError; cada InstalledStatus contém HRESULT. Não prova enumeração universal de instalados. |
| Instalar | PackageManager.InstallPackageAsync(CatalogPackage, InstallOptions). | InstallResultStatus: Ok, BlockedByPolicy, CatalogError, InternalError, InvalidOptions, DownloadError, InstallError, ManifestError, NoApplicableInstallers, NoApplicableUpgrade, PackageAgreementsNotAccepted. Também ExtendedErrorCode, InstallerErrorCode em InstallError e RebootRequired. |
| Upgrade | PackageManager.UpgradePackageAsync(CatalogPackage, InstallOptions). | InstallResult e o enum completo de Install. |
| Desinstalar | UninstallPackageAsync(CatalogPackage, UninstallOptions). | UninstallResultStatus: Ok, BlockedByPolicy, CatalogError, InternalError, InvalidOptions, UninstallError, ManifestError; ExtendedErrorCode, UninstallerErrorCode, RebootRequired. |
| Download | DownloadPackageAsync(CatalogPackage, DownloadOptions). | DownloadResultStatus: Ok, BlockedByPolicy, CatalogError, InternalError, InvalidOptions, DownloadError, ManifestError, NoApplicableInstallers, PackageAgreementsNotAccepted; ExtendedErrorCode. Contrato 7. |
| Repair | RepairPackageAsync(CatalogPackage, RepairOptions). | RepairResultStatus: Ok, BlockedByPolicy, CatalogError, DownloadError, InternalError, InvalidOptions, RepairError, ManifestError, NoApplicableRepairer, PackageAgreementsNotAccepted; ExtendedErrorCode, RepairerErrorCode, RebootRequired. Contrato 11; IDL registra limitação V1 para enum nativo original. |
| Atualizar fonte/catálogo | RefreshPackageCatalogAsync. | RefreshPackageCatalogStatus: Ok, GroupPolicyError, CatalogError, InternalError. |
| Adicionar catálogo | AddPackageCatalogAsync(AddPackageCatalogOptions). | AddPackageCatalogStatus: Ok, GroupPolicyError, CatalogError, InternalError, InvalidOptions, AccessDenied, AuthenticationError. |
| Remover catálogo | RemovePackageCatalogAsync(RemovePackageCatalogOptions). | RemovePackageCatalogStatus: Ok, GroupPolicyError, CatalogError, InternalError, AccessDenied, InvalidOptions. |
| Editar catálogo | EditPackageCatalog(EditPackageCatalogOptions). | EditPackageCatalogStatus: Ok, GroupPolicyError, CatalogError, InternalError, AccessDenied, InvalidOptions. |
| Preferências da API | PackageManagerSettings.SetCallerIdentifier, SetStateIdentifier, SetUserSettings. | Boolean/HRESULT; não é equivalente a CLI settings. |
| Progresso/lifecycle | GetInstallProgress, GetUninstallProgress, GetDownloadProgress e operações assíncronas com progresso. | Progresso e cancelamento têm fases descritas no IDL; COM pode indicar bytes somente quando o próprio WinGet baixa. |

Valores de enums e opções completas são os declarados no IDL vinculado. Versão mínima por enum tem atributo contract no IDL; suporte real precisa consultar WindowsPackageManagerContract no runtime. Nunca afirmar suporte universal por ler apenas o IDL de uma versão.

### Funções CLI sem equivalente COM

Busca negativa no IDL integral da tag: não há métodos/runtimeclasses para importar/exportar manifesto WinGet, pins, configuração DSC, hash de arquivo, validação de manifesto de submissão, ou settings/features/help/version/info do executável. Portanto cada capacidade correspondente fica ausente da pasta COM; não emular. Essa evidência é a superfície completa publicada no IDL e na spec COM. A ausência de método não prova inexistência de funcionalidade em versões futuras.

## Categorias neutras e cobertura

Categorias: Success, PrivilegeInsufficient/AccessDenied, Cancelled, AlreadyInstalled, NotInstalled, NothingApplicable, UnsupportedOption, InvalidRequest, AmbiguousMatch, PackageNotFound, CatalogOrSourceFailure, NetworkFailure, DownloadFailure, IntegrityFailure, ManifestFailure, PolicyBlocked, AgreementRequired, AuthenticationRequired, NoApplicableInstaller, NoApplicableUpgrade, InstallerFailure, RebootRequired, InternalFailure, Unknown. HRESULT estendido e códigos de instalador são campos distintos do enum status; reboot é booleano quando o IDL o fornece.

Teste por tabela: comparar conjunto do snapshot CLI e cada enum COM por operação com conjunto de mapeamentos; falhar em valor sem categoria/fonte, duplicidade de mapeamento incompatível, categoria de sucesso para erro, perda de raw code ou valor desconhecido não rotulado Unknown. Entradas de teste devem ser geradas e sintéticas.

## Dúvidas documentais pendentes

1. Learn não está fixado à mesma tag CLI. Pergunta: comparar cada opção com binário v1.29.380 antes de habilitar o descritor? Evidência: documentação rolling versus release fixa.
2. A tabela CLI é global, não por função, e não enumera códigos privados de cada instalador. Pergunta: catálogo global + código bruto de instalador como domínios separados satisfaz cobertura sem atribuir códigos a operações sem evidência?
3. Não há prova documental de que o artefato de download CLI/COM seja entrada de instalação subsequente. Pergunta: tratar download como operação autônoma por motor enquanto a integração com Install fica pendente?
4. dscv3 aparece na página atual, mas disponibilidade no executável fixado é HIPÓTESE. Pergunta: excluir da tag ou exigir versão mais nova explicitamente aprovada?
5. COM expõe versões contratuais. Pergunta: qual baseline de contrato Windows/App Installer será suportada? Gate runtime por versão do contrato é obrigatório antes de anunciar operação.
