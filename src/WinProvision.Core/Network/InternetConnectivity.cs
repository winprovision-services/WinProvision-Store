// Porte adaptado de UniGetUI.Core.Tools (WaitForInternetConnection / HttpConnectivityCheck) — Copyright (c) 2025
// Martí Climent — MIT License. Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-134).
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;

namespace WinProvision.Core.Network;

/// <summary>
/// Espera o computador ter acesso à Internet antes de tarefas que dependem dela (opção experimental, BLOCO-134).
/// Nunca trava para sempre: ao fim de <see cref="WaitTimeout"/> devolve falso e quem chamou segue em frente.
/// Chamadas simultâneas compartilham a mesma espera.
/// </summary>
public sealed class InternetConnectivity
{
    public static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan HttpCheckTimeout = TimeSpan.FromSeconds(5);

    private const string ConnectivityTestUrl = "http://www.msftconnecttest.com/connecttest.txt";
    private const string ConnectivityTestBody = "Microsoft Connect Test";

    private readonly Func<bool> _systemReportsInternet;
    private readonly Func<TimeSpan, CancellationToken, Task<bool>> _httpCheck;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly Lock _gate = new();
    private Task<bool>? _pending;

    public InternetConnectivity(
        Func<bool>? systemReportsInternet = null,
        Func<TimeSpan, CancellationToken, Task<bool>>? httpCheck = null,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _systemReportsInternet = systemReportsInternet ?? NetworkInterface.GetIsNetworkAvailable;
        _httpCheck = httpCheck ?? HttpCheckAsync;
        _delay = delay ?? Task.Delay;
    }

    /// <summary>Verdadeiro quando há Internet; falso se o prazo acabou (o chamador continua mesmo assim).</summary>
    public async Task<bool> WaitAsync(TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        Task<bool> shared;
        lock (_gate)
        {
            // A espera compartilhada não é cancelada por um chamador só: cada um desiste do seu lado.
            shared = _pending ??= RunAsync(timeout ?? WaitTimeout);
        }

        return await shared.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<bool> RunAsync(TimeSpan timeout)
    {
        try
        {
            var clock = Stopwatch.StartNew();
            while (true)
            {
                if (_systemReportsInternet())
                    return true;

                var left = timeout - clock.Elapsed;
                if (left <= TimeSpan.Zero)
                    return false;

                if (await _httpCheck(left < HttpCheckTimeout ? left : HttpCheckTimeout, CancellationToken.None).ConfigureAwait(false))
                    return true;

                left = timeout - clock.Elapsed;
                if (left <= TimeSpan.Zero)
                    return false;

                await _delay(left < PollInterval ? left : PollInterval, CancellationToken.None).ConfigureAwait(false);
            }
        }
        finally
        {
            lock (_gate)
                _pending = null;
        }
    }

    // A página de teste da Microsoft devolve um texto fixo: um portal cativo também responde 200, então o corpo é conferido.
    private static async Task<bool> HttpCheckAsync(TimeSpan budget, CancellationToken cancellationToken)
    {
        try
        {
            using var handler = new HttpClientHandler { AllowAutoRedirect = false };
            using var client = new HttpClient(handler) { Timeout = budget, MaxResponseContentBufferSize = 1024 };
            using var response = await client.GetAsync(ConnectivityTestUrl, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK)
                return false;

            return (await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false)).Trim() == ConnectivityTestBody;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException)
        {
            return false;
        }
    }
}
