# Fase 11b — validação da varredura

## 1. Achados visíveis rechecados em código de áreas migradas

| Área | Arquivo:linha | Texto anterior → catálogo atual | Por que a guarda anterior não pegou |
|---|---|---|---|
| Detalhes do pacote | `ViewModels/AppDetailsViewModel.cs:367` | “Local padrão do sistema” → `packages.location.default` | O teste não inspecionava essa atribuição do ViewModel. |
| Detalhes do pacote | `ViewModels/AppDetailsViewModel.cs:552` | “{gerenciador}: {origem}” → `packages.sourceDescription` | A concatenação interpolada não era verificada nessa tela. |
| Componentes compartilhados | `Controls/PackageScreenRowView.cs:99` | “{nome}, {status}” → `common.packageRow.status` | Faltava verificar `AutomationProperties.SetName` interpolado. |
| Descobrir | `ViewModels/StorefrontViewModel.cs:1274` | “Navegadores” → `discover.category.browsers` | A guarda verificava XAML, não o título atribuído em C#. |
| Gerenciadores | `Views/PackageManagersPage.xaml.cs:109` | `https://endereco-da-fonte` → `managers.source.urlPlaceholder` | A verificação C# anterior focava texto com letras acentuadas; a URL é ASCII. |

Outros achados lexicais foram falsos positivos após leitura: chaves passadas a `Text(...)`, nomes de propriedades JSON, `application/json`, formatação de data, marcas/produtos, saída de log, strings não ligadas à tela (`CatalogSyncText`, `ResultsTitle`, `HomeViewModel.StatusText`) e campos de nota já convertidos pelo ViewModel para chaves do catálogo.

## 2. Os 885 achados fora do inventário original

Contagens são ocorrências lexicais antes da revisão; incluem expressões/chaves, não apenas texto renderizado.

| Tipo | Total | Áreas (achados) |
|---|---:|---|
| AutomationProperties | 101 | Detalhes 36; Configurações 28; Provisionamento 11; Fila/Histórico 9; Gerenciadores 5; Conta 4; Janela 4; NoticeBar 1; Office 1; Sobre 1; Atualizações 1 |
| Mensagem/Footer (não implica InfoBar) | 32 | Fila/Histórico 8; Gerenciadores 6; Coleções 5; Descobrir 3; Configurações 3; Atualizações 2; Instalados 2; Serviços 2; Office 1 |
| Interpolação C# | 33 | Configurações 7; Detalhes 9; Serviços 4; Aplicativo/infra 4; Coleções 3; Componentes 3; Fila/Histórico, Gerenciadores e Instalados 1 cada |
| Outro (Text/Content/binding e demais sinks) | 584 | Provisionamento 111; Detalhes 100; Configurações 65; Coleções 62; Atualizações 59; Gerenciadores 36; Office 37; Conta 32; Fila/Histórico 23; Descobrir 20; Serviços 16; Instalados 6; Janela 8; NoticeBar 6; Sobre 2 |
| PlaceholderText | 11 | Provisionamento 4; Atualizações 2; Detalhes 2; Gerenciadores, Janela e Configurações 1 cada |
| Título/botão de diálogo | 106 | Configurações 22; Gerenciadores 21; Coleções 19; Instalados 10; Office 8; Conta 7; Serviços 6; demais áreas 13 |
| ToolTip | 18 | Detalhes 10; Fila/Histórico 3; Conta 2; Atualizações, Coleções e Gerenciadores 1 cada |

A guarda anterior não cobria de forma ampla atribuições C# interpoladas, `PlaceholderText` ASCII, `ToolTipService.SetToolTip` e `AutomationProperties.SetName` em C#. A guarda foi ampliada nos sinks confirmados; os testes de mutação detectaram arquivo e literal para atribuição/diálogo, placeholder, interpolação acessível, tooltip C#, tooltip XAML e nome acessível XAML. Não há elemento `InfoBar` em `src/WinProvision.Store`; “Message” no scanner lexical não confirma esse controle.

## 3. Reclassificação de bindings

Dos 628 `nao_confirmado`, 527 têm caminho de binding ou chave indexada e chegam a um sink de texto/tooltip/nome acessível em XAML; reclassificados como `visivel_ao_usuario` (valor dinâmico, não literal de catálogo). Restam **101 nao_confirmado**: binding sem caminho explícito, distribuído por Coleções 8, Configurações 1, Detalhes 3, Fila/Histórico 41, Gerenciadores 20, Janela 4, NoticeBar 5 e Office 19. Sem caminho, não foi possível seguir até a propriedade/valor efetivamente exibido. Dados externos já identificados permanecem classificados como `dado_externo`.

## 4. Textos comuns

A Fase 11 reuniu 10 variantes de rótulos duplicados: seis Cancelar e quatro Fechar; removeu 20 entradas antigas (10 por idioma). Chaves criadas: `common.close`, `common.cancel`, `common.confirm`, `common.import`, `common.uninstall`, `common.removeStoreEdition`, `common.fileType.csv`, `common.fileType.powershell`, `common.fileType.zip`, `common.fileType.text`, `common.fileType.profile`; esta fase acrescentou `common.packageRow.status` (12 no total). O teste de mutação dos componentes compartilhados já existia e foi repetido: falha identificando arquivo e literal.

## 5. Exceções e termos técnicos

Exceções inequívocas mantidas fora do catálogo: nomes de marca/produto; dados de pacote/origem fornecidos por catálogo externo; logs e saída bruta de processo; valores digitados pelo usuário (código, caminho e endereço). Não ampliei a lista de permissões da guarda; não houve novo literal dessas classes a permitir.
Termos técnicos ainda visíveis em áreas migradas: `PowerShell` (tipo de arquivo, `common.fileType.powershell`); `ID` (`installed.status.copiedId`, `installed.status.copyIdFailed`); “caminho” (`managers.copyExecutable`); “argumentos” (`managers.field.*Arguments*`, `packages.hint.installerOverride`, `packages.label.customArguments`); `WinGet` nos rótulos de argumentos (`managers.field.winget.*Arguments*`). WinGet também pode aparecer como origem. Não encontrei CLI, COM, ACL, PID, STDERR, hash, Elevator ou fallback nos textos de interface comuns examinados.

## Validação

- 34 catálogos: JSON objeto não vazio; teste focal: 24/24 aprovados.
- Debug x64: build passou, 0 erros (65 avisos CA1416 na solução).
- Suíte: 1.859 aprovados, 1 falha conhecida (`WinGetComProjectionTypesAreConfinedToProviderExceptStoreAotMetadata`) e 4 ignorados; +1 aprovado sobre o baseline de 1.858, correspondente ao teste novo da guarda. Nenhuma falha nova.
- Release Native AOT: publish passou; 5 WMC1510, todos em `SettingsNavigationCard.xaml` (Configurações). O EXE publicado iniciou, permaneceu ativo por 8 s e encerrou com código 0.
- Decisões: decidir se `PowerShell`, `ID`, caminhos, argumentos e `WinGet` nos rótulos de configuração de gerenciador devem permanecer. O campo `escopo` da varredura JSON diz Store/Copy, embora os 576 caminhos incluam `src/WinProvision.Core` e outros projetos; confirmei os 576 arquivos sob `src`, e registrei a inconsistência do metadado. Não verificado visualmente: leitores de tela, estados condicionais de cada binding e valores runtime dos dados externos.

