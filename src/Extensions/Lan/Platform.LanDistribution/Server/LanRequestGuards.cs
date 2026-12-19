using System.Security.Cryptography;
using System.Text;

namespace WinProvision.Platform.LanDistribution;

/// <summary>Validações de pedido comuns às rotas do servidor; a falha vira <see cref="LanHttpException"/>.</summary>
internal static class LanRequestGuards
{
    public static void RequireMethod(LanHttpRequest request, string method)
    {
        if (!string.Equals(request.Method, method, StringComparison.Ordinal))
            throw new LanHttpException(405, $"use {method} nesta rota");
    }

    public static string RequireQuery(LanHttpRequest request, string key)
    {
        if (!request.Query.TryGetValue(key, out var value) || string.IsNullOrEmpty(value))
            throw new LanHttpException(400, $"parâmetro '{key}' obrigatório");
        return value;
    }

    /// <summary>Sem PIN configurado, aceita qualquer pedido.</summary>
    public static void RequirePin(LanHttpRequest request, string? expected)
    {
        if (expected is null)
            return;
        if (!request.Query.TryGetValue("pin", out var pin) || !SecretMatches(expected, pin))
            throw new LanHttpException(401, "PIN inválido ou ausente");
    }

    /// <summary>Comparação em tempo constante para PIN e tokens.</summary>
    public static bool SecretMatches(string expected, string actual) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(actual));
}
