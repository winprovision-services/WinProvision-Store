# Fase 7b — Coleções e início de Provisionamento

## Parte 1 — pendências da Fase 6c

- Teste novo: `DiscoverResultCountsUseLocalizedPluralForms` (1.853 → 1.854 aprovados).
- Descobrir ainda mostra dados externos/curados em `Controls/DiscoverShowcase.xaml:9,25–28,44–47,55,88–89,122` (nome, publicador, origem, avaliação e instalações); prateleira “Navegadores” em `ViewModels/StorefrontViewModel.cs:1274`; estrela decorativa em `Controls/DiscoverShowcase.xaml:43`.
- WMC1510: baseline oficial 43 avisos únicos por arquivo/linha. Divergência da 6c não foi reaberta.

## Migração desta fase

| Área | Antes | Depois |
|---|---|---|
| Coleções e perfis | 45 chaves existentes; mensagens diretas de status, falha, progresso e confirmação no ViewModel; 8 avisos WMC1510 no template | 93 chaves por idioma; estados e mensagens passaram ao `ICopyProvider`; contagens usam plural; 8 bindings compilados tipados |
| Provisionamento | Texto direto no título, ações e estados de imagem/perfil | 27 chaves por idioma; título e ações principais, status de imagem/importação/exportação e estado vazio migrados |
| LAN | Fora do escopo | Sem alterações |

- Coleções adicionou 48 chaves por idioma. Reutiliza as 45 chaves anteriores, `operation.canceled`, `operation.failed`, `OperationCopy.Running/Failure` e o mapa existente de falhas.
- Provisionamento criou a área no carregador, 27 chaves por idioma e `empty.provisioning.wallpapers.title/subtitle`; usa `ICopyProvider` e `Describe.EmptyState`. Sem mecanismo novo.
- Backend removido do status comum de Coleções: progresso do serviço não repassa mais `OfflineCollectionProgress.Message`; a lista/relatório omite `Stage` e `Reason`. Erros seguem para `WinProvisionLog`; detalhes técnicos não são apresentados nessa lista.
- Exceções temporárias na guarda de literais, uma por termo ainda pendente da decisão da Fase 7: formato hexadecimal `#RRGGBB` (`ProvisioningViewModel.cs:391`) e regra do nome do computador (`ProvisioningViewModel.cs:393`). Comentários no teste explicam cada exceção.

## Termos técnicos mantidos, ainda aguardando decisão

| Tela | Texto/termo pendente | Arquivo e linha |
|---|---|---|
| Provisionamento | “Windows” na descrição | `Views/ProvisioningPage.xaml:35` |
| Provisionamento | “Tema do Windows” | `Views/ProvisioningPage.xaml:64` |
| Provisionamento | “Nome do computador” (rótulo e placeholder) | `Views/ProvisioningPage.xaml:58` |
| Provisionamento | Formato “hexadecimal … #RRGGBB” | `ViewModels/ProvisioningViewModel.cs:391` |
| Provisionamento | Regra com “nome do computador”, letras, números e hífens | `ViewModels/ProvisioningViewModel.cs:393` |
| LAN | “Endereço do servidor” e endereço principal | `Views/SettingsPage.xaml:397,399` |
| LAN | “Token” e código de conexão | `Views/SettingsPage.xaml:415,422,425,427,434–435` |
| LAN | “HTTP” e código de resposta | `Views/SettingsPage.xaml:469` |
| LAN | “Porta”, token HTTP sem criptografia e porta do servidor | `Views/SettingsPage.xaml:479–480` |
| LAN | Endereço HTTP, exemplo `http://192.168.1.20:8080` e token | `Views/SettingsPage.xaml:502–508` |
| LAN | Hash, SHA-256 e assinatura | `Views/SettingsPage.xaml:560–562,570–571` |
| LAN | `Zone.Identifier` e sua remoção | `Views/SettingsPage.xaml:573–574` |
| LAN | Argumentos silenciosos e timeout em segundos | `Views/SettingsPage.xaml:575,577` |

## WMC1510 e validação

- Rebuild limpo Release x64: **43 avisos únicos antes → 35 depois**. Os oito pontos de `CollectionsPage.xaml` foram removidos; os 35 restantes são de `MainWindow.xaml` (3), `NoticeBar.xaml` (7), `OfficePreferencesPage.xaml` (20) e `SettingsNavigationCard.xaml` (5). `ProvisioningPage.xaml` não acrescentou aviso.
- Debug x64: sucesso, 0 avisos/erros. Release Native AOT `win-x64`: publish final concluído; `WinProvision.Store.exe` (48.488.960 bytes) iniciou e manteve a janela `WinProvision Store` aberta por mais de 8 s.
- Suíte `WinProvision.Store.slnx`: 1.854 aprovados, 5 ignorados e a falha conhecida `WinGetComArchitectureTests.WinGetComProjectionTypesAreConfinedToProviderExceptStoreAotMetadata`; nenhuma falha nova contra o baseline de 1.854 aprovados.
- Testes dirigidos de catálogo/guarda: 19/19 aprovados. Os quatro catálogos tocados foram validados como objetos JSON não vazios antes dos commits.
- Commits: `289b229` (mensagens de Coleções); `4235b96` (mensagens de Provisionamento); `61ce695` (bindings compilados de Coleções). Branch mantida: `icones-padronizacao-wip`.

## Textos que sobraram e conferência manual

- Coleções: não restaram atribuições literais de status, erro ou confirmação no ViewModel. Conteúdo dinâmico dos pacotes continua vindo dos dados externos. Outros rótulos XAML da área permanecem os já migrados na Fase 7a.
- Provisionamento: ainda há rótulos e opções estáticas em `Views/ProvisioningPage.xaml:35,53–76,93,111–123`; texto de prévia ilustrativa em `:127–190`; e opções `Choice.Label` em `ViewModels/ProvisioningViewModel.cs:64–75`. As duas mensagens técnicas listadas acima permanecem no ViewModel.
- A janela foi iniciada, mas não consegui vincular a árvore de acessibilidade do CUA à janela nessa sessão. Conferir manualmente no executável publicado: abrir Coleções e testar seleção, instalação, download, limpar/excluir e exportação; confirmar que progresso/relatório não mostra etapas nem erro bruto; abrir Provisionamento, conferir o estado vazio de imagens, os campos, validação e importação/exportação; alternar pt-BR/en-US sem reiniciar e verificar fallback e atualização dos rótulos. LAN não foi aberta nem alterada.
- Ainda falta migrar os rótulos/opções restantes de Provisionamento. Os termos técnicos da tabela permanecem sem alteração até nova decisão; os dados externos de Descobrir seguem fora do catálogo.
