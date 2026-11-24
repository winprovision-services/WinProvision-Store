# WinProvision Store · Fase 1b

## Totais por categoria

| Categoria | Ocorrências |
|---|---|
| visivel_ao_usuario | 1458/4536 |
| tecnico_interno | 559/4536 |
| log_ou_saida_bruta | 146/4536 |
| marca_ou_produto | 74/4536 |
| nao_confirmado | 2299/4536 |

**1458 visíveis confirmados**, incluindo 721 reclassificados nesta fase.

| Área | Visíveis | Papel | Visíveis |
|---|---|---|---|
| Atualizações | 43 | ação | 242 |
| Coleções e perfis | 17 | erro | 54 |
| Configurações | 383 | notificação | 8 |
| Conta e backup | 92 | outro | 748 |
| Descobrir | 30 | status | 237 |
| Detalhes | 154 | subtítulo | 6 |
| Gerenciadores e logs | 66 | título | 163 |
| Histórico de operações | 47 |  |  |
| Infraestrutura e componentes compartilhados | 101 |  |  |
| Instalados | 8 |  |  |
| Janela e navegação | 18 |  |  |
| NoticeBar | 12 |  |  |
| Office | 78 |  |  |
| Operações e notificações | 175 |  |  |
| Provisionamento e LAN | 193 |  |  |
| Sobre | 41 |  |  |

O papel segue a propriedade ou a posição demonstrada no controle. Títulos e subtítulos são cabeçalhos ou linhas secundárias dedicadas. Ações são textos de controles acionáveis. Estado, erro e aviso seguem o destino do dado. Descrições e dicas sem papel específico ficam em outro.

## Pendências por motivo

| Motivo | Antes | Restantes | Impedimento recorrente |
|---|---|---|---|
| fluxo indireto | 2061 | 1683 | Retorno, catálogo ou adaptador com caminho incompleto |
| string montada | 521 | 458 | Composição sem destino demonstrado |
| binding dinâmico | 301 | 68 | Chave ou binding sem consumidor ativo identificado |
| outro | 249 | 19 | Literal ou ativação de controle sem uso demonstrado |
| valor vindo de dado externo | 82 | 71 | Valor final ou ramo de exibição depende de fonte externa |

## Estados técnicos

Pontos contam arquivo e linha únicos de tradução direta ou indireta. O inventário também distingue classificação, encaminhamento e redação de log. Os fluxos de fila, histórico, detalhes e notificação têm evidências próprias no JSON.

| Estado | Pontos | Arquivos principais |
|---|---|---|
| OperationHistoryStatus (ramo padrão) | 1 | OperationHistoryViewModel.cs |
| OperationHistoryStatus.Cancelled | 2 | OperationHistoryService.cs, OperationHistoryViewModel.cs |
| OperationHistoryStatus.Failed | 4 | OperationHistoryService.cs, OperationHistoryViewModel.cs |
| OperationHistoryStatus.Succeeded | 7 | OperationHistoryService.cs, OperationHistoryViewModel.cs |
| OperationState.Canceled | 6 | OperationHistoryEntry.cs, OperationHistoryService.cs, OperationsViewModel.cs |
| OperationState.Completed | 11 | OperationHistoryEntry.cs, OperationHistoryService.cs, OperationsViewModel.cs |
| OperationState.Divergent | 2 | OperationHistoryEntry.cs, OperationsViewModel.cs |
| OperationState.Failed | 5 | OperationHistoryEntry.cs, OperationHistoryService.cs, OperationsViewModel.cs |
| OperationState.IncompatibleScope | 3 | InstalledPackagesViewModel.cs, OperationHistoryEntry.cs, OperationsViewModel.cs |
| OperationState.NotApplicable | 2 | OperationHistoryEntry.cs, OperationsViewModel.cs |
| OperationState.Queued | 3 | OperationsViewModel.cs |
| OperationState.Running | 2 | OperationsViewModel.cs |
| OperationState.Unconfirmed | 4 | OperationHistoryEntry.cs, OperationsViewModel.cs |
| OperationState.UninstallTargetAmbiguous | 2 | OperationHistoryEntry.cs, OperationsViewModel.cs |
| OperationState.UninstallTargetMismatch | 2 | OperationHistoryEntry.cs, OperationsViewModel.cs |
| WingetFailureReason.BlockedByPolicy | 2 | OperationsViewModel.cs, WingetErrorTranslator.cs |
| WingetFailureReason.CatalogError | 2 | OperationsViewModel.cs, WingetErrorTranslator.cs |
| WingetFailureReason.DiskFull | 2 | OperationsViewModel.cs, WingetErrorTranslator.cs |
| WingetFailureReason.DownloadError | 2 | OperationsViewModel.cs, WingetErrorTranslator.cs |
| WingetFailureReason.ElevationCanceled | 4 | OfficeDeploymentToolService.cs, OperationsViewModel.cs, UpdatesViewModel.cs, WingetErrorTranslator.cs |
| WingetFailureReason.ElevationProhibited | 1 | WingetErrorTranslator.cs |
| WingetFailureReason.ElevationRequired | 2 | OperationsViewModel.cs, WingetErrorTranslator.cs |
| WingetFailureReason.FilesInUse | 2 | OperationsViewModel.cs, WingetErrorTranslator.cs |
| WingetFailureReason.IncompatibleScope | 2 | InstalledPackagesViewModel.cs, WingetErrorTranslator.cs |
| WingetFailureReason.InstallError | 2 | OperationsViewModel.cs, WingetErrorTranslator.cs |
| WingetFailureReason.InstallationInProgress | 2 | OperationsViewModel.cs, WingetErrorTranslator.cs |
| WingetFailureReason.InstallerHashMismatch | 2 | OperationsViewModel.cs, WingetErrorTranslator.cs |
| WingetFailureReason.InternalError | 2 | OperationsViewModel.cs, WingetErrorTranslator.cs |
| WingetFailureReason.NoApplicableInstallers | 2 | OperationsViewModel.cs, WingetErrorTranslator.cs |
| WingetFailureReason.NoApplicableUpgrade | 2 | OperationsViewModel.cs, WingetErrorTranslator.cs |
| WingetFailureReason.NoPackageFound | 2 | OperationsViewModel.cs, WingetErrorTranslator.cs |
| WingetFailureReason.OperationCanceled | 3 | OperationsViewModel.cs, WingetErrorTranslator.cs |
| WingetFailureReason.PackageAgreementsNotAccepted | 2 | OperationsViewModel.cs, WingetErrorTranslator.cs |
| WingetFailureReason.PackageNotInCatalog | 2 | OperationsViewModel.cs, WingetErrorTranslator.cs |
| WingetFailureReason.RebootRequiredBeforeInstall | 2 | OperationsViewModel.cs, WingetErrorTranslator.cs |
| WingetFailureReason.UninstallTargetAmbiguous | 1 | WingetErrorTranslator.cs |
| WingetFailureReason.UninstallTargetMismatch | 1 | WingetErrorTranslator.cs |
| WingetFailureReason.UserScopeElevationConflict | 2 | OperationsViewModel.cs, WingetErrorTranslator.cs |

## Limites editoriais

- Títulos com mais de 4 palavras. **21/163**.
- Subtítulos com mais de 60 caracteres. **1/6**.
- A ordem usa o excesso na unidade de cada papel. A medida é a do texto registrado. Placeholders contam como uma palavra em títulos.

| Tela | Papel e medida | Texto |
|---|---|---|
| Office | subtítulo · 142 caracteres | {SelectedCount} de {ApplicableCount} aplicativos · {(_office.HasInstalledProducts ? CatalogState("installed") : CatalogState("notInstalled"))} |
| Configurações | título · 10 palavras | Notificações do Windows quando o app estiver em segundo plano |
| Gerenciadores e logs | título · 8 palavras | Opções de instalação padrão para pacotes do {name} |
| Operações e notificações | título · 7 palavras | Avisar se o domínio do instalador mudar |
| Configurações | título · 6 palavras | Permitir pedidos de administrador pelo Elevator |
| Configurações | título · 6 palavras | Aceitar argumentos silenciosos de fontes externas |
| Configurações | título · 6 palavras | Limite de espaço para imagens baixadas |
| Configurações | título · 6 palavras | Verificar se uma imagem mudou após |
| NoticeBar | título · 6 palavras | Preferências de risco diferentes do padrão |
| Configurações | título · 5 palavras | Permitir argumentos silenciosos informados manualmente |
| Configurações | título · 5 palavras | Atualizar o WinProvision Store automaticamente |
| Configurações | título · 5 palavras | Capturas de tela dos aplicativos |
| Gerenciadores e logs | título · 5 palavras | Fontes e configurações do WinGet |
| Operações e notificações | título · 5 palavras | {packageName} concluído; reinicie o Windows |
| Gerenciadores e logs | título · 5 palavras | Preferências do gerenciador de pacotes |

## Montagem em C#

**110/1458** textos visíveis são montados em C#. Precisam de plural **20**, lista **2** e data **3**. Um texto pode entrar em mais de uma contagem.

## Candidatas a piloto

A ordem prioriza a variedade dos quatro tipos e depois o volume confirmado. Confirmação longa significa mais de 60 caracteres em um corpo com destino de confirmação demonstrado.

| Tela ou área | Plural | Estado técnico | Confirmação longa | Montagem em C# |
|---|---|---|---|---|
| Fila de operações e notificações | 10 | 83 | 0 | 12 |
| Coleções e perfis | 4 | 0 | 2 | 5 |
| Histórico de operações | 0 | 7 | 1 | 3 |

## Cobertura e lacunas

- **224/224** arquivos do inventário relidos. **185/185 C#**, **21/21 XAML** e **18/18 JSON**. A leitura complementar abrangeu 522 arquivos distintos.
- Permanecem sem confirmação as condições em execução, valores externos, variantes de exceção e trajetos indiretos sem destino estático demonstrado. O mapa lista os pontos encontrados na fonte. A exaustividade de todos os ramos, delegados e chaves dinâmicas ficou sem verificação.
- A auditoria partiu das 4.536 ocorrências existentes. O total de textos visíveis fora desse conjunto e a expansão dos placeholders em execução ficaram sem verificação.
