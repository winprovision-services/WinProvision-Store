using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using WinProvision.Core.Models;
using WinProvision.Core.Services;

namespace WinProvision.Core.Services.Backup;

/// <summary>
/// Backup em nuvem de TODAS as guias de pacotes (ver <see cref="ProfileBackupSet"/>),
/// num arquivo privado do serviço remoto do próprio usuário — usando
/// token de acesso informado diretamente (sem precisar registrar uma integração adicional
/// para o Device Flow).
///
/// Login é sempre OPCIONAL: sem token conectado, o app funciona normalmente e só o
/// <see cref="LocalBackupService"/> (sempre ativo, ver essa classe) mantém o backup.
/// Conectar aqui soma a cópia em nuvem por cima, sem substituir a local.
///
/// O arquivo remoto é localizado por DESCRIÇÃO fixa (<see cref="GistDescription"/>) entre os
/// arquivos da própria conta, não só pelo identificador salvo localmente — assim, se o usuário
/// desinstalar o app, formatar a máquina ou trocar de PC e logar de novo com o mesmo
/// token/conta, o backup existente é reencontrado e reaproveitado automaticamente em
/// vez de duplicado.
/// </summary>
[SupportedOSPlatform("windows")]
public partial class GitHubBackupService : ICloudBackupProvider
{
    private enum TokenRefreshResult { Refreshed, TemporarilyUnavailable, Rejected }

    public void Dispose() { _http.Dispose(); _rawHttp.Dispose(); }

    private const string ApiBase = NetworkEndpoints.GitHubApiBaseUrl;
    private const string BackupFileName = "profile.json";
    private const string LegacyBackupFileName = "winprovision-profile.json";
    private const string GistDescription = "WinProvision Store — backup automático de perfil (não editar manualmente)";
    private const string LegacyBootstrapGistDescription = "WinProvision Store — bootstrap de instalação e perfil";
    private const string LegacyBootstrapScriptFileName = "WinProvision-Bootstrap.ps1";
    private const int MaxTransientRetries = 2;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(1);

    // Mesmas opções usadas em todo o resto do app (ProfileService/ProvisioningService) — um
    // arquivo salvo por um lado sempre bate com o que o outro espera ao ler de volta.
    // (Anteriormente este serviço tinha sua própria referência a ManifestJsonOptions —
    //  agora usa a WinProvisionJsonOptions centralizada.)
    private static readonly JsonSerializerOptions ManifestJsonOptions = WinProvisionJsonOptions.Profile;

    private readonly HttpClient _http;
    private readonly HttpClient _rawHttp;
    private readonly string _accountInfoPath;
    private readonly string _tokenPath;
    private readonly SemaphoreSlim _syncLock = new(1, 1);
    private readonly SemaphoreSlim _tokenRefreshLock = new(1, 1);

    private BackupAccountInfo _account = new();
    private bool _connecting;

    public GitHubBackupService() : this(DefaultBackupDir())
    {
    }

    internal GitHubBackupService(string backupDir, HttpClient? authenticatedHttp = null, HttpClient? rawHttp = null)
    {
        _accountInfoPath = Path.Combine(backupDir, "github-account.json");
        _tokenPath = Path.Combine(backupDir, "github-token.dat");

        _http = authenticatedHttp ?? new HttpClient(new RequestRateLimitHandler(new HttpClientHandler { AllowAutoRedirect = false })) { Timeout = TimeSpan.FromSeconds(60) };
        _rawHttp = rawHttp ?? new HttpClient(new RequestRateLimitHandler(new HttpClientHandler { AllowAutoRedirect = false })) { Timeout = TimeSpan.FromSeconds(60) };
        _rawHttp.DefaultRequestHeaders.Authorization = null;
        _http.MaxResponseContentBufferSize = 16L * 1024 * 1024;
        _rawHttp.MaxResponseContentBufferSize = 16L * 1024 * 1024;
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("WinProvision-Store", "1.0"));
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        _http.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");

        LoadPersistedState();
    }

    private static string DefaultBackupDir() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WinProvision", "Backup");

    public bool IsConnected => !string.IsNullOrEmpty(_account.Login) && _http.DefaultRequestHeaders.Authorization is not null;

    public string? ConnectedLogin => _account.Login;

    public string? ConnectedAvatarUrl => _account.AvatarUrl
        ?? (!string.IsNullOrEmpty(_account.Login) ? NetworkEndpoints.GitHubAvatarUrl(_account.Login) : null);

    public string? ConnectedGistId => _account.GistId;

    public DateTime? LastSyncUtc => _account.LastSyncUtc;

    /// <summary>
    /// URL estática e reentrante do arquivo de backup automático
    /// (<see cref="ProfileBackupSet"/>), sempre apontando para a versão mais recente.
    /// Usada pela interface e pelo comando de manutenção automática.
    /// </summary>
    public string? BackupRawUrl =>
        IsConnected && !string.IsNullOrEmpty(_account.GistId) && !string.IsNullOrEmpty(_account.Login)
            ? $"{NetworkEndpoints.GitHubRawBaseUrl}/{_account.Login}/{_account.GistId}/raw/profile.json"
            : null;

    [SupportedOSPlatform("windows")]
    private static void SaveGistIdToRegistry(string? gistId)
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\WinProvision");
            if (string.IsNullOrEmpty(gistId))
            {
                key?.DeleteValue("GistId", throwOnMissingValue: false);
            }
            else
            {
                key?.SetValue("GistId", gistId, Microsoft.Win32.RegistryValueKind.String);
            }
        }
        catch (Exception recoveryException)
        {
            WinProvision.Core.Services.CoreLog.Warning(recoveryException, "GitHubBackupService.SaveGistIdToRegistry");

            // Melhor esforço — permissão restrita ou ambiente sem registro
        }
    }

    [SupportedOSPlatform("windows")]
    private static string? LoadGistIdFromRegistry()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\WinProvision");
            return key?.GetValue("GistId") as string;
        }
        catch (Exception recoveryException)
        {
            WinProvision.Core.Services.CoreLog.Warning(recoveryException, "GitHubBackupService.LoadGistIdFromRegistry");

            return null;
        }
    }

    /// <summary>Carrega token (se existir e for descriptografável) e metadados salvos, sem chamar a rede.</summary>
    [SupportedOSPlatform("windows")]
    private void LoadPersistedState()
    {
        if (File.Exists(_accountInfoPath))
        {
            try
            {
                string json = File.ReadAllText(_accountInfoPath);
                _account = WinProvision.Core.Services.AotJson.Deserialize<BackupAccountInfo>(json, WinProvisionJsonOptions.Compact) ?? new BackupAccountInfo();
            }
            catch (JsonException)
            {
                _account = new BackupAccountInfo();
            }
        }

        if (OperatingSystem.IsWindows() && string.IsNullOrEmpty(_account.GistId))
        {
            _account.GistId = LoadGistIdFromRegistry();
        }

        string? savedCredentials = SecureTokenStore.TryLoad(_tokenPath);
        if (!string.IsNullOrEmpty(savedCredentials) && !string.IsNullOrEmpty(_account.Login))
        {
            (string? token, string? refreshToken) = ReadCredentials(savedCredentials);
            _refreshToken = refreshToken;
            if (!string.IsNullOrEmpty(token))
                _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            else
                _account.Login = null;
        }
        else
        {
            // Token ilegível (ex.: outro usuário do Windows) ou login ausente — trata como desconectado.
            _account.Login = null;
        }
    }

    /// <summary>
    /// Valida o token colado pelo usuário, descobre o login e tenta localizar um backup
    /// arquivo remoto pré-existente na conta (ver descrição de <see cref="GitHubBackupService"/>).
    /// Não faz upload nenhum aqui — só conecta. O primeiro <see cref="UploadProfileAsync"/>
    /// cria o arquivo remoto se ainda não existir um.
    /// </summary>
    [SupportedOSPlatform("windows")]
    private string? _refreshToken;

    public async Task<CloudConnectResult> ConnectAsync(string token, CancellationToken ct = default, string? refreshToken = null)
    {
        await _syncLock.WaitAsync(ct);
        try
        {
        token = token?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(token))
            return CloudConnectResult.Fail("Cole um Personal Access Token antes de conectar.");

        using var request = new HttpRequestMessage(HttpMethod.Get, $"{ApiBase}/user");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, ct);
        }
        catch (HttpRequestException ex)
        {
            return CloudConnectResult.Fail($"Não foi possível contatar o GitHub: {ex.Message}");
        }
        catch (TaskCanceledException)
        {
            return CloudConnectResult.Fail("Tempo esgotado ao contatar o GitHub. Verifique sua conexão.");
        }

        using (response)
        {
        if (response.StatusCode == HttpStatusCode.Unauthorized)
            return CloudConnectResult.Fail("Token inválido ou expirado.");

        if (!response.IsSuccessStatusCode)
            return CloudConnectResult.Fail($"GitHub retornou erro ao validar o token ({(int)response.StatusCode}).");

        var user = await response.Content.ReadFromJsonAsync(WinProvision.Core.Services.AotJson.TypeInfo<GitHubUserResponse>(new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)), cancellationToken: ct);
        if (user?.Login is null)
            return CloudConnectResult.Fail("Não foi possível identificar o usuário do token.");

        // Tokens clássicos expõem os escopos concedidos neste header; tokens finos
        // (fine-grained) não expõem, então só bloqueamos quando o header EXISTE e
        // O recurso remoto está claramente ausente — não produzimos falso-negativo para permissões restritas.
        if (response.Headers.TryGetValues("X-OAuth-Scopes", out var scopeValues))
        {
            string scopes = string.Join(",", scopeValues);
            if (!string.IsNullOrWhiteSpace(scopes) && !scopes.Contains("gist", StringComparison.OrdinalIgnoreCase))
                return CloudConnectResult.Fail("Esse token não tem a permissão \"gist\". Gere um novo token com esse escopo marcado.");
        }

        bool accountChanged = !string.Equals(_account.Login, user.Login, StringComparison.OrdinalIgnoreCase);
        string? previousGistId = accountChanged ? null : _account.GistId ?? LoadGistIdFromRegistry();
        AuthenticationHeaderValue? previousAuthorization = _http.DefaultRequestHeaders.Authorization;
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        (string? Id, string? Error) gistLookup;
        try
        {
            _connecting = true;
            gistLookup = await ResolveOwnedGistIdAsync(previousGistId, ct);
        }
        finally
        {
            _connecting = false;
            _http.DefaultRequestHeaders.Authorization = previousAuthorization;
        }
        if (gistLookup.Error is not null)
            return CloudConnectResult.Fail(gistLookup.Error);

        try
        {
            SecureTokenStore.Save(_tokenPath, WriteCredentials(token, refreshToken));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            return CloudConnectResult.Fail($"Não foi possível salvar o token com segurança: {ex.Message}");
        }

        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        _refreshToken = refreshToken;
        _account.Login = user.Login;
        _account.AvatarUrl = user.AvatarUrl;
        if (accountChanged)
        {
            _account.GistId = null;
        }
        if (accountChanged)
            SaveGistIdToRegistry(null);
        _account.GistId = gistLookup.Id;
        PersistAccountInfo();

        return CloudConnectResult.Ok(user.Login);
        }
        }
        finally
        {
            _syncLock.Release();
        }
    }

    /// <summary>Desconecta localmente (apaga token e metadados desta máquina). O arquivo remoto não é apagado.</summary>
    public void Disconnect()
    {
        SecureTokenStore.Delete(_tokenPath);
        if (File.Exists(_accountInfoPath))
        {
            try { File.Delete(_accountInfoPath); } catch (IOException) { /* melhor esforço */ }
        }

        SaveGistIdToRegistry(null);
        _account = new BackupAccountInfo();
        _refreshToken = null;
        _http.DefaultRequestHeaders.Authorization = null;
    }

    /// <summary>Cria ou substitui o backup privado com todas as guias atuais.</summary>
    public async Task<CloudBackupUploadResult> UploadProfileAsync(ProfileBackupSet backupSet, CancellationToken ct = default)
    {
        if (!IsConnected)
            return CloudBackupUploadResult.Fail("Conecte o GitHub antes de sincronizar o backup.");

        await _syncLock.WaitAsync(ct);
        try
        {
            string json = WinProvision.Core.Services.AotJson.Serialize(backupSet, ManifestJsonOptions);
            var backupFiles = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [BackupFileName] = json,
                [BuildDeviceBackupFileName()] = json
            };

            // Confirma o marcador WinProvision antes de modificar o arquivo remoto salvo.
            var lookup = await ResolveOwnedGistIdAsync(_account.GistId ?? LoadGistIdFromRegistry(), ct);
            if (lookup.Error is not null)
                return CloudBackupUploadResult.Fail(lookup.Error);
            _account.GistId = lookup.Id;

            // Localiza todos os backups reconhecidos antes de alterar qualquer Gist.
            var duplicates = await FindMatchingBackupGistsAsync(backupFiles.Keys, ct);
            if (duplicates.Error is not null)
                return CloudBackupUploadResult.Fail(duplicates.Error);

            var upsert = await UpsertGistAsync(
                backupFiles, GistDescription, _account.GistId,
                onIdChanged: id =>
                {
                    _account.GistId = id;
                    SaveGistIdToRegistry(id);
                },
                onRecreateNeeded: () =>
                {
                    _account.GistId = null;
                    SaveGistIdToRegistry(null);
                },
                ct);

            if (!upsert.Success)
                return CloudBackupUploadResult.Fail(upsert.Error ?? "O GitHub não confirmou o salvamento do backup.");

            foreach (var duplicate in duplicates.Gists.Where(g => !string.Equals(g.Id, _account.GistId, StringComparison.OrdinalIgnoreCase)))
            {
                using var verify = await SendWithTransientRetryAsync(() => new HttpRequestMessage(HttpMethod.Get,
                    $"{ApiBase}/gists/{Uri.EscapeDataString(duplicate.Id)}"), ct);
                if (!verify.IsSuccessStatusCode)
                    return CloudBackupUploadResult.Fail("Backup principal salvo; não foi possível verificar outro Gist de backup.");
                var current = await verify.Content.ReadFromJsonAsync(AotJson.TypeInfo<GitHubGistResponse>(
                    new JsonSerializerOptions(JsonSerializerDefaults.Web)), cancellationToken: ct);
                if (!IsWinProvisionGist(current) || !string.Equals(current?.Id, duplicate.Id, StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(current?.Owner?.Login, _account.Login, StringComparison.OrdinalIgnoreCase))
                    return CloudBackupUploadResult.Fail("Backup principal salvo; outro Gist mudou durante a operação.");
                var matchingFiles = backupFiles.Where(file => duplicate.Files.Contains(file.Key) && current!.Files?.ContainsKey(file.Key) == true)
                    .ToDictionary(file => file.Key, file => file.Value, StringComparer.Ordinal);
                if (matchingFiles.Count == 0) continue;
                var payload = new Dictionary<string, object?> { ["files"] = matchingFiles.ToDictionary(
                    file => file.Key, file => (object)new Dictionary<string, object?> { ["content"] = file.Value }, StringComparer.Ordinal) };
                using var response = await SendWithTransientRetryAsync(() => new HttpRequestMessage(HttpMethod.Patch,
                    $"{ApiBase}/gists/{Uri.EscapeDataString(duplicate.Id)}")
                { Content = new StringContent(AotJson.Serialize(payload), System.Text.Encoding.UTF8, "application/json") }, ct);
                if (!response.IsSuccessStatusCode)
                    return CloudBackupUploadResult.Fail("Backup principal salvo, mas outro Gist de backup não foi atualizado: "
                        + await FormatGitHubErrorAsync(response, "atualizar o Gist", ct));
            }

            _account.LastSyncUtc = DateTime.UtcNow;
            PersistAccountInfo();
            CoreLog.Information("CloudBackup.Upload", $"guias={backupSet.Tabs.Count}");
            return CloudBackupUploadResult.Ok();
        }
        catch (HttpRequestException ex)
        {
            CoreLog.Warning(ex, "CloudBackup.Upload");
            return CloudBackupUploadResult.Fail($"Falha de rede ao sincronizar o backup: {ex.Message}");
        }
        catch (TaskCanceledException ex)
        {
            CoreLog.Warning(ex, "CloudBackup.Upload");
            return CloudBackupUploadResult.Fail(ct.IsCancellationRequested ? "A sincronização foi cancelada." : $"Tempo esgotado ao sincronizar com o GitHub: {ex.Message}");
        }
        catch (JsonException ex)
        {
            return CloudBackupUploadResult.Fail($"O GitHub retornou uma resposta inválida: {ex.Message}");
        }
        catch (IOException ex)
        {
            return CloudBackupUploadResult.Fail($"Não foi possível salvar o estado do backup: {ex.Message}");
        }
        finally
        {
            _syncLock.Release();
        }
    }

    private static async Task<string> FormatGitHubErrorAsync(HttpResponseMessage response, string action, CancellationToken ct)
    {
        if (response.StatusCode == HttpStatusCode.Unauthorized)
            return "A sessão do GitHub expirou ou foi revogada. Conecte sua conta novamente para sincronizar.";
        string body = await response.Content.ReadAsStringAsync(ct);
        string? message = null;
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.TryGetProperty("message", out var messageElement))
                message = messageElement.GetString();
        }
        catch (JsonException)
        {
            // Usa o status HTTP abaixo quando o corpo não for JSON.
        }

        string detail = string.IsNullOrWhiteSpace(message) ? response.ReasonPhrase ?? "sem detalhes" : message;
        string hint = response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => " Conecte sua conta GitHub novamente.",
            HttpStatusCode.Forbidden => " Verifique se o token tem o escopo gist e se o limite da API não foi atingido.",
            _ => string.Empty
        };
        return $"Não foi possível {action} (HTTP {(int)response.StatusCode}): {detail}.{hint}";
    }

    public async Task<CloudBackupDownloadResult> DownloadProfileAsync(CancellationToken ct = default)
    {
        if (!IsConnected)
            return CloudBackupDownloadResult.Fail("Conecte o GitHub antes de baixar o backup.");

        await _syncLock.WaitAsync(ct);
        try
        {
            // Perfil pode ter sido criado por outra instalação do app (outra máquina) que
            // nunca sincronizou por aqui — sempre reconfirma o identificador remoto em vez de confiar só
            // no cache local, que pode estar vazio ou desatualizado.
            var lookup = await ResolveOwnedGistIdAsync(_account.GistId ?? LoadGistIdFromRegistry(), ct);
            if (lookup.Error is not null)
                return CloudBackupDownloadResult.Fail(lookup.Error);
            _account.GistId = lookup.Id;
            if (string.IsNullOrEmpty(_account.GistId))
                return CloudBackupDownloadResult.NotFound();

            using var response = await SendWithTransientRetryAsync(
                () => new HttpRequestMessage(HttpMethod.Get, $"{ApiBase}/gists/{Uri.EscapeDataString(_account.GistId)}"), ct);
            if (!response.IsSuccessStatusCode)
                return CloudBackupDownloadResult.Fail(await FormatGitHubErrorAsync(response, "baixar o backup", ct));

            var gist = await response.Content.ReadFromJsonAsync(WinProvision.Core.Services.AotJson.TypeInfo<GitHubGistResponse>(new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)), cancellationToken: ct);
            if (!IsWinProvisionGist(gist))
                return CloudBackupDownloadResult.Fail("O Gist encontrado não corresponde ao backup do WinProvision Store.");
            var backupFile = gist?.Files?.GetValueOrDefault(BackupFileName)
                ?? gist?.Files?.GetValueOrDefault(LegacyBackupFileName);
            string? content = backupFile?.Content;
            if ((backupFile?.Truncated == true || string.IsNullOrEmpty(content))
                && !string.IsNullOrWhiteSpace(backupFile?.RawUrl))
            {
                using var rawResponse = await SendWithTransientRetryAsync(
                    () => new HttpRequestMessage(HttpMethod.Get, backupFile.RawUrl), ct);
                if (!rawResponse.IsSuccessStatusCode)
                    return CloudBackupDownloadResult.Fail(await FormatGitHubErrorAsync(rawResponse, "baixar o arquivo completo do backup", ct));
                content = await rawResponse.Content.ReadAsStringAsync(ct);
            }
            if (string.IsNullOrEmpty(content))
                return CloudBackupDownloadResult.NotFound();

            PersistAccountInfo();
            var backup = WinProvision.Core.Services.AotJson.Deserialize<ProfileBackupSet>(content, ManifestJsonOptions);
            return backup is null
                ? CloudBackupDownloadResult.Fail("O arquivo do backup está vazio ou em formato inválido.")
                : CloudBackupDownloadResult.Ok(backup);
        }
        catch (HttpRequestException ex)
        {
            return CloudBackupDownloadResult.Fail($"Falha de rede ao baixar o backup: {ex.Message}");
        }
        catch (TaskCanceledException ex)
        {
            return CloudBackupDownloadResult.Fail(ct.IsCancellationRequested ? "O download foi cancelado." : $"Tempo esgotado ao baixar o backup: {ex.Message}");
        }
        catch (JsonException ex)
        {
            return CloudBackupDownloadResult.Fail($"O arquivo do backup contém JSON inválido: {ex.Message}");
        }
        finally
        {
            _syncLock.Release();
        }
    }

    // Helper genérico para localizar e atualizar o arquivo remoto de backup do perfil.

    /// <summary>Varre os arquivos remotos da conta procurando exclusivamente a descrição própria do WinProvision.</summary>
    private async Task<(string? Id, string? Error)> TryFindGistIdAsync(string description, string fileName, CancellationToken ct)
    {
        try
        {
            for (int page = 1; page <= 10; page++)
            {
                using var response = await SendWithTransientRetryAsync(
                    () => new HttpRequestMessage(HttpMethod.Get, $"{ApiBase}/gists?per_page=100&page={page}"), ct);
                if (!response.IsSuccessStatusCode)
                    return (null, await FormatGitHubErrorAsync(response, "localizar o Gist de backup", ct));

                var gists = await response.Content.ReadFromJsonAsync(WinProvision.Core.Services.AotJson.TypeInfo<List<GitHubGistResponse>>(new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)), cancellationToken: ct);
                if (gists is null || gists.Count == 0)
                    return (null, null);

                var match = gists.FirstOrDefault(g =>
                    string.Equals(g.Description, description, StringComparison.Ordinal)
                    && g.Files?.ContainsKey(fileName) == true);

                if (match?.Id is not null)
                    return (match.Id, null);

                if (gists.Count < 100)
                    return (null, null);
            }

            return (null, null);
        }
        catch (HttpRequestException ex)
        {
            return (null, $"Falha de rede ao localizar o Gist de backup: {ex.Message}");
        }
        catch (JsonException ex)
        {
            return (null, $"O GitHub retornou uma lista de Gists inválida: {ex.Message}");
        }
    }

    private async Task<(List<(string Id, HashSet<string> Files)> Gists, string? Error)> FindMatchingBackupGistsAsync(
        IEnumerable<string> fileNames, CancellationToken ct)
    {
        var wanted = new HashSet<string>(fileNames, StringComparer.Ordinal);
        var result = new List<(string, HashSet<string>)>();
        for (int page = 1; page <= 10; page++)
        {
            using var response = await SendWithTransientRetryAsync(() => new HttpRequestMessage(HttpMethod.Get,
                $"{ApiBase}/gists?per_page=100&page={page}"), ct);
            if (!response.IsSuccessStatusCode)
                return (result, await FormatGitHubErrorAsync(response, "listar os backups", ct));
            var gists = await response.Content.ReadFromJsonAsync(AotJson.TypeInfo<List<GitHubGistResponse>>(
                new JsonSerializerOptions(JsonSerializerDefaults.Web)), cancellationToken: ct);
            if (gists is null) return (result, "O GitHub retornou uma lista de Gists inválida.");
            foreach (var gist in gists.Where(IsWinProvisionGist))
            {
                if (string.IsNullOrWhiteSpace(gist.Id) || gist.Files is null
                    || !string.Equals(gist.Owner?.Login, _account.Login, StringComparison.OrdinalIgnoreCase)) continue;
                var names = gist.Files.Keys.Where(wanted.Contains).ToHashSet(StringComparer.Ordinal);
                if (names.Count > 0) result.Add((gist.Id, names));
            }
            if (gists.Count < 100) return (result, null);
        }
        return (result, "Há mais de 1.000 Gists; o backup foi interrompido para evitar uma lista incompleta.");
    }

    private async Task<(string? Id, string? Error)> ResolveOwnedGistIdAsync(string? candidateId, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(candidateId))
        {
            try
            {
                using var response = await SendWithTransientRetryAsync(
                    () => new HttpRequestMessage(HttpMethod.Get, $"{ApiBase}/gists/{Uri.EscapeDataString(candidateId)}"), ct);
                if (response.IsSuccessStatusCode)
                {
                    var gist = await response.Content.ReadFromJsonAsync(WinProvision.Core.Services.AotJson.TypeInfo<GitHubGistResponse>(new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)), cancellationToken: ct);
                    if (IsWinProvisionGist(gist))
                        return (gist!.Id, null);
                }
                else if (response.StatusCode != HttpStatusCode.NotFound)
                {
                    return (null, await FormatGitHubErrorAsync(response, "validar o Gist de backup", ct));
                }
            }
            catch (HttpRequestException ex)
            {
                return (null, $"Falha de rede ao validar o Gist de backup: {ex.Message}");
            }
            catch (JsonException ex)
            {
                return (null, $"O GitHub retornou dados inválidos ao validar o Gist: {ex.Message}");
            }
        }

        return await TryFindGistIdAsync(GistDescription, BackupFileName, ct);
    }

    private static bool IsWinProvisionGist(GitHubGistResponse? gist) =>
        gist is not null
        && string.Equals(gist.Description, GistDescription, StringComparison.Ordinal);

    private static string BuildDeviceBackupFileName()
    {
        string identity = $"{Environment.MachineName}\\{Environment.UserName}";
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(identity));
        string suffix = Convert.ToHexString(hash.AsSpan(0, 8)).ToLowerInvariant();
        return $"profile-device-{suffix}.json";
    }

    internal static Dictionary<string, object?> BuildGistPayload(IReadOnlyDictionary<string, string> files, string description)
        => new()
        {
            ["description"] = description,
            ["public"] = false,
            ["files"] = files.ToDictionary(file => file.Key,
                file => (object)new Dictionary<string, object?> { ["content"] = file.Value }, StringComparer.Ordinal)
        };

    private async Task<(string? Id, string? Error)> CreateGistAsync(
        IReadOnlyDictionary<string, string> files, string description, CancellationToken ct)
    {
        var payload = BuildGistPayload(files, description);

        using var response = await SendWithTransientRetryAsync(() => new HttpRequestMessage(HttpMethod.Post, $"{ApiBase}/gists")
        {
            Content = new StringContent(AotJson.Serialize(payload), System.Text.Encoding.UTF8, "application/json")
        }, ct);
        if (!response.IsSuccessStatusCode)
            return (null, await FormatGitHubErrorAsync(response, "criar o Gist de backup", ct));

        var created = await response.Content.ReadFromJsonAsync(WinProvision.Core.Services.AotJson.TypeInfo<GitHubGistResponse>(new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)), cancellationToken: ct);
        return created?.Id is { Length: > 0 } id
            ? (id, null)
            : (null, "O GitHub aceitou a criação, mas não retornou o identificador do Gist.");
    }

    /// <summary>
    /// Cria (se <paramref name="existingGistId"/> for nulo/vazio) ou atualiza o arquivo remoto com o
    /// conjunto de arquivos dado. Em caso de 404 na atualização (arquivo remoto apagado ou sem acesso desde a última
    /// vez), reencontra por descrição/nome de arquivo e tenta de novo antes de desistir.
    /// Único chamador hoje é <see cref="UploadProfileAsync"/>.
    /// </summary>
    private async Task<(bool Success, string? Error)> UpsertGistAsync(
        IReadOnlyDictionary<string, string> files, string description, string? existingGistId,
        Action<string?> onIdChanged, Action onRecreateNeeded, CancellationToken ct)
    {
        try
        {
            if (string.IsNullOrEmpty(existingGistId))
            {
                var created = await CreateGistAsync(files, description, ct);
                if (created.Error is not null || created.Id is null)
                    return (false, created.Error ?? "O Gist não foi criado.");

                onIdChanged(created.Id);
                return (true, null);
            }

            var payload = new System.Collections.Generic.Dictionary<string, object?> { ["files"] = files.ToDictionary(file => file.Key, file => (object)new System.Collections.Generic.Dictionary<string, object?> { ["content"] = file.Value  }, StringComparer.Ordinal)
 };
            using var response = await SendWithTransientRetryAsync(
                () => new HttpRequestMessage(HttpMethod.Patch, $"{ApiBase}/gists/{Uri.EscapeDataString(existingGistId)}")
                {
                    Content = new StringContent(AotJson.Serialize(payload), System.Text.Encoding.UTF8, "application/json")
                }, ct);
            if (response.StatusCode != HttpStatusCode.NotFound)
                return response.IsSuccessStatusCode
                    ? (true, null)
                    : (false, await FormatGitHubErrorAsync(response, "atualizar o backup", ct));

            // O arquivo remoto foi apagado ou perdeu acesso desde a última vez — reencontra por
            // descrição/nome de arquivo antes de desistir, em vez de falhar direto.
            onRecreateNeeded();
            var rechecked = await TryFindGistIdAsync(description, BackupFileName, ct);
            if (rechecked.Error is not null)
                return (false, rechecked.Error);
            onIdChanged(rechecked.Id);
            if (rechecked.Id is null)
            {
                var created = await CreateGistAsync(files, description, ct);
                if (created.Error is not null || created.Id is null)
                    return (false, created.Error ?? "O Gist não foi recriado.");
                onIdChanged(created.Id);
                return (true, null);
            }

            // Reenvia uma única vez ao arquivo remoto reencontrado; não recursa indefinidamente.
            var retryPayload = new System.Collections.Generic.Dictionary<string, object?> { ["files"] = files.ToDictionary(file => file.Key, file => (object)new System.Collections.Generic.Dictionary<string, object?> { ["content"] = file.Value  }, StringComparer.Ordinal)
 };
            using var retryResponse = await SendWithTransientRetryAsync(
                () => new HttpRequestMessage(HttpMethod.Patch, $"{ApiBase}/gists/{Uri.EscapeDataString(rechecked.Id)}")
                {
                    Content = new StringContent(AotJson.Serialize(retryPayload), System.Text.Encoding.UTF8, "application/json")
                }, ct);
            return retryResponse.IsSuccessStatusCode
                ? (true, null)
                : (false, await FormatGitHubErrorAsync(retryResponse, "atualizar o backup reencontrado", ct));
        }
        catch (HttpRequestException ex)
        {
            return (false, $"Falha de rede ao salvar o backup: {ex.Message}");
        }
        catch (JsonException ex)
        {
            return (false, $"Não foi possível preparar os dados do backup: {ex.Message}");
        }
    }

    private static bool IsAllowedGitHubDestination(Uri uri, string host) =>
        uri.IsAbsoluteUri && uri.Scheme == Uri.UriSchemeHttps && uri.Port == 443
        && string.IsNullOrEmpty(uri.UserInfo) && uri.Host.Equals(host, StringComparison.OrdinalIgnoreCase);
    internal async Task<HttpResponseMessage> SendWithTransientRetryAsync(
        Func<HttpRequestMessage> createRequest, CancellationToken ct)
    {
        bool refreshAttempted = false;
        for (int attempt = 0; ; attempt++)
        {
            using var request = createRequest();
            Uri uri = request.RequestUri ?? throw new InvalidOperationException("Destino GitHub ausente.");
            bool api = IsAllowedGitHubDestination(uri, "api.github.com");
            if (!api && (!IsAllowedGitHubDestination(uri, "gist.githubusercontent.com") || request.Method != HttpMethod.Get))
                throw new HttpRequestException("Destino do backup GitHub bloqueado por segurança.");
            if (!api) request.Headers.Authorization = null;
            AuthenticationHeaderValue? failedAuthorization = api ? _http.DefaultRequestHeaders.Authorization : null;
            try
            {
                var response = await (api ? _http : _rawHttp).SendAsync(request, ct);
                if (api && response.StatusCode == HttpStatusCode.Unauthorized && !_connecting)
                {
                    if (!refreshAttempted && !string.IsNullOrWhiteSpace(_refreshToken))
                    {
                        refreshAttempted = true;
                        TokenRefreshResult refreshResult = await TryRefreshAccessTokenAsync(failedAuthorization, ct);
                        if (refreshResult == TokenRefreshResult.Refreshed)
                        {
                            response.Dispose();
                            continue;
                        }
                        if (refreshResult == TokenRefreshResult.TemporarilyUnavailable)
                            return response;
                    }
                    _http.DefaultRequestHeaders.Authorization = null;
                    try { SecureTokenStore.Delete(_tokenPath); }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                    {
                        CoreLog.Warning(exception, "GitHubBackupService.InvalidateToken");
                    }
                }
                bool transient = response.StatusCode == (HttpStatusCode)429 || (int)response.StatusCode >= 500;
                if (!transient || attempt >= MaxTransientRetries)
                    return response;

                TimeSpan delay = response.Headers.RetryAfter?.Delta is { } retryAfter
                    ? TimeSpan.FromSeconds(Math.Clamp(retryAfter.TotalSeconds, 1, 30))
                    : RetryDelay * (attempt + 1);
                response.Dispose();
                await Task.Delay(delay, ct);
            }
            catch (HttpRequestException) when (attempt < MaxTransientRetries)
            {
                await Task.Delay(RetryDelay * (attempt + 1), ct);
            }
        }
    }

    private async Task<TokenRefreshResult> TryRefreshAccessTokenAsync(AuthenticationHeaderValue? failedAuthorization, CancellationToken ct)
    {
        await _tokenRefreshLock.WaitAsync(ct);
        try
        {
            // Outra solicitação pode ter renovado enquanto esta aguardava o semáforo.
            // A tentativa da chamada atual será repetida com o token já atualizado.
            if (_http.DefaultRequestHeaders.Authorization is null)
                return TokenRefreshResult.Rejected;
            if (_http.DefaultRequestHeaders.Authorization != failedAuthorization)
                return TokenRefreshResult.Refreshed;
            if (string.IsNullOrWhiteSpace(_refreshToken))
                return TokenRefreshResult.Rejected;

            using var request = new HttpRequestMessage(HttpMethod.Post, $"{NetworkEndpoints.GitHubWebBaseUrl}/login/oauth/access_token")
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["client_id"] = "Ov23lii0QqRFfDSt5UA8",
                    ["grant_type"] = "refresh_token",
                    ["refresh_token"] = _refreshToken
                })
            };
            request.Headers.UserAgent.ParseAdd("WinProvision-Store/1.0");
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            using HttpResponseMessage response = await _rawHttp.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                return (int)response.StatusCode >= 500 || response.StatusCode == (HttpStatusCode)429
                    ? TokenRefreshResult.TemporarilyUnavailable
                    : TokenRefreshResult.Rejected;

            using JsonDocument document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            JsonElement root = document.RootElement;
            string? accessToken = root.TryGetProperty("access_token", out JsonElement access) ? access.GetString() : null;
            string? rotatedRefreshToken = root.TryGetProperty("refresh_token", out JsonElement refresh) ? refresh.GetString() : null;
            if (string.IsNullOrWhiteSpace(accessToken))
                return TokenRefreshResult.Rejected;

            string nextRefreshToken = string.IsNullOrWhiteSpace(rotatedRefreshToken) ? _refreshToken : rotatedRefreshToken;
            // Persiste o par rotacionado antes de usar o novo access token; tokens de
            // renovação do serviço remoto são de uso único.
            SecureTokenStore.Save(_tokenPath, WriteCredentials(accessToken, nextRefreshToken));
            _refreshToken = nextRefreshToken;
            _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            return TokenRefreshResult.Refreshed;
        }
        catch (HttpRequestException exception)
        {
            CoreLog.Warning(exception, "GitHubBackupService.RefreshToken");
            return TokenRefreshResult.TemporarilyUnavailable;
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException or CryptographicException)
        {
            CoreLog.Warning(exception, "GitHubBackupService.RefreshToken");
            return TokenRefreshResult.Rejected;
        }
        finally
        {
            _tokenRefreshLock.Release();
        }
    }

    private static string WriteCredentials(string accessToken, string? refreshToken) =>
        $"WPS-OAUTH-2\n{accessToken}\n{refreshToken ?? string.Empty}";

    private static (string? AccessToken, string? RefreshToken) ReadCredentials(string value)
    {
        if (!value.StartsWith("WPS-OAUTH-2\n", StringComparison.Ordinal))
            return (value, null); // Token legado: renova somente depois de um novo login.

        string[] parts = value.Split('\n', 3);
        return parts.Length == 3
            ? (parts[1], string.IsNullOrWhiteSpace(parts[2]) ? null : parts[2])
            : (null, null);
    }

    [SupportedOSPlatform("windows")]
    private void PersistAccountInfo()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_accountInfoPath)!);
        // Usa as mesmas opções de JSON do resto do app e UTF-8 sem BOM — evita inconsistências
        // se mais tarde alguém adicionar enums ou campos com nomes case-sensitive neste model.
        string json = WinProvision.Core.Services.AotJson.Serialize(_account, WinProvisionJsonOptions.Compact);
        AtomicFile.WriteAllText(_accountInfoPath, json);

        if (OperatingSystem.IsWindows() && !string.IsNullOrEmpty(_account.GistId))
        {
            SaveGistIdToRegistry(_account.GistId);
        }
    }

    internal class GitHubUserResponse
    {
        [JsonPropertyName("login")]
        public string? Login { get; set; }

        [JsonPropertyName("avatar_url")]
        public string? AvatarUrl { get; set; }
    }

    internal class GitHubGistResponse
    {
        [JsonPropertyName("id")]
        public string? Id { get; set; }

        [JsonPropertyName("description")]
        public string? Description { get; set; }

        [JsonPropertyName("owner")]
        public GitHubUserResponse? Owner { get; set; }

        [JsonPropertyName("files")]
        public Dictionary<string, GitHubGistFile>? Files { get; set; }
    }

    internal class GitHubGistFile
    {
        [JsonPropertyName("content")]
        public string? Content { get; set; }

        [JsonPropertyName("raw_url")]
        public string? RawUrl { get; set; }

        [JsonPropertyName("truncated")]
        public bool Truncated { get; set; }
    }
}
