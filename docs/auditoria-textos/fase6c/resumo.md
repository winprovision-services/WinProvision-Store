# Fase 6c — Descobrir

## Verificações da Fase 6b

- Mutação temporária da guarda: passou a falhar ao inserir literal em Instalados e Atualizações. Diagnósticos: `ViewModels/InstalledPackagesViewModel.cs: literal visível detectado: "MUTATION_INSTALLED_VISIBLE"` e `Controls/UpdatesDialogs.xaml.cs: literal visível detectado: "MUTATION_UPDATES_VISIBLE"`. Ambos os arquivos foram restaurados.
- Antes da 6b, três bindings WMC1510 do `PackageScreen.xaml` eram compartilhados por Instalados e Atualizações: subtítulo (linha 46), recarregar (60), tentar novamente no erro (100). Depois da 6b: zero; hoje são `x:Bind` nessas mesmas linhas. Os totais globais WMC1510 únicos passaram de 90 antes desta fase para 43 depois; Descobrir passou de 43 para zero. Os 43 restantes são de telas fora do escopo.
- Textos/valores ainda visíveis em Instalados e Atualizações: nome, identificador, versão e origem externos em `Controls/PackageScreenRowView.cs:128–145,183`; identificador e versão em `Controls/UpdatesDialogs.xaml:50–51`; nome sugerido do CSV com data em `ViewModels/InstalledPackagesViewModel.cs:652–654`. O cabeçalho do CSV de Atualizações (`ViewModels/UpdatesViewModel.cs:174`) é conteúdo exportado, não rótulo da tela.

## Descobrir

| Catálogo pt-BR/en-US | Antes | Depois | Diferença |
|---|---:|---:|---:|
| Entradas da área `discover` por idioma | 85 | 116 | +31 chaves (62 valores nos dois idiomas) |

- Chaves novas: `discover.action.copy`; `discover.featured.ranking.initial/metrics`; `discover.format.rating`, `discover.format.ratingCount.one/other`, `discover.format.featuredInstallCount.one/other`; `discover.status.cacheCleared`, `categoryCount.one/other`, `copied`, `copyFailed`, `downloaded`, `installed`, `linkCopied`, `linkUnavailable`, `manualCopied`, `manualStarted`, `manualUnavailable`, `noResults`, `partialResults.one/other`, `refreshing`, `reloadOnReturn`, `results.one/other`, `searching`, `searchPrompt`; `empty.discover.error.title/subtitle`.
- Chaves existentes alteradas: `discover.action.installAdmin` e `discover.action.updateIgnoreHash`.
- Reaproveitadas da Fila/mapa de operações: `operation.install.running/completed`, `operation.unconfirmed`, `operation.failed`, `operation.download.running`, `error.catalog`, `error.download`; gerador `Describe.EmptyState("discover.error")`. Também foram mantidas as chaves existentes de ações, filtros, busca, estados vazios e contagem da área Descobrir.
- Saída bruta de instalação removida do status comum; o fluxo de operações continua guardando a saída em seu log técnico (`OperationRunner.cs:889–890`), acessível pelo diálogo de saída. Exceções de busca, download e instalação não são mostradas como texto bruto; ficam no log técnico. Falha parcial de busca não exibe nome de gerenciador.
- Contagens de resultados, avaliações e instalações usam variantes plurais e argumentos numéricos do `ICopyProvider`, que formata segundo o idioma ativo. Badges e dados numéricos dos cards também são atualizados quando o idioma muda.
- Dados externos/curados continuam visíveis fora do catálogo: nome, publicador, origem e dados de avaliação/instalação de pacotes em `Controls/DiscoverShowcase.xaml:9,25–28,44–47,55,88–89,122`; título de prateleira curada “Navegadores” em `ViewModels/StorefrontViewModel.cs:1274`. O símbolo `★` em `DiscoverShowcase.xaml:43` é decorativo.
- Regras de texto técnicas comuns não são apresentadas nos status ou menus migrados. A ação de instalação manual ainda inicia o fluxo existente; as mensagens não mencionam terminal, comando ou backend.

## Validação e pendências

- Debug x64: build concluído, zero avisos e zero erros.
- Testes completos de `WinProvision.Store.slnx`: 1.854 aprovados, 4 ignorados e uma falha conhecida (`WinGetComArchitectureTests.WinGetComProjectionTypesAreConfinedToProviderExceptStoreAotMetadata`). Baseline: 1.853 aprovados; o aprovado adicional é o teste de plurais de Descobrir. Nenhuma falha nova.
- Release Native AOT `win-x64`: publicação concluída em `%TEMP%\WinProvisionStore-Phase6c-AOT\WinProvision.Store.exe`; o executável permaneceu ativo por 8 segundos. Sem conferência visual automatizada.
- Conferir manualmente no executável publicado: lista e cards; estados disponível, instalando, instalado e não confirmado; menus de ação; downloads e instalação manual; busca sem resultado e resultado parcial/rede indisponível; alternar pt-BR/en-US sem reiniciar e conferir contagens, avaliações e atualização dos rótulos.
- Revisão pendente: validar as traduções en-US marcadas como rascunho. Não foi possível verificar visualmente cada estado, nem falhas reais de rede/origem sem interação manual.
