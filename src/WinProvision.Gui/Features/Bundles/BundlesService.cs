// Serviço da página Coleções (BLOCO-34): abre, salva e instala bundles pelo MultiProviderOrchestrator.
// Escrito para o WinProvision; a leitura e escrita dos formatos ficam em BundleDocuments (Orchestration).
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Engine.Base.Bundles;
using WinProvision.Gui.Shared.Models;
using WinProvision.Orchestration;
using WinProvision.Orchestration.Bundles;

namespace WinProvision.Gui.Features.Bundles;

public sealed class BundlesService(MultiProviderOrchestrator orchestrator)
{
    /// <summary>Limite de leitura de um bundle, para não carregar arquivos grandes na RAM.</summary>
    public const long MaxBundleBytes = 16 * 1024 * 1024;

    private List<PackageRow> _rows = [];

    /// <summary>Linhas da coleção aberta ou do snapshot atual.</summary>
    /// <summary>Metadados completos do pacote (GetDetailsAsync do provedor), para a janela de detalhes.</summary>
    public Task<WinProvision.Contracts.Operations.OperationResult<WinProvision.Contracts.Packages.PackageDetails>> GetDetailsAsync(
        WinProvision.Contracts.Packages.PackageIdentity identity,
        CancellationToken cancellationToken) =>
        orchestrator.GetDetailsAsync(identity, cancellationToken);

    public IReadOnlyList<PackageRow> Rows => _rows;

    /// <summary>Lê um bundle em JSON (winget ou .ubundle) e substitui a coleção atual.</summary>
    public OperationResult Load(ReadOnlyMemory<byte> utf8Json)
    {
        if (utf8Json.Length > MaxBundleBytes)
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "O arquivo de coleção excede 16 MB.");

        var parsed = BundleDocuments.Parse(utf8Json);
        if (!parsed.IsSuccess || parsed.Value is null)
            return OperationResult.Fail(parsed.ErrorCode, parsed.Message ?? "Não foi possível ler a coleção.");

        _rows = parsed.Value.Entries.Select(ToRow).ToList();
        return OperationResult.Ok($"{_rows.Count} pacote(s) na coleção.");
    }

    /// <summary>Substitui a coleção pelos pacotes instalados. Lança se nenhum provedor responder.</summary>
    public async Task<int> SnapshotInstalledAsync(CancellationToken cancellationToken)
    {
        var snapshot = await orchestrator.SnapshotBundleAsync(null, cancellationToken);
        if (snapshot.Items.Count == 0 && snapshot.Failures.Count > 0)
        {
            var first = snapshot.Failures[0];
            throw new InvalidOperationException(
                $"Falha ao listar instalados em '{first.ProviderId}': {first.Result.Message ?? first.Result.ErrorCode.ToString()}");
        }

        _rows = snapshot.Items.Select(ToRow).ToList();
        return _rows.Count;
    }

    /// <summary>Acrescenta linhas à coleção atual ("Adicionar seleção à coleção"), sem repetir pacotes.</summary>
    public void Add(IEnumerable<PackageRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var keys = _rows.Select(row => row.RowKey).ToHashSet(StringComparer.Ordinal);
        _rows = [.. _rows, .. rows.Where(row => keys.Add(row.RowKey)).Select(row => new PackageRow(row.Identity, row.Name, row.Version))];
    }

    /// <summary>Gera o conteúdo do bundle para as linhas dadas. Devolve também quantas entradas o formato winget omitiu.</summary>
    public static (byte[] Bytes, int Skipped) Serialize(IEnumerable<PackageRow> rows, BundleFormat format)
    {
        ArgumentNullException.ThrowIfNull(rows);

        var bundle = new PackageBundle(rows.Select(row => new BundleEntry(
            row.Identity.ProviderId,
            row.Identity.PackageId,
            row.Name,
            row.Version,
            row.Identity.Source)).ToList());

        using var memory = new MemoryStream();
        var skipped = BundleDocuments.Write(memory, bundle, format);
        return (memory.ToArray(), skipped);
    }

    /// <summary>Instala as linhas selecionadas como um lote, na ordem da coleção. Cada resultado volta com sua linha.</summary>
    public async Task<IReadOnlyList<PackageOperationOutcome>> ApplyAsync(List<PackageRow> rows, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Count == 0)
            return [];

        var bundle = new PackageBundle(rows.Select(row => new BundleEntry(
            row.Identity.ProviderId,
            row.Identity.PackageId,
            row.Name,
            row.Version,
            row.Identity.Source)).ToList());

        // ApplyBundleAsync devolve os resultados na mesma ordem das entradas, então cada um volta com a linha de origem.
        var results = await orchestrator.ApplyBundleAsync(bundle, null, cancellationToken);
        return results
            .Select((item, index) => new PackageOperationOutcome(rows[index], item.Result))
            .ToList();
    }

    private static PackageRow ToRow(BundleEntry entry) =>
        new(new PackageIdentity(entry.ProviderId, entry.PackageId, entry.Source), entry.Name ?? entry.PackageId, entry.Version ?? "");
}
