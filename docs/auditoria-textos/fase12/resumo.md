# Fase 12 — Configurações, primeira fatia

## Parte 1 — varredura

- Dos 527 bindings visíveis: 263 vêm de chaves/`ICopyProvider` (115 indexadores diretos e 148 propriedades rastreadas); 3 eram literais ou montagens em C#; 5 vêm de dados externos; 256 não têm uma origem única demonstrável no rastreamento estático. Os grupos somam 527.
- Grupo (b), origem montada em C#: `SettingsPage.xaml:31` (`SearchResultSummary`, plural); `SettingsPage.xaml:134` (`AccessibleName`, título/categoria); `Controls/OperationsQueuePanel.xaml:44` (`AccessibleDescription`, título/status). Os dois primeiros foram migrados nesta fatia; a descrição da fila permanece pendente fora do escopo.
- Dos 101 não confirmados anteriores, 97 caminhos `x:Bind` chegam a propriedades de texto/nome/tooltip e foram confirmados como saídas visíveis; 4 bindings sem caminho permanecem não confirmados: `Controls/AppDetailsOverlay.xaml:143`, `Views/PackageManagersPage.xaml:132,325` e `Views/SettingsPage.xaml:408`. O XAML não declara o membro de origem e a resolução depende do DataContext/template em runtime.
- Divergência de escopo: `total_arquivos=576` mede arquivos lidos sob `src`, mas o metadado `escopo` nomeia Store/Copy. Os 885 fora do inventário são contagens lexicais da varredura ampla, não 885 textos de interface confirmados. Há inflação por expressões, bindings, valores não renderizados e textos já catalogados; há incompletude por construções/dados de runtime que a varredura lexical não resolve. Não há base para tratar 885 como total líquido de UI.

## Parte 2 — Configurações

- Fatia escolhida: Geral (14), Interface (23), Provisionamento (4) e Elevator (23), total de 64 slots conforme o mapa da Fase 11. É a primeira fatia e a de menor risco no mapa; Desenvolvedor, com rede/autenticação/execução, fica isolada.
- Antes/depois: 64 slots visíveis da fatia → 64 slots atendidos pelo catálogo `settings` em pt-BR/en-US. Catálogo criado: 148 entradas por idioma, incluindo rótulos, nomes acessíveis, descrições, opções, status e variantes de busca.
- Rótulos longos ajustados: título “Direitos de administrador e segurança” (5 palavras) → “Acesso administrativo” (2); subtítulo “Autorizações, elevação de operações e integridade do WinProvision Elevator” (9 palavras) → “Gerenciar autorizações e segurança do aplicativo.” (49 caracteres). Rótulos da área Interface e Geral foram encurtados ou movidos para descrições. Não foram alterados os textos das outras seções.
- Montagens: resumo da busca usa modelo plural (`count`); nome acessível do resultado usa placeholders `title` e `category`. Status de configuração usa chaves com placeholders onde há valor dinâmico.
- Termos: “Elevator” permanece apenas no nome do produto/área. Os textos novos da fatia não expõem UAC, SHA-256, worker, CLI, caminhos ou comandos; a localização e versão aparecem no painel de detalhes da integridade. Avisos vindos do catálogo de avisos foram preservados como dados configurados e não foram reescritos nesta fatia.
- Chaves: novas entradas `settings.*` (148 por idioma); `common.*` não precisou de nova entrada nesta fatia. O código reaproveita `ICopyProvider`, as notificações de troca de idioma e o carregamento de áreas existente, agora incluindo `settings`.
- WMC1510: 5 avisos únicos em `Controls/SettingsNavigationCard.xaml` antes; 0 após rebuild limpo. Os bindings migrados para `x:Bind` foram confirmados pelas propriedades de dependência existentes.

## Validação e pendências

- Guarda de literais: mutação temporária detectada com arquivo e texto; revertida. Testes focados: 25 aprovados.
- Debug x64 limpo: passou, 0 avisos/erros. Release Native AOT: publish passou, 0 avisos/erros. `publish/WinProvision.Store.exe` iniciou e permaneceu aberto com janela `WinProvision Store`.
- Suíte completa: 1.860 aprovados, 4 ignorados e 1 falha conhecida (`WinGetComProjectionTypesAreConfinedToProviderExceptStoreAotMetadata`), igual à falha de arquitetura COM já registrada. Comparação: +1 aprovado sobre 1.859.
- Próximas fatias restantes conforme o mapa: Manutenção (16) + Notificações (16) + Execução (13) + Operações (15) = 60; Desenvolvedor = 89.
- Conferir manualmente: troca pt-BR/en-US com a busca preenchida; navegação entre Geral/Interface/Provisionamento/Elevator; nomes acessíveis dos resultados; status de opções e avisos técnicos da área Elevator. A execução automática confirmou abertura, não a inspeção visual ou de leitor de tela.
- Não foi possível verificar visualmente todos os estados condicionais e avisos dependentes do sistema. Permanecem os quatro bindings sem caminho explícito citados acima. Catálogos validados como objetos JSON não vazios pelos testes; nenhum lock file ou RID foi alterado.
