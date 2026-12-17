# Preferências de atualização de pacotes — ativação (BLOCO-121 a BLOCO-124)

Referência: `UniGetUI.Avalonia` (`Views/Pages/SettingsPages/Updates.axaml`, `UpdatesViewModel`), `UpgradablePackagesLoader` e `WinGetPkgOperationHelper`.
Cada bloco: `dotnet test WinProvision.Next.slnx` com 0 falhas e commit próprio. Porte de código MIT registra em `THIRD-PARTY-NOTICES.md`.

## Diagnóstico (por leitura do código)

| Item | Problema |
|---|---|
| Idade mínima das atualizações | Combo em `UpdatesPage.axaml` marcado `UnavailableValue`, sem setting nem filtro. Falta o campo de dias personalizados. |
| Aviso de mudança de host do instalador (WinGet) | Toggle marcado `Unavailable`; nenhuma comparação de URL existe. |
| Tabela de compatibilidade de data de lançamento | Não existe na página. |
| Data de lançamento | `WinGetCatalog` e `PowerShellGalleryCatalog` já preenchem `ReleaseDate`, mas `PackageRow.ReleaseDateText` é fixo em `""`. |

Já ativos: instalar automaticamente, só marcados, intervalo (h), pacotes ignorados.

## BLOCO-121 — Data de lançamento até a lista de atualizações
- `PackageRow.ReleaseDateText` passa a refletir `ReleaseDate` (formato local); coluna e ordenação por data funcionam.
- Garantir que a lista de atualizáveis receba `ReleaseDate` dos provedores que a fornecem, sem submódulo conhecer outro (só o `Orchestrator` repassa).
- Testes: parsing/formatação, ordenação, provedor sem data.

## BLOCO-122 — Idade mínima das atualizações
- `SettingCatalog`: `updates.minimumAge` (`none`, `1d`, `3d`, `7d`, `14d`, `30d`, `custom`) e `updates.minimumAgeCustom` (dias, numérico).
- `ComboCard` ativo + `TextCard` numérico visível só em `custom` (como `IsCustomAgeSelected` do UniGetUI).
- Filtro na lista de atualizações e no "atualizar tudo"/automático: oculta atualizações com `ReleaseDate` mais recente que o mínimo. Sem data: **não filtra** (regra do UniGetUI), registrando em log.
- Opcional, se couber: valor por gerenciador (`PerManagerMinimumUpdateAge`).
- Testes: limites exatos, `custom` inválido, pacote sem data, persistência.

## BLOCO-123 — Tabela de compatibilidade de data de lançamento
- Componente na página Atualizações listando cada gerenciador e se fornece data de lançamento (sim/não), a partir de uma capacidade declarada pelo provedor via contrato (nada de reflexão).
- Testes: provedores WinGet, PowerShell Gallery e os sem data.

## BLOCO-124 — Aviso de mudança de host do instalador (WinGet)
- `SettingCatalog`: `updates.disableInstallerHostWarning` (padrão `false`; o toggle da GUI é invertido, como no UniGetUI).
- `WinGet.Catalog`/`Installer` expõem a URL do instalador instalado e da nova versão; **somente o `WinGet.Orchestrator`** compara hosts e devolve aviso (`OperationResult`/novo código), sem submódulos se conhecerem.
- GUI: diálogo de confirmação (continuar/cancelar); CLI: falha com exit code definido, `--force`/flag existente para prosseguir; modo automático/em segundo plano não instala e registra aviso.
- Testes: mesmo host, host diferente, versão desconhecida, aviso desligado, fluxo automático.
