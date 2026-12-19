// Porte adaptado de UniGetUI (GitHubApiClient) — Copyright (c) 2025 Martí Climent — MIT License.
// Ver THIRD-PARTY-NOTICES.md.
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using WinProvision.Contracts.Operations;

namespace WinProvision.Platform.CloudBackup;

/// <summary>
/// Cliente da API do GitHub usada pelo login e pelo backup. O token vai só no cabeçalho <c>Authorization</c> do host
/// da API e nunca aparece em mensagens. Respostas são lidas com limite de tamanho.
/// </summary>
public sealed class GitHubApiClient(HttpClient http, Uri webBase, Uri apiBase)
{
    private const int MaxResponseBytes = 8 * 1024 * 1024;
    private const string UserAgent = "WinProvision-CloudBackup";

    public static GitHubApiClient ForGitHub(HttpClient http) =>
        new(http, new Uri("https://github.com/"), new Uri("https://api.github.com/"));

    public Uri BuildAuthorizationUrl(string clientId, string redirectUri, string scope, string state) =>
        new(webBase, "login/oauth/authorize" +
            $"?client_id={Uri.EscapeDataString(clientId)}" +
            $"&redirect_uri={Uri.EscapeDataString(redirectUri)}" +
            $"&scope={Uri.EscapeDataString(scope)}" +
            $"&state={Uri.EscapeDataString(state)}");

    public async Task<OperationResult<string>> ExchangeCodeAsync(
        string clientId, string clientSecret, string code, string redirectUri, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(webBase, "login/oauth/access_token"))
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = clientId,
                ["client_secret"] = clientSecret,
                ["code"] = code,
                ["redirect_uri"] = redirectUri,
            }),
        };
        request.Headers.Accept.ParseAdd("application/json");

        var answer = await SendAsync(request, CloudBackupJsonContext.Default.AccessTokenDto, cancellationToken).ConfigureAwait(false);
        if (!answer.IsSuccess)
            return OperationResults.Fail<string>(answer.ErrorCode, answer.Message!);

        return answer.Value?.AccessToken is { Length: > 0 } token
            ? OperationResults.Ok(token)
            : OperationResults.Fail<string>(OperationErrorCode.InvalidArgument, "o GitHub não devolveu um token de acesso.");
    }

    public Task<OperationResult<GitHubUserDto>> GetUserAsync(string token, CancellationToken cancellationToken) =>
        GetAsync(token, "user", CloudBackupJsonContext.Default.GitHubUserDto, cancellationToken);

    public Task<OperationResult<GistDto[]>> ListGistsAsync(string token, CancellationToken cancellationToken) =>
        GetAsync(token, "gists?per_page=100", CloudBackupJsonContext.Default.GistDtoArray, cancellationToken);

    public Task<OperationResult<GistDto[]>> ListGistsPageAsync(string token, int page, CancellationToken cancellationToken) =>
        GetAsync(token, $"gists?per_page=100&page={page}", CloudBackupJsonContext.Default.GistDtoArray, cancellationToken);

    public async Task<OperationResult> DeleteGistAsync(string token, string gistId, CancellationToken cancellationToken)
    {
        using var request = ApiRequest(HttpMethod.Delete, $"gists/{Uri.EscapeDataString(gistId)}", token);
        request.Headers.UserAgent.ParseAdd(UserAgent);
        try
        {
            using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            return response.IsSuccessStatusCode
                ? OperationResult.Ok()
                : OperationResult.Fail(OperationErrorCode.NetworkUnavailable,
                    $"o GitHub respondeu HTTP {(int)response.StatusCode}.", (int)response.StatusCode);
        }
        catch (HttpRequestException ex)
        {
            return OperationResult.Fail(OperationErrorCode.NetworkUnavailable, $"falha ao falar com o GitHub: {ex.Message}");
        }
    }

    public Task<OperationResult<GistDto>> GetGistAsync(string token, string gistId, CancellationToken cancellationToken) =>
        GetAsync(token, $"gists/{Uri.EscapeDataString(gistId)}", CloudBackupJsonContext.Default.GistDto, cancellationToken);

    public Task<OperationResult<GistDto>> CreateGistAsync(string token, GistWriteRequest body, CancellationToken cancellationToken) =>
        WriteGistAsync(HttpMethod.Post, "gists", token, body, cancellationToken);

    public Task<OperationResult<GistDto>> EditGistAsync(string token, string gistId, GistWriteRequest body, CancellationToken cancellationToken) =>
        WriteGistAsync(HttpMethod.Patch, $"gists/{Uri.EscapeDataString(gistId)}", token, body, cancellationToken);

    /// <summary>Foto do perfil (sem token). Falhas devolvem <c>null</c>: a foto é só enfeite.</summary>
    public async Task<byte[]?> GetAvatarAsync(string url, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return null;

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.UserAgent.ParseAdd(UserAgent);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            return response.IsSuccessStatusCode
                ? await ReadLimitedAsync(response, MaxResponseBytes, cancellationToken).ConfigureAwait(false)
                : null;
        }
        catch (HttpRequestException)
        {
            return null;
        }
    }

    private async Task<OperationResult<T>> GetAsync<T>(string token, string path, JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken)
    {
        using var request = ApiRequest(HttpMethod.Get, path, token);
        return await SendAsync(request, typeInfo, cancellationToken).ConfigureAwait(false);
    }

    private async Task<OperationResult<GistDto>> WriteGistAsync(
        HttpMethod method, string path, string token, GistWriteRequest body, CancellationToken cancellationToken)
    {
        using var request = ApiRequest(method, path, token);
        request.Content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(body, CloudBackupJsonContext.Default.GistWriteRequest))
        {
            Headers = { ContentType = new MediaTypeHeaderValue("application/json") },
        };
        return await SendAsync(request, CloudBackupJsonContext.Default.GistDto, cancellationToken).ConfigureAwait(false);
    }

    private HttpRequestMessage ApiRequest(HttpMethod method, string path, string token)
    {
        var request = new HttpRequestMessage(method, new Uri(apiBase, path));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");
        return request;
    }

    private async Task<OperationResult<T>> SendAsync<T>(HttpRequestMessage request, JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken)
    {
        request.Headers.UserAgent.ParseAdd(UserAgent);
        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                var status = (int)response.StatusCode;
                return response.StatusCode switch
                {
                    HttpStatusCode.Unauthorized => OperationResults.Fail<T>(OperationErrorCode.InvalidArgument,
                        "o login do GitHub expirou ou foi revogado; entre novamente.", status),
                    HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests => OperationResults.Fail<T>(OperationErrorCode.NetworkUnavailable,
                        $"limite ou permissão da API do GitHub (HTTP {status}); tente mais tarde."),
                    _ => OperationResults.Fail<T>(OperationErrorCode.NetworkUnavailable, $"o GitHub respondeu HTTP {status}."),
                };
            }

            var body = await ReadLimitedAsync(response, MaxResponseBytes, cancellationToken).ConfigureAwait(false);
            return JsonSerializer.Deserialize(body, typeInfo) is { } value
                ? OperationResults.Ok(value)
                : OperationResults.Fail<T>(OperationErrorCode.CatalogError, "resposta vazia do GitHub.");
        }
        catch (JsonException)
        {
            return OperationResults.Fail<T>(OperationErrorCode.CatalogError, "resposta inválida do GitHub.");
        }
        catch (HttpRequestException ex)
        {
            return OperationResults.Fail<T>(OperationErrorCode.NetworkUnavailable, $"falha ao falar com o GitHub: {ex.Message}");
        }
    }

    private static async Task<byte[]> ReadLimitedAsync(HttpResponseMessage response, int limit, CancellationToken cancellationToken)
    {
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
