// Porte adaptado de UniGetUI (GitHubCloudBackupService) — Copyright (c) 2025 Martí Climent — MIT License.
// Ver THIRD-PARTY-NOTICES.md.
using System.Text;
using WinProvision.Contracts.Auth;
using WinProvision.Contracts.Gist;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Settings;
using WinProvision.Engine.Base.Bundles;

namespace WinProvision.Platform.CloudBackup;

/// <summary>Fonte do inventário de pacotes. Implementada pela raiz de composição, que é a única que conhece os provedores.</summary>
public interface IBackupPackageSource
{
    Task<OperationResult<PackageBundle>> SnapshotPackagesAsync(CancellationToken cancellationToken);
}

/// <summary>Backup local da lista de pacotes e backup automático (local e em Gist secreto).</summary>
public interface IBackupService
{
    /// <summary>Pasta dos backups locais: a escolhida nas preferências ou a padrão.</summary>
    Task<string> LocalDirectoryAsync(CancellationToken cancellationToken);

    /// <summary>Regrava o slot automático deste computador, criando-o se houver um slot livre.</summary>
    Task<OperationResult<GistBackupSlot>> CloudBackupAsync(CancellationToken cancellationToken);

    Task<OperationResult<string>> LocalBackupAsync(CancellationToken cancellationToken);

    Task<OperationResult<IReadOnlyList<LocalBackupInfo>>> ListLocalBackupsAsync(CancellationToken cancellationToken);

    /// <summary>Faz os backups que o usuário ativou (nuvem, local ou ambos).</summary>
    Task<OperationResult> RunAutomaticAsync(CancellationToken cancellationToken);
}

public sealed class BackupService(
    ISettingsStore settings,
    IBackupPackageSource packages,
    IGitHubAuthService auth,
    IGistBackupService gists,
    string defaultLocalDirectory,
    string? deviceName = null,
    Func<DateTime>? clock = null) : IBackupService
{
    private readonly string _automaticSlotName = "Auto - " + (deviceName ?? Environment.MachineName);

    public async Task<string> LocalDirectoryAsync(CancellationToken cancellationToken) =>
        LocalDirectory(await PreferencesAsync(cancellationToken).ConfigureAwait(false));

    public async Task<OperationResult<GistBackupSlot>> CloudBackupAsync(CancellationToken cancellationToken)
    {
        var listed = await gists.ListSlotsAsync(cancellationToken).ConfigureAwait(false);
        if (!listed.IsSuccess || listed.Value is null)
            return OperationResults.Fail<GistBackupSlot>(listed.ErrorCode, listed.Message ?? "não foi possível listar os backups.");

        return listed.Value.FirstOrDefault(slot => slot.Name == _automaticSlotName) is { } own
            ? await gists.UpdateSlotAsync(own.SlotNumber, cancellationToken).ConfigureAwait(false)
            : await gists.CreateBackupAsync(_automaticSlotName, GistBackupKind.Full, cancellationToken).ConfigureAwait(false);
    }

    public async Task<OperationResult<string>> LocalBackupAsync(CancellationToken cancellationToken)
    {
        var bundle = await BundleAsync(cancellationToken).ConfigureAwait(false);
        if (!bundle.IsSuccess)
            return bundle;

        var preferences = await PreferencesAsync(cancellationToken).ConfigureAwait(false);
        var directory = LocalDirectory(preferences);
        var fileName = string.IsNullOrWhiteSpace(preferences.LocalFileName) ? LocalBackupManager.DefaultFileName() : preferences.LocalFileName;
        try
        {
            var path = await LocalBackupManager.SaveAsync(directory, fileName, preferences.Timestamping, bundle.Value!,
                clock?.Invoke() ?? DateTime.Now, cancellationToken).ConfigureAwait(false);
            if (preferences.Timestamping)
                LocalBackupManager.ApplyRetention(directory, fileName, preferences.MaxLocalBackups);

            return OperationResults.Ok(path, $"backup local gravado em {path}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return OperationResults.Fail<string>(OperationErrorCode.Unknown, $"não foi possível gravar o backup: {ex.Message}");
        }
    }

    public async Task<OperationResult<IReadOnlyList<LocalBackupInfo>>> ListLocalBackupsAsync(CancellationToken cancellationToken)
    {
        var preferences = await PreferencesAsync(cancellationToken).ConfigureAwait(false);
        return OperationResults.Ok(LocalBackupManager.List(LocalDirectory(preferences)));
    }

    public async Task<OperationResult> RunAutomaticAsync(CancellationToken cancellationToken)
    {
        var preferences = await PreferencesAsync(cancellationToken).ConfigureAwait(false);
        var done = new List<string>();
        OperationResult? failure = null;

        if (preferences.LocalEnabled)
        {
            var local = await LocalBackupAsync(cancellationToken).ConfigureAwait(false);
            if (local.IsSuccess)
                done.Add("local");
            else
                failure = OperationResult.Fail(local.ErrorCode, local.Message ?? "falha no backup local.");
        }

        if (preferences.CloudEnabled
            && (await auth.GetStateAsync(cancellationToken).ConfigureAwait(false)).Value == GitHubAuthState.SignedIn)
        {
            var cloud = await CloudBackupAsync(cancellationToken).ConfigureAwait(false);
            if (cloud.IsSuccess)
                done.Add("nuvem");
            else
                failure = OperationResult.Fail(cloud.ErrorCode, cloud.Message ?? "falha no backup em nuvem.");
        }

        return failure ?? OperationResult.Ok(done.Count == 0 ? "nenhum backup automático a fazer." : $"backup feito: {string.Join(" e ", done)}.");
    }

    private string LocalDirectory(CloudBackupSettings preferences) =>
        string.IsNullOrWhiteSpace(preferences.LocalDirectory) ? defaultLocalDirectory : preferences.LocalDirectory;

    private async Task<CloudBackupSettings> PreferencesAsync(CancellationToken cancellationToken)
    {
        var loaded = await settings.LoadAsync(cancellationToken).ConfigureAwait(false);
        return loaded.Value?.CloudBackup ?? new CloudBackupSettings();
    }

    private async Task<OperationResult<string>> BundleAsync(CancellationToken cancellationToken)
    {
        var bundle = await packages.SnapshotPackagesAsync(cancellationToken).ConfigureAwait(false);
        if (!bundle.IsSuccess || bundle.Value is null)
            return OperationResults.Fail<string>(bundle.ErrorCode, bundle.Message ?? "inventário de pacotes indisponível.");

        using var buffer = new MemoryStream();
        PackageBundleCodec.Write(buffer, bundle.Value, BundleFormat.UniGetUI);
        return OperationResults.Ok(Encoding.UTF8.GetString(buffer.ToArray()));
    }
}
