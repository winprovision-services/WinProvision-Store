using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using WinProvision.Contracts.Operations;

namespace WinProvision.Platform.CloudBackup;

/// <summary>
/// Cliente da API de Gists do GitHub. O token é enviado só ao host da API (<c>Authorization</c>) e nunca aparece em
/// mensagens de erro. Respostas são lidas com limite de tamanho (protege a RAM).
/// </summary>
public sealed class GitHubGistClient(HttpClient http, Uri apiBase)
{
    public const int MaxResponseBytes = 8 * 1024 * 1024;

    /// <summary>Gist pelo identificador. Gist inexistente resulta em <c>Ok(null)</c>, não em erro.</summary>
    public async Task<OperationResult<GistDto?>> GetAsync(string token, string gistId, CancellationToken cancellationToken)
    {
        var response = await SendAsync(HttpMethod.Get, new Uri(apiBase, $"gists/{Uri.EscapeDataString(gistId)}"), token, null, cancellationToken);
        if (!response.IsSuccess)
            return response.Status == OperationStatus.Failed && response.HttpStatus == HttpStatusCode.NotFound
                ? OperationResults.Ok<GistDto?>(null)
                : OperationResults.Fail<GistDto?>(response.ErrorCode, response.Message!);

        return Deserialize<GistDto>(response.Body, CloudBackupJsonContext.Default.GistDto);
    }

    public Task<OperationResult<GistDto?>> CreateAsync(string token, GistWriteRequest body, CancellationToken cancellationToken) =>
        WriteAsync(HttpMethod.Post, new Uri(apiBase, "gists"), token, body, cancellationToken);

    public Task<OperationResult<GistDto?>> UpdateAsync(string token, string gistId, GistWriteRequest body, CancellationToken cancellationToken) =>
        WriteAsync(HttpMethod.Patch, new Uri(apiBase, $"gists/{Uri.EscapeDataString(gistId)}"), token, body, cancellationToken);

    /// <summary>Login do usuário dono do token; usado para confirmar que o token funciona.</summary>
    public async Task<OperationResult<string>> GetLoginAsync(string token, CancellationToken cancellationToken)
    {
        var response = await SendAsync(HttpMethod.Get, new Uri(apiBase, "user"), token, null, cancellationToken);
        if (!response.IsSuccess)
            return OperationResults.Fail<string>(response.ErrorCode, response.Message!);

        var user = Deserialize<GitHubUserDto>(response.Body, CloudBackupJsonContext.Default.GitHubUserDto);
        return user.IsSuccess && user.Value?.Login is { Length: > 0 } login
            ? OperationResults.Ok(login)
            : OperationResults.Fail<string>(OperationErrorCode.CatalogError, "resposta inesperada do GitHub ao validar o token.");
    }

    private async Task<OperationResult<GistDto?>> WriteAsync(HttpMethod method, Uri uri, string token, GistWriteRequest body, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(body, CloudBackupJsonContext.Default.GistWriteRequest);
        var response = await SendAsync(method, uri, token, payload, cancellationToken);
        if (!response.IsSuccess)
            return OperationResults.Fail<GistDto?>(response.ErrorCode, response.Message!);

        return Deserialize<GistDto>(response.Body, CloudBackupJsonContext.Default.GistDto);
    }

    private async Task<Response> SendAsync(HttpMethod method, Uri uri, string token, byte[]? jsonBody, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, uri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        request.Headers.UserAgent.ParseAdd("WinProvision-CloudBackup");
        request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");
        if (jsonBody is not null)
            request.Content = new ByteArrayContent(jsonBody) { Headers = { ContentType = new MediaTypeHeaderValue("application/json") } };

        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                var (code, message) = response.StatusCode switch
                {
                    HttpStatusCode.Unauthorized => (OperationErrorCode.InvalidArgument,
                        "token do GitHub inválido ou revogado; execute 'backup gist login' novamente."),
                    HttpStatusCode.NotFound => (OperationErrorCode.CatalogError, "Gist não encontrado (HTTP 404)."),
                    HttpStatusCode.Forbidden or (HttpStatusCode)429 => (OperationErrorCode.NetworkUnavailable,
                        $"limite ou permissão da API do GitHub (HTTP {(int)response.StatusCode}); tente mais tarde."),
                    _ => (OperationErrorCode.NetworkUnavailable, $"a API do GitHub respondeu HTTP {(int)response.StatusCode}."),
                };
                return Response.Failure(code, message, response.StatusCode);
            }

            var body = await ReadLimitedAsync(response, MaxResponseBytes, cancellationToken).ConfigureAwait(false);
            return Response.Success(body);
        }
        catch (HttpRequestException ex)
        {
            return Response.Failure(OperationErrorCode.NetworkUnavailable, $"falha ao falar com o GitHub: {ex.Message}", null);
        }
    }

    internal static OperationResult<T?> Deserialize<T>(byte[] body, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo)
    {
        try
        {
            return OperationResults.Ok<T?>(JsonSerializer.Deserialize(body, typeInfo));
        }
        catch (JsonException)
        {
            return OperationResults.Fail<T?>(OperationErrorCode.CatalogError, "resposta inválida do GitHub.");
        }
    }

    private sealed record Response(bool IsSuccess, byte[] Body, OperationErrorCode ErrorCode, string? Message, HttpStatusCode? HttpStatus)
    {
        public OperationStatus Status => IsSuccess ? OperationStatus.Success : OperationStatus.Failed;

        public static Response Success(byte[] body) => new(true, body, OperationErrorCode.None, null, null);

        public static Response Failure(OperationErrorCode code, string message, HttpStatusCode? status) =>
            new(false, [], code, message, status);
    }

    internal static async Task<byte[]> ReadLimitedAsync(HttpResponseMessage response, int limit, CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength is { } declared && declared > limit)
            throw new HttpRequestException($"resposta acima do limite de {limit} bytes.");

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > limit)
                throw new HttpRequestException($"resposta acima do limite de {limit} bytes.");

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }
}

/// <summary>
/// Fluxo OAuth Device Flow do GitHub (<c>/login/device/code</c> e <c>/login/oauth/access_token</c>). Exige um OAuth App
/// com Device Flow habilitado; o <c>client_id</c> é configurado pela raiz de composição, sem valor embutido.
/// </summary>
public sealed class GitHubDeviceAuthClient(HttpClient http, string clientId, Uri webBase, Func<TimeSpan, CancellationToken, Task>? delay = null)
{
    public const string Scope = "gist";
    public const string GrantType = "urn:ietf:params:oauth:grant-type:device_code";
    private static readonly TimeSpan DefaultInterval = TimeSpan.FromSeconds(5);

    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? ((wait, token) => Task.Delay(wait, token));

    /// <summary>
    /// Pede o código, chama <paramref name="onPrompt"/> para o usuário autorizar e faz polling até o token chegar,
    /// o código expirar ou o usuário negar.
    /// </summary>
    public async Task<OperationResult<string>> RunAsync(Action<DeviceAuthorizationPrompt> onPrompt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(onPrompt);
        if (string.IsNullOrWhiteSpace(clientId))
            return OperationResults.Fail<string>(OperationErrorCode.NotSupported,
                "login por navegador indisponível: defina WINPROVISION_GITHUB_CLIENT_ID ou a configuração backup.githubClientId, ou use 'backup gist login --pat'.");

        try
        {
            var codeResult = await PostFormAsync(new Uri(webBase, "login/device/code"),
                [KeyValuePair.Create("client_id", clientId), KeyValuePair.Create("scope", Scope)],
                CloudBackupJsonContext.Default.DeviceCodeDto, cancellationToken);
            if (!codeResult.IsSuccess || codeResult.Value is null)
                return OperationResults.Fail<string>(codeResult.ErrorCode, codeResult.Message ?? "falha ao iniciar o login no GitHub.");

            var code = codeResult.Value;
            if (code.DeviceCode is not { Length: > 0 } deviceCode || code.UserCode is not { Length: > 0 } userCode
                || code.VerificationUri is not { Length: > 0 } verificationUri)
                return OperationResults.Fail<string>(OperationErrorCode.CatalogError, "resposta de login do GitHub incompleta.");

            var expiresIn = TimeSpan.FromSeconds(Math.Max(code.ExpiresIn, 1));
            onPrompt(new DeviceAuthorizationPrompt(userCode, verificationUri, expiresIn));

            var interval = code.Interval > 0 ? TimeSpan.FromSeconds(code.Interval) : DefaultInterval;
            var remaining = expiresIn;
            while (remaining > TimeSpan.Zero)
            {
                await _delay(interval, cancellationToken).ConfigureAwait(false);
                remaining -= interval;

                var poll = await PostFormAsync(new Uri(webBase, "login/oauth/access_token"),
                    [KeyValuePair.Create("client_id", clientId), KeyValuePair.Create("device_code", deviceCode), KeyValuePair.Create("grant_type", GrantType)],
                    CloudBackupJsonContext.Default.AccessTokenDto, cancellationToken);
                if (!poll.IsSuccess || poll.Value is null)
                    return OperationResults.Fail<string>(poll.ErrorCode, poll.Message ?? "falha ao consultar o login no GitHub.");

                var answer = poll.Value;
                if (answer.AccessToken is { Length: > 0 } token)
                    return OperationResults.Ok(token);

                switch (answer.Error)
                {
                    case "authorization_pending":
                        break;
                    case "slow_down":
                        interval += TimeSpan.FromSeconds(answer.Interval is > 0 ? answer.Interval.Value : 5);
                        break;
                    case "access_denied":
                        return OperationResults.Fail<string>(OperationErrorCode.Cancelled, "autorização negada no GitHub.");
                    case "expired_token":
                        return OperationResults.Fail<string>(OperationErrorCode.Timeout, "o código de autorização expirou; repita o login.");
                    default:
                        return OperationResults.Fail<string>(OperationErrorCode.CatalogError, "o GitHub recusou o login de dispositivo.");
                }
            }

            return OperationResults.Fail<string>(OperationErrorCode.Timeout, "o código de autorização expirou; repita o login.");
        }
        catch (HttpRequestException ex)
        {
            return OperationResults.Fail<string>(OperationErrorCode.NetworkUnavailable, $"falha ao falar com o GitHub: {ex.Message}");
        }
    }

    private async Task<OperationResult<T?>> PostFormAsync<T>(
        Uri uri,
        IEnumerable<KeyValuePair<string, string>> fields,
        System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, uri)
        {
            Content = new FormUrlEncodedContent(fields),
        };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.UserAgent.ParseAdd("WinProvision-CloudBackup");

        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        // O GitHub responde 200 também para erros de fluxo (ex.: authorization_pending); 4xx sem JSON é falha real.
        if (!response.IsSuccessStatusCode && response.StatusCode is not System.Net.HttpStatusCode.BadRequest)
            return OperationResults.Fail<T?>(OperationErrorCode.NetworkUnavailable, $"o GitHub respondeu HTTP {(int)response.StatusCode} no login.");

        var body = await GitHubGistClient.ReadLimitedAsync(response, 64 * 1024, cancellationToken).ConfigureAwait(false);
        return GitHubGistClient.Deserialize(body, typeInfo);
    }
}
