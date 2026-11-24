# Fase 2 · Fila de operações e notificações

## Exposição de backend

O denominador fixo da triagem é **4.536** ocorrências da Fase 1b. A tabela distribui as **184 exposições localizadas** por tipo principal exclusivo. A lista inclui pontos dinâmicos confirmados no código. O JSON distingue superfícies técnicas existentes.

| Tipo | Ocorrências |
|---|---|
| segurança ou infraestrutura | 58/184 |
| rota ou motor | 51/184 |
| saída ou código bruto | 40/184 |
| formato ou artefato de dados | 14/184 |
| etapa de execução | 13/184 |
| caminho ou comando | 8/184 |

A rota aparece como prefixo do status; a linha de progresso tem prioridade em execução. A dica pode mostrar o log inteiro, e a notificação agrega até duas linhas do status de itens neutros. [OperationsViewModel.cs:156](../../../src/WinProvision.Store/ViewModels/OperationsViewModel.cs#L156) [OperationsQueuePanel.xaml:60](../../../src/WinProvision.Store/Controls/OperationsQueuePanel.xaml#L60) [OperationsViewModel.cs:167](../../../src/WinProvision.Store/ViewModels/OperationsViewModel.cs#L167) [App.xaml.cs:230](../../../src/WinProvision.Store/App.xaml.cs#L230)

## Matriz compacta de falhas e estados

Estado descreve a execução. Motivo qualifica a falha. O histórico mapeia Completed para Succeeded e Canceled para Cancelled. Os demais resultados terminais podem cair em Failed, inclusive divergência e escopo incompatível. Ações abaixo são candidatas e dependem do contexto. [OperationHistoryService.cs:95](../../../src/WinProvision.Core/Services/OperationHistoryService.cs#L95)

| Valores técnicos agrupados | Mensagem curta | Ação | Detalhes técnicos |
|---|---|---|---|
| Queued | Na fila | Cancelar | Posição e solicitação |
| Running | Em andamento | Cancelar | Etapa, origem da medição e comando |
| Completed · Succeeded | Concluída | Fechar | Método, versões e resultado da verificação |
| Completed · Succeeded + reinício exigido | Reiniciar o computador | Reiniciar depois | Indicador de reinício e código retornado |
| Canceled · Cancelled · ElevationCanceled/OperationCanceled | Cancelada | Tentar novamente | Se a pessoa cancelou a autorização ou a operação |
| Unconfirmed/Divergent · Failed | Resultado não confirmado | Verificar aplicativo | Versão esperada e observada, motivo da divergência |
| NotApplicable · Failed · NoApplicableUpgrade | Atualização indisponível | Verificar atualizações | Versão, critérios e código de aplicabilidade |
| IncompatibleScope · Failed · IncompatibleScope/UserScopeElevationConflict/ElevationProhibited | Operação incompatível | Abrir normalmente | Contexto da conta e permissões usadas |
| UninstallTargetMismatch/UninstallTargetAmbiguous · Failed · UninstallTargetMismatch/UninstallTargetAmbiguous | Aplicativo não identificado | Ver aplicativos | IDs, versões e códigos dos produtos candidatos |
| Failed · Failed · InstallationInProgress | Aguardar outra instalação | Tentar novamente | Código do instalador e estado conhecido |
| Failed · Failed · FilesInUse | Fechar o aplicativo | Tentar novamente | Processos e arquivos apontados |
| Failed · Failed · DiskFull | Espaço insuficiente | Liberar espaço | Volume, bytes disponíveis e saída |
| Failed · Failed · RebootRequiredBeforeInstall | Reiniciar para continuar | Reiniciar depois | Código de reinício prévio |
| Failed · Failed · NoPackageFound | Aplicativo não instalado | Ver aplicativos | ID e inventário pesquisado |
| Failed · Failed · ElevationRequired | Permissão necessária | Tentar novamente | Operação protegida e código de permissão |
| Failed · Failed · BlockedByPolicy | Operação bloqueada | Ver detalhes | Política ou código conhecido e se houve execução |
| Failed · Failed · NoApplicableInstallers | Instalação incompatível | Ver detalhes | Arquitetura, sistema e opções de instalação |
| Failed · Failed · PackageAgreementsNotAccepted | Aceitar os termos | Ver termos | Fonte, termos e código de recusa |
| Failed · Failed · DownloadError | Falha ao baixar | Tentar novamente | URL sem credenciais, HTTP e saída |
| Failed · Failed · InstallerHashMismatch | Arquivo não verificado | Ver detalhes | Valores de verificação, origem e evidência de bloqueio |
| Failed · Failed · CatalogError | Catálogo indisponível | Tentar novamente | Fonte, HTTP e diagnóstico |
| Failed · Failed · PackageNotInCatalog | Aplicativo não encontrado | Atualizar lista | ID, fonte e código da consulta |
| Failed · Failed · Unknown/UninstallCommandFailed/InstallError/InternalError | Operação não concluída | Ver detalhes | Motivo bruto, códigos, comando e saídas permitidas |

## Antes e depois

O JSON lista **208 entradas**. A tabela destaca variantes representativas. P significa palavras e C significa caracteres. Os limites incidem sobre o modelo. Em resumo de lote, escolher singular ou plural pela contagem correspondente. O nome do aplicativo fica em campo próprio para manter títulos curtos.

| Papel | Atual | Proposta pt-BR | Antes → depois | Plural |
|---|---|---|---|---|
| título | Operações | Operações | 1 → 1 P |  |
| subtítulo | {completed} de {total} operação concluída | {concluidas} de {total} concluída | 41 → 33 C | Sim |
| subtítulo | {completed} de {total} operações concluídas, {failed} falharam | {concluidas} de {total} concluídas · Falhas: {falhas} | 62 → 53 C | Sim |
| título | Operação concluída | Resumo das operações | 2 → 3 P |  |
| subtítulo | {completed} concluída | {quantidade} concluída | 21 → 22 C | Sim |
| subtítulo | {completed} falhas | {quantidade} falhas | 18 → 19 C | Sim |
| subtítulo | {completed} canceladas | {quantidade} canceladas | 22 → 23 C | Sim |
| ação | Cancelar | Cancelar | 1 → 1 P |  |
| ação | Fechar | Fechar | 1 → 1 P |  |
| ação | Tentar novamente as que falharam | Repetir falhas | 5 → 2 P |  |
| ação | Limpar bem-sucedidas | Limpar sucessos | 2 → 2 P |  |
| ação | Ver saída do terminal | Ver detalhes | 4 → 2 P |  |
| ação | Abrir local de instalação | Abrir pasta | 4 → 2 P |  |
| ação | Repetir como administrador | Autorizar execução | 3 → 2 P |  |
| ação | Repetir interativamente | Acompanhar instalação | 2 → 2 P |  |
| dica | Disponível somente para operações de pacote. | Disponível para operações com aplicativos | 44 → 41 C |  |
| dica | {packageName} — versão {version} | Versão {versao} | 32 → 15 C |  |
| título | Instalando {packageName}... | Instalar | 2 → 1 P |  |
| título | Instalando {packageName}... | Instalar | 2 → 1 P |  |
| título | Processando {packageName}... | Baixar | 2 → 1 P |  |
| título | {packageName} instalado com sucesso | Instalação concluída | 4 → 2 P |  |
| título | {packageName} concluído; reinicie o Windows | Reiniciar o computador | 5 → 3 P |  |
| título | Falha ao instalar {packageName} | Falha ao instalar | 4 → 3 P |  |
| título | Instalando {packageName} cancelado | Instalação cancelada | 3 → 2 P |  |
| status | Operação na fila (posição {position})... | Na fila · posição {posicao} | 40 → 27 C |  |
| status | Baixando... {value}% | Baixando · {percentual}% | 20 → 24 C |  |
| status | Aguardando o WinGet... | Em andamento | 22 → 12 C |  |
| status | Verificando e preparando a instalação... | Em andamento | 40 → 12 C |  |
| status | Instalando com Chocolatey… | Em andamento | 26 → 12 C |  |
| status | Executando Force Uninstall... | Em andamento | 29 → 12 C |  |
| status | O download falhou. | Falha ao baixar | 18 → 15 C |  |
| status | WinGet COM | Detalhes técnicos | 10 → — C |  |
| status | WinGet CLI (fallback) | Detalhes técnicos | 21 → — C |  |
| status | A solicitação de elevação para instalar {packageName} foi cancelada. | Cancelada | 68 → 9 C |  |
| status | O sistema bloqueou a operação para "{packageName}". | Operação bloqueada | 51 → 18 C |  |
| status | A verificação de segurança de "{packageName}" falhou. O instalador não foi executado. | Arquivo não verificado | 85 → 22 C |  |
| status | Não foi possível instalar "{packageName}". Feche o WinProvision e abra-o sem "Executar como administrador". | Operação incompatível | 107 → 21 C |  |
| título | Saída da Operação: {packageName} | Detalhes técnicos | 4 → 2 P |  |
| status | Nenhum registro ainda | Sem registros | 21 → 13 C |  |
| ação | Copiar | Copiar | 1 → 1 P |  |

## UniGetUI

- Tom e vocabulário. O histórico usa rótulos curtos como “Canceled”. A falha usa um enunciado direto como “Installation failed”. No sucesso, a frase declara o resultado no passado e inclui o nome do pacote. Fontes locais em OperationHistoryRowViewModel.cs e PackageOperations.cs.
- Organização e idioma. O projeto copia lang_*.json para Assets/Languages. LanguageEngine lê o idioma preferido ou CurrentUICulture e resolve o locale com fallback para en. O dicionário usa a frase de origem como chave. Translate retorna a própria frase quando a tradução falta e aplica formatação a argumentos nomeados. A cópia tem en e pt_BR. Fontes locais em LanguageEngine.cs, UniGetUI.Core.LanguageEngine.csproj, LanguagesReference.json e lang_en.json.
- Licença. MIT, copyright de 2025 de Martí Climent, no LICENSE da raiz. Os exemplos ilustram a análise e ficaram fora das propostas do catálogo.

## Decisões pendentes

1. Definir se o resumo do lote enfatiza quantidade, falhas ou ambas e se o Windows recebe a mesma redação do toast interno.
2. Definir se Cancelada agrega recusa de autorização e cancelamento intencional, e se o usuário pode tentar novamente em ambos.
3. Escolher se a fila exibe percentuais de download quando a medição é confiável ou apenas Em andamento.
4. Definir quais ações de recuperação estarão disponíveis, especialmente reiniciar, abrir normalmente, rever termos e repetir. Os rótulos da matriz são sugestões editoriais, sem confirmação de novos comandos.
5. Definir quais dados podem ser copiados de Detalhes técnicos e a política de ocultação de dados sensíveis em caminhos, comandos e saída.
6. Decidir onde mostrar nome e versão do aplicativo, e como tratar nomes extensos. O rascunho usa títulos de ação ou resultado com nome em campo próprio.
7. Confirmar se as ações administrativas e interativas devem ficar em Detalhes técnicos ou em um menu avançado com redação simples.
8. Aprovar a redação em pt-BR e o tratamento de neutralidade, plural e variantes antes de redigir en-US.

## Cobertura e lacunas

- **224/224** arquivos com ocorrências da Fase 1b foram relidos. A leitura WinProvision abrangeu 231 arquivos distintos. Os três enums foram conferidos no código, com 39 valores únicos por enum cobertos na matriz.
- A triagem estática incluiu referências do catálogo, estados de execução e caminhos dinâmicos. Alcance de todos os caminhos indiretos, conteúdo bruto em execução, recursos declarados sem chamada individual, casos condicionados a dados externos e textos ausentes do inventário seguem sem confirmação.
- Os limites foram medidos na redação proposta. Comprimento após interpolação, apresentação em tela e disponibilidade das ações propostas precisam de confirmação. O rascunho cobre pt-BR.
