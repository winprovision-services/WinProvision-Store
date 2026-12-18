# Tela Descobrir: backend ausente ou incompleto em relação ao UniGetUI

A interface de `Descobrir` segue o `UniGetUI` (`Views/SoftwarePages`, `MainWindow`, `SidebarView`, MIT).
Este documento lista o que a tela do `UniGetUI` faz e o WinProvision.Next ainda não entrega.
Referências do `UniGetUI` são relativas a `C:\Users\Gabriel\Documents\UniGetUI-main\src`.

## Funções de backend

| # | Função na tela | Situação hoje | O que implementar | Referência no UniGetUI |
|---|---|---|---|---|
| 1 | Ícone do pacote na lista | `PackageRow.IconBitmap` é sempre nulo; `BoundedIconCache` só é lido (`TryGetPath`), nada baixa ícones para ele | Serviço que resolve (`PackageMediaDatabase`), baixa e grava o ícone no cache, com carga sob demanda das linhas visíveis | `UniGetUI.Avalonia/Views/Controls/PackageIconLoader.cs` |
| 2 | Selo no ícone (instalado, atualizável, em fila, falhou) | `TagIconVisible` é sempre falso | Cruzar resultados da busca com instalados, atualizações e operações em andamento | `UniGetUI.PackageEngine.PackageClasses/PackageWrapper` |
| 3 | "Todas as origens": escolher onde pesquisar antes da busca | O menu só filtra resultados já carregados; `MultiProviderOrchestrator.SearchAsync` sempre consulta todos | Parâmetro de provedores/origens na busca e a lista de origens disponível antes da primeira pesquisa | `UniGetUI.Avalonia/Views/Controls/SearchSourceSelector.cs` |
| 4 | Resultados chegando por gerenciador, com progresso | A busca só devolve quando todos os provedores terminam | `SearchAsync` incremental (`IAsyncEnumerable` por provedor) | `UniGetUI.PackageEngine.PackageLoader/DiscoverablePackagesLoader` |
| 5 | "Copiar link" (menu de contexto) | Item desabilitado | Esquema de link de pacote, registro do protocolo e tratamento ao abrir | `PackageLink` |
| 6 | "Instalação manual" | Copia um comando montado na GUI (`winget`/`choco`) e mostra um diálogo | O provedor expor o comando real com as opções salvas; diálogo com opção de abrir o terminal | `ManualInstallHelper` |
| 7 | "Adicionar seleção à coleção" | Salva direto em arquivo | Coleção aberta em memória, compartilhada com a página Coleções, que passa a ser o destino | `PackageBundlesLoader.AddPackagesAsync` |
| 8 | "Instalar como administrador / interativa / ignorar hash" habilitados conforme o gerenciador | Sempre habilitados; o argumento de hash é o do WinGet (`--ignore-security-hash`) | `Capabilities` por provedor e tradução da opção para cada gerenciador | `IPackageManager.Capabilities` |
| 9 | Colunas "Origem do instalador", "Tamanho do download", "Data de lançamento" e "Preço" | `PackageRow` devolve texto vazio | Carregar esses metadados sob demanda para as linhas visíveis | `PackageRowValueLoader.cs` |
| 10 | Preferências da página (ordenação, colunas, larguras, modo de exibição, largura dos filtros, navegação recolhida) | Não são gravadas | Persistir em `Platform.Configuration` | `PackageListColumnLayout.cs`, `Settings.K` |
| 11 | Menu de ações "baixar instaladores selecionados" | Funciona em sequência, sem cartão no painel de operações | Registrar o download como operação, com progresso e cancelamento | `AvaloniaPackageOperationHelper.DownloadSelectedAsync` |

## Diferenças de interface que continuam

- Página **Provisionamento** na barra lateral: exclusiva do WinProvision, mantida depois de Coleções.
- Itens do `UniGetUI` sem equivalente: Catálogo de software, Repositórios Git, Agent Skills, Drivers, avatar do usuário.
- Sem reordenar itens da barra lateral por arrastar, nem menu de mostrar/ocultar itens.
- A pílula de seleção desliza, sem o efeito de esticar do `UniGetUI`; o painel sobreposto abre sem a transição de opacidade.
- Sem lembrança de tamanho e posição da janela (abre em 1450 x 900).
- Atalhos globais além de `Ctrl+F` não foram portados.

## Ícones

Os ícones desta tela são do Microsoft Fluent UI System Icons (MIT, `@fluentui/svg-icons` 1.1.341),
em `src/WinProvision.Gui/Assets/Icons/Symbols/`, com a licença na mesma pasta.
