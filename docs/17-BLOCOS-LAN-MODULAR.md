# Blocos de Modularização e Hardening do Sistema LAN (`BLOCO-208` a `BLOCO-212`)

> Referência de protocolo (somente leitura): `C:\Users\Gabriel\Documents\localsend-main` (LocalSend v2, Apache License 2.0).
> Preservar atribuição em `THIRD-PARTY-NOTICES.md` — **não** copiar código-fonte.

Objetivo: transformar `src/Extensions/Lan/Platform.LanDistribution` (atualmente 13 arquivos `.cs` planos na raiz) em um módulo **modular, desacoplado, organizado em pastas/subpastas, NativeAOT-safe e 100% funcional**, mantendo compatibilidade com `LocalSend v2` e com o modo Seed do WinProvision.

---

## Estrutura de Pastas Alvo

```text
src/Extensions/Lan/Platform.LanDistribution/
├── Protocol/
│   ├── LanProtocol.cs            # Constantes, rotas, validações, IsSafeFileName
│   ├── LanModels.cs              # Records, DTOs e LanJsonContext (source-gen)
│   └── LanProgress.cs            # Progresso e métricas de transferência
├── Discovery/
│   ├── LanPeerDiscovery.cs       # Multicast UDP 224.0.0.167:53317 + fallback HTTP
│   ├── LanPeerRegistry.cs        # Estado thread-safe de peers descobertos
│   ├── LanPeerCache.cs           # Implementação de ILanPeerCache
│   ├── ILanPeerScanner.cs        # Abstração interna da busca (testes sem socket)
│   ├── LanMulticastScanner.cs    # Uma rodada de busca UDP
│   └── LanPeerResolver.cs        # URL, IP[:porta], alias ou DNS -> URL base
├── Transport/
│   ├── LanHttpRequest.cs         # Parser HTTP streaming
│   └── LanHttpResponse.cs        # Escrita HTTP/JSON streaming
├── Server/
│   ├── LanServerOptions.cs       # Opções do servidor (porta, PIN, aprovação, TLS)
│   ├── LanTransferServer.cs      # Accept loop, limites de concorrência e roteamento
│   ├── LanUploadSessionStore.cs  # Sessões de upload, TTL e tokens por arquivo
│   ├── LanSeedHandler.cs         # Registro e listagem de seeds (/api/localsend/v2/seeds)
│   ├── LanPinGuard.cs            # PIN com limite de tentativas
│   └── LanRequestGuards.cs       # Validações comuns das rotas
├── Client/
│   └── LanTransferClient.cs      # Envio (upload), listagem e download de seeds
├── Storage/
│   └── LanFileStore.cs           # Escrita segura em disco + verificação SHA-256
└── Services/
    └── LanDistributionService.cs # Fachada ILanDistributionService (CLI/GUI)
```

---

## Roteiro de Execução (1 bloco por commit)

### `BLOCO-208` — Organização em pastas e subpastas sem alterar comportamento
- Mover os 13 arquivos `.cs` existentes para as pastas `Protocol/`, `Discovery/`, `Transport/`, `Server/`, `Client/`, `Storage/` e `Services/`.
- **Manter o namespace público** (`WinProvision.Platform.LanDistribution`) nesta etapa para não quebrar CLI, GUI nem testes.
- Verificar se todos os caminhos/referências em `.csproj` e testes continuam compilando.
- Critério de aceite: `dotnet test WinProvision.Next.slnx` verde com **0 falhas e 0 avisos de fronteira**.

### `BLOCO-209` — Desacoplar `LanTransferServer.cs` em componentes coesos
- Extrair o gerenciamento de sessões de upload (`UploadSession`, `MaxActiveSessions`, `SessionTtl`, limpeza e validação de token) para `Server/LanUploadSessionStore.cs`.
- Extrair o registro, catálogo e resposta de seeds (`RegisterSeedAsync`, `RegisterContentSeedAsync`, `HandleSeedsAsync`) para `Server/LanSeedHandler.cs`.
- Manter `LanTransferServer.cs` focado apenas em ciclo de vida do `TcpListener`, limites de conexão (`SemaphoreSlim`) e roteamento HTTP.
- Critério de aceite: `LanTransferServer.cs` mais curto e legível, com os mesmos contratos e todos os testes passando.

### `BLOCO-210` — Contratos explícitos e desacoplamento de descoberta/cache
- Revisar `Discovery/LanPeerDiscovery.cs`, `Discovery/LanPeerRegistry.cs` e `Services/LanDistributionService.cs`:
  - Separar claramente descoberta UDP multicast de fallback por IP/URL direta.
  - Garantir que `LanDistributionService` dependa de interfaces ou abstrações limpas quando fizer sentido (facilitando testes unitários sem abrir socket real).
  - Verificar `ILanPeerCache` em `WinProvision.Contracts.Lan` para garantir zero vazamento de tipos internos.
- Critério de aceite: testes unitários de descoberta/resolução de alias e `WinProvision.Architecture.Tests` com 0 violações.

### `BLOCO-211` — Alinhamento e interoperabilidade com LocalSend v2
- Comparar as rotas, payloads e comportamento de handshake com `C:\Users\Gabriel\Documents\localsend-main`:
  - `/api/localsend/v2/info`, `/register`, `/prepare-upload`, `/upload`, `/cancel`, `/download`.
  - Conferir tratamento de `https` (certificado autoassinado identificado por `fingerprint`), IPv6 com colchetes e cabeçalhos de erro.
  - Garantir que `GET /api/localsend/v2/seeds` continue isolado como extensão WinProvision (sem afetar peers LocalSend comuns).
- Critério de aceite: testes cobrindo validação de protocolo, nomes de arquivo inseguros e respostas de erro HTTP.

### `BLOCO-212` — Auditoria NativeAOT, cobertura de testes e revisão final
- Confirmar `<IsAotCompatible>true</IsAotCompatible>` e zero reflexão dinâmica (`LanJsonContext` para todo JSON).
- Revisar `src/WinProvision.Gui/Features/Lan` e CLI (`winprovision lan`) para garantir que consomem apenas `ILanDistributionService` / contratos públicos.
- Atualizar documentação de referência se necessário e rodar `dotnet test WinProvision.Next.slnx`.
- Critério de aceite: 0 falhas, 0 avisos de fronteira, e cada bloco commitado no padrão `[BLOCO-XX] ...` do `CLAUDE.md`.
