# Fase 3b · Pendências do piloto

## Entrega de textos e validação AOT

O piloto entrega textos por `ICopyProvider`, que resolve chaves tipadas contra JSON embutidos como recursos com nome explícito; usa `JsonDocument`, fallback pt-BR e notifica `Changed` para atualizar a fila na mesma sessão. A escolha reduz reflexão no caminho de texto e permite plural/argumentos localizados. O seletor da fila cobre pt-BR e en-US.

O publish Release x64 do app completo gerou `WinProvision.Store.exe` nativo (48.205.824 bytes). O executável publicado foi iniciado e abriu a janela WinProvision Store. Um segundo publish AOT incluiu o harness de validação existente. O smoke da fila foi executado nesse executável: uma operação em execução foi renderizada, duas conclusões validaram a forma plural, a troca pt-BR → en-US e o retorno pt-BR por fallback `fr-FR`; o processo terminou com código 0 e resultado `success=true`, sem erros de binding. A checagem do plural foi ampliada somente no worktree temporário de validação; nenhum teste ou harness foi alterado/commitado na branch.

O harness AOT ainda emite IL2075 em `tests/WinProvision.Store.Smoke/PackageScreensSmoke.cs:488`, dentro de reflexão de inspeção de virtualização. O mesmo `GetProperty("ItemsPanelRoot")` está no commit `912cf02`, linha 488; esse aviso antecede a Fase 3. O app completo publicado não emitiu IL2075. No harness, o aviso foi aceito para produzir a execução de validação; não foi corrigido.

## Textos visíveis restantes na Fila

| Conteúdo/cenário | Origem e local |
|---|---|
| Título da fila, rótulo e opções pt-BR/en-US, acessibilidade dos menus | JSON de operações: `src/WinProvision.Copy/Locales/pt-BR/operations.json:98-194`; bindings em `src/WinProvision.Store/Controls/OperationsQueuePanel.xaml:25-33`; rótulos em `.xaml.cs:19-21` |
| Títulos de execução, conclusão, falha, cancelamento, bloqueio e outros estados; subtítulo de permissão/instalador; status de fila e percentual | JSON de operações: `operations.json:2-98`; resolução em `src/WinProvision.Store/Services/OperationCopy.cs:7-45`; exibição em `src/WinProvision.Store/ViewModels/OperationsViewModel.cs:126-151` |
| Ações de linha e menus, estado vazio e ações de detalhes/cópia | JSON de operações: `operations.json:114-185`; binding da ação em `src/WinProvision.Store/Controls/OperationsQueuePanel.xaml:76-81` |
| Resumo de lote e plurais nas notificações | JSON `src/WinProvision.Copy/Locales/pt-BR/notifications.json:2-33`; montagem em `src/WinProvision.Store/Services/OperationCopy.cs:60-68` e cabeçalho em `src/WinProvision.Store/ViewModels/OperationsViewModel.cs:327-330` |
| Título/subtítulo de reinício | `operations.json:54-61`; estado e texto em `src/WinProvision.Store/ViewModels/OperationsViewModel.cs:126-136` |
| Nome do aplicativo, versão e separadores | Dados do pacote continuam dinâmicos em `OperationsViewModel.cs:121-124, 155-159`; separador textual e descrição acessível montados no mesmo arquivo: linhas 72 e 155. Os nomes/produtos são dados; os pontos médios são pontuação literal. |
| Mensagens curtas de falha | JSON `src/WinProvision.Copy/Locales/pt-BR/errors.json:2-54`; mapeamento das razões em `OperationCopy.cs:32-45` |

A linha da fila continua sem mostrar `LiveLine`, rota do gerenciador ou saída de processo: `PackageAndStatus` compõe nome e status em `OperationsViewModel.cs:155`; o binding fica em `OperationsQueuePanel.xaml:69`. A saída bruta permanece acessível somente pelo diálogo de detalhes acionado pelo usuário.

## Consistência para as próximas telas

A Fila recebe mudanças de idioma na sessão pelo evento `Changed`; estados técnicos são convertidos no adaptador da Store antes de chegar ao catálogo; plural e número usam formatação local; dados de produto ficam separados do texto de interface; conteúdo bruto só aparece na área de detalhes. As próximas telas ainda têm seus próprios catálogos/provedores legados e não passaram por esta migração.

## Decisões pendentes

- Aprovar os textos en-US, ainda identificados como rascunho.
- Definir se a preferência de idioma persiste entre sessões; hoje o piloto troca idioma apenas durante a sessão.
- Registrar “reiniciar pelo app” como funcionalidade futura. Não há botão nem comando para reiniciar o computador; o piloto exibe **Reinício necessário** e **Reinicie para concluir**.
- NU1004 permanece como pendência separada da Fase 3; lock files e RID não foram alterados.
