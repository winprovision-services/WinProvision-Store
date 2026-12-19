using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using WinProvision.Contracts.Auth;
using WinProvision.Contracts.Git;
using WinProvision.Contracts.Operations;
using WinProvision.Extensions.GitRepositories.Models;

namespace WinProvision.Extensions.GitRepositories.Services;

/// <summary>
/// Lista os repositórios da conta conectada, com o login de <see cref="IGitHubAuthService"/>. O token vai só no
/// cabeçalho <c>Authorization</c> da API e nunca entra em mensagens nem em log.
/// </summary>
public sealed class GitHubRepoProvider(HttpClient http, IGitHubAuthService auth) : IGitHubRepoProvider
{
    private const int PageSize = 100;
    private const int MaxPages = 10;
    private const long MaxResponseBytes = 8 * 1024 * 1024;
    private static readonly Uri Api = new("https://api.github.com/");

    private (string Token, GitHubRepositoryList List)? _cache;

    public async Task<OperationResult<GitHubRepositoryList>> ListAsync(bool refresh = false,
        CancellationToken cancellationToken = default)
    {
        var secret = await auth.GetTokenAsync(cancellationToken).ConfigureAwait(false);
        if (!secret.IsSuccess || secret.Value is not { Length: > 0 } token)
        {
            _cache = null;
            return Fail(secret.ErrorCode, "entre com o GitHub em Configurações > Backup.");
        }

        // A lista guardada só vale para o mesmo login.
        if (!refresh && _cache is { } cached && cached.Token == token)
            return OperationResults.Ok(cached.List);

        try
        {
            var user = await GetAsync(token, "user", GitJsonContext.Default.GitHubUserResponse, cancellationToken)
                .ConfigureAwait(false);
            if (!user.IsSuccess)
            {
                if (user.NativeExitCode == (int)HttpStatusCode.Unauthorized)
                    await auth.InvalidateAsync(token, cancellationToken).ConfigureAwait(false);
                return Fail(user.ErrorCode, user.Message!);
            }

            List<GitHubRepository> repositories = [];
            for (int page = 1; page <= MaxPages; page++)
            {
                var answer = await GetAsync(token, $"user/repos?per_page={PageSize}&sort=updated&page={page}",
                    GitJsonContext.Default.GitHubRepoResponseArray, cancellationToken).ConfigureAwait(false);
                if (!answer.IsSuccess)
                    return Fail(answer.ErrorCode, answer.Message!);

                repositories.AddRange(answer.Value!
                    .Where(repo => repo is { FullName.Length: > 0, CloneUrl.Length: > 0 })
                    .Select(repo => new GitHubRepository(repo.FullName!, repo.CloneUrl!, repo.Private, repo.Language, repo.UpdatedAt)));
                if (answer.Value!.Length < PageSize)
                    break;
            }

            var list = new GitHubRepositoryList(user.Value!.Login ?? "", repositories);
            _cache = (token, list);
            return OperationResults.Ok(list);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return OperationResults.Cancelled<GitHubRepositoryList>();
        }
        catch (JsonException)
        {
            return Fail(OperationErrorCode.CatalogError, "resposta inválida do GitHub.");
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException)
        {
            return Fail(OperationErrorCode.NetworkUnavailable, "não foi possível falar com o GitHub.");
        }
    }

    private static OperationResult<GitHubRepositoryList> Fail(OperationErrorCode code, string message) =>
        OperationResults.Fail<GitHubRepositoryList>(code, message);

    private async Task<OperationResult<T>> GetAsync<T>(string token, string path, JsonTypeInfo<T> type,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(Api, path));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        request.Headers.UserAgent.ParseAdd("WinProvision-Git");
        request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");

        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            return response.StatusCode == HttpStatusCode.Unauthorized
                ? OperationResults.Fail<T>(OperationErrorCode.InvalidArgument, "o login do GitHub expirou; entre novamente.", (int)response.StatusCode)
                : OperationResults.Fail<T>(OperationErrorCode.NetworkUnavailable,
                    $"o GitHub respondeu HTTP {(int)response.StatusCode}.");
        }

        if (response.Content.Headers.ContentLength > MaxResponseBytes)
            return OperationResults.Fail<T>(OperationErrorCode.CatalogError, "resposta grande demais do GitHub.");
        await response.Content.LoadIntoBufferAsync(MaxResponseBytes, cancellationToken).ConfigureAwait(false);
        var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        return await JsonSerializer.DeserializeAsync(stream, type, cancellationToken).ConfigureAwait(false) is { } value
            ? OperationResults.Ok(value)
            : OperationResults.Fail<T>(OperationErrorCode.CatalogError, "resposta vazia do GitHub.");
    }
}
