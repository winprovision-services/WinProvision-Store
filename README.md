# WinProvision.Next

Motor modular de gerenciamento de pacotes e provisionamento automatizado para Windows (`SetupComplete`, `FirstLogon` e uso interativo), licenciado sob **MIT**.

## Documentação da Arquitetura e Implantação

Para manter a documentação organizada, direta e fácil de navegar, o planejamento está dividido em módulos curtos:

- **[CLAUDE.md](CLAUDE.md)** — Regras de execução, isolamento modular e política obrigatória de commits por bloco.
- **[docs/01-VISAO-E-BENCHMARK.md](docs/01-VISAO-E-BENCHMARK.md)** — Premissas, comparação com os melhores projetos do GitHub (`UniGetUI`, `winget-cli`, `pinget`, `Scoop`) e política de reuso MIT.
- **[docs/02-ARQUITETURA-MODULAR.md](docs/02-ARQUITETURA-MODULAR.md)** — Estrutura de camadas, isolamento de submódulos especialistas e contratos de erro/progresso.
- **[docs/03-RECURSOS-E-PREVISIBILIDADE.md](docs/03-RECURSOS-E-PREVISIBILIDADE.md)** — Engenharia de baixo consumo (CPU, RAM, SSD), previsibilidade e NativeAOT.
- **[docs/04-MOTORES-BOOTSTRAP-E-TOOLS.md](docs/04-MOTORES-BOOTSTRAP-E-TOOLS.md)** — Verificação/provisionamento automático de motores (`WinGet`, `Store.exe`, `Chocolatey`) e padrão da pasta `Tools/`.
- **[docs/05-ESPECIFICACAO-CLI.md](docs/05-ESPECIFICACAO-CLI.md)** — Especificação da CLI consonante com `winget.exe` e `store.exe`.
- **[docs/06-PLANO-DE-IMPLANTACAO-BLOCOS.md](docs/06-PLANO-DE-IMPLANTACAO-BLOCOS.md)** — Plano completo de implantação dividido em blocos numerados (`BLOCO-01` a `BLOCO-14`).
- **[Tools/README.md](Tools/README.md)** & **[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)** — Organização de binários de terceiros e conformidade de licenças.
