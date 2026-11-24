# Fase 3 · Núcleo de textos e fila de operações

Branch **icones-padronizacao-wip**. Implementação em commits pequenos após o checkpoint **ecf32b8**. Alterações do piloto a partir de **d2262ed**.

## Arquivos

- **11 criados**. O projeto WinProvision.Copy, CopyProvider.cs, CopyRules.cs, seis JSON de idioma, o adaptador OperationCopy.cs e PilotCopyTests.cs.
- **17 alterados**, contando este resumo. Composição e serviços da Store, painel da fila, template do toast, diálogo de saída, catálogo legado e testes Core e Smoke.
- **1 removido**. O fixture operations.pt-BR.golden.json do catálogo que deixou de abastecer a fila. O teste novo cobre os catálogos atuais.

## Mecanismo

Os seis JSON incorporados têm nomes de manifesto explícitos. O runtime lê os streams com JsonDocument, sem desserialização reflexiva. Há 68 entradas por idioma nas áreas operations, notifications e errors. en-US está marcado como rascunho. O provedor publica Changed e usa pt-BR como fallback. Argumentos nomeados aceitam texto, número, data e lista. A troca atualiza a fila na mesma sessão.

A Store adapta OperationState, OperationHistoryStatus e WingetFailureReason para chaves. O projeto Copy fica sem referências à Store, à elevação ou ao WinGet. O status público usa o estado e o percentual determinado. A fila e as notificações de lote usam a mesma composição. Os bindings de título e mensagem do toast usam x:Bind OneWay, com atualização tipada e sem a busca reflexiva que disparava WMC1510. Os demais trechos sinalizados ficaram fora da edição.

NoPackageFound indica que a instalação procurada não foi encontrada. PackageNotInCatalog indica ausência no catálogo consultado. O piloto exibe “Aplicativo não encontrado” nos dois casos e preserva os motivos originais no diagnóstico. A fila não encaminha linha bruta, rota do gerenciador ou log para o status ou para o resumo de lote. O diálogo de detalhes abre sob demanda e aplica redação de credenciais reconhecidas e de nomes nos caminhos sob Users ao copiar.

## Validação

| Verificação | Resultado |
|---|---|
| Debug x64 | Passou com zero avisos e zero erros, com win-x64 explicitado como no script do projeto |
| Release Native AOT x64 da Store | Publish normal passou e produziu o executável nativo x64 |
| WMC1510 | **102 antes, 100 depois**. A diferença por arquivo está em MainWindow.xaml, de 5 para 3 |
| Runtime Native AOT de Copy | Passou. Um executável x64 leu recursos incorporados, formatou números e plural, alternou pt-BR/en-US e voltou a pt-BR para idioma não suportado |
| Fila renderizada e seletor | Smoke Debug dedicado passou, sem erros de binding. A linha existente mudou de pt-BR para en-US, atualizou percentual e plural, e voltou a pt-BR pelo fallback |
| Testes da solução WinProvision.Store.slnx | 1.844 aprovados, 1 falha conhecida e 4 ignorados. Nenhuma falha nova |

As duas falhas originais do checkpoint também ocorreram em **912cf02**. O teste do menu foi atualizado junto com a migração e passou. A falha remanescente é WinGetComProjectionTypesAreConfinedToProviderExceptStoreAotMetadata. Os testes novos cobrem paridade de chaves, órfãos, limites, termos proibidos, literais do painel, plurais e os três enums.

## Pendências e cobertura

- **NU1004** permanece fora da Fase 3. Os perfis com e sem RID disputam os mesmos lock files na restauração travada. Os lock files e os RIDs da branch foram preservados. A validação local usou cópias isoladas, com restauração fora do modo travado. O Debug com RID implícito também encontrou NETSDK1047 na chamada aninhada da CLI. A execução Debug com o mesmo RID padrão explicitado segue o perfil de scripts/build.ps1.
- O publish Native AOT com o harness completo de interface encontrou IL2075 em PackageScreensSmoke.cs, na reflexão de uma inspeção de telas fora do piloto. A publicação normal e o teste isolado do catálogo são verificações separadas.
- O piloto informa “Reinício necessário”. A busca no código não encontrou um comando existente para reiniciar o computador. Os botões específicos “Reiniciar agora” e “Depois” ficaram pendentes. A linha continua com as ações aplicáveis já existentes.
- A fila mantém marcas e nomes de pacotes como dados. Versões aparecem na dica. O diálogo compartilhado mantém os quatro textos legados usados pelo Histórico, que ficou fora da migração. Notificações de outros cenários mantêm seus títulos e mensagens próprios.
- Falta confirmar se a escolha de idioma deve persistir entre sessões e aprovar os textos en-US. O piloto não mede todos os nomes de pacote, todas as dimensões de janela, todas as formas de caminhos personalizados nem o comportamento efetivo de entrega de toast sob todas as políticas do Windows.
