# Fase 1B — modularização independente dos motores WinGet

**Estado:** plano para avaliação do proprietário. Nenhuma implementação foi feita nesta revisão. A CLI própria continua suspensa até a migração dos workers. “WinGet CLI” significa o motor `winget.exe`; “CLI própria” significa o executável `WinProvision.Cli`.

## 1. Fontes e limites da evidência

O recorte das fontes do projeto WinGet fica fixado em **release `v1.29.380`**, publicada em 21/09/2026, commit `000f6b55151cb0f1afd2933bb54c62a4724b9ca8` (assinatura verificada na página de release). Não usar `master` como evidência versionada.

| Fonte primária | Uso neste plano |
|---|---|
| [Release v1.29.380](https://github.com/microsoft/winget-cli/releases/tag/v1.29.380) / [commit integral](https://github.com/microsoft/winget-cli/commit/000f6b55151cb0f1afd2933bb54c62a4724b9ca8) | Versão de referência, tag, data e SHA completo. |
| [Comandos e opções CLI](https://learn.microsoft.com/en-us/windows/package-manager/winget/) | Lista de comandos exposta pela documentação Microsoft. |
| [Documentação dos comandos](https://learn.microsoft.com/en-us/windows/package-manager/winget/) e páginas específicas linked ali (install, download, repair, search, show, etc.) | Semântica e opções publicadas de cada operação; a tabela abaixo não afirma paridade de opções entre motores. |
| [IDL `PackageManager.idl` em v1.29.380](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/Microsoft.Management.Deployment/PackageManager.idl) | Interfaces, métodos, enums e contratos da API COM usada pelo projeto. Ausência é verificada no IDL completo desta tag, não inferida do nome de uma interface. |
| [COM API spec #888 em v1.29.380](https://github.com/microsoft/winget-cli/blob/v1.29.380/doc/specs/%23888%20-%20Com%20Api.md) | Escopo/documentação de uso da API COM. |
| [Códigos WinGet CLI em v1.29.380](https://github.com/microsoft/winget-cli/blob/v1.29.380/doc/windows/package-manager/winget/returnCodes.md) | Catálogo global de códigos documentados. A fonte descreve códigos HRESULTs e códigos de instalador, mas não uma lista exaustiva e separada por cada comando. |
| [Download command](https://learn.microsoft.com/en-us/windows/package-manager/winget/download) | Download do instalador, dependências e, para Store, licença; destino e opções. |
| [Install command](https://learn.microsoft.com/en-us/windows/package-manager/winget/install) | Instalação por consulta ou manifesto YAML local; não documenta aceitar diretamente o arquivo retornado por `download` como entrada do comando install. |
| [COM API Microsoft Learn](https://learn.microsoft.com/en-us/windows/win32/appxpkg/windows-package-manager-com-api) | Página legada sobre Package Manager COM da plataforma. Não confundir com o WinGet COM IDL acima. |

**Precisão do inventário:** a documentação Microsoft lista `install`, `show`, `source`, `search`, `list`, `upgrade`, `uninstall`, `hash`, `validate`, `settings`, `features`, `export`, `import`, `pin`, `configure`, `download`, `repair` e `dscv3`, além de opções globais. Essa lista é documental e pode variar entre releases do cliente. O CLI também aceita opções globais; opções por comando devem ser inventariadas a partir das páginas oficiais de cada comando na implementação. “Não suportado” pela COM só será concluído após busca negativa no IDL versionado por interfaces, métodos, enums e cláusulas relevantes. Sem essa busca registrada, o estado é **HIPÓTESE**.

## 2. Matriz de capacidades por motor

`SUPORTADO` abaixo significa que existe operação expressa em documentação/API; **não** significa que todas as opções do outro motor ou todas as versões do Windows suportam o mesmo comportamento. `NÃO SUPORTADO` só fica confirmado com a busca negativa documentada no IDL `v1.29.380`. `HIPÓTESE` marca qualquer item que ainda não foi confrontado integralmente com a fonte fixa. Sem estado `partial`: capacidades compostas devem ser decompostas em operações atômicas e opções individuais.

| Operação documentada | WinGet CLI | WinGet COM | Evidência / observação |
|---|---|---|---|
| Busca de pacotes | SUPORTADO | SUPORTADO | CLI `search`; COM `PackageCatalog.FindPackagesAsync`. [CLI](https://learn.microsoft.com/en-us/windows/package-manager/winget/search), [IDL](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/Microsoft.Management.Deployment/PackageManager.idl). |
| Exibir informações/detalhes | SUPORTADO | SUPORTADO | CLI `show`; COM objetos de catálogo/versão no IDL. Confirmar equivalência campo a campo: HIPÓTESE. |
| Inventário de instalados | SUPORTADO | HIPÓTESE | CLI `list`; declarar ausência COM só após busca documentada de método no IDL. |
| Descobrir atualização de um pacote | SUPORTADO | SUPORTADO | CLI `upgrade`/consulta de versão; COM tem modelo de versão e operação de upgrade. A equivalência de seleção é HIPÓTESE. |
| Descobrir todas as atualizações | SUPORTADO | HIPÓTESE | CLI `upgrade` sem ID e saída correspondente; não afirmar método COM em lote sem cláusula IDL. |
| Instalar pacote | SUPORTADO | SUPORTADO | CLI `install`; COM `InstallPackageAsync`. |
| Atualizar pacote | SUPORTADO | SUPORTADO | CLI `upgrade`; COM `UpgradePackageAsync`. |
| Desinstalar pacote | SUPORTADO | SUPORTADO | CLI `uninstall`; COM `UninstallPackageAsync`. |
| Exportar lista/manifesto | SUPORTADO | HIPÓTESE | CLI `export`; declarar ausência COM só após busca integral no IDL. |
| Importar manifesto/lista | SUPORTADO | HIPÓTESE | CLI `import`; declarar ausência COM só após busca integral no IDL. |
| Baixar instalador/dependências | SUPORTADO | SUPORTADO | CLI `download`; IDL contém operação COM de download. Contrato de artefatos e consumo posterior ainda não resolvido. |
| Reparar aplicativo | SUPORTADO | SUPORTADO | CLI `repair`; IDL lista operação COM de repair. Versão disponível no Windows alvo precisa de teste. |
| Adicionar/editar/remover/atualizar fontes | SUPORTADO | HIPÓTESE | CLI `source`; granularizar cada ação e confrontar métodos do IDL antes de confirmar suporte/ausência COM. |
| Pins | SUPORTADO | HIPÓTESE | CLI `pin`; ausência COM requer busca integral no IDL. |
| Configuração DSC | SUPORTADO | HIPÓTESE | CLI `configure`; não atribuir esta função a COM sem método e semântica no IDL. |
| Hash de instalador | SUPORTADO | HIPÓTESE | CLI `hash`; ausência COM requer busca integral. |
| Validar manifesto | SUPORTADO | HIPÓTESE | CLI `validate`; ausência COM requer busca integral. |
| Settings/features/info/help/version | SUPORTADO | HIPÓTESE | Interface administrativa do cliente CLI; API COM não deve receber equivalência presumida. Classificar cada comando/opção separadamente. |
| DSC v3 resource commands | SUPORTADO | HIPÓTESE | Listado na página geral atual; confirmar presença no CLI `v1.29.380` e na documentação da versão antes de adoção. |

Esta matriz **não deve virar JSON central de política**. Cada módulo registra seu próprio descritor tipado com operações e opções suportadas. A orquestração consulta os descritores registrados antes do dispatch e, com política COM-primeiro, seleciona COM quando o módulo COM declara suporte integral à requisição; caso contrário seleciona CLI se declarado. Falha depois do dispatch não troca de motor. Opcionalmente, snapshots JSON dos descritores podem existir somente para teste de consistência/schema; não são fonte runtime de decisão.

### Códigos de resultado COM já confirmados no IDL fixado

Estes são membros nomeados documentados, não HRESULTs numéricos. O HRESULT permanece campo separado (`ExtendedErrorCode`). `InstallResult` e `UninstallResult` também expõem `RebootRequired`; `InstallerErrorCode`/`UninstallerErrorCode` só têm significado pelo instalador específico. [IDL, Install](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/Microsoft.Management.Deployment/PackageManager.idl#L2243-L2320), [Uninstall](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/Microsoft.Management.Deployment/PackageManager.idl#L2372-L2426), [Repair/Download](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/Microsoft.Management.Deployment/PackageManager.idl#L2476-L2613), [FindPackages](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/Microsoft.Management.Deployment/PackageManager.idl#L3398-L3461).

| Operação COM | Enum completo no IDL v1.29.380 | Categorias neutras candidatas (mapeamento a fechar por teste) |
|---|---|---|
| FindPackages | `Ok`, `BlockedByPolicy`, `CatalogError`, `InternalError`, `InvalidOptions`, `AuthenticationError`, `AccessDenied` (últimos dois contract 10) | Sucesso, política bloqueada, falha catálogo, falha interna, pedido inválido, autenticação requerida, acesso negado/privilégio insuficiente. |
| Install | `Ok`, `BlockedByPolicy`, `CatalogError`, `InternalError`, `InvalidOptions`, `DownloadError`, `InstallError`, `ManifestError`, `NoApplicableInstallers`, `NoApplicableUpgrade` (contract 4), `PackageAgreementsNotAccepted` (contract 6) | Sucesso, política, catálogo, interna, pedido inválido, download, instalador, manifesto, nada aplicável, nenhuma atualização aplicável, acordo requerido. `RebootRequired` é campo adicional. |
| Uninstall | `Ok`, `BlockedByPolicy`, `CatalogError`, `InternalError`, `InvalidOptions`, `UninstallError`, `ManifestError` | Sucesso, política, catálogo, interna, pedido inválido, desinstalador, manifesto. `RebootRequired` é campo adicional. |
| Repair | `Ok`, `BlockedByPolicy`, `CatalogError`, `DownloadError`, `InternalError`, `InvalidOptions`, `RepairError`, `ManifestError`, `NoApplicableRepairer`, `PackageAgreementsNotAccepted` | Sucesso, política, catálogo, download, interna, pedido inválido, reparador, manifesto, nada aplicável, acordo requerido. IDL comenta que enum de erro original não é implementado em V1. `RebootRequired` é campo adicional. |
| Download | `Ok`, `BlockedByPolicy`, `CatalogError`, `InternalError`, `InvalidOptions`, `DownloadError`, `ManifestError`, `NoApplicableInstallers`, `PackageAgreementsNotAccepted` | Sucesso, política, catálogo, interna, pedido inválido, download, manifesto, nada aplicável, acordo requerido. |
| Outras operações/métodos | Não transcritos nesta tabela porque a extração integral por interface não foi completada nesta revisão | Permanecem HIPÓTESE até inventário automatizado dos enums/resultados restantes no mesmo IDL. |

Essa tabela é parcial quanto à **superfície total da API COM**, mas completa para os cinco enums consultados acima. Não confundir “tabela de status COM” com HRESULTs numéricos: o teste tem de ler também valores/atributos HRESULT e exceções de projeção. Não há no IDL uma declaração textual que todos os COM status sejam códigos de processo CLI.

Opção pedida e não declarada pelo descritor resulta em `UnsupportedOption`, com dado bruto preservado. Não pode ser ignorada. As capacidades devem representar todas as opções documentadas por aquela operação, inclusive combinações incompatíveis declaradas pelo motor. A documentação pode mudar após a tag; atualizar a versão de referência é mudança explícita do plano e requer regenerar auditoria/testes.

## 3. Códigos, categorias neutras e cobertura

### Limite documental e estratégia

Não há evidência primária consultada de uma tabela **exaustiva de código por função CLI**. A página `returnCodes.md` v1.29.380 é catálogo global; não atribui necessariamente cada HRESULT a um comando. Além disso, o processo pode devolver erro do comando WinGet ou código próprio do instalador invocado. Por isso este plano não inventa tabela por operação nem presume códigos que não constam da fonte. No COM, os resultados são enums por operação no IDL, acompanhados de HRESULT/erro estendido e, em certos casos, erro nativo do instalador. O resultado `RebootRequired` é informação separada em resultados COM onde definido, não deve ser deduzido de um código genérico.

Antes da implementação, a tabela de referência gerada deve ter uma linha para cada combinação documentada `(motor, operação, domínio do código, valor bruto, membro/nome oficial, categoria neutra, fonte/linha ou seção)`. Para CLI, copiar/importar todos os códigos globais da tag e marcar atribuição por operação como “não especificada pela fonte”; para COM, extrair todos os membros dos enums aplicáveis e HRESULTs documentados. Códigos arbitrários produzidos por instaladores não são enumeráveis universalmente: classificá-los como `InstallerSpecificFailure` preservando o código bruto, sem chamá-los de códigos WinGet documentados.

### Categorias neutras mínimas

`Success`; `PrivilegeInsufficient`; `Cancelled`; `AlreadyInstalled`; `NotInstalled`; `NothingApplicable`; `UnsupportedOption`; `InvalidRequest`; `AmbiguousMatch`; `PackageNotFound`; `CatalogOrSourceFailure`; `NetworkFailure`; `DownloadFailure`; `IntegrityFailure`; `ManifestFailure`; `PolicyBlocked`; `AgreementRequired`; `AuthenticationRequired`; `NoApplicableInstaller`; `NoApplicableUpgrade`; `InstallerFailure`; `RebootRequired`; `InternalFailure`; `Unknown`. Cada valor de resultado inclui `RawCode` (domínio + inteiro sem sinal/sinal original), nome simbólico se documentado, operação, dados estruturados disponíveis e eventual status de reboot. `Unknown` é explícito e não é sucesso nem fallback.

### Teste dirigido por tabela

Para cada fonte versionada, o teste carrega tabela gerada/validada em build e compara conjuntos: cada enum/API status e cada código documentado têm exatamente um mapeamento; códigos duplicados ou sem categoria falham; código sem fonte falha; nenhum resultado desconhecido vira sucesso; erro de instalador mantém domínio separado; status COM de cada operação não pode ser mapeado por tabela de outra operação. Testes de casos representativos validam categorias, mas não substituem cobertura do conjunto. Saída CLI de texto não é fonte para classificar falha se houver código de saída estruturado.

**Pergunta não respondida pelas fontes:** uma tabela pública do WinGet CLI não fornece uma partição completa por comando nem enumera códigos de todo instalador. Proposta: tabela completa global da release + valores específicos retornados pelo processo como brutos, com categoria genérica documentada. Isso atende o requisito sem alegar uma relação por função que a Microsoft não publica; aguardar decisão do proprietário antes de fechar o formato.

## Regras de generalização

**Princípio:** módulo de motor executa sua função para qualquer pacote válido aceito pelo contrato e pelo motor. O módulo não inclui comportamento para um produto, editor ou URL individual. Cada regra abaixo tem enforcement previsto; essa proposta não afirma que os controles já existem.

| Regra | Aplicação | Mecanismo futuro de enforcement |
|---|---|---|
| A. Nenhum identificador, nome, editor, URL, caminho de instalação ou condição por esses dados no código dos módulos. | Valores específicos de pacote são dados, nunca fluxo de controle ou constante de módulo. | Teste que varre arquivos dos módulos e seus testes/fixtures procurando identificadores reais conhecidos, domínios, nomes/editors e caminhos. Analisador Roslyn adicional detecta comparação/branch com literais ou constantes de identidade do pacote. Exceções para nomes genéricos de campos e formatos não podem virar allowlist por pacote. |
| B. Ramificações só por valores definidos oficialmente pelo motor. | Permitidos valores como escopo, arquitetura, tipo de instalador, tipo de fonte, opção documentada e código/status de retorno. Cada branch aponta para página/IDL e versão de referência. | Analisador exige atributo/documentação de origem junto ao enum/mapeamento; teste compara enum e opções com fontes versionadas. Branch sobre strings/campos vindos de pedido só é permitido quando o schema/documentação do motor define esse domínio. |
| C. Proibidos listas de casos especiais, tabelas de exceção por pacote, valores que só se aplicam a um instalador e comentários justificando caso individual. | Uma situação nova deve ser expressa por comportamento geral/documentado ou por dado de entrada, não exceção para identidade individual. | Analisador de literais e revisão estática; teste procura tabelas de identidade/pacote e condicionais dentro dos módulos. Revisão de PR exige referência documental de toda exceção de algoritmo. |
| D. Dados variáveis por pacote vêm do pedido ou do manifesto. | URL, hash, caminho, versão, editor, escopo/arquitetura declarados são dados externos validados; módulo não os substitui por valor fixo. | Contratos tipados e validação de entrada/schema. Teste de propriedade altera dados sintéticos e confirma que o módulo usa o valor recebido sem depender de nome específico. |
| E. Testes usam dados sintéticos gerados. | Nenhum identificador de pacote real em testes, fontes de teste, snapshots ou fixtures. | Teste de repositório com dicionário de nomes/IDs/URLs de catálogos reais e padrões comuns; fixtures usam generator de IDs/nomes/URLs reservados para teste. Build de CI falha em hit não suprimível por comentário ou allowlist. |
| F. Novo caso de falha amplia tabela de códigos ou categoria neutra. | Não adicionar catch/if por produto ou resultado específico para ocultar falha. Código bruto desconhecido permanece `Unknown` até mapeamento documentado. | Teste dirigido por tabela confere cobertura total de códigos por operação e valida fonte/categoria única. Um novo resultado não mapeado falha o build/teste; mudança de categoria altera contrato e testes de consumidores. |

### Enforcement integrado

1. **Scanner de conteúdo:** examina todos os arquivos-fonte dos módulos, testes, snapshots e fixtures; compara IDs/names/editors/URLs de catálogos conhecidos, padrões de domínio e caminhos de instalação. Para dados sintéticos gerados, valida que identificadores são reservados para teste. A lista do scanner é corpus de detecção, nunca lista de exceções de código.
2. **Analisador de literais:** proíbe constantes/comparações textuais nos módulos exceto: valores de tabelas de retorno geradas a partir da fonte versionada; argumentos e valores enumerados oficialmente documentados; mensagens/diagnósticos que não controlam comportamento. A regra distingue dado de fluxo de controle por análise semântica Roslyn. Literais de URL, app, editor e caminho são banidos em qualquer caso.
3. **Teste de arquitetura:** verifica projeto, namespace e pasta por módulo; cada motor tem uma pasta exclusiva e subpastas para operações. Proíbe `Utilities`, `Common` ou outra pasta genérica sob a raiz de um motor. Verifica referências autorizadas por módulo e ausência de acesso a adapters, host, outro motor e identidade de pacote.
4. **Teste dirigido por tabela com geração:** para cada operação, produz entradas sintéticas válidas e inválidas e executa cada status/código bruto documentado. Gera também valores desconhecidos. Asserta categoria, preservação do código bruto, ausência de troca de motor e cobertura de opções; sem dados reais ou fixtures reais.

### Kernel ou duplicação: registro de decisão por elemento comum

O Kernel aceita somente conceitos sem negócio compartilhados por **três ou mais capacidades**, com regra de admissão testável. Valores comuns de resultado de Packages ficam em `Packages.Contracts`, não no Kernel. Para cada caso compartilhado, o ADR da fatia registra os consumidores e escolhe:

| Elemento comum proposto | Decisão inicial | Justificativa / condição |
|---|---|---|
| Primitivos de cancelamento/async e tipos BCL | Usar BCL; não copiar para Kernel | Tipos já padronizados pelo runtime e semântica não específica do produto. |
| Categorias/resultados de operação WinGet CLI e COM | Manter em `Packages.Contracts` | Compartilhados pelos dois módulos de uma capacidade, não por três capacidades; não satisfaz admissão no Kernel. |
| Parsers, seletores de pacote, comandos/opções e mapeadores de retorno | Não compartilhar; duplicação aceita entre motores se necessário | São semântica específica de motor/operação. Um “utilitário” comum criaria acoplamento e tabela de casos. |
| Código genérico candidato futuro | Kernel só após prova de uso por >=3 capacidades independentes e teste que rejeita admissão abaixo do limiar | Até satisfazer critério, duplicação local documentada é preferível a promover abstração prematura. |

## 4. Resultado CLI sem dependência do idioma

Prioridade do módulo CLI: (1) exit code bruto do processo; (2) arquivos/saídas estruturados **somente quando uma opção está documentada para aquele comando e versão**; (3) dados não estruturados permanecem texto bruto e não são usados como contrato estável para decidir categoria. Não foi encontrada na fonte geral evidência de uma opção universal `--output json` para todos os comandos. Portanto o plano não a pressupõe. Busca, show e list precisam de auditoria por comando para confirmar se há modo estruturado oficial na tag. Se não houver, a forma de obter dados neutros e independente de idioma fica como bloqueio arquitetural a decidir, sem parser baseado em frases traduzidas ou default silencioso.

O contrato de execução de processo é `ICommandProcess` no contrato do módulo CLI: vetor de argumentos, ambiente/cwd definidos pelo host, streams brutos, progresso, cancelamento e código integral do processo. O adaptador externo implementa a porta. A porta não contém informação de elevação, Worker, núcleo ou outro motor. Erro de processo (não iniciou, cancelado, timeout) é distinto do exit code do WinGet.

## 5. COM: API tipada ou porta neutra completa

| Alternativa | Vantagem | Custo / risco |
|---|---|---|
| **A. Módulo COM usa tipos `Microsoft.Management.Deployment`; adapter só ativa/gerencia ciclo de vida** | Menos DTOs e enums duplicados; fidelidade direta às versões do IDL. | O módulo passa a conhecer API de plataforma/WinRT e ativação fica parcialmente dentro do módulo; aumenta risco AOT/versão e enfraquece a regra uniforme de módulos dependentes só do próprio contrato. |
| **B. Porta neutra completa, adapter traduz COM** | O módulo só conhece `Packages.Com.Contracts`; activation, WinRT types, HRESULT e versões ficam no adapter. Testes do módulo não exigem COM. | Alguma duplicação de projeção de dados e mapeamento de status; risco de deriva se enums/fields forem mantidos manualmente. Pode ser reduzido gerando/verificando mapeamentos a partir do IDL fixo e modelando apenas os campos consumidos por operações públicas, sem copiar a API inteira. |

**Recomendação:** B, gerando/validando a projeção e cobertura de status a partir da versão do IDL aprovada. Projeto de módulo COM referencia só o contrato por capacidade; adaptador COM referencia o contrato e os tipos/API. Proibir no módulo `Microsoft.Management.Deployment`, WinRT/COM activation e HRESULTs específicos de infraestrutura; preservar os códigos brutos no contrato sem tipos COM. A decisão final de arquitetura continua do proprietário.

## 6. Fluxo de referência: instalar pacote sintético

1. Catálogo resolve a identidade/versão e declara, se conhecido, o escopo de elevação exigido pela instalação. Isso é dado da requisição, não uma decisão do módulo WinGet.
2. O núcleo futuro combina pedido e descritores. Decide COM antes de executar, exceto se o descritor COM não cobrir a requisição/opções; então escolhe CLI. Se o catálogo declarar que precisa de contexto elevado, núcleo/host chama Elevator **antes** de entregar o pedido. Módulo não recebe flag de elevação nem conhece o Elevator.
3. Sem declaração de elevação, o núcleo envia o pedido no contexto atual. Se o motor retornar acesso negado/privilégio insuficiente, o resultado bruto e categorizado volta. O núcleo pode construir um **novo pedido** em contexto autorizado, após política/consentimento; o módulo não repete e não troca de motor.
4. Em qualquer caso, erro após dispatch permanece erro daquele motor. Sem fallback, retry, cascata, complementação ou tentativa do outro provider.

### Download antes da instalação: inconclusivo documentalmente

`winget download` documenta baixar installer, dependências e, quando aplicável, licença; `winget install --manifest` documenta iniciar instalação a partir de manifesto YAML local. As páginas consultadas não demonstram que o comando install consome o artefato produzido por download como entrada direta. O IDL oferece uma operação COM de download, porém não foi confirmado que o seu resultado é um arquivo reutilizável por `InstallPackageAsync` nem qual sequência faz essa ligação. Também não há evidência consultada de que Aria2C deva baixar um artefato WinGet gerenciado por outro motor.

**Pergunta ao proprietário:** em cada motor, download é operação autônoma do próprio módulo (CLI/COM), ou o fluxo de produto deve usar a capacidade Downloads/Aria2C? E o requisito “baixar antes” implica necessariamente instalação posterior do mesmo artefato? As fontes consultadas não resolvem isso. Não se deve inventar integração; validar nas páginas e no IDL da tag, incluindo parâmetros/retorno de download e install, antes de decidir.

## 7. Contratos, descritores e árvore proposta

Árvore conceitual — sem criar agora. Cada pasta contém exclusivamente operações efetivamente documentadas para aquele motor; não criar pastas de ausência confirmada. O esqueleto não declara `Export`, `Import`, `Pin` etc. na COM até concluir busca integral no IDL.

```text
src/
  Kernel/                                      # primitivos genéricos aprovados na arquitetura-alvo
  Capabilities/Packages.Contracts/             # pedidos/resultados neutros por capacidade
  Modules/Packages/WinGet.Cli/
    Search/ Show/ List/ UpgradeDiscovery/
    Install/ Upgrade/ Uninstall/ Export/ Import/
    Download/ Repair/ Sources/ Hash/ Validate/
    Settings/ Features/ Configure/ Pin/ Dscv3/
  Modules/Packages/WinGet.Com/
    Search/ Show/ [operações confirmadas no IDL]/
  Adapters/WinGet/Com/                          # API, ativação e lifetime COM
  Adapters/Process/                             # implementação da porta de processo
  Orchestration/Packages/                       # política de seleção pré-dispatch
  Hosts/Store/                                  # composition root + UI
  Hosts/Worker/                                 # nome existente na arquitetura-alvo
  Hosts/Terminal/                               # host de terminal futuro, CLI antiga descartada
```

O host `WinProvision.Worker` da arquitetura-alvo continua uma casca fina e pode hospedar entrypoints de worker para capacidades distintas; Packages, LAN e Updates continuam áreas funcionais separadas, cada uma com seu próprio módulo/contrato. Se isolamento operacional exigir hosts separados, separar por capacidade no host sem fundir os módulos. O plano não afirma que a COM requer processo separado: o código atual inicia worker para cenários selecionados, mas a documentação não estabelece uma exigência geral de processo COM. A fronteira de processo/elevacão é decisão de host/núcleo antes do pedido; nenhum desses termos aparece em contratos ou módulos.

### Contrato mínimo

- **Pedido:** identificador de operação; dados tipados de entrada da operação; opções expressas de forma neutra; `CancellationToken`. Sem motor, rota, elevação, UI, catálogo, worker ou processo.
- **Resultado:** categoria neutra, domínio e código bruto, nome simbólico de origem, dados de saída, erro diagnosticável e indicação de reinício quando fornecida pelo motor. Sem fallback, motor alternativo ou estado do host.
- **Progresso:** eventos tipados de fase, unidades/percentual quando o motor informa, mensagem bruta opcional. Sem string localizada interpretada como controle. Cancelamento coopera com API/processo e mantém resultado cancelado explícito.
- **Descritor do módulo:** operações e opções suportadas, obrigatórias/opcionais, restrições documentadas e versão da fonte. Opção desconhecida resulta `UnsupportedOption`. Descritores de cada módulo são a fonte runtime; JSON opcional apenas testa consistência.
- **Portas externas:** CLI declara `ICommandProcess` porque `winget.exe` é processo externo; COM declara porta de ativação/lifetime/API, implementada pelo adapter COM. Nenhuma porta menciona elevação. Não se adicionam porta de catálogo/UI/núcleo/Elevator/worker sem necessidade comprovada de I/O.

### Regras de dependência compiláveis

1. `Modules.Packages.WinGet.Cli` referencia apenas `Packages.Contracts` e o Kernel aprovado; sem COM, adapter, Store, catálogo, núcleo, Elevator, worker ou outro módulo.
2. `Modules.Packages.WinGet.Com` referencia apenas `Packages.Contracts` e o Kernel; não referencia assembly/API WinRT/COM. Adapter implementa a porta.
3. Adapters referenciam os contratos implementados e APIs técnicas. Nenhum adapter chama outro motor ou orquestração.
4. Somente composition root dos hosts instancia módulo/adapters; núcleo/orquestração seleciona antes do dispatch usando descritores, sem composição concreta.
5. BannedApiAnalyzers + testes de arquitetura verificam referências e namespaces. Regra exemplo: “`WinProvision.Modules.Packages.WinGet.*` proíbe referência a `WinProvision.Adapters.*`, `WinProvision.Store`, `WinProvision.Worker`, `WinProvision.Cli`, `WinProvision.Core`, `Microsoft.Management.Deployment`, `System.Diagnostics.Process` e qualquer outro módulo”. A mesma matriz de proibições é declarada uma vez no teste de arquitetura; não criar allowlist por classe.

## 9. Inventário de código legado e remoções previstas

As referências e linhas abaixo reproduzem inventário já registrado no plano anterior, não uma nova compilação/varredura exaustiva. Antes de cada migração, atualizar linhas e fazer busca completa. Cada item é um padrão, não autorização para implementar agora.

| Arquivo / evidência atual | Classe e acoplamento | Destino / o que deixa de existir |
|---|---|---|
| `src/WinProvision.Core/Services/WingetExecutor.cs:13,250-385,621-719,1020-1075`; `WingetAutoRetryPolicy.cs:7-48` | Executor CLI em Core; decisão de elevação, retries, alteração de parâmetros e tentativas por scope/arquitetura/740/download. | CLI module + process adapter; apagam-se política de retry e ramos que alteram pedido/tentam de novo. |
| `src/WinProvision.Providers.WinGet.Cli/WinGetCliClient.cs:3,25-33,48-118,145-...`; `.csproj:11` | Adapter CLI conhece Elevation e inicia processo diretamente. | Porta de processo implementada por adapter; retirar referência/semântica de elevação. |
| `src/WinProvision.Providers.WinGet.Com/WinGetComClient.cs:39,62-76,79-...,190-209,226-...,311-312`; `Queries/WinGetComClient.Queries.cs:12-...` | Ativação/API COM, mapeamento de status; consultas/ações possivelmente repetidas em operações. | Adapter COM + módulo COM; módulo não usa tipos WinRT; códigos/status mapeados sem perda. Linhas `...` pendem de confirmação. |
| `Providers.WinGet.Com/Activation/WinGetComActivation.cs:35-89,109-157` | Estratégias de ativação em cascata. | Configuração explícita do adapter; remover troca automática de estratégia após falha. |
| `PackageManagement/WinGetRouteResolver.cs:38-78`; `WinGetSearchService.cs:21-88`; `WinGetService.cs:87-195,320-...` | Escolha de rota, fallback COM↔CLI, fallback de inventário/remoção/instalação. | Dois módulos especialistas + descritores; apagar fallback/delegates duplos e estado `IsFallback`. |
| `PackageManagement/WinGetUpdateDiscoveryService.cs:88-150,244-263`; `WinGetFallbackService.cs:57-116` | Fallback de busca, união de resultados de ambos motores e retry com outro ID. | Cada motor fornece somente sua resposta; apagar `MergeUpdates`, retry/local-ID e combinação entre motores. |
| `PackageManagement/WinGetOperationVerificationService.cs:214-...`; `WinGetComOperationService.cs`; `WinGetElevatedComService.cs:30-48,133-179` | Consulta CLI valida operação COM; decisão de elevar/repetir COM e protocolo/worker vazam para PackageManagement. | Mesma rota retorna resultado próprio; composição/elevação/processo no host e núcleo futuro; apagar consulta cruzada e dependência de Elevator. |
| `Core/Services/WingetBootstrapper.cs:304-325`; `WinGetReadinessService.cs:65-...`; `WinGetFactoryHelper.cs` | Bootstrap/readiness altera política do motor e pode provocar segunda rota. | Provisionamento/reparo do runtime é módulo futuro fora desta árvore e escopo; remover do roteador de operação de pacote. |
| `Store/App.Services.cs:45-86,157-163,192-238` | Composition root da Store conecta services/providers concretos e estado visual. | Store traduz e compõe orchestration no único composition root; sem decidir motor dentro de ViewModel. |
| `WinProvision.Cli/Program.cs:12-124`; `scripts/build.ps1:15-36`; `Store.csproj` entradas CLI/worker | Terminal e workers COM/LAN/Updates no mesmo executável; Store publica CLI como worker. | Primeiro mover workers para `WinProvision.Worker`/hosts próprios. Só após isso remover a CLI própria, por último. |

### Varredura de violações de generalização observadas

Escopo pesquisado: código C# em `WinProvision.Core`, `WinProvision.PackageManagement`, `WinProvision.Providers.WinGet.Cli` e `WinProvision.Providers.WinGet.Com`; padrões de IDs/produtos, editor, URL/caminho, branches por identificador e valores/tabelas especiais. Esta busca estática encontrou os casos abaixo; não é prova de que todo arquivo, artefato gerado ou código dinâmico esteja coberto. Os caminhos e linhas são do estado atual consultado nesta revisão.

| Arquivo e linhas | Evidência observada | Regra violada / classificação |
|---|---|---|
| `src/WinProvision.PackageManagement/WinGetOperationVerificationService.cs:316-325` | Compara `offered.Id` com um identificador individual e constrói caminho fixo sob `ProgramFiles` para o runtime correspondente. | A e D: branch por identidade e caminho específico do produto. Exceção local para conciliar versão instalada ofertada. Deve desaparecer ao usar metadado genérico do manifesto/resultado, sem inspeção por identidade. |
| `src/WinProvision.Core/Services/PowerShell7Bootstrapper.cs:28-30,43-45,258-309` | URL de API/repositórios específicos de um produto, `GetPackageAsync` com identificador individual, diretório fixo de runtime e escolha em cascata entre catálogo próprio, manifesto WinGet e release API. | A, C, D: produto/editor/URLs e fluxo especial codificados. É provisionador de runtime dedicado, não código genérico de motor; fica fora dos módulos WinGet propostos e requer decisão arquitetural separada, sem transplantar essas exceções para módulo. |
| `src/WinProvision.Core/Services/WinProvisionApiService.cs:894-900` | Comentário usa exemplo de identificador de pacote específico para explicar colisão de nomes; comparação por publisher/nomes é algoritmo geral. | C: comentário de caso individual e fixture conceitual em comentário. Remover exemplo específico; manter regra genérica de desempate, se continuar necessária na capacidade de inventário/catálogo. |
| `src/WinProvision.Core/Services/WinProvisionApiService.cs:1009-1016` | Comentário usa nome de produto e arquitetura concretos para motivar remoção do sufixo de versão principal; o algoritmo usa versão como dado. | C: comentário que justifica caso individual. Retirar exemplo; a transformação só pode permanecer se apoiada em formato geral documentado, com testes sintéticos. |
| `src/WinProvision.Core/Services/UninstallerEngineService.cs:1176-1190` | `ProtectedProcesses` contém executáveis conhecidos individualmente; a lista governa o que não encerrar. | C: lista fixa de casos especiais por nome. Embora seja proteção do host e não um módulo WinGet, não migrar para módulos. A regra geral de segurança deve vir de API/política de sistema documentada, ou permanecer como comportamento explicitamente aprovado fora do escopo de motor. |
| `src/WinProvision.Core/Services/PowerShell7Bootstrapper.cs:263,285-309` | Falha de uma fonte faz o mesmo serviço tentar fontes diferentes em cascata. | C: recuperação por fallback local, além de A/D acima. Está fora do futuro módulo WinGet; não usar como padrão de motores independentes. |
| `src/WinProvision.Providers.WinGet.Com/WinGetComClient.cs:99-100` | Rejeita seleção de arquitetura para instalação COM com status fixo `InvalidOptions` e HRESULT constante. | B/F: possibilidade de API não aceitar opção é válida somente se ligada ao IDL/contrato documentado; manter mapeamento geral por operação/opção, nunca por pacote. A origem do HRESULT e a cobertura do resultado requerem confirmação na fonte fixada. |
| `src/WinProvision.Providers.WinGet.Cli/Parsing/WinGetCliParsing.cs:39-46` | Tabela condiciona o mesmo código de retorno à operação para devolver `NoUpdates` ou `PackageNotFound`; demais códigos caem em `InstallerFailed`. | F: mapeamento pontual incompleto e default silencioso para categoria de instalador. Deve ser substituído por tabela completa de código/domínio/operação, com desconhecidos preservados como `Unknown`; sem fallback genérico. |

Não foram encontrados, nesta busca literal, nomes de apps nos contratos dos providers além dos achados listados; isso não certifica ausência em JSON, recursos, arquivos ignorados ou dados montados dinamicamente. A busca também não prova que cada branch por scope/arquitetura/tipo de instalador tem referência documental; essa associação fica para scanner/analisador e inventário de cada branch antes de implementação.

### Fallback, retry, cascata e hardcodes que deixam de existir

Saem `ResolveFallback`, `WinGetFailurePhase` usado para fallback, `IsFallback`, preferência/override de motor dentro de serviço, `forceComOnly`, `requiresCliOptions`, `CliFallbackAllowed`, delegates COM+CLI simultâneos, `MergeUpdates`, consulta CLI de verificação pós-COM, retry por identificador alternativo, retry de 740, relaxamento automático de scope/arquitetura, retry de download/transiente, estratégia automática alternativa de ativação COM, flag global “COM desativado nesta sessão” como roteador, e qualquer retorno `WasElevated` usado para executar novamente. Os nomes exatos devem ser confirmados no código quando migrados. Provisionamento `WingetBootstrapper` não vira engine nem fallback; permanece fora de escopo para proposta futura.

Não se remove o serviço antigo antes de todos os consumidores migrarem numa fatia que compile. Testes atuais seguem o código: testes de builders/parsers vão ao adapter CLI; mapeamentos COM e ciclo de vida ao adapter COM; política de seleção vai a testes de orchestration; testes de fallback/retry/cross-check são apagados junto com o comportamento proibido; testes IPC/processo de workers ficam com os hosts. Inventário de classes e arquivos de teste exatos permanece por atualizar no preflight de implementação; não declarado exaustivo aqui.

## 10. Efeitos de produto e decisões pendentes

- **Updates em lote:** uma operação COM unitária não se transforma em capacidade em lote. Se o CLI declarar descoberta total e COM não, o núcleo seleciona CLI antes do início para essa requisição; nunca combina listas ou muda de motor após erro. A UI poderá receber cobertura funcional distinta segundo o descritor.
- **Inventário universal:** nenhum motor deve completar a lista do outro. A resposta é a cobertura da operação do motor escolhido; se o produto exigir inventário universal, isso é um requisito composto que precisa de capacidade explícita e aprovação, não merge oculto.
- **Download antes de instalar:** fonte/contrato do artefato não confirmado; pergunta do proprietário acima.
- **Saída estruturada CLI:** não há prova consultada de JSON universal; a auditoria por comando é bloqueio para contratos de resultados de busca/detalhes/lista.
- **Códigos por comando:** Microsoft publica tabela global, não partição exaustiva por função. Confirmar se o modelo global + códigos brutos específicos é aceito.
- **COM em Windows 10/11 e versões App Installer:** matriz de disponibilidade não executada. Não declarar suporte em runtime sem ensaio por sistema/versão.
- **COM worker:** existe uso atual de worker em caminhos escolhidos pelo app, mas não foi provado que a API COM exija processo separado. Registrar identidade/contexto do processo em teste futuro antes de fixar topologia.
- **Escopo do pacote sintético `pkg.synthetic.example`:** o catálogo de teste declara requisito de elevação conforme manifesto sintético. Se a declaração estiver ausente, o primeiro resultado de privilégio insuficiente não dispara retry do módulo.
- **Hash da tag:** release informa short hash `000f6b5`; hash integral associado e conteúdo da tabela por operação precisam ser capturados no preflight. Não inventar linha de IDL/enum sem essa extração.

## 11. Ordem recomendada de commits compiláveis

1. **Preflight versionado:** fixar commit/tag, extrair todas as operações/opções CLI e interfaces/enums/atributos por operação do IDL; identificar testes atuais e confirmar as linhas do inventário. Sem mudança de runtime.
2. **Contratos Packages:** pedidos, categorias/resultados brutos, progresso/cancelamento, descritores. Adicionar testes de cobertura do catálogo global CLI e enums COM que falham em código não mapeado.
3. **CLI process port + adapter:** isolar iniciar/extrair streams/exit code/cancelar; compilar sem alterar o roteamento consumidor legado. Remover dependência de idioma onde fonte estruturada documentada existir; restante fica explicitamente aberto, sem parser inventado.
4. **Módulo WinGet CLI:** mover cada operação/opções documentadas para pasta própria e publicar descritor. Builds/testes deste módulo; consumidor legado permanece temporariamente.
5. **Adapter COM e módulo WinGet COM:** projeção neutra e tabela exaustiva de enums/retornos do IDL; sem fallback ou chamada CLI dentro do novo módulo.
6. **Conectar operações de leitura, depois escrita:** migrar uma operação vertical por vez; Store usa a orquestração e descritores. Só apagar a rota legada da operação quando testes comprovarem paridade funcional permitida. Remover fallback/retry/cascata/cross-check no mesmo commit da migração correspondente, não antes.
7. **Atualizações e inventário:** decidir diferenças de escopo por descritor antes do dispatch; retirar `MergeUpdates` e inventário universal composto. Testar UI/contratos com resultado de cada motor.
8. **Workers:** separar COM, LAN e Updates da superfície interativa para `WinProvision.Worker` da arquitetura-alvo ou hosts por capacidade aprovados. LAN e Updates não passam a ser módulos de pacotes. Preservar processo/isolamento enquanto teste de identidade e fluxo valida o novo host.
9. **Limpar código legado e testes proibidos:** excluir fallbacks/retries/ifs por motor quando nenhum consumidor restar; transferir testes de adapter/orquestração/host como descrito. Remover projetos antigos somente após busca de referências e build.
10. **CLI própria por último:** após Store e todos os workers deixarem de depender do executável atual, remover o host antigo em commit isolado. Nenhum substituto é criado nesta fase; eventual host Terminal é reconstruído depois sobre casos de uso.

Cada commit declara os consumidores ainda no legado, o conjunto de testes/builds executados e os ramos que desapareceram. “Compilável” significa solução e testes relevantes compilarem; o plano não afirma esses gates já executados.

## 12. O que não foi verificado

- Não foi extraída nesta revisão a tabela integral de opções CLI e o cruzamento exato de códigos globais por operação; a documentação pública consultada não promete essa partição.
- Não foi concluída a extração automatizada linha a linha de todos os enums/status/atributos e cláusulas negativas do IDL `v1.29.380`. Os itens COM marcados HIPÓTESE não viram `NÃO SUPORTADO` até esse trabalho.
- Não foi confirmado o hash integral do commit `000f6b5`.
- Não foi provado que o resultado do download CLI/COM alimenta uma instalação subsequente, nem se Aria2C é requerido para esse caminho.
- Não foi confirmado JSON/saída estruturada oficial por busca/show/list nem output uniforme entre locales.
- Não foram executados testes Windows 10/11 para disponibilidade das interfaces COM, versões do App Installer, elevação, cancelamento e lifecycle.
- A lista de linhas legadas usa evidência já anotada e contém `...` onde falta precisão; não equivale a busca completa de ocorrências. Classes e testes individuais ainda precisam de inventário antes de implementação.
- Nenhuma alteração de código, remoção, build ou validação de runtime foi executada como parte desta revisão documental.

**Aguardar decisão do proprietário.** Até a aprovação, este plano não autoriza apagar fallback/retry, mover projetos, construir o núcleo ou remover a CLI própria.

## Política local do Elevator

A Store e a CLI usam o perfil versionado do Core. A política resolve o caminho do
executável e as raízes, inclusive links. Para o Worker COM, o perfil limita a
leitura a `--probe` e `--probe-installers <arquivo absoluto>` e valida os pedidos
de instalação, atualização e remoção codificados em Base64. As listas de opções
são específicas por operação. O log registra decisão, alvo e motivo e omite
argumentos e conteúdo do pedido. Em Enforce, uma recusa retorna 1625 antes do
despacho.

O token efetivo precisa ter o mesmo SID do token primário do processo e o mesmo ID
de sessão do processo. O executável do processo precisa resolver para dentro da raiz
`App` do perfil. Essa regra verifica a consistência local da identidade e do caminho
em instalações e builds de desenvolvimento sem Authenticode. Portanto, a
proteção também depende das permissões do diretório de implantação.

Em Debug e Release, a Store compila o Worker para o RID de destino, calcula o
SHA-256 do executável que copia para o diretório `winget-worker` e incorpora o
digest na própria Store. O valor vem do artefato do build, antes de qualquer
tentativa de execução. Uma Store sem esse recurso fornece um digest vazio e a
verificação de integridade do runner falha fechada, inclusive em LogOnly. Em
Enforce, o caminho canônico aprovado é repassado aos runners e o executável fica
aberto para leitura sem compartilhamento de escrita ou exclusão durante o
despacho. O digest cobre o arquivo `.exe` alvo. O diretório distribuído contém
também DLLs e arquivos de runtime, cuja integridade depende da implantação.

A composição atual usa o helper GSudo distribuído. O digest do Worker e a
verificação independente de integridade do helper têm escopos diferentes. Um
helper externo só pode ser usado por uma composição que forneça explicitamente
seu caminho e seu próprio digest confiável em `GsudoRunnerOptions`. Trocar o
helper distribuído pelo binário do usuário sem atualizar essa composição provoca
recusa antes do cache de elevação.

### Recusa de UAC e diagnóstico do instalador

O código Win32 1223 significa que o usuário cancelou o consentimento. O helper
pode retornar 999, que também representa outros erros do helper. A categoria
`UacCancelled` depende do diagnóstico de recusa, inclusive quando o código
bruto é 999. Na rota de pacotes, `ElevationRefused` identifica a recusa no
resultado bruto e usa o HRESULT 0x800704C7 quando o código está ausente.
Na Store, a fila recebe `ElevationCanceled`. O pacote fica com operação não
iniciada, sem nova tentativa automática. Um processo filho que termina com 999
na rota direta conserva seu código de saída.

O adaptador COM registra `elevationProhibited` no diagnóstico. Escopo e
requisitos efetivos determinam a rota. Quando a execução elevada de um
instalador marcado retorna erro nativo de contexto ou privilégio, o coordenador
preserva o código bruto e o classifica como falha do instalador, sem reenvio.
A recusa do UAC e a decisão da política do Elevator continuam resultados
próprios.

### Distribuição do Worker e concorrência do logger

O Worker é autocontido e distribuído em vários arquivos. Publicá-lo em arquivo
único exigiria trocar o build por publish por RID, testar carregamento e
extração de DLLs nativas e validar a ativação COM e o caminho do shim nos dois
RIDs. O executável e o custo de armazenamento ou extração na primeira execução
também aumentariam. O hash atual cobre apenas o executável alvo. Proteção das
DLLs depende do diretório de implantação. [Publicação em arquivo único no .NET](https://learn.microsoft.com/dotnet/core/deploying/single-file/overview)

Cada processo da Store configura seu próprio sink no mesmo diretório e no
mesmo arquivo JSONL diário por usuário, sujeito à rotação por tamanho. A fila
serializa escritas dentro de cada processo. Entre processos, a abertura usa
FileShare.Read, sem coordenação global de escrita. Duas instâncias podem
disputar o arquivo e o sink contabiliza o evento descartado se a abertura
falhar. CLI e Worker escrevem seus diagnósticos em outros canais.

### Condição de implantação para o digest do Worker

A implantação de produção informada usa Inno Setup em uma pasta do sistema
gravável somente por administradores. A pasta do app e sua subpasta
`winget-worker` precisam manter essa restrição, inclusive para substituição,
remoção e redirecionamento dos arquivos. Essa condição protege as DLLs e os
arquivos de runtime que o Worker carrega ao lado do executável. O SHA-256
embutido cobre o executável; a integridade do restante da distribuição depende
das permissões da instalação. O publish usado no smoke fica na área de trabalho
do projeto e serve para validação funcional, sem representar as ACLs de produção.

Release incorpora somente o perfil base. Debug incorpora também a extensão de
raízes de desenvolvimento. Em Release, `App` continua partindo de
`AppContext.BaseDirectory`, mas o chamador precisa estar sob Program Files
(ou Program Files x86) e ter proprietário e ACL protegidos. O alvo e os
diretórios do caminho também são verificados. Um proprietário ou uma permissão
de escrita fora de Administradores, SYSTEM e TrustedInstaller, ou uma ACL
indisponível, impede o despacho. A regra é conservadora e pode recusar
diretórios de sistema que o usuário padrão não consegue inspecionar.

| Raiz exclusiva de Debug | Uso anterior |
| --- | --- |
| `LocalApplicationData/Microsoft/WindowsApps` | Alias por usuário do App Installer, em WinGet e remoção. A rota elevada da Store já procura o executável físico instalado em WindowsApps. |
| `LocalApplicationData/Programs/chocolatey` | Instalação por usuário do cliente Chocolatey. Em Release, o cliente elevado precisa estar em uma raiz protegida do perfil. |
| `LocalApplicationData/WinProvision/OfficeDeploymentTool` | Cache por usuário do executável do Office Deployment Tool. |
| `LocalApplicationData/WinProvision/Office` | Área local do módulo Office, historicamente aceita para ferramentas e artefatos do fluxo. |
| `LocalApplicationData/WinProvision/InstallerCache` | Cache de instaladores verificados. O fluxo da API copia o instalador para uma área de trabalho antes de executá-lo. |
| `LocalApplicationData/WinProvisionStore/ApiCache` | Cache da API e do catálogo. O perfil antigo também aceitava executáveis nesse diretório. |
| `Temp/WinProvision` | Área de trabalho e extração dos instaladores baixados pela API. A rota elevada de Release exige preparação em pasta protegida. |
| `LocalApplicationData/Programs` | Desinstaladores de programas instalados por usuário. A exclusão da raiz afeta o despacho elevado. |
| `Temp/WinProvisionUpdate` | Área do observador de reinício em token padrão. Em Release, a instalação de máquina usa a preparação protegida descrita abaixo. |

Para inspecionar a implantação real em PowerShell, substitua o caminho abaixo
pelo diretório escolhido no Inno Setup. O comando lista as ACLs e não as altera.

```powershell
$pastaInstalada = "$env:ProgramFiles\WinProvision Store"
icacls.exe $pastaInstalada /T /C
```

Confira a pasta, `winget-worker`, os executáveis e as DLLs. Identidades comuns
como Usuários, Usuários Autenticados e Todos devem ter no máximo leitura e
execução. Uma permissão efetiva de gravação, modificação, controle total,
exclusão, alteração de ACL ou tomada de posse para essas identidades invalida
a condição de implantação. Verifique também se a saída não tem acesso negado ou
arquivos não processados. A fonte do instalador e as ACLs do exemplar instalado
precisam ser verificadas na máquina de destino.

### Rotas do Elevator em Release

Em todas as rotas de despacho, o chamador precisa estar instalado sob Program
Files ou Program Files (x86), no usuário e sessão esperados. A verificação
normal exige alvo e diretórios com ACL legível, dono e direitos de escrita
restritos a Administradores, SYSTEM ou TrustedInstaller.

| Rota | Alvo e raiz | Resultado esperado |
| --- | --- | --- |
| Worker COM modular e sonda de leitura | `App/winget-worker/WinProvision.WinGet.Worker.exe`, raiz `App/winget-worker` | Permitido com ACL protegida, digest incorporado e argumentos válidos. |
| WinGet CLI modular e cliente CLI elevado | `winget.exe` físico, raiz `ProgramFiles/WindowsApps` | Permitido com a regra abaixo. O alias em LocalApplicationData continua recusado. |
| Fallback COM → CLI e reenvio D4 | Mesmo `winget.exe` físico e mesma raiz | Mesma decisão do CLI. Fallback de mutação só por infraestrutura antes de iniciar. D4 não inclui retomada ou checkpoint. |
| Host COM legado | `App/cli/winprovision.exe` ou `App/winprovision.exe`, raízes `App/cli` e `App` | Permitido com ACL protegida e protocolo compatível. |
| Chocolatey | `ProgramData/chocolatey/bin/choco.exe` ou cópia em `ProgramFiles/Chocolatey` | Permitido com ACL protegida. Cópia em LocalApplicationData continua recusada. |
| Bootstrap do Chocolatey | `System/WindowsPowerShell/v1.0/powershell.exe` com script baixado em Temp | Recusado. O chamador usa a categoria Chocolatey, cujas raízes não cobrem PowerShell. |
| ODT, download elevado e configuração | `setup.exe`, raízes `ProgramFiles` e `ProgramFilesX86` | Permitido se preparado em pasta protegida dessas raízes. O cache padrão por usuário continua recusado. |
| Remoção do Office | Desinstalador registrado em raiz de remoção, ou `GetHelpCmd.exe` | O método registrado exige ACL protegida e assinatura Microsoft. GetHelpCmd no cache por usuário continua recusado. |
| Remoção por comando registrado | Desinstalador ou `msiexec.exe`, raízes Program Files, Program Files x86, System, Chocolatey protegido ou WindowsApps | Permitido se a raiz e a ACL forem válidas. LocalApplicationData continua recusado. |
| Instalador da API própria | Executável preparado em `Temp/WinProvision`; `DownloadedInstaller` tem raiz Release `CommonApplicationData/WinProvisionStore/lan-run` | O preparo padrão em Temp continua recusado, mesmo com hash válido. |
| LAN, worker de lote | `App/cli/winprovision.exe`, raízes `App/cli` e `App` | Permitido com ACL protegida. O pedido LAN tem validações próprias. Os instaladores do lote seguem o fluxo do worker já elevado. |
| LAN, despacho individual | Alvo do runner `LanClient`, raízes `App/cli` e `App` | Executável externo ou temporário fica fora dessas raízes. |
| Firewall LAN | `System/netsh.exe`, raiz `System` | Permitido com ACL de sistema e consentimento. |
| Limpeza da tarefa agendada legada | `System/schtasks.exe`, raiz `System` em `AppUpdate` | Permitido com ACL de sistema. Só recorre ao Elevator após falha da remoção local. |
| Autoatualização de máquina | `App/cli/winprovision.exe` e depois `ProgramFiles/WinProvision Update-<uuid>/setup.exe` | Permitido após conferir o digest oficial e a cópia protegida. Execução em Temp continua recusada. |
| Autorização manual | `App/Tool/gsudo/WinProvision Elevator.exe`, cache do helper | Sem alvo de pacote. Helper distribuído exige o SHA-256 fixo. |
| Categoria Other | Sem raiz | Recusada. |

O perfil identifica o executável físico do App Installer pelo nome e pelo
formato da pasta diretamente abaixo de WindowsApps. Se a raiz for legível,
sua ACL também é verificada. Se somente ela devolver acesso negado, o arquivo,
a pasta do pacote e Program Files ainda precisam ter dono e ACL confiáveis.

Na autoatualização, o download carrega o digest publicado no nome. O
coordenador instalado consulta de novo a origem oficial. Ele cria pasta e
arquivos com dono Administradores e escrita apenas para Administradores e
SYSTEM. Confere a cópia protegida e o worker confere novamente antes de
executar. O observador em Temp roda com token padrão e apenas reabre a Store
após o sinal protegido. [Criação de arquivos com ACL no .NET](https://learn.microsoft.com/dotnet/api/system.io.filesystemaclextensions.create?view=net-10.0)

### Prova de leitura na instalação Release

Feche a Store e execute de um PowerShell com token padrão, ajustando o
caminho para o destino real da instalação.

```powershell
$app = "$env:ProgramFiles\WinProvision Store\WinProvision.Store.exe"
$relatorio = Join-Path $env:TEMP ("elevator-read-" + [guid]::NewGuid().ToString("N") + ".txt")
Start-Process -FilePath $app -ArgumentList @('--probe-elevator-read', ('"' + $relatorio + '"')) -Wait
Get-Content -LiteralPath $relatorio
```

Anote quantas janelas de UAC apareceram. Em sessão sem cache, espera-se uma.
O relatório registra PID e estado do chamador, decisão Enforce, bruto, PID e
TokenElevation do filho e presença de resultado de catálogo. A busca não
altera o inventário. A contagem de janelas vem da observação.

Em 24/11/2026, o operador executou a sonda da versão 1.0.15 instalada
pelo Inno Setup em Program Files, a partir de um PowerShell sem elevação.

| Evidência | Resultado observado |
| --- | --- |
| Chamador | `caller-pid=13420 caller-elevated=False` |
| Política | `category=PackageManager decision=allowed mode=Enforce reason=within-approved-root integrity=sha256-provided` |
| Alvo | `C:\Program Files\WinProvision Store\winget-worker\WinProvision.WinGet.Worker.exe` |
| Resultado | `status=Success raw=0 child-pid=16892 token-elevation=True result-frame=True` |
| Operação | `operation=search package-mutation=false` |
| UAC | 1 janela, contada pelo operador |

A prova cobre o despacho elevado do Worker e o retorno da busca de leitura
na instalação Release.
