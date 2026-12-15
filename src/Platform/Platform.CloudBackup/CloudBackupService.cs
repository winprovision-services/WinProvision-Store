using System.Text;
using System.Text.Json;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Settings;
using WinProvision.Engine.Base.Bundles;

namespace WinProvision.Platform.CloudBackup;

/// <summary>Onde o módulo guarda seus arquivos locais.</summary>
/// <param name="SnapshotDirectory">Snapshots de segurança com rotação (<see cref="LocalBackupManager"/>).</param>
/// <param name="ProfilesDirectory">Perfis de provisionamento (<c>profile-*.json</c>) incluídos no backup.</param>
/// <param name="RestoreDirectory">Destino do <c>packages.ubundle</c> restaurado; a instalação segue por <c>winprovision import</c>.</param>
/// <param name="DefaultLocalBackupPath">Caminho padrão do backup local quando <c>--file</c> não é informado.</param>
public sealed record CloudBackupLocations(
    string SnapshotDirectory,
    string ProfilesDirectory,
    string RestoreDirectory,
    string DefaultLocalBackupPath);

/// <summary>Resultado de uma restauração: onde ficou o pacote de programas e qual snapshot de segurança foi criado.</summary>
public sealed record RestoreOutcome(string PackagesBundlePath, int ProfileCount, string SnapshotPath);

/// <summary>Estado local do backup em nuvem (sem consultar a rede).</summary>
public sealed record CloudBackupStatus(bool LoggedIn, string? GistId, string DefaultLocalBackupPath);

/// <summary>Arquivo de um Gist de backup.</summary>
public sealed record GistFileInfo(string Name, long SizeBytes);

/// <summary>Fonte do inventário de pacotes. Implementada pela raiz de composição, que é a única que conhece os provedores.</summary>
public interface IBackupPackageSource
{
    Task<OperationResult<PackageBundle>> SnapshotPackagesAsync(CancellationToken cancellationToken);
}

/// <summary>Operações do backup em nuvem e local, expostas à CLI e ao agendador.</summary>
public interface ICloudBackupService
{
    Task<OperationResult<CloudBackupStatus>> StatusAsync(CancellationToken cancellationToken);

    Task<OperationResult> LoginWithDeviceAsync(Action<DeviceAuthorizationPrompt> onPrompt, CancellationToken cancellationToken);

    Task<OperationResult> LoginWithTokenAsync(string token, CancellationToken cancellationToken);

    Task<OperationResult> LogoutAsync(CancellationToken cancellationToken);

    Task<OperationResult<string>> GistPushAsync(CancellationToken cancellationToken);

    Task<OperationResult<RestoreOutcome>> GistPullAsync(CancellationToken cancellationToken);

    Task<OperationResult<IReadOnlyList<GistFileInfo>>> GistListAsync(CancellationToken cancellationToken);

    Task<OperationResult<string>> LocalPushAsync(string path, CancellationToken cancellationToken);

    Task<OperationResult<RestoreOutcome>> LocalPullAsync(string path, CancellationToken cancellationToken);

    Task<OperationResult<IReadOnlyList<SnapshotInfo>>> LocalListAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Backup de configurações, perfis e lista de pacotes para um Gist privado do GitHub ou para um arquivo local.
/// O token do GitHub fica só no <see cref="ISecureSettingsStore"/> (DPAPI) e nunca entra no pacote. Antes de qualquer
/// restauração, o estado atual é gravado em um snapshot local com rotação; se a aplicação falhar, o snapshot é reaplicado.
/// </summary>
public sealed class CloudBackupService(
    ISettingsStore settings,
    ISecureSettingsStore secrets,
    IBackupPackageSource packages,
    GitHubGistClient gists,
    GitHubDeviceAuthClient deviceAuth,
    LocalBackupManager snapshots,
    CloudBackupLocations locations,
    string appVersion,
    Func<DateTimeOffset>? clock = null) : ICloudBackupService
{
    /// <summary>Nome do segredo com o token do GitHub (no DPAPI).</summary>
    public const string TokenSecretName = "github.token";

    /// <summary>Limite por arquivo enviado ao Gist: a API não devolve conteúdo acima de 1 MB.</summary>
    public const int MaxGistFileBytes = 900 * 1024;

    public const int MaxProfileBytes = 256 * 1024;
    public const int MaxLocalBackupBytes = 16 * 1024 * 1024;
    private const string GistDescription = "WinProvision - backup de configurações e pacotes";

    private DateTimeOffset Now() => clock?.Invoke() ?? DateTimeOffset.UtcNow;

    public async Task<OperationResult<CloudBackupStatus>> StatusAsync(CancellationToken cancellationToken)
    {
        var token = await secrets.GetSecretAsync(TokenSecretName, cancellationToken).ConfigureAwait(false);
        if (!token.IsSuccess)
            return OperationResults.Fail<CloudBackupStatus>(token.ErrorCode, token.Message ?? "segredos indisponíveis.");

        var loaded = await LoadSettingsAsync(cancellationToken).ConfigureAwait(false);
        if (!loaded.IsSuccess || loaded.Value is null)
            return OperationResults.Fail<CloudBackupStatus>(loaded.ErrorCode, loaded.Message ?? "configurações indisponíveis.");

        return OperationResults.Ok(new CloudBackupStatus(
            !string.IsNullOrEmpty(token.Value), loaded.Value.CloudBackup.GistId, locations.DefaultLocalBackupPath));
    }

    public async Task<OperationResult> LoginWithDeviceAsync(Action<DeviceAuthorizationPrompt> onPrompt, CancellationToken cancellationToken)
    {
        var token = await deviceAuth.RunAsync(onPrompt, cancellationToken).ConfigureAwait(false);
        if (!token.IsSuccess || token.Value is null)
            return OperationResult.Fail(token.ErrorCode, token.Message ?? "falha no login do GitHub.");

        return await SaveTokenAsync(token.Value, cancellationToken).ConfigureAwait(false);
    }

    public Task<OperationResult> LoginWithTokenAsync(string token, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token))
            return Task.FromResult(OperationResult.Fail(OperationErrorCode.InvalidArgument, "o token informado está vazio."));

        return SaveTokenAsync(token.Trim(), cancellationToken);
    }

    public async Task<OperationResult> LogoutAsync(CancellationToken cancellationToken)
    {
        var removed = await secrets.RemoveSecretAsync(TokenSecretName, cancellationToken).ConfigureAwait(false);
        return removed.IsSuccess
            ? OperationResult.Ok("login removido deste computador; o Gist de backup não foi apagado.")
            : removed;
    }

    public async Task<OperationResult<string>> GistPushAsync(CancellationToken cancellationToken)
    {
        var token = await RequireTokenAsync(cancellationToken).ConfigureAwait(false);
        if (!token.IsSuccess || token.Value is null)
            return OperationResults.Fail<string>(token.ErrorCode, token.Message ?? "login indisponível.");

        var payload = await BuildPayloadAsync(cancellationToken).ConfigureAwait(false);
        if (!payload.IsSuccess || payload.Value is null)
            return OperationResults.Fail<string>(payload.ErrorCode, payload.Message ?? "não foi possível montar o backup.");

        foreach (var (name, content) in payload.Value)
        {
            if (Encoding.UTF8.GetByteCount(content) > MaxGistFileBytes)
                return OperationResults.Fail<string>(OperationErrorCode.InvalidArgument,
                    $"o arquivo '{name}' excede o limite de {MaxGistFileBytes / 1024} KB do Gist.");
        }

        var loaded = await LoadSettingsAsync(cancellationToken).ConfigureAwait(false);
        if (!loaded.IsSuccess || loaded.Value is null)
            return OperationResults.Fail<string>(loaded.ErrorCode, loaded.Message ?? "configurações indisponíveis.");

        var gistId = loaded.Value.CloudBackup.GistId;
        GistDto? existing = null;
        if (gistId is not null)
        {
            var fetched = await gists.GetAsync(token.Value, gistId, cancellationToken).ConfigureAwait(false);
            if (!fetched.IsSuccess)
                return OperationResults.Fail<string>(fetched.ErrorCode, fetched.Message ?? "falha ao consultar o Gist.");

            existing = fetched.Value; // nulo quando o Gist foi apagado: cria um novo abaixo
        }

        string savedId;
        if (existing is null)
        {
            var created = await gists.CreateAsync(token.Value,
                new GistWriteRequest(GistDescription, Public: false, ToGistFiles(payload.Value, stale: [])), cancellationToken).ConfigureAwait(false);
            if (!created.IsSuccess || created.Value?.Id is not { Length: > 0 } createdId)
                return OperationResults.Fail<string>(created.ErrorCode, created.Message ?? "falha ao criar o Gist de backup.");

            savedId = createdId;
        }
        else
        {
            // Arquivos gerenciados que sumiram do backup (ex.: perfil apagado) são removidos do Gist; os alheios ficam.
            var stale = new List<string>();
            if (existing.Files is not null)
            {
                foreach (var name in existing.Files.Keys)
                {
                    if (CloudBackupPayload.IsOwnedFile(name) && !payload.Value.ContainsKey(name))
                        stale.Add(name);
                }
            }

            var updated = await gists.UpdateAsync(token.Value, gistId!,
                new GistWriteRequest(GistDescription, Public: null, ToGistFiles(payload.Value, stale)), cancellationToken).ConfigureAwait(false);
            if (!updated.IsSuccess)
                return OperationResults.Fail<string>(updated.ErrorCode, updated.Message ?? "falha ao atualizar o Gist de backup.");

            savedId = gistId!;
        }

        if (loaded.Value.CloudBackup.GistId != savedId)
        {
            var saved = await settings.SaveAsync(loaded.Value with { CloudBackup = new CloudBackupSettings { GistId = savedId } }, cancellationToken)
                .ConfigureAwait(false);
            if (!saved.IsSuccess)
                return OperationResults.Fail<string>(saved.ErrorCode, saved.Message ?? "backup enviado, mas o identificador do Gist não foi gravado.");
        }

        return OperationResults.Ok(savedId, "backup enviado ao Gist privado.");
    }

    public async Task<OperationResult<RestoreOutcome>> GistPullAsync(CancellationToken cancellationToken)
    {
        var token = await RequireTokenAsync(cancellationToken).ConfigureAwait(false);
        if (!token.IsSuccess || token.Value is null)
            return OperationResults.Fail<RestoreOutcome>(token.ErrorCode, token.Message ?? "login indisponível.");

        var loaded = await LoadSettingsAsync(cancellationToken).ConfigureAwait(false);
        if (!loaded.IsSuccess || loaded.Value is null)
            return OperationResults.Fail<RestoreOutcome>(loaded.ErrorCode, loaded.Message ?? "configurações indisponíveis.");

        if (loaded.Value.CloudBackup.GistId is not { Length: > 0 } gistId)
            return OperationResults.Fail<RestoreOutcome>(OperationErrorCode.InvalidArgument,
                "nenhum Gist de backup configurado: execute 'backup gist push' antes.");

        var fetched = await gists.GetAsync(token.Value, gistId, cancellationToken).ConfigureAwait(false);
        if (!fetched.IsSuccess)
            return OperationResults.Fail<RestoreOutcome>(fetched.ErrorCode, fetched.Message ?? "falha ao consultar o Gist.");
        if (fetched.Value?.Files is null)
            return OperationResults.Fail<RestoreOutcome>(OperationErrorCode.CatalogError, "Gist de backup não encontrado.");

        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, file) in fetched.Value.Files)
        {
            if (file.Truncated || file.Content is null)
                return OperationResults.Fail<RestoreOutcome>(OperationErrorCode.CatalogError,
                    $"o arquivo '{name}' do Gist é grande demais para restaurar.");

            files[name] = file.Content;
        }

        return await RestoreAsync(files, cancellationToken).ConfigureAwait(false);
    }

    public async Task<OperationResult<IReadOnlyList<GistFileInfo>>> GistListAsync(CancellationToken cancellationToken)
    {
        var token = await RequireTokenAsync(cancellationToken).ConfigureAwait(false);
        if (!token.IsSuccess || token.Value is null)
            return OperationResults.Fail<IReadOnlyList<GistFileInfo>>(token.ErrorCode, token.Message ?? "login indisponível.");

        var loaded = await LoadSettingsAsync(cancellationToken).ConfigureAwait(false);
        if (!loaded.IsSuccess || loaded.Value is null)
            return OperationResults.Fail<IReadOnlyList<GistFileInfo>>(loaded.ErrorCode, loaded.Message ?? "configurações indisponíveis.");

        if (loaded.Value.CloudBackup.GistId is not { Length: > 0 } gistId)
            return OperationResults.Ok<IReadOnlyList<GistFileInfo>>([]);

        var fetched = await gists.GetAsync(token.Value, gistId, cancellationToken).ConfigureAwait(false);
        if (!fetched.IsSuccess)
            return OperationResults.Fail<IReadOnlyList<GistFileInfo>>(fetched.ErrorCode, fetched.Message ?? "falha ao consultar o Gist.");

        var remoteFiles = fetched.Value?.Files ?? new Dictionary<string, GistFileDto>(StringComparer.Ordinal);
        IReadOnlyList<GistFileInfo> listed = remoteFiles
            .Select(entry => new GistFileInfo(entry.Key, entry.Value.Size))
            .OrderBy(info => info.Name, StringComparer.Ordinal)
            .ToList();
        return OperationResults.Ok(listed);
    }

    public async Task<OperationResult<string>> LocalPushAsync(string path, CancellationToken cancellationToken)
    {
        if (!TryFullPath(path, out var fullPath))
            return OperationResults.Fail<string>(OperationErrorCode.InvalidArgument, "caminho de backup inválido.");

        var payload = await BuildPayloadAsync(cancellationToken).ConfigureAwait(false);
        if (!payload.IsSuccess || payload.Value is null)
            return OperationResults.Fail<string>(payload.ErrorCode, payload.Message ?? "não foi possível montar o backup.");

        try
        {
            await LocalBackupManager.WriteAtomicAsync(fullPath, new LocalBackupDocument(CloudBackupPayload.SchemaVersion, payload.Value), cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return OperationResults.Fail<string>(OperationErrorCode.Unknown, $"não foi possível gravar o backup: {ex.Message}");
        }

        return OperationResults.Ok(fullPath, $"backup local gravado em {fullPath}.");
    }

    public async Task<OperationResult<RestoreOutcome>> LocalPullAsync(string path, CancellationToken cancellationToken)
    {
        if (!TryFullPath(path, out var fullPath) || !File.Exists(fullPath))
            return OperationResults.Fail<RestoreOutcome>(OperationErrorCode.InvalidArgument, "arquivo de backup local não encontrado.");

        if (new FileInfo(fullPath).Length > MaxLocalBackupBytes)
            return OperationResults.Fail<RestoreOutcome>(OperationErrorCode.InvalidArgument, "arquivo de backup maior que o limite.");

        LocalBackupDocument? document;
        try
        {
            var bytes = await File.ReadAllBytesAsync(fullPath, cancellationToken).ConfigureAwait(false);
            document = JsonSerializer.Deserialize(bytes, CloudBackupJsonContext.Default.LocalBackupDocument);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return OperationResults.Fail<RestoreOutcome>(OperationErrorCode.CatalogError, "arquivo de backup inválido.");
        }

        if (document is null || document.Files is null)
            return OperationResults.Fail<RestoreOutcome>(OperationErrorCode.CatalogError, "arquivo de backup inválido.");

        return await RestoreAsync(document.Files, cancellationToken).ConfigureAwait(false);
    }

    public Task<OperationResult<IReadOnlyList<SnapshotInfo>>> LocalListAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(OperationResults.Ok<IReadOnlyList<SnapshotInfo>>(snapshots.List()));
    }

    private async Task<OperationResult> SaveTokenAsync(string token, CancellationToken cancellationToken)
    {
        var account = await gists.GetLoginAsync(token, cancellationToken).ConfigureAwait(false);
        if (!account.IsSuccess || account.Value is null)
            return OperationResult.Fail(account.ErrorCode, account.Message ?? "o GitHub recusou o token.");

        var stored = await secrets.SetSecretAsync(TokenSecretName, token, cancellationToken).ConfigureAwait(false);
        if (!stored.IsSuccess)
            return stored;

        return OperationResult.Ok($"login concluído na conta '{account.Value}'.");
    }

    private async Task<OperationResult<string>> RequireTokenAsync(CancellationToken cancellationToken)
    {
        var token = await secrets.GetSecretAsync(TokenSecretName, cancellationToken).ConfigureAwait(false);
        if (!token.IsSuccess)
            return OperationResults.Fail<string>(token.ErrorCode, token.Message ?? "segredos indisponíveis.");

        return string.IsNullOrEmpty(token.Value)
            ? OperationResults.Fail<string>(OperationErrorCode.InvalidArgument, "nenhum login no GitHub: execute 'backup gist login'.")
            : OperationResults.Ok(token.Value);
    }

    private async Task<OperationResult<AppSettings>> LoadSettingsAsync(CancellationToken cancellationToken)
    {
        var loaded = await settings.LoadAsync(cancellationToken).ConfigureAwait(false);
        return loaded.IsSuccess && loaded.Value is not null
            ? OperationResults.Ok(loaded.Value)
            : OperationResults.Fail<AppSettings>(loaded.ErrorCode, loaded.Message ?? "configurações indisponíveis.");
    }

    /// <summary>Monta o mapa de arquivos do backup atual. Preferências saem sem o identificador do Gist.</summary>
    private async Task<OperationResult<Dictionary<string, string>>> BuildPayloadAsync(CancellationToken cancellationToken)
    {
        var loaded = await LoadSettingsAsync(cancellationToken).ConfigureAwait(false);
        if (!loaded.IsSuccess || loaded.Value is null)
            return OperationResults.Fail<Dictionary<string, string>>(loaded.ErrorCode, loaded.Message ?? "configurações indisponíveis.");

        var portable = loaded.Value with { CloudBackup = new CloudBackupSettings() };
        var files = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [CloudBackupPayload.SettingsFile] = JsonSerializer.Serialize(portable, CloudBackupJsonContext.Default.AppSettings),
        };

        var bundle = await packages.SnapshotPackagesAsync(cancellationToken).ConfigureAwait(false);
        if (!bundle.IsSuccess || bundle.Value is null)
            return OperationResults.Fail<Dictionary<string, string>>(bundle.ErrorCode, bundle.Message ?? "inventário de pacotes indisponível.");

        using (var buffer = new MemoryStream())
        {
            PackageBundleCodec.Write(buffer, bundle.Value, BundleFormat.UniGetUI);
            files[CloudBackupPayload.PackagesFile] = Encoding.UTF8.GetString(buffer.ToArray());
        }

        foreach (var (name, content) in ReadProfiles())
            files[CloudBackupPayload.ProfilePrefix + name + CloudBackupPayload.ProfileSuffix] = content;

        var manifest = new BackupManifest(
            CloudBackupPayload.SchemaVersion,
            Now(),
            appVersion,
            files.ToDictionary(entry => entry.Key, entry => CloudBackupPayload.Sha256Hex(entry.Value), StringComparer.Ordinal));
        files[CloudBackupPayload.ManifestFile] = JsonSerializer.Serialize(manifest, CloudBackupJsonContext.Default.BackupManifest);
        return OperationResults.Ok(files);
    }

    private IEnumerable<(string Name, string Content)> ReadProfiles()
    {
        if (!Directory.Exists(locations.ProfilesDirectory))
            yield break;

        foreach (var path in Directory.EnumerateFiles(locations.ProfilesDirectory, "*.json"))
        {
            var name = Path.GetFileNameWithoutExtension(path);
            if (!CloudBackupPayload.IsValidProfileName(name) || new FileInfo(path).Length > MaxProfileBytes)
                continue;

            yield return (name, File.ReadAllText(path, Encoding.UTF8));
        }
    }

    /// <summary>
    /// Restaura um backup verificado. Ordem: verificar tudo → snapshot do estado atual → aplicar. Se a aplicação falhar,
    /// reaplica o snapshot, de modo que a máquina volta ao estado anterior.
    /// </summary>
    private async Task<OperationResult<RestoreOutcome>> RestoreAsync(IReadOnlyDictionary<string, string> files, CancellationToken cancellationToken)
    {
        var verified = CloudBackupPayload.Verify(files);
        if (!verified.IsSuccess)
            return OperationResults.Fail<RestoreOutcome>(verified.ErrorCode, verified.Message ?? "backup inválido.");

        if (CloudBackupPayload.ParseSettings(files[CloudBackupPayload.SettingsFile]) is null)
            return OperationResults.Fail<RestoreOutcome>(OperationErrorCode.CatalogError, "settings.json do backup é inválido.");

        var current = await BuildPayloadAsync(cancellationToken).ConfigureAwait(false);
        if (!current.IsSuccess || current.Value is null)
            return OperationResults.Fail<RestoreOutcome>(current.ErrorCode,
                $"snapshot de segurança indisponível; nada foi alterado. {current.Message}");

        var currentSettings = await LoadSettingsAsync(cancellationToken).ConfigureAwait(false);
        var gistId = currentSettings.Value?.CloudBackup.GistId;

        string snapshotPath;
        try
        {
            snapshotPath = await snapshots.CreateSnapshotAsync(new LocalBackupDocument(CloudBackupPayload.SchemaVersion, current.Value), Now(), cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return OperationResults.Fail<RestoreOutcome>(OperationErrorCode.Unknown,
                $"não foi possível gravar o snapshot de segurança; nada foi alterado: {ex.Message}");
        }

        var applied = await ApplyAsync(files, gistId, cancellationToken).ConfigureAwait(false);
        if (!applied.IsSuccess)
        {
            var rollback = await ApplyAsync(current.Value, gistId, cancellationToken).ConfigureAwait(false);
            var tail = rollback.IsSuccess
                ? "o estado anterior foi reaplicado a partir do snapshot."
                : $"o rollback falhou; o snapshot está em {snapshotPath}.";
            return OperationResults.Fail<RestoreOutcome>(applied.ErrorCode, $"{applied.Message} {tail}");
        }

        var profileCount = files.Keys.Count(name => CloudBackupPayload.TryGetProfileName(name, out _));
        return OperationResults.Ok(new RestoreOutcome(
            Path.Combine(locations.RestoreDirectory, CloudBackupPayload.PackagesFile), profileCount, snapshotPath));
    }

    /// <summary>Grava preferências (sem sobrescrever o Gist local), perfis e o pacote de programas.</summary>
    private async Task<OperationResult> ApplyAsync(IReadOnlyDictionary<string, string> files, string? gistId, CancellationToken cancellationToken)
    {
        var parsed = CloudBackupPayload.ParseSettings(files[CloudBackupPayload.SettingsFile]);
        if (parsed is null)
            return OperationResult.Fail(OperationErrorCode.CatalogError, "settings.json inválido.");

        var saved = await settings.SaveAsync(parsed with { CloudBackup = new CloudBackupSettings { GistId = gistId } }, cancellationToken)
            .ConfigureAwait(false);
        if (!saved.IsSuccess)
            return saved;

        try
        {
            foreach (var (name, content) in files)
            {
                if (!CloudBackupPayload.TryGetProfileName(name, out var profileName))
                    continue;

                await LocalBackupManager.WriteTextAtomicAsync(
                    Path.Combine(locations.ProfilesDirectory, profileName + CloudBackupPayload.ProfileSuffix), content, cancellationToken)
                    .ConfigureAwait(false);
            }

            await LocalBackupManager.WriteTextAtomicAsync(
                Path.Combine(locations.RestoreDirectory, CloudBackupPayload.PackagesFile),
                files[CloudBackupPayload.PackagesFile], cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return OperationResult.Fail(OperationErrorCode.Unknown, $"falha ao gravar arquivos restaurados: {ex.Message}");
        }

        return OperationResult.Ok();
    }

    private static Dictionary<string, GistContentDto?> ToGistFiles(IReadOnlyDictionary<string, string> files, IEnumerable<string> stale)
    {
        var result = new Dictionary<string, GistContentDto?>(StringComparer.Ordinal);
        foreach (var (name, content) in files)
            result[name] = new GistContentDto(content);

        // Valor nulo no PATCH remove o arquivo do Gist.
        foreach (var name in stale)
            result[name] = null;

        return result;
    }

    private static bool TryFullPath(string path, out string fullPath)
    {
        fullPath = string.Empty;
        if (string.IsNullOrWhiteSpace(path))
            return false;

        try
        {
            fullPath = Path.GetFullPath(path);
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

}
