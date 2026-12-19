using System.Net;

namespace WinProvision.Platform.LanDistribution;

/// <summary>
/// Exige o PIN configurado. Como no LocalSend, três erros do mesmo endereço passam a responder 429 até o servidor
/// reiniciar; um acerto antes disso zera a contagem. Pedido sem PIN não conta. Thread-safe.
/// </summary>
internal sealed class LanPinGuard(string? expected)
{
    private const int MaxAttempts = 3;
    private const int MaxTrackedAddresses = 1024;

    private readonly Lock _sync = new();
    private readonly Dictionary<IPAddress, int> _failures = [];

    public void Require(LanHttpRequest request)
    {
        if (expected is null)
            return;

        var address = request.RemoteAddress ?? IPAddress.None;
        lock (_sync)
        {
            var failures = _failures.GetValueOrDefault(address);
            if (failures >= MaxAttempts)
                throw new LanHttpException(429, "tentativas de PIN demais");
            if (!request.Query.TryGetValue("pin", out var pin))
                throw new LanHttpException(401, "PIN obrigatório");
            if (LanRequestGuards.SecretMatches(expected, pin))
            {
                _failures.Remove(address);
                return;
            }

            // Teto de memória: numa rede hostil, esquece tudo em vez de crescer sem limite.
            if (_failures.Count >= MaxTrackedAddresses)
                _failures.Clear();
            _failures[address] = failures + 1;
            throw new LanHttpException(401, "PIN inválido");
        }
    }
}
