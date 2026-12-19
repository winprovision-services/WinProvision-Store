// Porte adaptado de UniGetUI (GitHubCloudBackupService) — Copyright (c) 2025 Martí Climent — MIT License.
// Ver THIRD-PARTY-NOTICES.md.
using System.Text;
using WinProvision.Contracts.Auth;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Settings;
using WinProvision.Engine.Base.Bundles;

namespace WinProvision.Platform.CloudBackup;

/// <param name="LoggedIn">Há uma sessão do GitHub salva neste computador.</param>
/// <param name="LoginAvailable">O build tem o client_id do OAuth App.</param>
public sealed record CloudBackupStatus(bool LoggedIn, bool LoginAvailable, string? Login, string LocalDirectory);

public sealed record GitHubAccount(string Login, string DisplayName, byte[]? Avatar);

/// <summary>Backup de um computador dentro do Gist.</summary>
public sealed record CloudBackupEntry(string Key, long SizeBytes);

/// <summary>Fonte do inventário de pacotes. Implementada pela raiz de composição, que é a única que conhece os provedores.</summary>
public interface IBackupPackageSource
{
    Task<OperationResult<PackageBundle>> SnapshotPackagesAsync(CancellationToken cancellationToken);
}

/// <summary>Login no GitHub e backup da lista de pacotes (nuvem e local), como no UniGetUI.</summary>
public interface ICloudBackupService
{
    Task<OperationResult<CloudBackupStatus>> StatusAsync(CancellationToken cancellationToken);

    /// <summary>Device Flow: entrega o código a <paramref name="showCode"/> e espera a autorização.</summary>
    Task<OperationResult> LoginAsync(Action<GitHubDeviceCode> showCode, CancellationToken cancellationToken);

    Task<OperationResult> LogoutAsync(CancellationToken cancellationToken);

    Task<OperationResult<GitHubAccount>> GetAccountAsync(CancellationToken cancellationToken);

    Task<OperationResult<string>> CloudBackupAsync(CancellationToken cancellationToken);

    Task<OperationResult<IReadOnlyList<CloudBackupEntry>>> ListCloudBackupsAsync(CancellationToken cancellationToken);

    /// <summary>Conteúdo <c>.ubundle</c> de um backup da nuvem; quem chama decide o que instalar.</summary>
    Task<OperationResult<string>> GetCloudBackupAsync(string key, CancellationToken cancellationToken);

    Task<OperationResult<string>> LocalBackupAsync(CancellationToken cancellationToken);

    Task<OperationResult<IReadOnlyList<LocalBackupInfo>>> ListLocalBackupsAsync(CancellationToken cancellationToken);

    /// <summary>Faz os backups que o usuário ativou (nuvem, local ou ambos).</summary>
    Task<OperationResult> RunAutomaticAsync(CancellationToken cancellationToken);
}

/// <summary>
/// O backup é só a lista de pacotes em formato <c>.ubundle</c>. Na nuvem, um Gist privado guarda um arquivo por
/// computador e usuário. O login é o de <see cref="IGitHubAuthService"/>.
/// </summary>
public sealed class CloudBackupService(
    ISettingsStore settings,
    ISecureSettingsStore secrets,
    IBackupPackageSource packages,
    GitHubApiClient api,
    IGitHubAuthService auth,
    string defaultLocalDirectory,
    string? deviceName = null,
    Func<DateTime>? clock = null) : ICloudBackupService
{
    /// <summary>Onde o login antigo (fluxo com client_secret) guardava o token; apagado ao entrar ou sair.</summary>
    private static readonly string[] LegacySecretNames = ["github.token", "github.login"];

    private const string GistDescriptionKey = "@[WINPROVISION_BACKUP_V1]";
    private const string GistDescription = "WinProvision package backups - DO NOT RENAME OR MODIFY " + GistDescriptionKey;
    private const string PackagesKey = "@[PACKAGES]";
    private const string ReadMeFile = "- WinProvision Package Backups";
    private const string ReadMe = "Este Gist guarda os backups de pacotes do WinProvision Store.\n"
        + "NÃO altere os arquivos nem a descrição.\n";

    /// <summary>A API não devolve o conteúdo de arquivos de Gist acima de 1 MB.</summary>
    private const int MaxGistFileBytes = 900 * 1024;

    private readonly string _deviceKey = (deviceName ?? Environment.MachineName + "\\" + Environment.UserName).Replace(" ", string.Empty);

    public async Task<OperationResult<CloudBackupStatus>> StatusAsync(CancellationToken cancellationToken)
    {
        var state = await auth.GetStateAsync(cancellationToken).ConfigureAwait(false);
        if (!state.IsSuccess)
            return OperationResults.Fail<CloudBackupStatus>(state.ErrorCode, state.Message ?? "login indisponível.");

        var loggedIn = state.Value == GitHubAuthState.SignedIn;
        var login = loggedIn ? (await auth.GetProfileAsync(false, cancellationToken).ConfigureAwait(false)).Value?.Login : null;
        var preferences = await PreferencesAsync(cancellationToken).ConfigureAwait(false);
        return OperationResults.Ok(new CloudBackupStatus(loggedIn, auth.IsConfigured, login, LocalDirectory(preferences)));
    }

    public async Task<OperationResult> LoginAsync(Action<GitHubDeviceCode> showCode, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(showCode);
        var code = await auth.BeginSignInAsync(cancellationToken).ConfigureAwait(false);
        if (!code.IsSuccess || code.Value is null)
            return OperationResult.Fail(code.ErrorCode, code.Message ?? "falha no login do GitHub.");

        showCode(code.Value);
        var user = await auth.CompleteSignInAsync(code.Value, cancellationToken).ConfigureAwait(false);
        if (!user.IsSuccess)
            return OperationResult.Fail(user.ErrorCode, user.Message ?? "falha no login do GitHub.");

        await RemoveLegacySecretsAsync(cancellationToken).ConfigureAwait(false);
        return OperationResult.Ok($"login concluído na conta '{user.Value!.Login}'.");
    }

    public async Task<OperationResult> LogoutAsync(CancellationToken cancellationToken)
    {
        await RemoveLegacySecretsAsync(cancellationToken).ConfigureAwait(false);
        var removed = await auth.SignOutAsync(cancellationToken).ConfigureAwait(false);
        return removed.IsSuccess
            ? OperationResult.Ok("login removido deste computador; o Gist de backup não foi apagado.")
            : removed;
    }

    public async Task<OperationResult<GitHubAccount>> GetAccountAsync(CancellationToken cancellationToken)
    {
        var user = await auth.GetProfileAsync(true, cancellationToken).ConfigureAwait(false);
        if (!user.IsSuccess)
            user = await auth.GetProfileAsync(false, cancellationToken).ConfigureAwait(false); // offline: o perfil salvo
        if (!user.IsSuccess || user.Value is not { } profile)
            return OperationResults.Fail<GitHubAccount>(user.ErrorCode, user.Message ?? "o GitHub não informou a conta.");

        var avatar = profile.AvatarUrl is { } url ? await api.GetAvatarAsync(url, cancellationToken).ConfigureAwait(false) : null;
        var name = string.IsNullOrWhiteSpace(profile.Name) ? profile.Login : profile.Name;
        return OperationResults.Ok(new GitHubAccount(profile.Login, name, avatar));
    }

    private async Task RemoveLegacySecretsAsync(CancellationToken cancellationToken)
    {
        foreach (var name in LegacySecretNames)
            await secrets.RemoveSecretAsync(name, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Um 401 encerra a sessão salva.</summary>
    private async Task<T> CheckSessionAsync<T>(T result, string token, CancellationToken cancellationToken)
        where T : OperationResult
    {
        if (result.NativeExitCode == 401)
            await auth.InvalidateAsync(token, cancellationToken).ConfigureAwait(false);
        return result;
    }

    public async Task<OperationResult<string>> CloudBackupAsync(CancellationToken cancellationToken)
    {
        var token = await RequireTokenAsync(cancellationToken).ConfigureAwait(false);
        if (!token.IsSuccess)
            return token;

        var bundle = await BundleAsync(cancellationToken).ConfigureAwait(false);
        if (!bundle.IsSuccess)
            return bundle;

        if (Encoding.UTF8.GetByteCount(bundle.Value!) > MaxGistFileBytes)
            return OperationResults.Fail<string>(OperationErrorCode.InvalidArgument,
                $"a lista de pacotes passa de {MaxGistFileBytes / 1024} KB, o limite do Gist.");

        var found = await FindGistAsync(token.Value!, cancellationToken).ConfigureAwait(false);
        if (!found.IsSuccess)
            return OperationResults.Fail<string>(found.ErrorCode, found.Message!);

        var gistId = found.Value?.Id;
        if (gistId is null)
        {
            var created = await api.CreateGistAsync(token.Value!,
                new GistWriteRequest(GistDescription, false, new() { [ReadMeFile] = new(ReadMe) }), cancellationToken).ConfigureAwait(false);
            if (!created.IsSuccess || created.Value?.Id is not { Length: > 0 } createdId)
                return OperationResults.Fail<string>(created.ErrorCode, created.Message ?? "falha ao criar o Gist de backup.");

            gistId = createdId;
        }

        var key = $"{PackagesKey} {_deviceKey}";
        var updated = await api.EditGistAsync(token.Value!, gistId,
            new GistWriteRequest(GistDescription, null, new() { [key] = new(bundle.Value!) }), cancellationToken).ConfigureAwait(false);
        return updated.IsSuccess
            ? OperationResults.Ok(_deviceKey, "backup enviado ao Gist privado.")
            : OperationResults.Fail<string>(updated.ErrorCode, updated.Message!);
    }

    public async Task<OperationResult<IReadOnlyList<CloudBackupEntry>>> ListCloudBackupsAsync(CancellationToken cancellationToken)
    {
        var token = await RequireTokenAsync(cancellationToken).ConfigureAwait(false);
        if (!token.IsSuccess)
            return OperationResults.Fail<IReadOnlyList<CloudBackupEntry>>(token.ErrorCode, token.Message!);

        var found = await FindGistAsync(token.Value!, cancellationToken).ConfigureAwait(false);
        if (!found.IsSuccess)
            return OperationResults.Fail<IReadOnlyList<CloudBackupEntry>>(found.ErrorCode, found.Message!);

        IReadOnlyList<CloudBackupEntry> entries = (found.Value?.Files ?? [])
            .Where(file => file.Key.StartsWith(PackagesKey, StringComparison.Ordinal))
            .Select(file => new CloudBackupEntry(file.Key[PackagesKey.Length..].Trim(), file.Value.Size))
            .OrderBy(entry => entry.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return OperationResults.Ok(entries);
    }

    public async Task<OperationResult<string>> GetCloudBackupAsync(string key, CancellationToken cancellationToken)
    {
        var token = await RequireTokenAsync(cancellationToken).ConfigureAwait(false);
        if (!token.IsSuccess)
            return token;

        var found = await FindGistAsync(token.Value!, cancellationToken).ConfigureAwait(false);
        if (!found.IsSuccess)
            return OperationResults.Fail<string>(found.ErrorCode, found.Message!);

        if (found.Value?.Id is not { Length: > 0 } gistId)
            return OperationResults.Fail<string>(OperationErrorCode.CatalogError, "nenhum backup encontrado nesta conta.");

        var full = await api.GetGistAsync(token.Value!, gistId, cancellationToken).ConfigureAwait(false);
        if (!full.IsSuccess)
            return OperationResults.Fail<string>(full.ErrorCode, full.Message!);

        if (full.Value?.Files?.GetValueOrDefault($"{PackagesKey} {key}") is not { Content: { } content, Truncated: false })
            return OperationResults.Fail<string>(OperationErrorCode.CatalogError, $"backup '{key}' não encontrado ou grande demais.");

        return PackageBundleCodec.Parse(Encoding.UTF8.GetBytes(content)).IsSuccess
            ? OperationResults.Ok(content)
            : OperationResults.Fail<string>(OperationErrorCode.CatalogError, $"o backup '{key}' não é uma coleção de pacotes válida.");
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

        if (preferences.CloudEnabled)
        {
            var token = await auth.GetTokenAsync(cancellationToken).ConfigureAwait(false);
            if (token.IsSuccess)
            {
                var cloud = await CloudBackupAsync(cancellationToken).ConfigureAwait(false);
                if (cloud.IsSuccess)
                    done.Add("nuvem");
                else
                    failure = OperationResult.Fail(cloud.ErrorCode, cloud.Message ?? "falha no backup em nuvem.");
            }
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

    private async Task<OperationResult<string>> RequireTokenAsync(CancellationToken cancellationToken)
    {
        var token = await auth.GetTokenAsync(cancellationToken).ConfigureAwait(false);
        return token.IsSuccess
            ? token
            : OperationResults.Fail<string>(token.ErrorCode, "entre com o GitHub para usar o backup em nuvem.");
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

    /// <summary>O Gist é reconhecido pela marca na descrição. Conta sem backup resulta em <c>Ok(null)</c>.</summary>
    private async Task<OperationResult<GistDto?>> FindGistAsync(string token, CancellationToken cancellationToken)
    {
        var listed = await CheckSessionAsync(
            await api.ListGistsAsync(token, cancellationToken).ConfigureAwait(false), token, cancellationToken).ConfigureAwait(false);
        return listed.IsSuccess
            ? OperationResults.Ok(listed.Value!.FirstOrDefault(gist =>
                gist.Description?.EndsWith(GistDescriptionKey, StringComparison.Ordinal) == true))
            : OperationResults.Fail<GistDto?>(listed.ErrorCode, listed.Message!);
    }
}
