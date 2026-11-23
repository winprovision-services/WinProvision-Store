# Fila de fechamento modular WinGet/COM

Branch `icones-padronizacao-wip-modular-clean`. Cada concluída exige critério de aceite reproduzido e commit dedicado. Bloqueada requer erro literal e próxima ação. Uma função/ação pequena por linha.

| ID | Unidade | Status | Commit | Critério de aceite |
|---|---|---|---|---|
| U0 | Atualizar pin estável, referências CLI/IDL e registrar fonte/data | concluída | este commit | release oficial, revisão e snapshot existente alinhados; gate reservado ao fechamento |
| U1 | Inventariar funções oficiais e decidir abrangência de configuração | concluída | este commit | fontes fixadas e lacunas na fila; matriz somente no relatório final |
| U2 | CLI: informação/versão | em revisão | este commit | versão estruturada e 228 testes locais aprovados; faltam descritor histórico, informação e integração de leitura |
| U2 | CLI: source list | em revisão | este commit | descritor/opções/códigos/testes completos |
| U2 | CLI: search | em revisão | este commit | descritor/opções/códigos/testes completos |
| U2 | CLI: show | em revisão | este commit | descritor/opções/códigos/testes completos |
| U2 | CLI: list | em revisão | este commit | descritor/opções/códigos/testes completos |
| U2 | CLI: export (leitura/arquivo) | em revisão | este commit | JSON source-generated e teste |
| U2 | CLI: hash | em revisão | este commit | descritor/opções/códigos/testes completos |
| U2 | CLI: validate | em revisão | este commit | descritor/opções/códigos/testes completos |
| U2 | CLI: features | em revisão | este commit | descritor/opções/códigos/testes completos |
| U2 | CLI: settings read/export | em revisão | este commit | descritor/opções/códigos/testes completos |
| U2 | CLI: pin list | em revisão | este commit | descritor/opções/códigos/testes completos |
| U3 | COM: catálogos/fontes | em revisão | este commit | operações IDL representadas, tabela de status e teste |
| U3 | COM: busca | em revisão | este commit | descritor e enum/status completos; teste real leitura se disponível |
| U3 | COM: detalhes de pacote | em revisão | este commit | descritor/status e teste |
| U3 | COM: lista de instalados | em revisão | este commit | descritor/status e teste |
| U3 | COM: informações do instalador | em revisão | este commit | descritor/status e teste |
| U3 | COM: versão/canal | em revisão | este commit | capacidade confirmada pelo IDL e teste |
| U4 | CLI: install, upgrade, uninstall, repair, download, import | em revisão | este commit | uma unidade/commit por função; somente porta falsa e dados sintéticos |
| U4 | CLI: source add/remove/update/reset | em revisão | este commit | unidade por ação/commit, descritor/códigos/teste |
| U4 | CLI: settings set | em revisão | este commit | contrato geral suporta argumentos, teste sem execução mutável real |
| U4 | CLI: pin add/remove | em revisão | este commit | unidade por ação/commit e teste |
| U4 | CLI: configure e dscv3 | em revisão | este commit | configure raiz e DSC stdin/JSON ligados; faltam opções e datas oficiais |
| U5 | COM: install, upgrade, uninstall, repair, download | em revisão | este commit | chamadas COM e teste por operação concluídos; faltam opções restantes e datas |
| U6 | Núcleo: versão e suporte de opção por versão (D3) | em revisão | este commit | decisão exaustiva; opção futura dá UnsupportedOption |
| U6 | Núcleo: precedência de privilégio/escopo e fonte de decisão (D4) | em revisão | este commit | tabela exaustiva, conflitos testados e sem inferência por escopo |
| U6 | Núcleo: fallback, início, privilégios, serialização | em revisão | este commit | fluxos testados; falta totalidade da tabela de privilégio |
| U6 | Status COM gerados a partir do IDL de Deployment | concluída | este commit | validação do gerador e 52 testes COM, incluindo totalidade na projeção |
| U6 | Totalidade dos códigos oficiais CLI | concluída | este commit | 202 entradas comparadas com snapshot independente e 240 testes locais aprovados |
| U6 | Classificação de estágio e associação por função CLI | em revisão | este commit | cinco códigos com início negativo e fonte; revisar os demais antes de atribuir estágio |
| U7 | Três provas F7 | concluída | este commit | falhas CLI/COM, WPL001 e WPL004 reproduzidas; arquivos restaurados |
| U8 | Integrações de leitura CLI e COM in-process | concluída | este commit | CLI v1.29.380 e consulta sintética; COM win-x64 retorna Ok |
| U8 | COM elevado e estado Containers-DisposableClientVM | não aplicável | este commit | App Installer 1.29.380 retornou 0x80040154 em token elevado na medição do proprietário. Elevação usa CLI (D4). |
| U9 | Relatório único | concluída | este commit | matriz, saídas literais e pendências registradas |
| U9 | Remover relatórios parciais | concluída | este commit | git rm em commit próprio |

| U2 | CLI: help, error e complete | em revisão | este commit | descriptor, fonte oficial, status e teste de tabela |
| U2 | CLI: experimental e font | em revisão | este commit | descriptor, fonte oficial, status e teste de tabela |
| U2 | CLI: MCP e ações documentadas | pendente | — | descriptor, fonte oficial, status e teste de tabela |
| U3 | COM: verificar estado do instalador | em revisão | este commit | descriptor, fonte oficial, status e teste de tabela |
| U3 | COM: progresso de instalação | em revisão | este commit | descriptor, fonte oficial, status e teste de tabela |
| U3 | COM: progresso de desinstalação | em revisão | este commit | descriptor, fonte oficial, status e teste de tabela |
| U3 | COM: progresso de download | em revisão | este commit | descriptor, fonte oficial, status e teste de tabela |
| U3 | COM: configurações do motor in-process | em revisão | este commit | descriptor, fonte oficial, status e teste de tabela |
| U4 | CLI: source edit e export | em revisão | este commit | descriptor, fonte oficial, status e teste de tabela |
| U4 | CLI: settings reset e configurações administrativas | em revisão | este commit | descriptor, fonte oficial, status e teste de tabela |
| U4 | CLI: pin reset | em revisão | este commit | descriptor, fonte oficial, status e teste de tabela |
| U4 | CLI: resume | em revisão | este commit | descriptor, fonte oficial, status e teste de tabela |
| U5 | COM: adicionar catálogo | em revisão | este commit | descriptor, fonte oficial, status e teste de tabela |
| U5 | COM: remover catálogo | em revisão | este commit | descriptor, fonte oficial, status e teste de tabela |
| U5 | COM: editar catálogo | em revisão | este commit | descriptor, fonte oficial, status e teste de tabela |
| U5 | COM: atualizar catálogo | em revisão | este commit | descriptor, fonte oficial, status e teste de tabela |
| U5 | COM configuração: abrir conjunto e ler detalhes | em revisão | este commit | descriptor, fonte oficial, status e teste de tabela |
| U5 | COM configuração: conflitos, histórico e descoberta | em revisão | este commit | descriptor, fonte oficial, status e teste de tabela |
| U5 | COM configuração: testar conjunto | em revisão | este commit | descriptor, fonte oficial, status e teste de tabela |
| U5 | COM configuração: aplicar conjunto | em revisão | este commit | descriptor, fonte oficial, status e teste de tabela |
| U5 | COM configuração: ler configurações e unidades | em revisão | este commit | descriptor, fonte oficial, status e teste de tabela |

## Registro

- Decisão de autorização: alterações de documentação e módulos permitidas dentro da área modular do worktree; workspace principal e áreas funcionais explicitamente proibidas permanecem fora do escopo.
- Evidência de início U0: Latest oficial consultada em 21/11/2026 aponta v1.29.380, publicada em 21/09/2026 18:45:34 UTC (prerelease=False), revisão 000f6b55151cb0f1afd2933bb54c62a4724b9ca8. A CLI local retornou v1.29.380. Fonte: https://github.com/microsoft/winget-cli/releases.

- Fontes da U1 na revisão fixada: [RootCommand::GetCommands](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Commands/RootCommand.cpp), [PackageManager.idl](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/Microsoft.Management.Deployment/PackageManager.idl), [ConfigurationProcessor](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/Microsoft.Management.Configuration/Microsoft.Management.Configuration.idl), [ConfigureCommand.cpp](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Commands/ConfigureCommand.cpp), [DscCommand.cpp](https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Commands/DscCommand.cpp). ConfigurationProcessor entra pela superfície pública de configuração e pelo uso em configure. DscCommand enumera recursos nativos distintos. Debug e Test dependem da compilação e os recursos de teste do DSC precisam ser discriminados pelos guardas oficiais na unidade correspondente.- F2: contratos aceitam versão de introdução em função/ação/opção, alvo de versão/canal no protocolo, informação de versão e autoelevação explícita. Teste de contratos: 3 aprovados. Consumo nos módulos e no núcleo continua nas unidades correspondentes.

- Leituras CLI: cotejo de opções com os comandos fixados, datas do primeiro release estável onde demonstradas, ordenação repetível, export exige destino, 239 testes locais aprovados. Restam datas de opções posteriores, atribuição de códigos com evidência e a integração prevista para F7. O comando de informação entrega saída bruta porque o formato de RootCommand usa recursos localizados.
- Leituras COM: enumeração de catálogos, consulta sem filtro obrigatório, fonte local de instalados, seleção da versão solicitada em Show e informação de versão/canal via PackageManager.Version. Testes: 51 no módulo COM e 12 no núcleo aprovados. Restam opções e metadados do IDL, datas, status e integração F7.
- Núcleo D3/D4/D6: porta de versão, comparação do mínimo, precedência com conflito, nova solicitação elevada limitada a requisito desconhecido e início negativo, autorização explícita de fallback por registro e efeito do descritor. 20 testes do núcleo aprovados. Restam totalidade dos fluxos e protocolo nas portas de teste.
- Ações CLI: Settings set/reset recebem argumentos posicionais, opções de administração recebem valor e exigem privilégio, Source edit trata explicit como opção com valor, operações de fonte e pin registram efeito. 243 testes da CLI com porta falsa aprovados. Restam datas históricas e associação de códigos por função.
- Mutações Deployment COM: chamadas reais ligadas às portas com progresso e códigos preservados. Teste por operação exclusivamente com porta falsa, 57 aprovados. Restam autenticação, propriedades de versões posteriores, as datas de introdução e a revisão de estágios/HRESULTs.
- Inspeção COM: ações de Show invocam GetApplicableInstaller e CheckInstalledStatusAsync, com resultado estruturado e dois casos por porta falsa. Total COM local: 59 aprovados. Faltam metadados do IDL, datas e opções.
- Catálogos COM: caminhos add/remove/edit/update ligados ao IDL e cobertos por porta falsa, 63 testes locais aprovados. Edit é oferecido pelo adapter in-process. O manifesto instalado não registra a classe de Edit para a variante out-of-process. Restam datas e verificação oficial dessa diferença de ativação.
- Comandos raiz oficiais: error, complete, experimental, font list e resume ligados às opções do código-fonte. Testes CLI locais: 248 aprovados. Restam datas de introdução recentes, formato de saída de Error e estágios por função.
- COM ConfigurationProcessor usa a projeção oficial OutOfProc fixada. Abrir, histórico, detalhes, conflitos, descoberta, teste, validação, aplicação e enumeração de unidades passam pela porta. 72 testes locais COM aprovados. Permanecem opções, GetUnitSettings/GetAllUnitSettings, metadados completos e operações unitárias; nenhuma configuração executada no ambiente.
- CLI DSC: JSON por stdin e saída estruturada por stdout, arquivo ou diretório de manifestos. Configure raiz habilitado e variantes mutáveis conservadoras no núcleo. 249 testes locais CLI aprovados. Nenhum DSC executado no ambiente.
- Preparação F7: o script elevado consulta a feature por DISM em leitura e grava a saída da integração COM em arquivo. A consulta CLI usa entrada gerada e desativa interatividade. Execuções reservadas ao gate F7.
- Núcleo: tabela de fallback agora passa pelo coordenador e verifica uma tentativa por registro e nova avaliação de privilégio. A porta elevada falsa usa round-trip do protocolo por JSON source-generated. 22 testes do núcleo aprovados.- Classificação de infraestrutura: COM distingue falha de ativação de exceções após ativação. CLI conserva início desconhecido quando a porta não informa se chegou a criar o processo. Testes locais de ambos os motores aprovados.

- COM: observação de instalação/desinstalação/download pelo IDL. Cancelamento interrompe a espera local sem cancelar a operação observada. PackageManagerSettings expõe leitura e alteração somente in-process. 76 testes locais COM aprovados; faltam datas.
- Mutações CLI: argumentos confrontados com o código da tag. Install/Upgrade/Uninstall aceitam múltiplas consultas posicionais; adicionadas opções de channel de pacote e obrigatoriedade de arquivo do Import. 252 testes locais CLI aprovados. Restam metadados de versão completos e códigos por função.- F7: gate inicial detectou a heurística de identidade em ErrorCommand.cpp, que estava como trecho isolado de URL. As URLs oficiais agora aparecem completas. Arquitetura reexecutada nos dois modos, com 7 testes aprovados em cada; builds CLI Debug e Release com 0 avisos.
- L1: medição CLI a partir dos descritores compilados e do código fixado. Acrescentadas quatro opções comuns e corrigidas opções de Configure list/export. 252 testes CLI aprovados. A contagem mede presença de entradas; paridade comportamental e COM seguem abertas.
- L2: script consulta as notas estáveis até a revisão fixada e emite candidatos com fonte. Uma ocorrência por si só não comprova introdução. Os itens sem evidência permanecem nulos; cobertura completa pendente.
- L3: busca dirigida indexa os símbolos oficiais nas fontes e grava arquivo/linha como evidência candidata. Os dois resultados de Validate têm atribuição exclusiva comprovada. Outras referências exigem análise de fluxo, inclusive códigos de helpers compartilhados.
- L4: ConfigurationTestResult classificado na tabela gerada a partir do segundo IDL, com status bruto preservado e cinco casos testados. Outros enums operacionais e HRESULTs permanecem abertos.
- L5: adicionada teoria para falha de execução já elevada, com os três valores de início e asserção de tentativa única. A medição separa fluxos em teoria de testes individuais e lacunas.
- L6: Info extrai apenas a versão invariável do cabeçalho oficial. O restante da saída localizada é preservado. Teoria cobre Info e Version com e sem canal.
- Medição L4/L5: o script cruza valores dos dois IDLs com a tabela gerada e distingue fluxos D3/D4/D6 executados por teorias dos fluxos em testes individuais. O numerador de COM conta correspondências simbólicas na tabela, separado da paridade de opções por função.
- L7: gate apontou indentação da teoria de Info no teste de arquitetura. Após corrigir a indentação, 7 testes de arquitetura aprovados em Debug e Release, sem repetição do gate inteiro.
- L7: builds Debug e Release do filtro com zero avisos. Arquitetura corrigida e retestada em ambos os modos, três provas falharam como esperado e foram restauradas, integrações CLI e COM in-process aprovadas. COM elevado não verificado, depende do proprietário. Contagens e comando no relatório; L1–L6 ainda têm lacunas registradas.
- M1: InstallOptions aplica sete propriedades adicionais; contrato nativo 1/2/4/5/6/7 registrado separadamente de SinceVersion. O atributo do IDL indica revisão de contrato, sem implicar diretamente uma versão release. Autenticação e demais superfícies COM continuam abertas.
- M2: os dois IDLs separam status de resultado, opções/filtros de entrada e valores auxiliares. O denominador da métrica de categoria COM agora conta apenas status; estágio, falha do motor e paridade dos valores de entrada em descritores ainda não foram demonstrados para todos os casos.
- M3: clone raso filtrado com 143 tags. Script reconhece as duas formas da definição central, inclui pré-lançamentos ou filtra estáveis e emite a linha oficial. A amostra ainda não cobre todas as 84 entradas nem prova a inclusão da opção em cada comando.
- M3/M4: no-vt e correlation confirmados como globais nas tags estáveis 1.0.11451 e 1.11.400. Moniker já constava no baseline. Para Sort/NoProgress a definição central antecede a nota usada no descritor e mantivemos a evidência documental. COMMAND_REQUIRES_ADMIN também sai de FontFlow antes da ação de uma fonte individual, sem prova de não início para o pedido inteiro; CLI conserva Unknown e não dispara nova elevação D4. Códigos de proibição agora usam categoria própria.
- M5: seis fluxos foram convertidos em teorias com cenários distintos. A teoria de precedência passou a cobrir todos os requisitos nomeados, inclusive DependsOnRequest e DoesNotRequireElevation. A medição confere os 16 fluxos específicos por teoria.
- M6: gate Debug/Release completo com 0 avisos e 378 testes aprovados por configuração. Três provas reproduzidas e revertidas. Integrações de leitura CLI e COM passaram; elevação não repetida. M5 medido 16/16. M1–M4 mantêm lacunas nos critérios descritos no relatório.
- C1: descritores recebem valores de dez enums IDL gerados, com teste de totalidade contra a projeção. Busca COM inclui PackageFamilyName/ProductCode, instalação aceita os dois escopos OrUnknown e inspeção aceita combinação de InstalledStatusType. Demais classes e valores continuam sem certificação.
- C3/C4: HRESULT 0x8A150019 indica preflight comprovado apenas nos três domínios de mutação de catálogo COM. CLI tem dois pontos de emissão, EnsureRunningAsAdmin e FontUninstallImpl. O segundo está dentro do fluxo por pacote, chamado também pelo lote; o wrapper transforma falhas individuais em erro agregado. Sem prova uniforme para o pedido inteiro, o resultado CLI conserva Unknown. Política e proibição não elegem nova tentativa.
- C5: 744 entradas CLI sem versão congeladas como HIPÓTESE; histórico e fontes preservados. Opções sem data chegam ao motor. Apenas rejeição de argumentos indicada pelo próprio motor com código bruto é normalizada em opção não suportada; erro local ou genérico permanece intacto. Teoria cobre os três casos.
- C2: o IDL confirma contract por tipo e membro. ApiInformation consulta presença de metadados WinRT visíveis ao processo; a especificação não garante que reflita a instância WinGet in-process ou servidor out-of-process acionado. PackageManager.Version devolve versão de cliente, sem revisão de contrato. Bloqueio de evidência: nenhuma consulta oficial à revisão do servidor foi identificada. Mantida revisão no descritor e versão de introdução do COM como HIPÓTESE.
- C6: clean/restore/build/test Debug e Release aprovados, 395 testes e 0 avisos por modo. Provas de totalidade, WPL001 e WPL004 falharam como esperado, com arquivos restaurados. CLI e COM in-process passaram em leitura. Relatório atualizado com contagens e lacunas; elevação depende do proprietário.
- InstallOptions. Métodos 25/80 → 25/80; propriedades 52/74 → 54/74; valores 49/101 → 52/101; revisões 16/74 → 18/74. InstallOptions 18/18. 101 testes COM aprovados.
- DownloadOptions (métodos, propriedades, valores, revisões): 25/80 → 25/80, 54/74 → 56/74, 52/101 → 52/101, 18/74 → 32/74. Seleção por versão/catálogo/canal e autenticação; revisões 7, 12 e 13 do IDL.
- RepairOptions (métodos, propriedades, valores, revisões): 25/80 → 25/80, 56/74 → 58/74, 52/101 → 52/101, 32/74 → 42/74. A revisão 11 vale para o grupo inicial e 12 para autenticação. A propriedade PackageVersionId é encaminhada; o IDL define a versão instalada como alvo efetivo do reparo.
- UninstallOptions (métodos, propriedades, valores, revisões): 25/80 → 25/80, 58/74 → 59/74, 52/101 → 52/101, 42/74 → 48/74. Revisões 4 e 5 do IDL. A propriedade PackageVersionId é encaminhada; o IDL define a versão instalada como alvo efetivo.
- AddPackageCatalogOptions (métodos, propriedades, valores, revisões): 25/80 → 25/80, 59/74 → 60/74, 52/101 → 52/101, 48/74 → 55/74. Nome encaminhado, revisões 12 e 29.
- RemovePackageCatalogOptions (métodos, propriedades, valores, revisões): 25/80 → 25/80, 60/74 → 61/74, 52/101 → 52/101, 55/74 → 57/74. Nome encaminhado pela porta; revisões por membro do IDL.
- EditPackageCatalogOptions (métodos, propriedades, valores, revisões): 25/80 → 25/80, 61/74 → 62/74, 52/101 → 52/101, 57/74 → 60/74. Nome encaminhado pela porta; revisões por membro do IDL.
- FindPackagesOptions (métodos, propriedades, valores, revisões): 25/80 → 25/80, 62/74 → 65/74, 52/101 → 52/101, 60/74 → 63/74. Seletores, filtros e limite são entradas tipadas da requisição; o descritor registra o contrato 1.
- PackageMatchFilter (métodos, propriedades, valores, revisões): 25/80 → 25/80, 65/74 → 68/74, 52/101 → 64/101, 63/74 → 66/74. Seletor e filtro declaram os três membros e valores do IDL.
- FindUnitProcessorsOptions (métodos, propriedades, valores, revisões): 25/80 → 25/80, 68/74 → 69/74, 64/101 → 70/101, 66/74 → 69/74. Flags de detalhe e propriedades da classe no contrato 4; descoberta serializada porque o IDL permite Download/Load.
- AuthenticationArguments (métodos, propriedades, valores, revisões): 25/80 → 25/80, 69/74 → 71/74, 70/101 → 70/101, 69/74 → 71/74. Membros no contrato 10; o uso pelos objetos de opções continua sujeito ao contrato 12.
- CreateCompositePackageCatalogOptions (métodos, propriedades, valores, revisões): 25/80 → 26/80, 71/74 → 74/74, 70/101 → 74/101, 71/74 → 74/74. Busca composta usa referências nomeadas, comportamento e escopo instalado.
- PackageManager (métodos, propriedades, valores, revisões): 26/80 → 28/80, 74/74 → 74/74, 74/101 → 80/101, 74/74 → 74/74. Consultas de catálogo por nome, predefinido e local; enums oficiais no descritor.
- PackageVersionInfo (métodos, propriedades, valores, revisões): 28/80 → 32/80, 74/74 → 74/74, 80/101 → 86/101, 74/74 → 74/74. Comparação, metadados por campo/localidade e teste de instalador aplicável.
- PackageManagerSettings (métodos, propriedades, valores, revisões): 32/80 → 35/80, 74/74 → 74/74, 86/101 → 86/101, 74/74 → 74/74. SetCallerIdentifier, SetStateIdentifier e SetUserSettings têm vínculo conferido. 135 testes COM aprovados.
- PackageCatalog (métodos, propriedades, valores, revisões): 35/80 → 36/80, 74/74 → 74/74, 86/101 → 86/101, 74/74 → 74/74. FindPackages síncrono acessível por ação explícita; FindPackagesAsync permanece no fluxo padrão.
- ConfigurationProcessor, variantes síncronas (métodos, propriedades, valores, revisões): 36/80 → 43/80, 74/74 → 74/74, 86/101 → 94/101, 74/74 → 74/74. Inclui flags de aplicação e nível de diagnóstico.
- PackageCatalogReference (métodos, propriedades, valores, revisões): 43/80 → 45/80, 74/74 → 74/74, 94/101 → 94/101, 74/74 → 74/74. Conexão síncrona e assíncrona com status e dados de catálogo.
- CatalogPackage (métodos, propriedades, valores, revisões): 45/80 → 47/80, 74/74 → 74/74, 94/101 → 94/101, 74/74 → 74/74. CheckInstalledStatus síncrono e consulta explícita GetPackageVersionInfo.
- ConfigurationProcessor, métodos de unidade (métodos, propriedades, valores, revisões): 47/80 → 57/80, 74/74 → 74/74, 94/101 → 94/101, 74/74 → 74/74. Detalhes, settings, all settings, Apply e Test síncronos e assíncronos. Settings preservados na serialização nativa.
- ConfigurationSet (métodos, propriedades, valores, revisões): 57/80 → 61/80, 74/74 → 74/74, 94/101 → 94/101, 74/74 → 74/74. Serialização nativa, ambientes das unidades e remoção por identificador do histórico. Corrigida a entrada de medição de GetAllUnits síncrono já ligado.
- ConfigurationUnit (métodos, propriedades, valores, revisões): 61/80 → 62/80, 74/74 → 74/74, 94/101 → 98/101, 74/74 → 74/74. Cópia nativa serializada e intenção opcional projetada do IDL.
- ConfigurationEnvironment (métodos, propriedades, valores, revisões): 62/80 → 62/80, 74/74 → 74/74, 98/101 → 101/101, 74/74 → 74/74. Contexto e identificador de processador aplicados à cópia da unidade em memória.
- IConfigurationStatics (métodos, propriedades, valores, revisões): 62/80 → 67/80, 74/74 → 74/74, 101/101 → 101/101, 74/74 → 74/74. Fábrica, processador, conjunto, unidade e disponibilidade ligados. Habilitação coberta só pela porta falsa.
- IConfigurationStatics2 (métodos, propriedades, valores, revisões): 67/80 → 68/80, 74/74 → 74/74, 101/101 → 101/101, 74/74 → 74/74. Criação nativa e seleção da ação verificadas com porta falsa.
- IConfigurationStatics3 (métodos, propriedades, valores, revisões): 68/80 → 69/80, 74/74 → 74/74, 101/101 → 101/101, 74/74 → 74/74. Criação nativa e seleção da ação verificadas com porta falsa.
- IConfigurationSetProcessorFactory (métodos, propriedades, valores, revisões): 69/80 → 70/80, 74/74 → 74/74, 101/101 → 101/101, 74/74 → 74/74. Cria o processador a partir do conjunto informado e devolve capacidades.
- IConfigurationSetProcessor (métodos, propriedades, valores, revisões): 70/80 → 72/80, 74/74 → 74/74, 101/101 → 101/101, 74/74 → 74/74. Ações e encaminhamento validados com porta falsa.
- IConfigurationUnitProcessor (métodos, propriedades, valores, revisões): 72/80 → 75/80, 74/74 → 74/74, 101/101 → 101/101, 74/74 → 74/74. Ações e encaminhamento validados com porta falsa.
- IGetAllSettingsConfigurationUnitProcessor (métodos, propriedades, valores, revisões): 75/80 → 76/80, 74/74 → 74/74, 101/101 → 101/101, 74/74 → 74/74. Ações e encaminhamento validados com porta falsa.
- IGetAllUnitsConfigurationUnitProcessor (métodos, propriedades, valores, revisões): 76/80 → 77/80, 74/74 → 74/74, 101/101 → 101/101, 74/74 → 74/74. Ações e encaminhamento validados com porta falsa.
- IFindUnitProcessorsSetProcessor (métodos, propriedades, valores, revisões): 77/80 → 78/80, 74/74 → 74/74, 101/101 → 101/101, 74/74 → 74/74. Ações e encaminhamento validados com porta falsa.
- IConfigurationGroupProcessor (métodos, propriedades, valores, revisões): 78/80 → 80/80, 74/74 → 74/74, 101/101 → 101/101, 74/74 → 74/74. Ações e encaminhamento validados com porta falsa.
- Fechamento C1/C2. Métodos 80/80, propriedades 74/74, valores 101/101, revisões 74/74. As quatro listas de faltantes saíram vazias. Gate limpo Debug e Release com zero avisos, zero erros e 471 testes aprovados em cada configuração, excluídas as categorias dependentes do ambiente.
- Auditoria COM sem filtro. Eventos 0/4, propriedades de saída 0/246, assinaturas sobrecarregadas 0/6. A lista nominal e a inclusão no escopo de paridade constam no relatório. Núcleo Release 44/44, incluindo oito casos de independência da revisão nativa.

### Paridade dos membros de saída COM v1.29.380

- Base fixa do IDL sem filtro. Ordem das frações por classe: eventos, propriedades de saída e assinaturas de sobrecarga. Base 0/4, 0/246, 0/6.
- AddPackageCatalogResult: 0/4, 0/246, 0/6 → 0/4, 2/246, 0/6.
- ApplyConfigurationSetResult: 0/4, 2/246, 0/6 → 0/4, 4/246, 0/6.
- ApplyConfigurationUnitResult: 0/4, 4/246, 0/6 → 0/4, 9/246, 0/6.
- AuthenticationInfo: 0/4, 9/246, 0/6 → 0/4, 11/246, 0/6.
- CatalogPackage: 0/4, 11/246, 0/6 → 0/4, 18/246, 4/6.
- CatalogPackageMetadata: 0/4, 18/246, 4/6 → 0/4, 40/246, 4/6.
- CheckInstalledStatusResult: 0/4, 40/246, 4/6 → 0/4, 42/246, 4/6.
- ConfigurationChangeData: 0/4, 42/246, 4/6 → 0/4, 45/246, 4/6.
- ConfigurationConflict: 0/4, 45/246, 4/6 → 0/4, 51/246, 4/6.
- ConfigurationConflictSetting: 0/4, 51/246, 4/6 → 0/4, 54/246, 4/6.
- ConfigurationEnvironment: 0/4, 54/246, 4/6 → 0/4, 55/246, 4/6.
- ConfigurationProcessor: 0/4, 55/246, 4/6 → 2/4, 55/246, 4/6.
- ConfigurationSet: 2/4, 55/246, 4/6 → 3/4, 61/246, 4/6.
- ConfigurationSetChangeData: 3/4, 61/246, 4/6 → 3/4, 66/246, 4/6.
- ConfigurationUnit: 3/4, 66/246, 4/6 → 3/4, 71/246, 4/6.
- ConnectResult: 3/4, 71/246, 4/6 → 3/4, 74/246, 4/6.
- Documentation: 3/4, 74/246, 4/6 → 3/4, 76/246, 4/6.
- DownloadResult: 3/4, 76/246, 4/6 → 3/4, 79/246, 4/6.
- EditPackageCatalogResult: 3/4, 79/246, 4/6 → 3/4, 81/246, 4/6.
- FindPackagesResult: 3/4, 81/246, 4/6 → 3/4, 85/246, 4/6.
- GetAllConfigurationUnitSettingsResult: 3/4, 85/246, 4/6 → 3/4, 87/246, 4/6.
- GetAllConfigurationUnitsResult: 3/4, 87/246, 4/6 → 3/4, 89/246, 4/6.
- GetConfigurationSetDetailsResult: 3/4, 89/246, 4/6 → 3/4, 90/246, 4/6.
- GetConfigurationUnitDetailsResult: 3/4, 90/246, 4/6 → 3/4, 93/246, 4/6.
- GetConfigurationUnitSettingsResult: 3/4, 93/246, 4/6 → 3/4, 95/246, 4/6.
- IApplyGroupMemberSettingsResult: 3/4, 95/246, 4/6 → 3/4, 100/246, 4/6.
- IApplyGroupSettingsResult: 3/4, 100/246, 4/6 → 3/4, 104/246, 4/6.
- IApplySettingsResult: 3/4, 104/246, 4/6 → 3/4, 107/246, 4/6.
- Icon: 3/4, 107/246, 4/6 → 3/4, 112/246, 4/6.
- IConfigurationGroupProcessor: 3/4, 112/246, 4/6 → 3/4, 113/246, 4/6.
- IConfigurationSetProcessorFactory: 3/4, 113/246, 4/6 → 4/4, 113/246, 4/6.
- IConfigurationStatics: 4/4, 113/246, 4/6 → 4/4, 114/246, 4/6.
- IConfigurationUnitProcessor: 4/4, 114/246, 4/6 → 4/4, 115/246, 4/6.
- IConfigurationUnitProcessorDetails: 4/4, 115/246, 4/6 → 4/4, 133/246, 4/6.
- IConfigurationUnitProcessorDetails2: 4/4, 133/246, 4/6 → 4/4, 134/246, 4/6.
- IConfigurationUnitProcessorDetails3: 4/4, 134/246, 4/6 → 4/4, 135/246, 4/6.
- IConfigurationUnitResultInformation: 4/4, 135/246, 4/6 → 4/4, 139/246, 4/6.
- IConfigurationUnitSettingDetails: 4/4, 139/246, 4/6 → 4/4, 147/246, 4/6.
- IDiagnosticInformation: 4/4, 147/246, 4/6 → 4/4, 149/246, 4/6.
- IGetAllSettingsResult: 4/4, 149/246, 4/6 → 4/4, 152/246, 4/6.
- IGetAllUnitsResult: 4/4, 152/246, 4/6 → 4/4, 155/246, 4/6.
- IGetSettingsResult: 4/4, 155/246, 4/6 → 4/4, 158/246, 4/6.
- InstalledStatus: 4/4, 158/246, 4/6 → 4/4, 161/246, 4/6.
- InstallResult: 4/4, 161/246, 4/6 → 4/4, 166/246, 4/6.
- ITestGroupSettingsResult: 4/4, 166/246, 4/6 → 4/4, 170/246, 4/6.
- ITestSettingsResult: 4/4, 170/246, 4/6 → 4/4, 173/246, 4/6.
- MatchResult: 4/4, 173/246, 4/6 → 4/4, 175/246, 4/6.
- MicrosoftEntraIdAuthenticationInfo: 4/4, 175/246, 4/6 → 4/4, 177/246, 4/6.
- OpenConfigurationSetResult: 4/4, 177/246, 4/6 → 4/4, 183/246, 4/6.
- PackageAgreement: 4/4, 183/246, 4/6 → 4/4, 186/246, 4/6.
- PackageCatalog: 4/4, 186/246, 4/6 → 4/4, 188/246, 4/6.
- PackageCatalogConnectionValidationEventArgs: 4/4, 188/246, 4/6 → 4/4, 189/246, 4/6.
- PackageCatalogInfo: 4/4, 189/246, 4/6 → 4/4, 198/246, 4/6.
- PackageCatalogReference: 4/4, 198/246, 4/6 → 4/4, 203/246, 4/6.
- PackageInstallerInfo: 4/4, 203/246, 4/6 → 4/4, 210/246, 4/6.
- PackageInstallerInstalledStatus: 4/4, 210/246, 4/6 → 4/4, 212/246, 4/6.
- PackageManager: 4/4, 212/246, 4/6 → 4/4, 213/246, 4/6.
- PackageVersionId: 4/4, 213/246, 4/6 → 4/4, 216/246, 4/6.
- PackageVersionInfo: 4/4, 216/246, 4/6 → 4/4, 224/246, 6/6.
- RefreshPackageCatalogResult: 4/4, 224/246, 6/6 → 4/4, 226/246, 6/6.
- RemovePackageCatalogResult: 4/4, 226/246, 6/6 → 4/4, 228/246, 6/6.
- RepairResult: 4/4, 228/246, 6/6 → 4/4, 233/246, 6/6.
- SourceAgreement: 4/4, 233/246, 6/6 → 4/4, 236/246, 6/6.
- TestConfigurationSetResult: 4/4, 236/246, 6/6 → 4/4, 238/246, 6/6.
- TestConfigurationUnitResult: 4/4, 238/246, 6/6 → 4/4, 241/246, 6/6.
- UninstallResult: 4/4, 241/246, 6/6 → 4/4, 246/246, 6/6.
- Testes de totalidade e tipos por classe, inscrição e cancelamento por evento, e rotas das seis sobrecargas.
- Arquitetura: o gate detectou um falso positivo em Windows.Foundation.DateTime. A regra aceita apenas seis nomes WinRT exatos nos descritores COM gerados. A suíte de arquitetura Debug passou após o ajuste.
- Fechamento. Medição Release dos dois IDLs sem filtro: eventos 4/4, propriedades de saída 246/246, assinaturas 6/6. Listas de faltantes vazias. Gate Debug e Release concluído com 556 testes por configuração e zero avisos de build. C2 e testes de independência preservados.
- C4 v1.29.380. Busca dirigida dos sete símbolos CLI de privilégio e política. COMMAND_REQUIRES_ADMIN permanece desconhecido e inelegível ao reenvio elevado. Dois estágios conclusivos registrados, INSTALLER_PROHIBITS_ELEVATION antes da execução e INSTALL_BLOCKED_BY_POLICY após o instalador. Evidências no relatório. CLI Release: 261 testes aprovados.
- C4 final e C5. Install e upgrade de alvo único classificam COMMAND_REQUIRES_ADMIN como não iniciada. Lotes, desinstalação e fontes permanecem desconhecidos. A segunda invocação usa o comando original sem ID de Resume. C5 mantém 744/924 históricas como HIPÓTESE e os testes confirmaram encaminhamento e preservação do código bruto.
- C6 final. Gate limpo com 569 testes aprovados em Debug e em Release, zero avisos e zero erros de build. Script sem filtro confirmou as contagens da revisão D1. Elevação COM: não verificado, depende do proprietário.
- Integração COM elevada retirada por decisão de design. Verificador sem passo elevado. Gate Debug e Release 573/573, zero avisos, medição CLI/COM concluída, D4 2/2.
