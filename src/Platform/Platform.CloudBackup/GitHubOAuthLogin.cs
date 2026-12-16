// Porte adaptado de UniGetUI (GitHubAuthService e GHAuthApiRunner) — Copyright (c) 2025 Martí Climent — MIT License.
// Diferença: o parâmetro state é conferido no retorno. Ver THIRD-PARTY-NOTICES.md.
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using WinProvision.Contracts.Operations;

namespace WinProvision.Platform.CloudBackup;

/// <summary>Credenciais do OAuth App, embutidas no build. Variáveis de ambiente de mesmo nome têm prioridade.</summary>
public sealed partial record GitHubOAuthCredentials(string ClientId, string ClientSecret)
{
    public bool IsConfigured => !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret);

    public static GitHubOAuthCredentials FromBuildOrEnvironment() => new(
        Pick("WINPROVISION_GITHUB_CLIENT_ID", BuildClientId),
        Pick("WINPROVISION_GITHUB_CLIENT_SECRET", BuildClientSecret));

    private static string Pick(string variable, string fallback) =>
        Environment.GetEnvironmentVariable(variable) is { } value && !string.IsNullOrWhiteSpace(value) ? value.Trim() : fallback;
}

/// <summary>
/// Login OAuth pelo navegador: sobe um servidor mínimo em <c>127.0.0.1</c>, entrega a URL de autorização a quem chama
/// (que abre o navegador), recebe o código no redirecionamento e o troca pelo token.
/// </summary>
public sealed class GitHubOAuthLogin(
    GitHubApiClient api,
    GitHubOAuthCredentials credentials,
    int port = GitHubOAuthLogin.DefaultPort,
    TimeSpan? timeout = null)
{
    /// <summary>A URL de retorno cadastrada no OAuth App deve ser <c>http://127.0.0.1:58642/</c>.</summary>
    public const int DefaultPort = 58642;

    public const string Scope = "read:user gist";

    private readonly TimeSpan _timeout = timeout ?? TimeSpan.FromMinutes(2);

    public bool IsConfigured => credentials.IsConfigured;

    public async Task<OperationResult<string>> RunAsync(Action<Uri> openBrowser, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(openBrowser);
        if (!credentials.IsConfigured)
            return OperationResults.Fail<string>(OperationErrorCode.NotSupported,
                "login do GitHub não configurado neste build (WINPROVISION_GITHUB_CLIENT_ID e WINPROVISION_GITHUB_CLIENT_SECRET).");

        var listener = new TcpListener(IPAddress.Loopback, port);
        try
        {
            listener.Start();
        }
        catch (SocketException)
        {
            return OperationResults.Fail<string>(OperationErrorCode.Unknown,
                $"a porta {port} está ocupada; feche outro login em andamento e tente de novo.");
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(_timeout);
        try
        {
            var redirectUri = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/";
            var state = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
            openBrowser(api.BuildAuthorizationUrl(credentials.ClientId, redirectUri, Scope, state));

            var code = await WaitForCodeAsync(listener, state, limit.Token).ConfigureAwait(false);
            if (code is null)
                return OperationResults.Fail<string>(OperationErrorCode.Cancelled, "autorização cancelada no GitHub.");

            return await api.ExchangeCodeAsync(credentials.ClientId, credentials.ClientSecret, code, redirectUri, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return OperationResults.Fail<string>(OperationErrorCode.Timeout, "o login não foi concluído a tempo; tente de novo.");
        }
        finally
        {
            listener.Stop();
        }
    }

    /// <summary>Código recebido, ou <c>null</c> quando o usuário negou. Pedidos sem o state esperado são ignorados.</summary>
    private static async Task<string?> WaitForCodeAsync(TcpListener listener, string state, CancellationToken cancellationToken)
    {
        while (true)
        {
            using var client = await listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);

            // Uma conexão muda (pré-conexão do navegador) não pode prender o laço.
            using var readLimit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            readLimit.CancelAfter(TimeSpan.FromSeconds(5));
            try
            {
                await using var stream = client.GetStream();
                var buffer = new byte[8192];
                var length = 0;
                int read;
                while (length < buffer.Length
                       && (read = await stream.ReadAsync(buffer.AsMemory(length), readLimit.Token).ConfigureAwait(false)) > 0)
                {
                    length += read;
                    if (buffer.AsSpan(0, length).IndexOf((byte)'\n') >= 0)
                        break;
                }

                var requestLine = Encoding.ASCII.GetString(buffer, 0, length).Split('\n')[0];
                var ours = Parameter(requestLine, "state") == state;
                var code = ours ? Parameter(requestLine, "code") : null;
                var denied = ours && Parameter(requestLine, "error") is not null;
                var title = code is not null ? "Login concluído" : denied ? "Login cancelado" : "Falha no login";

                var body = $"<!doctype html><meta charset=\"utf-8\"><title>WinProvision</title>" +
                           $"<body style=\"font-family:sans-serif;text-align:center;margin-top:40vh\"><h1>{title}</h1>" +
                           "<p>Pode fechar esta janela e voltar ao WinProvision.</p>";
                var header = $"HTTP/1.1 {(code is not null || denied ? "200 OK" : "400 Bad Request")}\r\n" +
                             "Content-Type: text/html; charset=utf-8\r\n" +
                             $"Content-Length: {Encoding.UTF8.GetByteCount(body)}\r\nConnection: close\r\n\r\n";
                await stream.WriteAsync(Encoding.UTF8.GetBytes(header + body), readLimit.Token).ConfigureAwait(false);

                if (code is not null || denied)
                    return code;
            }
            catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException
                                       && !cancellationToken.IsCancellationRequested)
            {
                // conexão interrompida: espera a próxima
            }
        }
    }

    private static string? Parameter(string requestLine, string key)
    {
        var start = requestLine.IndexOf('?');
        if (start < 0)
            return null;

        var end = requestLine.IndexOf(' ', start);
        foreach (var pair in requestLine[(start + 1)..(end < 0 ? requestLine.Length : end)].Split('&'))
        {
            var parts = pair.Split('=', 2);
            if (parts.Length == 2 && parts[0] == key && parts[1].Length > 0)
                return Uri.UnescapeDataString(parts[1]);
        }

        return null;
    }
}
