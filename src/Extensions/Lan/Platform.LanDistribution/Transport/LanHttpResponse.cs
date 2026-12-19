using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace WinProvision.Platform.LanDistribution;

/// <summary>Erro HTTP a ser devolvido ao peer. A mensagem nunca contém segredos (PIN, token).</summary>
internal sealed class LanHttpException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

/// <summary>Escrita de respostas HTTP/1.1 com <c>Connection: close</c>.</summary>
internal static class LanHttpResponse
{
    public static Task WriteJsonAsync<T>(Stream stream, int status, T value, JsonTypeInfo<T> typeInfo, CancellationToken ct) =>
        WriteBytesAsync(stream, status, "application/json", JsonSerializer.SerializeToUtf8Bytes(value, typeInfo), ct);

    public static Task WriteTextAsync(Stream stream, int status, string text, CancellationToken ct) =>
        WriteBytesAsync(stream, status, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(text), ct);

    public static async Task WriteBytesAsync(Stream stream, int status, string contentType, ReadOnlyMemory<byte> body, CancellationToken ct)
    {
        await WriteHeadAsync(stream, status, contentType, body.Length, ct).ConfigureAwait(false);
        await stream.WriteAsync(body, ct).ConfigureAwait(false);
        await stream.FlushAsync(ct).ConfigureAwait(false);
    }

    public static async Task WriteHeadAsync(Stream stream, int status, string contentType, long contentLength, CancellationToken ct)
    {
        var head = $"HTTP/1.1 {status} {ReasonPhrase(status)}\r\nContent-Type: {contentType}\r\nContent-Length: {contentLength}\r\nConnection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head), ct).ConfigureAwait(false);
    }

    private static string ReasonPhrase(int status) => status switch
    {
        200 => "OK",
        400 => "Bad Request",
        401 => "Unauthorized",
        403 => "Forbidden",
        404 => "Not Found",
        405 => "Method Not Allowed",
        408 => "Request Timeout",
        409 => "Conflict",
        411 => "Length Required",
        413 => "Content Too Large",
        422 => "Unprocessable Content",
        429 => "Too Many Requests",
        431 => "Request Header Fields Too Large",
        500 => "Internal Server Error",
        501 => "Not Implemented",
        _ => "Error",
    };
}
