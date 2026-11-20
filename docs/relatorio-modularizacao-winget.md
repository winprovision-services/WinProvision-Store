# Relatório da modularização WinGet

## Estado da entrega

A implementação desta fase **não está completa**. Foram entregues commits separados para a estrutura, guia versionado, contratos, módulo CLI inicial, testes de fronteira/generalização e a fronteira do módulo COM. O novo módulo CLI ainda não cobre integralmente todas as opções e formatos de saída do comando; o componente COM ainda não tem um adaptador funcional que invoque a API `Microsoft.Management.Deployment`. Por isso, não afirmo que os dois motores estejam prontos para uso pela Store.

Branch: `icones-padronizacao-wip`.

## Commits desta execução

| Commit | Conteúdo |
|---|---|
| `f6850ac` | Esqueleto dos projetos, pastas por motor/operação, configurações locais e solução. |
| `27209b6` | Guia oficial ancorado na versão `v1.29.380` (`000f6b55151cb0f1afd2933bb54c62a4724b9ca8`). |
| `148efd8` | Contratos neutros e testes de serialização source-generated. |
| `5f8b583` | Módulo CLI inicial, snapshot de códigos de retorno e testes dirigidos pela tabela. |
| `0f143b7` | Testes de fronteira e verificação estática inicial de generalização. |
| `a918b3d` | Wrapper do módulo COM e testes de mapeamento de status com porta simulada. |
| `38f61f5` | Teste legado de arquitetura atualizado para admitir a localização do adapter COM modular. |

## Implementado

- Estrutura modular nova adicionada à solução: Kernel, Packages.Contracts, módulos CLI/COM, adapters CLI/COM e projetos de testes. As pastas por operação têm arquivos de orientação, ainda sem implementação individual completa em cada pasta.
- Contratos de pedido, resultado, progresso, cancelamento, categorias neutras, descritores e portas. O contrato JSON de retorno usa `System.Text.Json` source generation.
- CLI: comandos declarados no descritor, validação de opções aceitas pelo descritor, composição de argumentos em tokens, chamada apenas pela porta de processo e preservação de stdout, stderr e exit code. A tabela versionada contém 202 linhas globais extraídas do catálogo oficial em `v1.29.380`; valores não mapeados permanecem `Unknown` com o valor bruto.
- COM: wrapper encaminha somente as sete operações declaradas (busca, detalhes, instalação, atualização, desinstalação, download e reparo) pela porta neutra e preserva status numérico, nome e HRESULT.
- Testes: 2 de contratos, 5 do módulo CLI, 15 do wrapper COM e 3 de fronteira/generalização.

## Cobertura e limites por motor

### WinGet CLI

A cobertura da tabela global é 202/202 valores do snapshot no teste; códigos que não constam nela preservam o valor e viram `Unknown`. A fonte global não declara uma tabela exaustiva de códigos por operação nem esgota códigos arbitrários emitidos por instaladores. A categorização da tabela também é agrupada em categorias neutras, sem interpretação da saída textual.

A implementação **não cobre ainda todas as opções** descritas nas páginas por comando e **não implementa leitura de saída estruturada** quando disponível. O descritor de opções atual precisa ser confrontado, opção por opção, com o guia antes de ser considerado completo. O gerador PowerShell cria o snapshot global, mas a sincronização ainda não foi validada como etapa de build.

### WinGet COM

Os testes cobrem 14 nomes de status e o caso desconhecido, mas por meio de uma porta falsa. Isso comprova o mapeamento do wrapper, não a execução COM real. O `Adapters/WinGet.Com` ainda não implementa `IPackageApiPort`; nenhum método COM é invocado pelo módulo novo. A ativação COM, a projeção dos resultados de cada operação, os enums completos por método, HRESULTs/erros estendidos e disponibilidade dos contratos em runtime **não foram verificados**. Assim, não existe cobertura real de resultados COM nem declaração segura de suporte funcional.

## Enforcement

Os testes novos verificam referências dos projetos de módulos, dependências de processo/host no código dos módulos, namespaces esperados e literais de identidade com uma heurística estática. A busca heurística não substitui um analisador sintático completo: precisa ser reforçada antes de tratar o requisito de proibição de identificadores reais como garantia.

Ainda não foram implementados: varredura completa de referências/namespace por cada subpasta e arquivo, verificação da tabela oficial completa por operação, analisador abrangente de literais fora das tabelas documentadas, matriz de opções por fonte e validação de versão COM em runtime. O teste legado de projeções COM foi ajustado para aceitar `Adapters/WinGet.Com`; execução filtrada passou (3 testes).

## Saídas de verificação

Comandos executados em x64. Os resumos literais finais observados:

```text
Debug (dotnet build WinProvision.Store.slnx -c Debug -p:Platform=x64):
error NETSDK1047: O arquivo de ativos '...WinProvision.Core\\obj\\project.assets.json' não tem um destino para 'net10.0-windows/win-x64'.
1 Erro(s)
```

A mesma falha ocorreu com `-m:1`; o build Debug da solução não passou. Antes do erro, os projetos novos compilaram. O build também validou os ícones: `Ícones validados: 56 funções, 56 desenhos, arquivos gerados atualizados.`

```text
Release (dotnet build WinProvision.Store.slnx -c Release -p:Platform=x64):
Compilação com êxito.
163 Aviso(s)
0 Erro(s)
```

```text
dotnet test WinProvision.Store.slnx -c Debug -p:Platform=x64 --no-build --logger "console;verbosity=minimal":
Aprovado! – Com falha: 0, Aprovado: 3, Ignorado: 0, Total: 3 - WinProvision.Architecture.Tests
Aprovado! – Com falha: 0, Aprovado: 5, Ignorado: 0, Total: 5 - WinProvision.Modules.WinGet.Cli.Tests
Aprovado! – Com falha: 0, Aprovado: 15, Ignorado: 0, Total: 15 - WinProvision.Modules.WinGet.Com.Tests
Aprovado! – Com falha: 0, Aprovado: 2, Ignorado: 0, Total: 2 - WinProvision.Packages.Contracts.Tests
Aprovado! – Com falha: 0, Aprovado: 33, Ignorado: 0, Total: 33 - WinProvision.Viper.Tests
Aprovado! – Com falha: 0, Aprovado: 1081, Ignorado: 1, Total: 1082 - WinProvision.Core.Tests
```

Total: 1.139 aprovados, 1 ignorado, 0 falhas. A falha arquitetural encontrada na primeira execução foi corrigida na regra do teste legado; a execução filtrada posterior passou.

```text
dotnet publish src/WinProvision.Store/WinProvision.Store.csproj -c Release -p:Platform=x64 --no-restore
Exit code: 0
```

Apesar do exit code 0, a pasta `bin/x64/Release/net10.0-windows10.0.26100.0/win-x64/publish` não contém `WinProvision.Store.exe`; contém `WinProvision.Store.dll` e `.pri`. A tentativa de iniciar o EXE falhou porque o arquivo não existe. Portanto, a abertura do publish não foi verificada. O publish produziu arquivos com timestamp de 19/11/2026; não comprova um executável novo.

## Divergências e dúvidas pendentes

- O guia usa a tag fixa `v1.29.380`; a documentação atual do Learn pode avançar independentemente da tag. Divergências entre opções da versão fixada e páginas atuais precisam ser resolvidas antes de congelar descritores completos.
- A tabela `returnCodes.md` é global, não por função. Ela não cobre necessariamente os códigos próprios de instaladores chamados pelo WinGet; esses valores não podem ser enumerados sem a saída específica do instalador.
- O plano exige verificar a versão do contrato COM em runtime; não foi feita essa verificação. Pergunta exata: **qual versão mínima do Windows/App Installer deve ser suportada para cada método COM?** A evidência disponível é a versão de contrato indicada pelo IDL, que sozinha não prova disponibilidade em runtime.
- Pergunta exata: **qual forma documentada de saída estruturada do CLI deve entrar no contrato neutro e quais comandos a oferecem na versão fixada?** Não foi concluída a coleta por comando.
- UniGetUI não foi consultado; não foi necessário para as decisões de estrutura feitas nesta execução.

## Não verificado / continua para fases posteriores

- Implementação e teste de integração real da API COM, incluindo os sete métodos, enums/resultados completos e versão de contrato.
- Lista completa de opções do CLI, output JSON e CLI estruturado, e execução real do `winget.exe` por adapter.
- Compatibilidade AOT/trimming dos módulos COM em processo real; teste de instalação, elevação, cancelamento e progresso.
- Build Debug completo da solução por causa de `NETSDK1047` e abertura de EXE publicado, porque o publish não gerou EXE.
- Busca de violações em todos os arquivos ignorados, `bin` e `obj`; o enforcement novo é restrito às pastas modulares e uma heurística.
- Integração com a Store, composition root/núcleo, decisão COM-primeiro, política de seleção, hospedagem no worker elevado e migração/remoção da CLI própria. Permanecem fora do escopo desta fase.
- Mudanças WIP anteriores foram preservadas e não entraram nos commits desta execução.
