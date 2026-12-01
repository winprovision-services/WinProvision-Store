# Fase 13 — Configurações, segunda fatia

## Parte 1 — verificações da Fase 12

1. **Elevator e termos:** os valores do catálogo `settings` usados pela interface comum não contêm Elevator, COM, hash, ACL ou PID; `CopyRules.HasRestrictedTerm` valida também as chaves `settings.*` em `PilotCopyTests.CatalogsHaveIdenticalReferencedKeysAndFitTheirRoles`. Mutação `settings.title` → “COM Configurações” falhou nomeando `settings.title`; arquivo restaurado.

   | Rótulo antigo | Rótulo atual | caracteres |
   |---|---|---:|
   | Como as operações pedem administrador | Acesso administrativo | 37 → 21 |
   | Restrições nas operações de instalação | Restrições de instalação | 38 → 24 |
   | Permitir pedidos de administrador pelo Elevator | Permitir acesso administrativo | 47 → 30 |
   | Permitir argumentos silenciosos informados manualmente | Permitir opções manuais | 54 → 23 |
   | Aceitar argumentos silenciosos de fontes externas | Aceitar opções externas | 49 → 23 |

   A política ativa, aberta por ação própria, ainda mostra conteúdo técnico em `Views/SettingsPage.xaml.cs:302-320` e `ViewModels/SettingsViewModel.Elevation.cs:277-307`. Os registros brutos aparecem no diálogo de logs (`SettingsPage.xaml.cs:323-340`, `SettingsViewModel.Elevation.cs:310-328`). “API COM” permanece em Desenvolvedor (`SettingsPage.xaml:372`), fora das seções migradas.
2. **Seletores e persistência:** Interface: plano de fundo e página inicial selecionam por `Id`/enum; tema usa enum em botões. Elevator e Provisionamento usam booleanos. Manutenção, Execução e armazenamento/cache usam ComboBox `SelectedValuePath=Value`; o código persiste `option.Value` sob `Definition.StorageKey` ou pelo provedor declarado. Notificações seleciona `Tag` (`All`, `Important`, `ErrorsOnly`) e persiste enum; o toggle do Windows é booleano. Não há RadioButtons nessas seções nem comparação com rótulo exibido.
3. Trocar o idioma recria os rótulos a partir dos mesmos valores guardados; o teste `SettingsSelectionLabelsChangeWithoutChangingStoredValues` confirma rótulos diferentes com o valor `Weekly` intacto. Não há seletor de idioma visível para executar a troca na janela; conferir a troca e seleção quando a interface de idioma estiver disponível.
4. Quatro bindings sem origem: `AppDetailsOverlay.xaml:143`, `PackageManagersPage.xaml:132,325`, `SettingsPage.xaml:408`; continuam sem confirmação estática porque o XAML não declara o membro de origem e depende de DataContext/template em runtime.
5. Escopo: `total_arquivos=576` mede arquivos varridos em `src`; `escopo=Store/Copy` é metadado. Os 885 são achados lexicais, não 885 textos visíveis líquidos; incluem bindings/expressões e têm origem não resolvida.
6. Sobras nas seções já migradas: `SettingsPage.xaml:22` tooltip/nome de Voltar; `SettingsPage.xaml:194` nome acessível “Verificando atualizações”. Em detalhes técnicos permanecem os diálogos e dados acima. Nenhum texto comum novo expõe os termos bloqueados.

## Parte 2 — migração

- **Fatia:** Manutenção (16), Notificações (16), Execução (13) e Operações/armazenamento (15), 60 ocorrências do mapa; escolhida por ser a próxima fatia de menor risco na ordem da Fase 11. Cartões e cabeçalhos dessas seções também foram ligados ao catálogo.
- **Antes/depois:** 60 posições de texto visível do mapa → 60 posições atendidas por catálogo/binding. Abaixo, caracteres antes → depois; os demais textos do recorte, estados, opções e confirmações também foram catalogados.

  | Tela/papel | Antes | Depois |
  |---|---|---|
  | Notificações / título | Preferências de notificação (27) | Notificações (12) |
  | Notificações / subtítulo | Exibir notificações em diferentes eventos. (42) | Avisos e histórico do app. (26) |
  | Execução / título | Operações e downloads (21) | Execução (8) |
  | Execução / subtítulo | Ajuste os limites simultâneos e os downloads de instaladores. (61) | Preferências para instalar e baixar pacotes. (44) |
  | Manutenção / título | Manutenção agendada (19) | Manutenção (10) |
  | Armazenamento / título | Armazenamento e cache (21) | Armazenamento (13) |
  | Elevator / título de grupo | Restrições nas operações de instalação (38) | Restrições de instalação (24) |

- **Limites:** 0 novos títulos acima de 4 palavras e 0 subtítulos acima de 60 caracteres, conforme a guarda de papéis nos catálogos.
- **Modelos:** datas de histórico/próxima execução usam `{date}`; tamanho e contagem de arquivos/dispositivos de cache usam `{size}`, `{count}` e plural por idioma. Não há modelo de lista nesta fatia.
- **Chaves:** 160 novas chaves `settings.*` e 2 `common.*` (`common.clear`, `common.save`) por idioma. Reutilizados `settings.interface.enabled/disabled` e o resolvedor existente de opções `operations.*`; valores e chaves de persistência permaneceram inalterados.
- **WMC1510:** 0 antes → 0 depois; contagem de avisos únicos após rebuild limpo. Debug x64: passou, 0 avisos/erros. Release Native AOT: publish passou; `publish/WinProvision.Store.exe` abriu e permaneceu responsivo.
- **Testes:** 1.861 aprovados, 4 ignorados e 1 falha. Comparação com 1.860: +1 aprovado (teste de seleção estável); única falha é a conhecida `WinGetComProjectionTypesAreConfinedToProviderExceptStoreAotMetadata` de arquitetura COM.
- **Mutação:** “COM Configurações” em `settings.title` fez a guarda falhar; teste e catálogo retornaram ao estado válido.
- **Fatias restantes:** Desenvolvedor (89 textos), conforme mapa da Fase 11.
- **Conferência manual/limites:** conferir a seleção de opções ao trocar idioma com a seção aberta e os estados condicionais de Manutenção/cache. O app não oferece seletor de idioma visível, então a troca foi coberta pelo teste do `CopyProvider`, não por interação na janela. A execução AOT confirmou abertura e responsividade, não revisão visual detalhada.
- **Decisões pendentes:** nenhuma decisão de redação. A conferência visual de troca em runtime depende de um seletor de idioma disponível.
- **Commits:** `bdd0a07` (catálogos); `cb96f19` (código e teste). Lock files e RID não foram incluídos; os arquivos de lock conferem byte a byte com o commit.