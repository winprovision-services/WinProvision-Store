# Fase 3 · Validação da base

Checkpoint **ecf32b8** em **icones-padronizacao-wip**. O commit preservou todo o estado anterior, incluindo a auditoria. A implementação do catálogo e do piloto ainda não começou.

## Restauração

- A restauração travada da CLI com RID global win-x64 retornou NU1004 tanto em 912cf02, pai do checkpoint, quanto em ecf32b8. O problema já existia.
- No checkpoint, a restauração travada da CLI com as propriedades padrão passou. O alvo IncludeDevelopmentComWorker da Store chama Restore e Build da CLI com RuntimeIdentifier como propriedade global. Essa configuração chega a dependências cujos lock files usam o perfil sem RID. O lock da própria CLI já contém win-x64 e win-arm64.
- O build Debug local regravou sete lock files em uma cópia isolada. A restauração travada padrão então falhou ao encontrar seções win-x64 nas dependências. Os experimentos demonstram um conflito entre perfis de restauração que compartilham os mesmos arquivos. A branch preserva os lock files do checkpoint.

## Build e testes do checkpoint

| Verificação | Resultado |
|---|---|
| Build da Store Debug x64, RID padrão, restauração local | Passou com zero avisos e zero erros |
| Publish da Store Release x64 com Native AOT, RID padrão, restauração local | Passou. O compilador gerou código nativo e registrou 102 avisos WMC1510 |
| Testes da solução WinProvision.Store.slnx, Debug x64 | 1.839 aprovados, 2 falhas e 4 ignorados, em 7 projetos |

- OperationActionResolverTests.DefaultResolverMatchesCapturedLegacyMenuFixture falhou ao procurar uma ação primária visível no fixture.
- WinGetComArchitectureTests.WinGetComProjectionTypesAreConfinedToProviderExceptStoreAotMetadata encontrou referências fora dos locais esperados.
- Os testes Core repetiram as duas falhas em uma segunda execução.
- O publish comprova a compilação AOT da base. A execução do aplicativo e o comportamento do catálogo futuro ficaram sem validação.

## Sobreposição com WMC1510

O compilador registrou WMC1510 nos bindings de título e mensagem do toast em [MainWindow.xaml:13](../../../src/WinProvision.Store/MainWindow.xaml#L13) e [MainWindow.xaml:14](../../../src/WinProvision.Store/MainWindow.xaml#L14). Esses bindings fazem parte do piloto. A edição aguarda resolução dessa sobreposição e uma base com os testes existentes aprovados.

Esta validação acrescenta um arquivo de documentação. Código, XAML e lock files da branch foram preservados após o checkpoint.
