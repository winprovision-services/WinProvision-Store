# Blocos: ativar as Configurações experimentais e de Internet

Referência: `UniGetUI.Avalonia/Views/Pages/SettingsPages/Experimental.axaml` e `Internet` (MIT), em `C:\Users\Gabriel\Documents\UniGetUI-main\src`.
Hoje as opções abaixo estão com `Unavailable="True"` em `ExperimentalPage.axaml` e `InternetPage.axaml`.
Regras de sempre: um bloco por vez, `dotnet test WinProvision.Next.slnx` com 0 falhas, commit `[BLOCO-XX]` ao fim de cada um.
Cada toggle ativado perde o `Unavailable` e passa a gravar em `Platform.Configuration`, com teste de leitura/escrita.

## Grupo 1: ligar o que já tem base

| Bloco | Entrega | Chave no UniGetUI | Pontos de atenção |
|---|---|---|---|
| BLOCO-128 | Mostrar a versão na barra de título | `ShowVersionNumberOnTitlebar` | `MainWindowViewModel.TitleBarText`; aplicar ao reiniciar (como no UniGetUI). |
| BLOCO-129 | Desativar o limite de 1 minuto das operações | `DisableTimeoutOnPackageListingTasks` | O toggle é invertido na UI. Ler o valor no ponto onde o BLOCO-127 aplica o timeout. |
| BLOCO-130 | Otimizar CPU em segundo plano | `DisableDMWThreadOptimizations` | Ligar ao `IdleResourceGovernor` e ao EcoQoS já existentes; desligado = sem EcoQoS. |
| BLOCO-131 | Instalar também os já instalados ao instalar uma coleção | `InstallInstalledPackagesBundlesPage` | Parâmetro em `BundlesService`; padrão desligado. Ver `PackageBundlesPage.cs:124` no UniGetUI. |

## Grupo 2: exigem código novo pequeno

| Bloco | Entrega | Chave no UniGetUI | Pontos de atenção |
|---|---|---|---|
| BLOCO-132 | URL personalizada do banco de ícones e capturas | `IconDataBaseURL` | `PackageMediaDatabase.DatabaseUrl` hoje é `static readonly null`. Torná-lo configurável, validar `https`, vazio = padrão. |
| BLOCO-133 | Verificação de integridade ao iniciar | `DisableIntegrityChecks` | Reaproveitar hashing do `WinProvision.Core` e a checagem de `Tools/`. Em segundo plano, sem travar a abertura. |
| BLOCO-134 | Aguardar a Internet antes de tarefas de rede | `DisableWaitForInternetConnection` | Serviço comum em `WinProvision.Core` (`WaitForInternetConnection`), usado por atualizações, backup e LAN. Porta em `UniGetUI.Core.Tools/Tools.cs:1568`. |

## Grupo 3: Proxy (bloco próprio)

| Bloco | Entrega | Chaves | Pontos de atenção |
|---|---|---|---|
| BLOCO-135 | Proxy personalizado, endereço e autenticação | `ProxyURL`, `EnableProxyAuth`, `ProxyUsername` | Senha guardada com DPAPI (bloco 20). Aplicar em `HttpClient`, variáveis de ambiente dos processos dos provedores e nas ferramentas de `Tools/`. Capabilities por provedor (`SupportsProxyAuth`), como em `ProcessEnvironmentConfigurator`. Sem reflexão, compatível com NativeAOT. |

## Decisão pendente (fora dos blocos acima)

- **API em segundo plano** (`DisableApi`, porta 7058): o WinProvision não tem widgets nem app de compartilhamento. Decidir se vira API de status da CLI/LAN ou se sai da tela.
- **GSudo, Catálogo de software, Editor de catálogo**: existem só no UniGetUI; ficam fora, conforme `docs/12`.
