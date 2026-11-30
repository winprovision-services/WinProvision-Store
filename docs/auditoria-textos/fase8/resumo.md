# Fase 8 — Office

## Parte 1: pendências
- WMC1510: `cb13a2e` e `1206153` resultaram em 35 avisos únicos (arquivo + linha) após rebuild limpo. A diferença reportada na 7c (39) veio da contagem por coluna/ocorrência; os quatro excedentes não eram avisos únicos novos. Medição atual: 15 avisos únicos, nenhum em `OfficePreferencesPage`/tela Office (35 → 15 no projeto).
- Suíte: 1.854 aprovados, 4 ignorados, 1 falha conhecida de arquitetura COM (`WinGetComArchitectureTests...`). Os ignorados são 3 testes de integração COM condicionados à disponibilidade/plataforma e 1 teste de SVG já existente; não surgiu falha nova.
- Mutação da guarda: o teste falhou pelas mutações temporárias `Mutacao visivel Provisionamento` e `Mutacao visivel LAN`, nomeando arquivo e texto; ambos os XAML foram restaurados. O teste dirigido voltou a passar sem mutações.
- Sobras verificadas: Provisionamento contém nomes de marcas/produtos no preview (`ProvisioningPage.xaml:138, 144–148, 150, 152, 163, 170`) e datas/detalhes de exemplo (`:176, :179`). Em LAN, há separador `·` (`SettingsPage.xaml:454`), rótulo `HTTP` com status (`:469`) e placeholder `192.168.1.20:8080` (`:503`).

## Parte 2: Office

| Conteúdo | Antes | Depois |
|---|---|---|
| Confirmação de instalação | Modelo montado em C#: 235 caracteres com placeholders normalizados | `Instalar {product}? ...`: 195 caracteres; contagens e listas localizadas |
| Título, subtítulo, rótulos, seletores, ações, estados, erros e confirmações | Literais XAML/C# e valores de canal/status | Catálogo pt-BR/en-US via `ICopyProvider`; troca ao vivo |
| Mensagem de instalação | Incluía arquitetura, idioma, canal e Click-to-Run | Remove especificação de backend; placeholders `{product}`, `{excludedCount}`, `{excluded}`, `{additionalCount}`, `{additional}` |

- Os modelos de lista/contagem usam `CopyArgument.List` e `CopyArgument.Number`; data de verificação usa `CopyArgument.Date`. A ordem da lista e a formatação são resolvidas pelo provider do idioma ativo.
- Catálogos: 152 entradas `office.*` por idioma; `en-US` marcado como rascunho. Chaves novas: catálogo da área Office, incluindo `empty.office.title` e `empty.office.subtitle`. Reaproveitados: `ICopyProvider`, `Describe.EmptyState`, tela comum de pacotes e execução/operações já existentes. Não foi necessário adicionar estado técnico ao mapa de falhas.
- Backend removido dos status e confirmações comuns: mensagens brutas de exceção/validação e detalhes de comando deixam de ser apresentados; exceções continuam no log. Saídas brutas ficam no fluxo de detalhes/log já existente.
- Termos técnicos: arquitetura e canal permanecem como opções de configuração com rótulos traduzidos e simples; Click-to-Run, IDs e detalhes do instalador foram retirados da confirmação comum. Nomes Microsoft/Office e nomes próprios de aplicativos/produtos permanecem como marcas/produtos.
- Textos residuais: nomes de produtos e aplicativos fornecidos pelo catálogo Office (`OfficePlan.DisplayName`/`OfficeAppCatalog`, `src/WinProvision.Core/Models/Office/OfficePlan.cs`, linha 23 e linhas 215–235) são dados de marca/produto. `OfficePage.xaml` apenas hospeda a tela compartilhada; não contém literal visível. Não foi identificado outro literal comum fora do catálogo nas telas Office migradas.
- WMC1510: 35 únicos antes da série de migração; 15 após rebuild limpo, todos fora das duas telas Office. Office: 0 avisos únicos restantes.
- Validação: Debug x64 e Release Native AOT publicados; `WinProvision.Store.exe` da pasta de publicação iniciou e permaneceu responsivo (`WinProvision.Store`, janela principal ativa). Catálogos pt-BR/en-US validados como objetos JSON não vazios.
- Conferência manual: validar a tela Office e a troca pt-BR/en-US sem reiniciar; seleção de produto/canal/arquitetura/idioma/interface após a troca; estados sem produtos; seleção de aplicativos; confirmar e cancelar instalação/remoção sem executar operação real.
- Não verificado: execução real de instalação/remoção Office e resposta do catálogo de ofertas externo em todos os cenários de rede. Dados externos e marcas permanecem fora do sistema de textos.


