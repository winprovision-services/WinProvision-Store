using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using WinProvision.Contracts.Auth;
using WinProvision.Contracts.Operations;

namespace WinProvision.Platform.GitHubAuth;

/// <summary>
/// OAuth Device Flow do GitHub: sem PAT, sem <c>client_secret</c> e sem servidor local. O token só vai ao cabeçalho
/// <c>Authorization</c> e ao <see cref="IGitHubSessionStore"/>; nunca entra em mensagens.
/// </summary>
public sealed class GitHubDeviceAuthService(
    HttpClient http,
    IGitHubSessionStore store,
    string clientId,
    Func<TimeSpan, CancellationToken, Task>? delay = null,
    TimeProvider? time = null) : IGitHubAuthService, IDisposable
{
    public const string Scope = "read:user gist";

    private const long MaxResponseBytes = 256 * 1024;
    private static readonly Uri DeviceCodeUrl = new("https://github.com/login/device/code");
    private static readonly Uri TokenUrl = new("https://github.com/login/oauth/access_token");
    private static readonly Uri UserUrl = new("https://api.github.com/user");

    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile bool _awaiting;

    public void Dispose() => _gate.Dispose();

    public bool IsConfigured => !string.IsNullOrWhiteSpace(clientId);

    public async Task<OperationResult<GitHubAuthState>> GetStateAsync(CancellationToken cancellationToken = default)
    {
        var loaded = await store.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (!loaded.IsSuccess)
            return OperationResults.Fail<GitHubAuthState>(loaded.ErrorCode, loaded.Message!);

        return OperationResults.Ok(loaded.Value is not null ? GitHubAuthState.SignedIn
            : _awaiting ? GitHubAuthState.AwaitingUser : GitHubAuthState.SignedOut);
    }

    public async Task<OperationResult<GitHubDeviceCode>> BeginSignInAsync(CancellationToken cancellationToken = default)
    {
        if (!IsConfigured)
        {
            return OperationResults.Fail<GitHubDeviceCode>(OperationErrorCode.InvalidArgument,
                "login do GitHub não configurado neste build (WINPROVISION_GITHUB_CLIENT_ID).");
        }

        var answer = await PostAsync(DeviceCodeUrl, new() { ["client_id"] = clientId, ["scope"] = Scope },
            GitHubAuthJsonContext.Default.DeviceCodeDto, cancellationToken).ConfigureAwait(false);
        if (!answer.IsSuccess)
            return OperationResults.Fail<GitHubDeviceCode>(answer.ErrorCode, answer.Message!);

        var dto = answer.Value!;
        if (dto.DeviceCode is not { Length: > 0 } || dto.UserCode is not { Length: > 0 }
            || !Uri.TryCreate(dto.VerificationUri, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
            || uri.Host != "github.com")
        {
            return OperationResults.Fail<GitHubDeviceCode>(OperationErrorCode.CatalogError,
                "o GitHub não devolveu um código de login; confira se o Device Flow está ativado no OAuth App.");
        }

        return OperationResults.Ok(new GitHubDeviceCode(dto.DeviceCode, dto.UserCode, uri,
            dto.Interval > 0 ? dto.Interval : 5,
            _time.GetUtcNow().AddSeconds(dto.ExpiresIn > 0 ? dto.ExpiresIn : 900)));
    }

    public async Task<OperationResult<GitHubUserProfile>> CompleteSignInAsync(
        GitHubDeviceCode code, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(code);
        _awaiting = true;
        try
        {
            var interval = code.IntervalSeconds;
            var networkFailures = 0;
            while (_time.GetUtcNow() < code.ExpiresAt)
            {
                await _delay(TimeSpan.FromSeconds(interval), cancellationToken).ConfigureAwait(false);
                var answer = await PostAsync(TokenUrl, new()
                {
                    ["client_id"] = clientId,
                    ["device_code"] = code.DeviceCode,
                    ["grant_type"] = "urn:ietf:params:oauth:grant-type:device_code",
                }, GitHubAuthJsonContext.Default.TokenDto, cancellationToken).ConfigureAwait(false);

                if (!answer.IsSuccess)
                {
                    // Uma oscilação de rede durante a espera não derruba o login.
                    if (answer.ErrorCode == OperationErrorCode.NetworkUnavailable && ++networkFailures < 3)
                        continue;
                    return Fail(answer.ErrorCode, answer.Message!);
                }

                networkFailures = 0;
                var dto = answer.Value!;
                if (dto.AccessToken is { Length: > 0 } token)
                    return await SignInAsync(token, dto.Scope ?? Scope, cancellationToken).ConfigureAwait(false);

                switch (dto.Error)
                {
                    case "authorization_pending":
                        break;
                    case "slow_down":
                        interval = dto.Interval > interval ? dto.Interval : interval + 5;
                        break;
                    case "access_denied":
                        return Fail(OperationErrorCode.Cancelled, "o login foi recusado no GitHub.");
                    case "expired_token":
                        return Expired();
                    default:
                        return Fail(OperationErrorCode.InvalidArgument, "o GitHub recusou o login.");
                }
            }

            return Expired();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return OperationResults.Cancelled<GitHubUserProfile>("login cancelado.");
        }
        finally
        {
            _awaiting = false;
        }
    }

    public async Task<OperationResult<string>> GetTokenAsync(CancellationToken cancellationToken = default)
    {
        var loaded = await store.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (!loaded.IsSuccess)
            return OperationResults.Fail<string>(loaded.ErrorCode, loaded.Message!);

        return loaded.Value is { } session
            ? OperationResults.Ok(session.AccessToken)
            : OperationResults.Fail<string>(OperationErrorCode.InvalidArgument, "entre com o GitHub.");
    }

    public async Task<OperationResult<GitHubUserProfile>> GetProfileAsync(
        bool refresh = false, CancellationToken cancellationToken = default)
    {
        var loaded = await store.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (!loaded.IsSuccess)
            return Fail(loaded.ErrorCode, loaded.Message!);
        if (loaded.Value is not { } session)
            return Fail(OperationErrorCode.InvalidArgument, "entre com o GitHub.");
        if (!refresh)
            return OperationResults.Ok(session.User);

        var user = await FetchUserAsync(session.AccessToken, cancellationToken).ConfigureAwait(false);
        if (user.NativeExitCode == (int)HttpStatusCode.Unauthorized)
            await InvalidateAsync(session.AccessToken, cancellationToken).ConfigureAwait(false);
        return user;
    }

    public async Task<byte[]?> GetAvatarAsync(string url, CancellationToken cancellationToken = default)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return null;

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.UserAgent.ParseAdd("WinProvision-Auth");
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return null;

            await response.Content.LoadIntoBufferAsync(8 * MaxResponseBytes, cancellationToken).ConfigureAwait(false);
            return await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return null;
        }
    }

    public async Task<OperationResult> SignOutAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await store.ClearAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task InvalidateAsync(string token, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Um 401 atrasado de um token antigo não apaga o login novo.
            var loaded = await store.LoadAsync(cancellationToken).ConfigureAwait(false);
            if (loaded.Value?.AccessToken == token)
                await store.ClearAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<OperationResult<GitHubUserProfile>> SignInAsync(string token, string scope, CancellationToken cancellationToken)
    {
        var user = await FetchUserAsync(token, cancellationToken).ConfigureAwait(false);
        if (!user.IsSuccess)
            return user;

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var saved = await store.SaveAsync(new GitHubAuthSession(token, scope, user.Value!, _time.GetUtcNow()), cancellationToken)
                .ConfigureAwait(false);
            return saved.IsSuccess ? user : Fail(saved.ErrorCode, saved.Message!);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<OperationResult<GitHubUserProfile>> FetchUserAsync(string token, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, UserUrl);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        var answer = await SendAsync(request, GitHubAuthJsonContext.Default.UserDto, cancellationToken).ConfigureAwait(false);
        if (!answer.IsSuccess)
            return Fail(answer.ErrorCode, answer.Message!, answer.NativeExitCode);

        return answer.Value!.Login is { Length: > 0 } login
            ? OperationResults.Ok(new GitHubUserProfile(login, answer.Value.Name, answer.Value.AvatarUrl))
            : Fail(OperationErrorCode.CatalogError, "o GitHub não informou a conta.");
    }

    private async Task<OperationResult<T>> PostAsync<T>(Uri url, Dictionary<string, string> form, JsonTypeInfo<T> type,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new FormUrlEncodedContent(form) };
        request.Headers.Accept.ParseAdd("application/json");
        return await SendAsync(request, type, cancellationToken).ConfigureAwait(false);
    }

    private async Task<OperationResult<T>> SendAsync<T>(HttpRequestMessage request, JsonTypeInfo<T> type,
        CancellationToken cancellationToken)
    {
        request.Headers.UserAgent.ParseAdd("WinProvision-Auth");
        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return OperationResults.Fail<T>(
                    response.StatusCode == HttpStatusCode.Unauthorized
                        ? OperationErrorCode.InvalidArgument
                        : OperationErrorCode.NetworkUnavailable,
                    response.StatusCode == HttpStatusCode.Unauthorized
                        ? "o login do GitHub expirou ou foi revogado; entre novamente."
                        : $"o GitHub respondeu HTTP {(int)response.StatusCode}.",
                    (int)response.StatusCode);
            }

            await response.Content.LoadIntoBufferAsync(MaxResponseBytes, cancellationToken).ConfigureAwait(false);
            var body = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            return JsonSerializer.Deserialize(body, type) is { } value
                ? OperationResults.Ok(value)
                : OperationResults.Fail<T>(OperationErrorCode.CatalogError, "resposta vazia do GitHub.");
        }
        catch (JsonException)
        {
            return OperationResults.Fail<T>(OperationErrorCode.CatalogError, "resposta inválida do GitHub.");
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return OperationResults.Fail<T>(OperationErrorCode.NetworkUnavailable, "não foi possível falar com o GitHub.");
        }
    }

    private static OperationResult<GitHubUserProfile> Fail(OperationErrorCode code, string message, int? native = null) =>
        OperationResults.Fail<GitHubUserProfile>(code, message, native);

    private static OperationResult<GitHubUserProfile> Expired() =>
        Fail(OperationErrorCode.Timeout, "o código expirou; comece o login de novo.");
}
