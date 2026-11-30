# Fase 9b — Gerenciadores e logs

Branch: `icones-padronizacao-wip`. Commits: `6f4bbba` (calendário por cultura), `1badf7e` (migração Gerenciadores) e `cfe6c20` (teste do catálogo).

## Parte 1 — pendências

1. **WMC1510 — reconciliado.** Rebuild limpo dos commits `cb13a2e` e `1206153` em worktree temporário: ambos têm 35 avisos únicos por arquivo+linha e 39 quando coluna também identifica. Os quatro excedentes são colunas adicionais nos mesmos locais: `Controls/NoticeBar.xaml:23` (20 e 47) e `Views/OfficePreferencesPage.xaml:56` (30 e 89), `:59` (30 e 68), `:62` (30 e 87). Não são quatro avisos novos da 7c. Os 20 avisos removidos na Fase 8 eram todos de `OfficePreferencesPage.xaml`. O worktree temporário foi removido. No publish AOT desta fase, restam 15 locais únicos por arquivo+linha; nenhum em Gerenciadores.
2. **Testes ignorados — quatro.** `In_process_activation_searches_the_catalog_without_package_identity` e `Explicit_versions_with_cli_installer_also_have_a_com_installer` dependem de `WINPROVISION_COM_INTEGRATION=1` e RID `win-x64`; `Windows_compatibility_is_declared_by_each_executable_in_the_inventory` depende de `WINPROVISION_HOST_MANIFEST_CASES`. São condicionais. `EmbeddedManagerSvgAssetsResolveToSvgUris` tem `[Fact(Skip=...)]` fixo, sem condição de ambiente/plataforma.
3. **LAN — protocolo digitado.** `SettingsPage.xaml:503` deixa o usuário inserir o endereço; `LanTransportSecurity.cs:32–39` exige URI absoluta e esquema `http`. O exemplo em `SettingsPage.xaml:503` (`192.168.1.20:8080`) permanece dica fixa, sem tradução. O status de atividade com HTTP aparece em `SettingsPage.xaml:469`.
4. **Provisionamento — demonstração visível.** A prévia está na interface final (`ProvisioningPage.xaml:138,163,170,176,192`). Os textos `Edge`/`Microsoft Edge` são marcas/produtos e permanecem fora do catálogo. O estado da prévia de calendário usa a cultura ativa.
5. **Prévia de calendário.** `15692d3` adicionou formatação cultural para números de dias, mas não substituiu nomes de dia/mês que vinham do catálogo. `6f4bbba` passou data, dia da semana e abreviações para `CultureInfo` (`ProvisioningViewModel.cs`, `FormatCalendarDate`/`FormatWeekdays`) e removeu `provisioning.preview.calendarDate` e `.weekdays` dos dois idiomas. O teste `ProvisioningCalendarNamesUseTheActiveCulture` cobre essa regra.
6. **Conta/backup — mutação detectada.** `AccountPageDoesNotRenderCopyLiteralsOrCloudIdentifiers` falhou com a mutação temporária `Mutação visível Conta fase 9b`, identificando `Views/AccountSyncPage.xaml`; o arquivo foi restaurado.
7. **Resíduos nas áreas anteriores.** Office: nomes de produtos/pacotes são dados externos (`OfficeViewModel.cs`, catálogo do gerenciador). LAN: dica fixa `SettingsPage.xaml:503` e status de desenvolvimento `:469`. Provisionamento: marca/produto Edge em `ProvisioningPage.xaml:138,163,170,192`. Conta: link fixo `AccountSyncPage.xaml:56`, código e login dinâmicos em `:59,89`; dados da conta/backup não são literais do catálogo.

## Parte 2 — Gerenciadores e logs

| Superfície contada | Antes | Depois | Regra de contagem |
|---|---:|---:|---|
| Literais visíveis no XAML de Gerenciadores | 28 | 4 | Atributos Text, Content, Header, PlaceholderText, ToolTip e AutomationProperties.Name; os quatro restantes são `Office` e `WinProvision API` (marca/produto e nomes acessíveis). |
| Atribuições de texto literal em diálogos C# | 7 | 1 | Título, conteúdo, botões e placeholder; resta o exemplo de endereço fixo `https://endereco-da-fonte`. |

- Os textos comuns da tela, rótulos dinâmicos de campos, ações, confirmações, estados, descrições e erros agora vêm do catálogo. `managers.json` tem 125 entradas em cada idioma; `managers` foi registrado no carregador. O estado vazio usa `Describe.EmptyState("managers")` e `empty.managers.title`/`subtitle`.
- Chaves novas: área `managers.*`, inclusive estado vazio. Reaproveitadas: formato plural do provider, gerador de estado vazio e `OperationCopy.Failure(WingetFailureReason.Unknown)` para falhas genéricas; não foi necessário criar estado no mapa de falhas.
- Argumentos, arquitetura, seleção COM, hash/checksum, executável e detalhes de status ficam no expansor recolhido **Detalhes técnicos**. Mensagens brutas de exceção/status não são mostradas como estado comum. A ação de abrir logs navega para o visualizador na área técnica do Histórico; saída de log continua fora do catálogo.
- Termos técnicos: detalhes de configuração e execução foram confinados a Detalhes técnicos; rótulos essenciais foram simplificados. Nome do gerenciador permanece como origem. Não ficou termo técnico para decisão nesta área.
- Teste dirigido por dados: incluídos `PackageManagersPage.xaml`, code-behind, ViewModels e adaptadores no escopo de literais. A mutação `Mutação visível Gerenciadores fase 9b` foi detectada em `Views/PackageManagersPage.xaml` pelo teste `PackageManagersPageDoesNotRenderCopyLiterals`; o arquivo foi restaurado. Guardas de catálogo e testes de idioma/plural também passaram.
- **WMC1510:** 15 locais únicos antes e 15 depois do rebuild/publish; nenhum binding da área foi acrescentado à lista.

## Validação e limites

- Debug x64: build passou, 0 avisos/erros.
- Suíte completa: baseline 1.855 aprovados. Uma execução registrou 1.857 aprovados e a falha COM conhecida. Em uma repetição, houve 1.856 aprovados e duas falhas: a mesma falha COM e uma falha isolada em `InstallerInspectionIntegrationTests.RealPeManifestHasTypeSpecificSemantics` (resultado de inspeção duplicado). Executado isoladamente, esse teste passou (7 casos); não há evidência de relação com esta migração. Quatro testes ignorados.
- Release Native AOT: publish concluído; `WinProvision.Store.exe` publicado iniciou e permaneceu em execução. Catálogos pt-BR/en-US validados como objetos JSON não vazios. A interface não foi conferida visualmente.
- Conferir manualmente: lista e seleção de gerenciadores; ativar/desativar Office; abrir e fechar Detalhes técnicos; diálogo de adicionar fonte; confirmações; navegação para logs; alternância pt-BR/en-US sem reiniciar.
- Não foi possível verificar operações reais de fontes/gerenciadores ou conteúdo dos logs em execução. Configurações não foi alterada. Nenhum lock file ou RID foi alterado.
