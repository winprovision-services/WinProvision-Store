// Inspirado em UniGetUI.Core.Settings (GetProxyUrl / GetProxyCredentials) e ProcessEnvironmentConfigurator.ApplyProxySettingsToProcess
// — Copyright (c) 2025 Martí Climent — MIT License. Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-135).
using System.Net;
using WinProvision.Contracts.Settings;

namespace WinProvision.Core.Network;

/// <summary>
/// Proxy do aplicativo (opção das configurações de Internet, BLOCO-135). Instalado uma única vez como
/// <see cref="HttpClient.DefaultProxy"/>: todo <see cref="HttpClient"/> padrão passa a consultá-lo a cada requisição, então
/// mudar a configuração vale na hora, até para clientes já criados. Os processos filhos recebem as variáveis de ambiente.
/// Desligado, delega ao proxy do sistema que existia antes. A senha nunca é registrada em log nem gravada em arquivo comum.
/// </summary>
public static class ProxyRuntime
{
    /// <summary>Nome do segredo da senha do proxy no <see cref="ISecureSettingsStore"/>.</summary>
    public const string PasswordSecret = "proxy.password";

    private static readonly string[] EnvironmentNames = ["HTTP_PROXY", "HTTPS_PROXY"];
    private static readonly Lock Gate = new();
    private static ConfigurableProxy? _proxy;
    private static Dictionary<string, string?>? _originalEnvironment;

    /// <summary>Esquemas aceitos para o endereço do proxy.</summary>
    public static bool IsValidProxyUrl(string? value, out Uri? uri)
    {
        uri = null;
        if (!Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var parsed)
            || parsed.Scheme is not ("http" or "https" or "socks4" or "socks5")
            || string.IsNullOrEmpty(parsed.Host)
            || parsed.UserInfo.Length > 0)
        {
            return false;
        }

        uri = parsed;
        return true;
    }

    /// <summary>Instala o proxy configurável como padrão do <see cref="HttpClient"/>. Idempotente.</summary>
    public static void Install()
    {
        lock (Gate)
        {
            if (_proxy is not null)
                return;

            _proxy = new ConfigurableProxy(HttpClient.DefaultProxy);
            HttpClient.DefaultProxy = _proxy;
        }
    }

    /// <summary>Aplica a configuração ao <see cref="HttpClient"/> e às variáveis de ambiente dos processos filhos.</summary>
    public static void Apply(ProxySettings settings, string? password)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Install();

        Uri? uri = null;
        var active = settings.Enabled && IsValidProxyUrl(settings.Url, out uri);
        NetworkCredential? credentials = active && settings.AuthEnabled && !string.IsNullOrEmpty(settings.Username) && !string.IsNullOrEmpty(password)
            ? new NetworkCredential(settings.Username, password)
            : null;

        lock (Gate)
        {
            _proxy!.Configure(active ? uri : null, credentials);
            ApplyEnvironment(active ? uri : null, credentials);
        }
    }

    /// <summary>Lê as configurações e a senha guardada e aplica. Falha de leitura deixa o proxy desligado.</summary>
    public static async Task ApplyAsync(ISettingsStore settings, ISecureSettingsStore secrets, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(secrets);

        var loaded = await settings.LoadAsync(cancellationToken).ConfigureAwait(false);
        var proxy = loaded.Value?.Proxy ?? new ProxySettings();
        string? password = null;
        if (proxy.Enabled && proxy.AuthEnabled)
            password = (await secrets.GetSecretAsync(PasswordSecret, cancellationToken).ConfigureAwait(false)).Value;

        Apply(proxy, password);
    }

    /// <summary>Valor de HTTP_PROXY para o endereço e as credenciais; a senha vai codificada na URL, como no UniGetUI.</summary>
    internal static string BuildEnvironmentValue(Uri proxy, NetworkCredential? credentials)
    {
        if (credentials is null)
            return proxy.AbsoluteUri;

        return $"{proxy.Scheme}://{Uri.EscapeDataString(credentials.UserName)}:{Uri.EscapeDataString(credentials.Password)}@{proxy.Authority}{proxy.PathAndQuery}";
    }

    private static void ApplyEnvironment(Uri? proxy, NetworkCredential? credentials)
    {
        // Guarda o que o usuário já tinha, para devolver quando o proxy for desligado.
        _originalEnvironment ??= EnvironmentNames.ToDictionary(name => name, name => Environment.GetEnvironmentVariable(name), StringComparer.Ordinal);

        foreach (var name in EnvironmentNames)
        {
            var value = proxy is null ? _originalEnvironment[name] : BuildEnvironmentValue(proxy, credentials);
            Environment.SetEnvironmentVariable(name, value, EnvironmentVariableTarget.Process);
        }
    }

    /// <summary>Proxy que lê a configuração atual a cada requisição. Rede local e loopback nunca passam pelo proxy.</summary>
    private sealed class ConfigurableProxy(IWebProxy fallback) : IWebProxy
    {
        private volatile ProxyState? _state;

        public ICredentials? Credentials
        {
            get => _state?.Credentials ?? fallback.Credentials;
            set => throw new NotSupportedException("As credenciais vêm das configurações do WinProvision.");
        }

        public void Configure(Uri? uri, NetworkCredential? credentials) =>
            _state = uri is null ? null : new ProxyState(uri, credentials);

        public Uri? GetProxy(Uri destination) =>
            _state is { } state
                ? IsLocal(destination) ? null : state.Uri
                : fallback.GetProxy(destination);

        public bool IsBypassed(Uri host) =>
            _state is not null ? IsLocal(host) : fallback.IsBypassed(host);

        // O LAN (BLOCO-26) fala com pares de endereço privado; o proxy não os alcançaria.
        private static bool IsLocal(Uri destination)
        {
            if (destination.IsLoopback)
                return true;

            if (IPAddress.TryParse(destination.Host, out var address))
            {
                if (IPAddress.IsLoopback(address))
                    return true;

                var bytes = address.GetAddressBytes();
                return address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork
                    && (bytes[0] == 10 || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31) || (bytes[0] == 192 && bytes[1] == 168) || (bytes[0] == 169 && bytes[1] == 254));
            }

            return !destination.Host.Contains('.', StringComparison.Ordinal);
        }
    }

    private sealed record ProxyState(Uri Uri, NetworkCredential? Credentials);
}
