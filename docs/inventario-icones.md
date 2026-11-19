# Inventário de ícones

O inventário completo e mantido pelo build está em `src/WinProvision.Store/Assets/Icons/icons.json` e `src/WinProvision.Store/Assets/Icons/fluent/library.json`. O catálogo contém 56 chaves semânticas, um desenho atribuído a cada função, três tamanhos (16, 20 e 24) e oito papéis de cor. Existem 54 SVG físicos porque algumas funções compatíveis compartilham a mesma forma. A licença MIT acompanha os desenhos.

As chaves são usadas em XAML e C#; configurações persistidas guardam nomes semânticos, não glifos. Ícones de marcas de produtos e imagens de catálogo são conteúdo de identidade do produto, não ícones de ação, e mantêm a fonte e os avisos próprios. Para incluir uma ação nova, registre uma chave, selecione desenho Fluent, tamanho e papel de cor no JSON; não adicione uma segunda biblioteca de ícones nem glifos de fonte.

Para conferir todas as referências e detectar arquivos sem uso, execute `pwsh -NoProfile -File scripts/Sync-Icons.ps1 -Validate`.
