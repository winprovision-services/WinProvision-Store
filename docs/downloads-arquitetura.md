# Downloads na arquitetura-alvo

**Estado:** análise subordinada a [`arquitetura-alvo.md`](arquitetura-alvo.md). Não implementada. A primeira fatia vertical inclui Contracts, módulo de downloads, adapter aria2 e migração/remoção completa do Viper; não é um adapter plugado ao desenho atual de Core.

## Fronteiras

```text
Módulo de capacidade declara DownloadRequest
  (URL, hash esperado, destino e metadados do artefato)
                         ↓ Orchestration conecta
Módulo Downloads aplica contrato e entrega resultado verificável
                         ↓ depende de Contracts
Adapter aria2 implementa a execução externa
                         ↓ usa adaptadores de plataforma
Processo / sistema de arquivos / rede
```

Contracts é uma biblioteca sem I/O: descreve pedido, progresso, cancelamento, resultado, integridade e falha. Módulos que precisam de um artefato declaram URL, hash esperado quando disponível e destino lógico; não importam `WinProvision.Viper`, APIs de aria2, `HttpClient`, `Process`, nem outro módulo. A Orchestration liga declaração e capacidade Downloads. O adapter aria2 traduz o contrato ao protocolo do motor e devolve dados; não escolhe política de negócio nem decide publicação do arquivo.

Módulo de downloads e módulo consumidor se relacionam pela Orchestration e Contracts, sem referência direta entre módulos. Download não absorve a validação de domínio de Office, updates, catálogo ou pacote: o módulo dono define hash esperado e condições de publicação; o adapter só transfere, e a Orchestration entrega resultado ao dono para validação/publicação atômica.

## Estado atual e dependência a remover

O grafo atual tem `WinProvision.Core → WinProvision.Viper`; portanto Viper não é componente isolado. Usos localizados:

| Referência atual | Papel na primeira fatia |
| --- | --- |
| `Core/Services/WinProvisionApiService.cs` (`WinProvision.Viper`) | Transporte HTTP, limite/progresso de request, hash/download de artefatos de API; migrar request para contrato Downloads e separar client HTTP genérico do motor |
| `Core/Services/RequestRateLimitHandler.cs` (`ViperHttpConnection`) | Conexão e rate limiting; retirar dependência do motor e colocar transporte genérico no adapter HTTP |
| `Core/Services/Office/OfficeDeploymentToolService.cs` | Downloads concorrentes, validação de manifestos/hash, reutilização e arquivos de reparo `.viper-*`; migrar cada URL/hash/destino como pedido e manter política de validação/publicação no módulo Office |
| `OfficeViperProgress.cs`, `OfficeOfflinePayload.cs`, `OfficePlan.cs`, `OfficeInstallOptions.cs`, `OfficeProfileConfiguration.cs` e JSONs relacionados | Tipo/progresso, cálculo de integridade ou opção de motor exposta ao produto; substituir por contrato de progresso neutro e retirar configuração específica de Viper |
| `WinProvision.Store/Services/ApplicationPreferencesService.cs`, `SettingsViewModel.*`, `OfficeViewModel.cs`, `Styles/OperationsQueue.xaml`, `Assets/Localization/elevation-settings.pt-BR.json` | Preferência, apresentação, rótulos/cores de motor; remover acoplamento à implementação e expor somente conceitos funcionais se necessários |
| `OperationRunner.cs` e testes de operação | Progresso/estado que pode carregar vocabulário de motor; manter eventos de operação independentes do motor |
| Projetos Viper/CLI/testes, referências de solução, `Core.Tests.csproj` e source link `ViperTestServer.cs` | Remoção completa de projetos, referências, includes, fixtures, locks e menções após migração dos consumidores |

Não preservar compatibilidade com valores persistidos de Viper: o app ainda não foi publicado. Configurações, enums, nomes de arquivo e recursos pontuais de Viper devem ser removidos junto da migração; não criar exceções por consumidor.

## Sequência da primeira fatia compilável

1. Definir em Contracts pedidos e resultados neutros, sem tipos de processo, HTTP, Viper ou aria2. Usar valores explícitos para URL, destino lógico/final, hash esperado, tamanho opcional, progresso/cancelamento e estado de validação.
2. Implementar módulo de downloads com política comum de destino temporário, conclusão, falha e resultado. A transferência não concede autorização para publicar: o consumidor valida integridade de domínio e conclui publicação atômica.
3. Implementar `Adapters.Aria2` como executor da interface. Configuração do processo, parâmetros, protocolo, logs, limites, cancelamento e encerramento pertencem ao adapter. Não usar shell nem procurar binário implicitamente em `PATH`; versão, origem, hash, arquitetura, distribuição e licença do executável requerem aprovação específica antes de empacotar.
4. Compor adapter e módulo via Orchestration no host provisório, sem adicionar o motor a `Core` nem a `Store`. Essa composição é temporária e deve obedecer às mesmas interfaces da arquitetura-alvo.
5. Migrar verticalmente todos os consumidores Viper da tabela e seus testes. Cobrir transporte, integridade, cancelamento, progresso, concorrência, retomada/reuso somente quando requisito de contrato, e publicação atômica. Nenhum teste unitário depende da rede externa; teste de integração usa binário/fixture versionado e isolado.
6. Remover por completo projetos/namespace `WinProvision.Viper`, `WinProvision.Viper.Cli`, testes, entradas `.sln/.slnx`, `ProjectReference`, `PackageReference`, include condicional do Smoke, handlers/usings, opções/UI, cores/textos, paths `.viper-*`, notices, locks e documentação Viper. Preservar testes de comportamento por contratos neutros, não por tipos Viper.
7. Executar busca case-insensitive no repositório inteiro, incluindo arquivos ignorados, `bin` e `obj`, confirmando nenhuma referência Viper; compilar solução e projetos/testes consumidores. A fatia só fecha com o build verde e nenhuma rota funcional ainda usando o motor antigo.

## Política de atualização e distribuição do aria2

Esta proposta escolhe aria2 como motor externo pedido pelo proprietário, sem alterar seu código upstream. A versão e o binário concretos não estão fixados por este documento. Antes de incluir artefato, registrar origem oficial, versão imutável, arquitetura, SHA-256, licença/avisos e processo reprodutível de atualização. Automatização de versionamento deve alterar apenas o manifesto único do artefato e abrir revisão; CI verifica hash e metadados, sem baixar “latest” silenciosamente durante execução do app. O proprietário aprova a distribuição após revisão de licença e segurança.

## Verificação e critérios de aceite

- Teste de arquitetura confirma que módulos não referenciam adapters ou outros módulos e que só Orchestration conhece implementações concretas.
- Adapter testa processo/RPC com fixture local: sucesso, erro HTTP, hash inconsistente, timeout, cancelamento, saída inválida, progresso e encerramento, sem rede externa nos unit tests.
- Teste de módulo verifica contrato, não o executável aria2 diretamente; teste de integração valida o adapter com binário fixado por versão/hash.
- Host não contém retry de negócio, seleção de motor, validação de pacote, regra de integridade nem publicação do arquivo.
- Busca de solução confirma remoção integral do Viper, inclusive opções e nomes que não contenham `Viper` no nome do arquivo mas tratem especificamente seu motor.
- Build Debug e Release/AOT, testes e artefato publish confirmam que a composição injeta o adapter sem regressão de carregamento/reflection.
