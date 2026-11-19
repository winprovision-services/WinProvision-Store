# Padronização de ícones — execução do plano v4

## Estado

Implementação concluída no código. A interface usa uma única biblioteca: Fluent UI System Icons (`@fluentui/svg-icons` 1.1.347, licença MIT). O mapa semântico tem 56 funções, em tamanhos de 16, 20 e 24 px e oito papéis de cor. Os 54 desenhos SVG distintos ocupam 24.141 bytes de origem; os dados C# gerados ocupam cerca de 51 KB. Os SVG de origem ficam fora do pacote instalado; o app compila os caminhos e os renderiza por `PathIcon`.

## Compatibilidade e limites verificados

- O projeto continua em Windows App SDK 1.8 e mantém o mínimo declarado Windows 10 1809 (build 17763). A implementação não depende de fontes do sistema nem de APIs de geometria novas: o leitor cobre os comandos SVG presentes na coleção e transforma os caminhos em geometrias WinUI.
- XamlMcp não foi incorporado: a versão disponível exige Windows App SDK 2.3.1 ou superior, enquanto este projeto usa 1.8. Atualizar o SDK só para adotar a ferramenta contrariaria a restrição de compatibilidade do plano. A validação automatizada de UIA/smoke já existente no repositório foi adaptada para o novo controle.
- A máquina de execução é Windows 11. Windows 10 não estava disponível para execução direta; a compatibilidade é preservada por alvo mínimo e uso de APIs já disponíveis, mas precisa de confirmação em máquina Windows 10 antes de declarar teste de sistema operacional.
- Não foi medido o tamanho de um pacote Release/AOT anterior e posterior na mesma configuração. O pacote gerenciado FluentIcons.WinUI foi removido dos manifests e seus arquivos não são copiados como conteúdo; o catálogo resultante acrescenta cerca de 51 KB de fontes geradas ao assembly antes da compressão/otimização.

## Organização

- `src/WinProvision.Store/Assets/Icons/icons.json`: chaves funcionais, tamanhos, papéis de cor e biblioteca ativa.
- `src/WinProvision.Store/Assets/Icons/icons.schema.json`: esquema das chaves.
- `src/WinProvision.Store/Assets/Icons/fluent/library.json`: versão, origem e ligação entre chaves e desenhos.
- `src/WinProvision.Store/Assets/Icons/fluent/_shared/`: desenhos SVG licenciados e organizados por biblioteca.
- `src/WinProvision.Store/Icons/Generated/`: dados C# derivados dos JSON/SVG; não editar manualmente.
- `src/WinProvision.Store/Styles/Icons.xaml`: cores que acompanham o tema do app.
- `scripts/Sync-Icons.ps1`: valida e gera os dados de runtime.

## Rotina

Depois de alterar o catálogo ou desenhos, execute `pwsh -NoProfile -File scripts/Sync-Icons.ps1 -Generate`, revise os arquivos gerados e faça o build. `-Validate` confere chaves, tamanhos, papéis, SVGs, comandos suportados, licença, desenhos sem uso e se os arquivos gerados estão atualizados. O build executa essa validação automaticamente.

Trocar a biblioteca no futuro exige adicionar um adaptador/gerador para a biblioteca escolhida, atualizar o catálogo e os desenhos, validar e reiniciar o app para recriar os recursos em memória. A escolha por usuário não foi ativada nesta fase.
