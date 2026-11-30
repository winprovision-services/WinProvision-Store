# Mapa de Configurações — Fase 11

Somente leitura. A tela e os ViewModels foram conferidos; nenhuma tela de Configurações foi alterada.
A contagem representa slots de texto visíveis mapeados na Fase 9 e rechecados nos arquivos abaixo.

| Seção | Textos | Arquivos principais | Termos técnicos visíveis |
|---|---:|---|---|
| Geral | 14 | `Views/SettingsPage.xaml`; `ViewModels/SettingsViewModel.General.cs`; `Assets/elevation-settings.json` | CLI, cache |
| Interface | 23 | `Views/SettingsPage.xaml`; `ViewModels/SettingsViewModel.cs` | tema, página inicial |
| Provisionamento | 4 | `Views/SettingsPage.xaml`; `ViewModels/ProvisioningViewModel.cs` | perfil do Windows, plano de energia |
| Elevator | 23 | `Views/SettingsPage.xaml`; `ViewModels/SettingsViewModel.Elevation.cs`; catálogo de preferências/avisos | Elevator, UAC, SHA-256, worker, argumentos |
| Desenvolvedor | 89 | `Views/SettingsPage.xaml`; `ViewModels/SettingsViewModel.Lan.cs`; `Assets/notices.json`; dados de preferências | HTTP, IP, porta, token, servidor, URI, SHA-256, Zone.Identifier, comandos, registros |
| Manutenção | 16 | `Views/SettingsPage.xaml`; `ViewModels/SettingsViewModel.Maintenance.cs`; catálogo de preferências | tarefa em segundo plano, intervalo, horário, cache |
| Notificações | 16 | `Views/SettingsPage.xaml`; `ViewModels/SettingsViewModel.cs`; catálogo de preferências | notificações do Windows, Não incomodar, gravidade |
| Execução | 13 | `Views/SettingsPage.xaml`; `ViewModels/SettingsViewModel.Execution.cs`; catálogo de preferências | WinGet CLI/COM, escopo, argumentos, instalador |
| Operações | 15 | `Views/SettingsPage.xaml`; `ViewModels/SettingsViewModel.Operations.cs`; `SettingsViewModel.Portability.cs` | lote, downloads, instalação, atualização, cache |

Total mapeado: **213** textos (14+23+4+23+89+16+16+13+15).

## Rótulos acima de quatro palavras

- Navegação/categoria: “Autorizações, elevação de operações e integridade do WinProvision Elevator” (`SettingsPage.xaml:77–80`).
- Elevator: “Permitir pedidos de administrador pelo Elevator”; “Permitir argumentos silenciosos informados manualmente”; “Aceitar argumentos silenciosos de fontes externas”; “Caminho, versão e última verificação” (`SettingsPage.xaml`, seção Elevator).
- Geral: “Atualizar o WinProvision Store automaticamente” (`SettingsPage.xaml`, seção Geral).
- Manutenção/Cache: “Limite de espaço para imagens baixadas” (`SettingsPage.xaml`, seção Manutenção).
- Operações: “Avisar se o domínio do instalador mudar” (`SettingsPage.xaml`, seção Operações).
- A busca da tela também expõe descrições longas de categoria (`SettingsPage.xaml:77–124`).

## Confirmações e avisos longos

- Limpar instaladores, com quantidade e tamanho (`SettingsViewModel.Cache.cs:232`).
- Ativar preferências de risco; aviso obtido do catálogo (`SettingsViewModel.Elevation.cs:190–193`).
- Instalar por LAN, com contagem e itens sem assinatura (`SettingsViewModel.Lan.cs:876–882`).
- Aplicar atualização do app (`SettingsViewModel.Operations.cs:222–225`).
- Importar configurações portáteis (`SettingsViewModel.Portability.cs:61–65`).
- Avisos dinâmicos de risco (`SettingsPage.xaml:278–298, 378–419, 729`).

## Ordem de fases proposta (60–100 textos)

1. Geral (14) + Interface (23) + Provisionamento (4) + Elevator (23) = **64**.
2. Manutenção (16) + Notificações (16) + Execução (13) + Operações (15) = **60**.
3. Desenvolvedor = **89**, isolada por concentrar rede, autenticação e detalhes de execução.
