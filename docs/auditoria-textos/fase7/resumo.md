# Fase 7 — ponto de parada

## Parte 1 — Fase 6c

- **WMC1510:** o resumo anterior não fecha aritmeticamente: 90 → 43 no total implica 47 avisos fora de Descobrir, enquanto ele atribui 43 a Descobrir e zero depois. O log de compilação preservado registra, na reconstrução imediatamente anterior à remoção, 40 pontos únicos em `DiscoverShowcase.xaml` e 47 fora dela (87 no total, já após três alterações no XAML). O log final preservado registra 43 pontos, todos fora de Descobrir. Os registros disponíveis não permitem reconciliar os três pontos entre a linha de base 90 e o log 87, nem os quatro pontos entre os 47 de fora e os 43 finais; o resumo da 6c não documentou essa variação.
- Pontos ainda listados no diagnóstico final: `CollectionsPage.xaml` (8), `MainWindow.xaml` (3), `NoticeBar.xaml` (7), `OfficePreferencesPage.xaml` (20) e `SettingsNavigationCard.xaml` (5). Total: 43 pontos únicos.
- **Mutação da guarda:** inseri temporariamente `MUTATION_DISCOVER_VISIBLE` em `Controls/DiscoverShowcase.xaml`. `QueueDoesNotRenderLiteralOrProcessOutput` falhou e nomeou arquivo e texto. O XAML foi restaurado; a mutação não está no diff.
- **Teste novo na 6c:** `DiscoverResultCountsUseLocalizedPluralForms`, que elevou o total reportado de 1.853 para 1.854 aprovados.
- **Descobrir restante:** nome, publicador, origem, avaliações/instalações e título curado vêm dos dados externos/curadoria em `Controls/DiscoverShowcase.xaml` (linhas 9, 25–28, 44–47, 55, 88–89 e 122); “Navegadores” em `ViewModels/StorefrontViewModel.cs:1274`; `★` decorativo em `Controls/DiscoverShowcase.xaml:43`.

## Parte 2 — ponto parcial em Coleções

Apliquei a decisão de simplificar os rótulos, preservando os campos necessários à configuração. **A migração não está completa:** parei após o primeiro conjunto revisável de Coleções; Provisionamento e LAN ainda não foram migrados.

| Recorte | Antes | Depois |
|---|---:|---:|
| Ações do painel e diálogos de coleção | 27 posições de ação + 12 ocorrências de diálogo/status com literais | Catálogo `collections` em pt-BR/en-US; 45 entradas por idioma |
| Faixa do relatório de exportação | 4 rótulos/dica literais | Catálogo `collections` e atualização ao trocar idioma |
| Resumo/seleção/estado vazio | 4 mensagens literais | `ICopyProvider`, modelos com números e `Describe.EmptyState` |

- **Chaves novas:** 45 entradas em cada catálogo `collections.json`, incluindo ações, diálogos, estados vazios, subtítulo plural e rótulos do relatório. A lista de ações usa `collections.action.*`.
- **Reaproveitado:** `ICopyProvider`, `Describe.EmptyState` e a troca de idioma já existentes. Nenhum mecanismo novo foi criado. Catálogos foram validados após a última gravação: cada arquivo é objeto JSON não vazio.
- **Backend:** a exceção de ação não é mais interpolada no status comum; o fluxo mostra uma mensagem genérica. Ainda há status de execução/relatório e mensagens em `CollectionsViewModel.cs` que não foram migrados.
- **Termos técnicos encontrados e proposta solicitada:**

| Tela/arquivo, linha | Texto/termo | Proposta após sua decisão de simplificar |
|---|---|---|
| LAN, `SettingsPage.xaml:469` | HTTP e código de resposta | Manter apenas na atividade avançada |
| LAN, `SettingsPage.xaml:479–503` | porta, token, servidor, endereço HTTP, exemplo de URL | Simplificar rótulos; preservar valores e instruções que permitem conectar |
| LAN, `SettingsPage.xaml:560–577` | hash/SHA-256, assinatura, `Zone.Identifier`, argumentos, timeout | Mostrar estado resumido na lista; detalhes no conteúdo expandido |
| Provisionamento, `ProvisioningPage.xaml` e `ProvisioningViewModel.cs:354` | Windows, cor hexadecimal `#RRGGBB`, nome do computador | Simplificar a redação e preservar o formato exigido para a cor |
| Coleções, `CollectionsViewModel.cs` | JSON, PowerShell, ZIP, ID, nome de gerenciador | Ainda visíveis em mensagens/status; revisar e migrar antes de encerrar esta área |

## Validação e pendências

- WMC1510: referência antes desta fase = 43; após o recorte parcial = 43. Os bindings restantes de Coleções não foram migrados.
- Debug x64: build concluído, zero avisos e zero erros.
- Testes de `WinProvision.Store.slnx`: 1.854 aprovados, 4 ignorados e a falha conhecida `WinGetComArchitectureTests.WinGetComProjectionTypesAreConfinedToProviderExceptStoreAotMetadata`; nenhuma falha nova.
- Release Native AOT e execução do executável publicado **não realizados**: a migração foi interrompida antes da validação final. Conferir manualmente após a continuação: estados e exportações de Coleções; campos e mensagens de Provisionamento; conexão, sincronização, integridade do instalador e troca pt-BR/en-US na LAN.
- **Falta migrar:** mensagens/status de `CollectionsViewModel.cs`; os textos restantes de `CollectionsPage.xaml`/ViewModel; todos os textos visíveis de `ProvisioningPage.xaml`, `ProvisioningViewModel.cs` e da seção LAN em `SettingsPage.xaml`/`SettingsViewModel.Lan.cs`; termos técnicos da tabela; testes literais e WMC1510 dessas áreas; Release Native AOT e conferência do executável.
- **Cobertura desta fase:** leitura confirmada de `CollectionsPage.xaml(.cs)`, `CollectionsViewModel.cs`, `CollectionsPackageScreenProvider.cs`, `ProvisioningPage.xaml(.cs)`, `ProvisioningViewModel.cs`, `SettingsPage.xaml`, `SettingsViewModel.Lan.cs`, `LanProvisioningService.cs`, catálogos e testes citados. Os fluxos completos de exportação/relatório, todos os estados de Provisionamento/LAN e a execução visual AOT não foram verificados.

### Exemplos de texto migrado (contagem de caracteres)

| Antes | Depois | Contagem antes → depois |
|---|---|---:|
| Tentar novamente os que falharam | Tentar novamente | 32 → 16 |
| A retentativa fica indisponível enquanto outra operação está em andamento. | Aguardar a operação atual | 74 → 25 |
| Abrir pasta do ZIP | Abrir pasta | 18 → 11 |
| Copiar relatório | Copiar relatório | 16 → 16 |
| Deseja excluir a coleção “{profile}”? | Excluir {profile}? Os aplicativos instalados permanecem. | 37 → 56 |

A última confirmação passou a usar `{profile}` no modelo e tem 56 caracteres sem contar o valor substituído; o comprimento visível varia com o nome da coleção.

### Textos ainda visíveis no escopo não migrado

- Coleções: `CollectionsViewModel.cs:361, 430, 457, 463, 760–847, 884–930, 961–1048, 1071–1289, 1302–1331` (status, resultados de operações, download/exportação, erros, progresso e confirmações).
- Provisionamento: `ProvisioningPage.xaml:35–228` e `ProvisioningViewModel.cs:113–392` (títulos, controles, prévia, estados, validação, importação e exportação).
- LAN: `SettingsPage.xaml:397–577` e `SettingsViewModel.Lan.cs:36–219, 293–792` (endereços, token, porta, conexão, sincronização, integridade, assinatura e instalação).
- O teste de literais foi ampliado para a marcação de Coleções e os diálogos em `CollectionsPage.xaml.cs`; ainda não cobre os literais do ViewModel de Coleções nem Provisionamento e LAN.
