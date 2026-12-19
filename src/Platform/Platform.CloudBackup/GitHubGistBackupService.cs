using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using WinProvision.Contracts.Auth;
using WinProvision.Contracts.Gist;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Settings;
using WinProvision.Engine.Base.Bundles;

namespace WinProvision.Platform.CloudBackup;

/// <summary>
/// Até três backups independentes, um Gist secreto por slot. Cada Gist é reconhecido pela marca na descrição e tem um
/// manifesto e um payload; a restauração confere versão e SHA-256 antes de tocar em qualquer arquivo local.
/// </summary>
public sealed class GitHubGistBackupService(
    IGitHubAuthService auth,
    GitHubApiClient api,
    ISettingsStore settings,
    IBackupPackageSource packages,
    string workDirectory,
    string appVersion,
    Func<DateTimeOffset>? clock = null) : IGistBackupService, IDisposable
{
    public const string ManifestFile = "winprovision-backup-manifest.json";
    public const string PayloadFile = "winprovision-backup-payload.json";

    /// <summary>Cópia das preferências feita antes de cada restauração.</summary>
    public const string RollbackFile = "gist-restore-rollback.json";

    private const string Marker = "@[WINPROVISION_SLOT_V1:";
    private const int SchemaVersion = 1;
    private const int MaxFileBytes = 900 * 1024;
    private const int MaxListPages = 10;
    private const int Max = GistBackupLimits.MaxGistBackupSlots;

    private readonly SemaphoreSlim _gate = new(1, 1);

    public void Dispose() => _gate.Dispose();

    private sealed record Slot(int Number, string GistId);

    public Task<OperationResult<IReadOnlyList<GistBackupSlot>>> ListSlotsAsync(CancellationToken cancellationToken = default) =>
        WithTokenAsync(async token =>
        {
            var found = await FindSlotsAsync(token, cancellationToken).ConfigureAwait(false);
            if (!found.IsSuccess)
                return Forward<IReadOnlyList<GistBackupSlot>>(found);

            List<GistBackupSlot> slots = [];
            foreach (var slot in found.Value!)
            {
                var gist = await api.GetGistAsync(token, slot.GistId, cancellationToken).ConfigureAwait(false);
                if (!gist.IsSuccess)
                    return Forward<IReadOnlyList<GistBackupSlot>>(gist);

                // Manifesto ilegível ainda ocupa o slot: precisa aparecer para poder ser excluído.
                slots.Add(Describe(slot, ReadManifest(gist.Value!)));
            }

            return OperationResults.Ok<IReadOnlyList<GistBackupSlot>>(slots);
        }, cancellationToken);

    public Task<OperationResult<GistBackupSlot>> CreateBackupAsync(
        string name, GistBackupKind kind, CancellationToken cancellationToken = default) =>
        WithTokenAsync(async token =>
        {
            var found = await FindSlotsAsync(token, cancellationToken).ConfigureAwait(false);
            if (!found.IsSuccess)
                return Forward<GistBackupSlot>(found);
            if (found.Value!.Count >= Max)
            {
                return Fail<GistBackupSlot>(OperationErrorCode.InvalidArgument,
                    $"os {Max} slots de backup estão em uso; exclua um ou atualize um deles.");
            }

            var number = Enumerable.Range(1, Max).First(candidate => found.Value.All(slot => slot.Number != candidate));
            var trimmed = string.IsNullOrWhiteSpace(name) ? $"Backup {number}" : name.Trim();
            return await WriteAsync(token, null, number, trimmed.Length > 60 ? trimmed[..60] : trimmed, kind, cancellationToken)
                .ConfigureAwait(false);
        }, cancellationToken);

    public Task<OperationResult<GistBackupSlot>> UpdateSlotAsync(int slotNumber, CancellationToken cancellationToken = default) =>
        WithTokenAsync(async token =>
        {
            var target = await LoadSlotAsync(token, slotNumber, cancellationToken).ConfigureAwait(false);
            if (!target.IsSuccess)
                return Forward<GistBackupSlot>(target);

            var (slot, gist) = target.Value;
            if (ReadManifest(gist) is not { } manifest)
                return Fail<GistBackupSlot>(OperationErrorCode.CatalogError, "o backup deste slot está corrompido; exclua-o.");

            return await WriteAsync(token, slot.GistId, slot.Number, manifest.Name, manifest.Kind, cancellationToken)
                .ConfigureAwait(false);
        }, cancellationToken);

    public Task<OperationResult<GistBackupPayload>> RestoreSlotAsync(int slotNumber, CancellationToken cancellationToken = default) =>
        WithTokenAsync(async token =>
        {
            var target = await LoadSlotAsync(token, slotNumber, cancellationToken).ConfigureAwait(false);
            if (!target.IsSuccess)
                return Forward<GistBackupPayload>(target);

            var payload = Validate(target.Value.Gist);
            if (!payload.IsSuccess || payload.Value!.SettingsJson is not { } json)
                return payload;

            var applied = await ApplySettingsAsync(json, cancellationToken).ConfigureAwait(false);
            return applied.IsSuccess ? payload : Forward<GistBackupPayload>(applied);
        }, cancellationToken);

    public async Task<OperationResult> DeleteSlotAsync(int slotNumber, CancellationToken cancellationToken = default)
    {
        var deleted = await WithTokenAsync(async token =>
        {
            var found = await FindSlotsAsync(token, cancellationToken).ConfigureAwait(false);
            if (!found.IsSuccess)
                return Forward<bool>(found);
            if (found.Value!.FirstOrDefault(slot => slot.Number == slotNumber) is not { } slot)
                return Fail<bool>(OperationErrorCode.InvalidArgument, "slot de backup vazio.");

            var result = await api.DeleteGistAsync(token, slot.GistId, cancellationToken).ConfigureAwait(false);
            return result.IsSuccess ? OperationResults.Ok(true) : Forward<bool>(result);
        }, cancellationToken).ConfigureAwait(false);

        return deleted.IsSuccess
            ? OperationResult.Ok("backup excluído.")
            : OperationResult.Fail(deleted.ErrorCode, deleted.Message!);
    }

    /// <summary>Uma operação por vez; um 401 encerra a sessão salva.</summary>
    private async Task<OperationResult<T>> WithTokenAsync<T>(
        Func<string, Task<OperationResult<T>>> action, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var token = await auth.GetTokenAsync(cancellationToken).ConfigureAwait(false);
            if (!token.IsSuccess)
                return Forward<T>(token);

            var result = await action(token.Value!).ConfigureAwait(false);
            if (result.NativeExitCode == 401)
                await auth.InvalidateAsync(token.Value!, cancellationToken).ConfigureAwait(false);
            return result;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return Fail<T>(OperationErrorCode.Unknown, "o backup falhou; verifique a rede e tente de novo.");
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<OperationResult<IReadOnlyList<Slot>>> FindSlotsAsync(string token, CancellationToken cancellationToken)
    {
        List<(int Wanted, string Id)> marked = [];
        for (var page = 1; page <= MaxListPages; page++)
        {
            var listed = await api.ListGistsPageAsync(token, page, cancellationToken).ConfigureAwait(false);
            if (!listed.IsSuccess)
                return Forward<IReadOnlyList<Slot>>(listed);

            foreach (var gist in listed.Value!)
            {
                if (gist.Id is { Length: > 0 } id && MarkedSlot(gist.Description) is { } wanted)
                    marked.Add((wanted, id));
            }

            if (listed.Value!.Length < 100)
                break;
        }

        // Dois computadores podem ter criado o mesmo número: o repetido vai para um número livre.
        var slots = new SortedDictionary<int, Slot>();
        List<string> repeated = [];
        foreach (var (wanted, id) in marked)
        {
            if (wanted is >= 1 and <= Max && !slots.ContainsKey(wanted))
                slots[wanted] = new Slot(wanted, id);
            else
                repeated.Add(id);
        }

        foreach (var (number, id) in Enumerable.Range(1, Max).Where(n => !slots.ContainsKey(n)).ToList().Zip(repeated))
            slots[number] = new Slot(number, id);

        return OperationResults.Ok<IReadOnlyList<Slot>>(slots.Values.ToList());
    }

    private async Task<OperationResult<(Slot Slot, GistDto Gist)>> LoadSlotAsync(
        string token, int slotNumber, CancellationToken cancellationToken)
    {
        var found = await FindSlotsAsync(token, cancellationToken).ConfigureAwait(false);
        if (!found.IsSuccess)
            return Forward<(Slot, GistDto)>(found);
        if (found.Value!.FirstOrDefault(slot => slot.Number == slotNumber) is not { } slot)
            return Fail<(Slot, GistDto)>(OperationErrorCode.InvalidArgument, "slot de backup vazio.");

        var gist = await api.GetGistAsync(token, slot.GistId, cancellationToken).ConfigureAwait(false);
        return gist.IsSuccess ? OperationResults.Ok((slot, gist.Value!)) : Forward<(Slot, GistDto)>(gist);
    }

    private async Task<OperationResult<GistBackupSlot>> WriteAsync(
        string token, string? gistId, int number, string name, GistBackupKind kind, CancellationToken cancellationToken)
    {
        var payload = await CollectAsync(kind, cancellationToken).ConfigureAwait(false);
        if (!payload.IsSuccess)
            return Forward<GistBackupSlot>(payload);

        var content = JsonSerializer.Serialize(payload.Value!, GistBackupJsonContext.Default.GistBackupPayload);
        var bytes = Encoding.UTF8.GetBytes(content);
        if (bytes.Length > MaxFileBytes)
        {
            return Fail<GistBackupSlot>(OperationErrorCode.InvalidArgument,
                $"o backup passa de {MaxFileBytes / 1024} KB, o limite do Gist.");
        }

        var manifest = new GistManifest(SchemaVersion, number, name, kind, clock?.Invoke() ?? DateTimeOffset.UtcNow,
            appVersion, bytes.Length, Convert.ToHexString(SHA256.HashData(bytes)));
        var request = new GistWriteRequest(
            $"WinProvision backup {number} - DO NOT RENAME {Marker}{number.ToString(CultureInfo.InvariantCulture)}]",
            gistId is null ? false : null, // false = Gist secreto; a API não permite mudar depois
            new()
            {
                [ManifestFile] = new(JsonSerializer.Serialize(manifest, GistBackupJsonContext.Default.GistManifest)),
                [PayloadFile] = new(content),
            });

        var written = gistId is null
            ? await api.CreateGistAsync(token, request, cancellationToken).ConfigureAwait(false)
            : await api.EditGistAsync(token, gistId, request, cancellationToken).ConfigureAwait(false);
        return written.IsSuccess && written.Value!.Id is { Length: > 0 } id
            ? OperationResults.Ok(Describe(new Slot(number, id), manifest), "backup salvo num Gist secreto.")
            : Forward<GistBackupSlot>(written);
    }

    private async Task<OperationResult<GistBackupPayload>> CollectAsync(GistBackupKind kind, CancellationToken cancellationToken)
    {
        string? settingsJson = null;
        string? packagesJson = null;

        if (kind is GistBackupKind.Settings or GistBackupKind.Full)
        {
            var path = Path.Combine(workDirectory, "gist-export.tmp");
            var exported = await settings.ExportAsync(path, cancellationToken).ConfigureAwait(false);
            if (!exported.IsSuccess)
                return Forward<GistBackupPayload>(exported);
            settingsJson = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
            File.Delete(path);
        }

        if (kind is GistBackupKind.Collections or GistBackupKind.Full)
        {
            var bundle = await packages.SnapshotPackagesAsync(cancellationToken).ConfigureAwait(false);
            if (!bundle.IsSuccess || bundle.Value is null)
                return Fail<GistBackupPayload>(bundle.ErrorCode, bundle.Message ?? "inventário de pacotes indisponível.");

            using var buffer = new MemoryStream();
            PackageBundleCodec.Write(buffer, bundle.Value, BundleFormat.UniGetUI);
            packagesJson = Encoding.UTF8.GetString(buffer.ToArray());
        }

        return OperationResults.Ok(new GistBackupPayload(kind, settingsJson, packagesJson));
    }

    private static OperationResult<GistBackupPayload> Validate(GistDto gist)
    {
        OperationResult<GistBackupPayload> Corrupt(string why) =>
            Fail<GistBackupPayload>(OperationErrorCode.CatalogError, $"backup rejeitado: {why}.");

        if (ReadManifest(gist) is not { } manifest)
            return Corrupt("manifesto ausente ou ilegível");
        if (manifest.Schema != SchemaVersion)
            return Corrupt("versão de formato não suportada");
        if (gist.Files?.GetValueOrDefault(PayloadFile) is not { Content: { } content, Truncated: false })
            return Corrupt("conteúdo ausente ou grande demais");
        if (!Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content)))
                .Equals(manifest.Sha256, StringComparison.OrdinalIgnoreCase))
            return Fail<GistBackupPayload>(OperationErrorCode.HashMismatch, "backup rejeitado: o SHA-256 não confere.");

        try
        {
            var payload = JsonSerializer.Deserialize(content, GistBackupJsonContext.Default.GistBackupPayload);
            var needsSettings = manifest.Kind is GistBackupKind.Settings or GistBackupKind.Full;
            var needsPackages = manifest.Kind is GistBackupKind.Collections or GistBackupKind.Full;
            if (payload is null || payload.Kind != manifest.Kind
                || needsSettings != (payload.SettingsJson is not null) || needsPackages != (payload.PackagesJson is not null))
                return Corrupt("o conteúdo não corresponde ao tipo");
            if (payload.PackagesJson is { } bundle && !PackageBundleCodec.Parse(Encoding.UTF8.GetBytes(bundle)).IsSuccess)
                return Corrupt("a coleção de pacotes é inválida");
            return OperationResults.Ok(payload);
        }
        catch (JsonException)
        {
            return Corrupt("JSON inválido");
        }
    }

    private async Task<OperationResult> ApplySettingsAsync(string json, CancellationToken cancellationToken)
    {
        var previous = await settings.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (!previous.IsSuccess)
            return previous;

        var rollback = Path.Combine(workDirectory, RollbackFile);
        var snapshot = await settings.ExportAsync(rollback, cancellationToken).ConfigureAwait(false);
        if (!snapshot.IsSuccess)
            return snapshot;

        var incoming = Path.Combine(workDirectory, "gist-restore.tmp");
        try
        {
            Directory.CreateDirectory(workDirectory);
            await File.WriteAllTextAsync(incoming, json, cancellationToken).ConfigureAwait(false);
            var imported = await settings.ImportAsync(incoming, cancellationToken).ConfigureAwait(false);
            if (imported.IsSuccess)
                return imported;

            // O SaveAsync final devolve as opções restritas, que uma importação nunca religa.
            await settings.ImportAsync(rollback, CancellationToken.None).ConfigureAwait(false);
            await settings.SaveAsync(previous.Value!, CancellationToken.None).ConfigureAwait(false);
            return OperationResult.Fail(imported.ErrorCode, $"restauração desfeita: {imported.Message}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return OperationResult.Fail(OperationErrorCode.Unknown, "não foi possível aplicar o backup.");
        }
        finally
        {
            if (File.Exists(incoming))
                File.Delete(incoming);
        }
    }

    private static int? MarkedSlot(string? description)
    {
        if (description is null || !description.EndsWith(']'))
            return null;

        var start = description.LastIndexOf(Marker, StringComparison.Ordinal);
        return start >= 0 && int.TryParse(description.AsSpan(start + Marker.Length, description.Length - start - Marker.Length - 1),
            NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;
    }

    private static GistManifest? ReadManifest(GistDto gist)
    {
        if (gist.Files?.GetValueOrDefault(ManifestFile) is not { Content: { } content })
            return null;

        try
        {
            return JsonSerializer.Deserialize(content, GistBackupJsonContext.Default.GistManifest) is
                { Name: not null, Sha256: not null, AppVersion: not null } manifest ? manifest : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static GistBackupSlot Describe(Slot slot, GistManifest? manifest) => manifest is null
        ? new(slot.Number, slot.GistId, "?", GistBackupKind.Full, DateTimeOffset.MinValue, "", 0, "")
        : new(slot.Number, slot.GistId, manifest.Name, manifest.Kind, manifest.UpdatedAt, manifest.AppVersion,
            manifest.SizeBytes, manifest.Sha256);

    private static OperationResult<T> Fail<T>(OperationErrorCode code, string message) => OperationResults.Fail<T>(code, message);

    private static OperationResult<T> Forward<T>(OperationResult failed) => OperationResults.Fail<T>(
        failed.ErrorCode, failed.Message ?? "falha no backup.", failed.NativeExitCode);
}
