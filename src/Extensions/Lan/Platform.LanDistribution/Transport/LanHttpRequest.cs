using System.Globalization;
using System.Net;
using System.Text;

namespace WinProvision.Platform.LanDistribution;

/// <summary>
/// Requisição HTTP/1.1 mínima para o protocolo LocalSend: corpo com <c>Content-Length</c> ou <c>chunked</c> (o LocalSend de celular usa).
/// Cabeçalhos têm limite de tamanho; o corpo é exposto em streaming, nunca acumulado na RAM.
/// </summary>
internal sealed class LanHttpRequest
{
    private const int MaxHeaderBytes = 16 * 1024;
    private static readonly TimeSpan HeaderTimeout = TimeSpan.FromSeconds(30);

    private LanHttpRequest(
        string method,
        string path,
        IReadOnlyDictionary<string, string> query,
        long contentLength,
        LanBodyReader body,
        IPAddress? remoteAddress)
    {
        Method = method;
        Path = path;
        Query = query;
        ContentLength = contentLength;
        Body = body;
        RemoteAddress = remoteAddress;
    }

    public string Method { get; }

    public string Path { get; }

    public IReadOnlyDictionary<string, string> Query { get; }

    /// <summary>Tamanho anunciado pelo cliente; <c>-1</c> quando o cabeçalho não existe.</summary>
    public long ContentLength { get; }

    public LanBodyReader Body { get; }

    public IPAddress? RemoteAddress { get; }

    public static async Task<LanHttpRequest> ReadAsync(Stream network, IPAddress? remoteAddress, CancellationToken ct)
    {
        var buffer = new byte[MaxHeaderBytes];
        var length = 0;
        int headerEnd;
        while (true)
        {
            if (length == buffer.Length)
                throw new LanHttpException(431, "cabeçalhos grandes demais");

            int read;
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                timeout.CancelAfter(HeaderTimeout);
                try
                {
                    read = await network.ReadAsync(buffer.AsMemory(length), timeout.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    throw new LanHttpException(408, "tempo esgotado aguardando cabeçalhos");
                }
            }

            if (read == 0)
                throw new LanHttpException(400, "conexão encerrada antes dos cabeçalhos");

            length += read;
            headerEnd = buffer.AsSpan(0, length).IndexOf("\r\n\r\n"u8);
            if (headerEnd >= 0)
                break;
        }

        var lines = Encoding.ASCII.GetString(buffer, 0, headerEnd).Split("\r\n");
        var requestLine = lines[0].Split(' ');
        if (requestLine.Length != 3 || !requestLine[2].StartsWith("HTTP/1.", StringComparison.Ordinal))
            throw new LanHttpException(400, "linha de requisição inválida");

        var target = requestLine[1];
        var questionMark = target.IndexOf('?', StringComparison.Ordinal);
        var path = questionMark < 0 ? target : target[..questionMark];
        if (!path.StartsWith('/'))
            throw new LanHttpException(400, "alvo de requisição inválido");

        var query = ParseQuery(questionMark < 0 ? string.Empty : target[(questionMark + 1)..]);

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 1; i < lines.Length; i++)
        {
            var colon = lines[i].IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0)
                throw new LanHttpException(400, "cabeçalho inválido");
            headers[lines[i][..colon].Trim()] = lines[i][(colon + 1)..].Trim();
        }

        var chunked = headers.TryGetValue("Transfer-Encoding", out var encoding);
        if (chunked && !string.Equals(encoding, "chunked", StringComparison.OrdinalIgnoreCase))
            throw new LanHttpException(501, "Transfer-Encoding não suportado");
        if (chunked && headers.ContainsKey("Content-Length"))
            throw new LanHttpException(400, "Content-Length e Transfer-Encoding juntos");

        var contentLength = -1L;
        if (headers.TryGetValue("Content-Length", out var rawLength) &&
            (!long.TryParse(rawLength, NumberStyles.None, CultureInfo.InvariantCulture, out contentLength) || contentLength < 0))
        {
            throw new LanHttpException(400, "Content-Length inválido");
        }

        var bodyStart = headerEnd + 4;
        var body = new LanBodyReader(network, buffer, bodyStart, length - bodyStart, chunked ? -1 : Math.Max(contentLength, 0));
        return new LanHttpRequest(requestLine[0], path, query, contentLength, body, remoteAddress);
    }

    private static Dictionary<string, string> ParseQuery(string raw)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in raw.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var equals = pair.IndexOf('=', StringComparison.Ordinal);
            var key = Uri.UnescapeDataString(equals < 0 ? pair : pair[..equals]);
            var value = equals < 0 ? string.Empty : Uri.UnescapeDataString(pair[(equals + 1)..]);
            result[key] = value;
        }
        return result;
    }
}

/// <summary>
/// Corpo de requisição limitado por <c>Content-Length</c> ou decodificado de <c>chunked</c>. Primeiro consome os bytes já lidos junto com os
/// cabeçalhos e depois lê do socket com timeout de inatividade.
/// </summary>
internal sealed class LanBodyReader
{
    private static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(60);

    private readonly Stream _network;
    private readonly byte[] _prefix;
    private readonly int _prefixEnd;
    private int _prefixPosition;
    private long _remaining;
    private long _chunkLeft;
    private bool _chunkOpen;
    private bool _ended;

    /// <param name="length">Tamanho do corpo, ou <c>-1</c> quando vem em <c>chunked</c>.</param>
    public LanBodyReader(Stream network, byte[] prefix, int prefixStart, int prefixCount, long length)
    {
        _network = network;
        _prefix = prefix;
        _prefixPosition = prefixStart;
        _prefixEnd = prefixStart + prefixCount;
        _remaining = length;
    }

    public bool IsChunked => _remaining < 0;

    public async ValueTask<int> ReadAsync(Memory<byte> destination, CancellationToken ct)
    {
        if (destination.IsEmpty)
            return 0;
        if (IsChunked)
            return await ReadChunkedAsync(destination, ct).ConfigureAwait(false);
        if (_remaining == 0)
            return 0;

        var read = await ReadRawAsync(destination[..(int)Math.Min(destination.Length, _remaining)], ct).ConfigureAwait(false);
        _remaining -= read;
        return read;
    }

    private async ValueTask<int> ReadChunkedAsync(Memory<byte> destination, CancellationToken ct)
    {
        if (_ended)
            return 0;

        if (_chunkLeft == 0)
        {
            if (_chunkOpen && (await ReadLineAsync(ct).ConfigureAwait(false)).Length != 0)
                throw new LanHttpException(400, "chunk inválido");

            var line = await ReadLineAsync(ct).ConfigureAwait(false);
            var size = line.Split(';')[0].Trim();
            if (!long.TryParse(size, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out _chunkLeft) || _chunkLeft < 0)
                throw new LanHttpException(400, "tamanho de chunk inválido");
            _chunkOpen = true;

            if (_chunkLeft == 0)
            {
                // Trailers, se houver, até a linha vazia final.
                for (var i = 0; (await ReadLineAsync(ct).ConfigureAwait(false)).Length != 0; i++)
                {
                    if (i == 32)
                        throw new LanHttpException(400, "trailers demais");
                }

                _ended = true;
                return 0;
            }
        }

        var read = await ReadRawAsync(destination[..(int)Math.Min(destination.Length, _chunkLeft)], ct).ConfigureAwait(false);
        _chunkLeft -= read;
        return read;
    }

    private async ValueTask<string> ReadLineAsync(CancellationToken ct)
    {
        var line = new StringBuilder();
        var one = new byte[1];
        while (true)
        {
            await ReadRawAsync(one, ct).ConfigureAwait(false);
            if (one[0] == '\n')
                return line.ToString().TrimEnd('\r');
            if (line.Length == 256)
                throw new LanHttpException(400, "linha de chunk longa demais");
            line.Append((char)one[0]);
        }
    }

    private async ValueTask<int> ReadRawAsync(Memory<byte> destination, CancellationToken ct)
    {
        var limit = destination.Length;
        if (_prefixPosition < _prefixEnd)
        {
            var fromPrefix = Math.Min(limit, _prefixEnd - _prefixPosition);
            _prefix.AsMemory(_prefixPosition, fromPrefix).CopyTo(destination);
            _prefixPosition += fromPrefix;
            return fromPrefix;
        }

        int read;
        using (var idle = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            idle.CancelAfter(IdleTimeout);
            try
            {
                read = await _network.ReadAsync(destination[..limit], idle.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new LanHttpException(408, "tempo esgotado aguardando o corpo");
            }
        }

        if (read == 0)
            throw new EndOfStreamException("corpo incompleto");

        return read;
    }

    /// <summary>Lê o corpo inteiro para a memória; só usado para mensagens de controle pequenas.</summary>
    public async Task<byte[]> ReadAllAsync(int maxBytes, CancellationToken ct)
    {
        if (_remaining > maxBytes)
            throw new LanHttpException(413, "corpo grande demais");

        using var bytes = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = await ReadAsync(chunk, ct).ConfigureAwait(false)) > 0)
        {
            if (bytes.Length + read > maxBytes)
                throw new LanHttpException(413, "corpo grande demais");
            bytes.Write(chunk, 0, read);
        }

        return bytes.ToArray();
    }

    /// <summary>Descarta o corpo pendente (até <paramref name="maxBytes"/>) para não fechar o socket com dados não lidos.</summary>
    public async Task DiscardAsync(long maxBytes, CancellationToken ct)
    {
        if (_remaining > maxBytes)
            return;

        var scratch = new byte[8192];
        var total = 0L;
        int read;
        while (total <= maxBytes && (read = await ReadAsync(scratch, ct).ConfigureAwait(false)) > 0)
            total += read;
    }
}
