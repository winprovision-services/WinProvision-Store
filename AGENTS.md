# Regras do projeto para ícones

- Use somente `AppIconElement` ou `{AppIcon Key=...}` para ícones funcionais da interface. Não use `FontIcon`, `SymbolIcon`, caracteres de fonte ou uma biblioteca paralela.
- Use chaves semânticas definidas em `src/WinProvision.Store/Assets/Icons/icons.json`; uma função tem um desenho, tamanho e papel de cor consistentes.
- Registre desenhos apenas na biblioteca ativa em `src/WinProvision.Store/Assets/Icons/fluent/`. Mantenha a licença, a origem e a versão registradas; não edite os arquivos C# gerados à mão.
- Execute `pwsh -NoProfile -File scripts/Sync-Icons.ps1 -Generate` após mudanças no catálogo e confira com `-Validate`. O build também faz a validação.
- Logos e arte de produtos preservam a identidade da marca e seus avisos; não os converta em ícones funcionais.
