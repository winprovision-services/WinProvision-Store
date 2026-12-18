using System.Buffers;
using System.Security.Cryptography;

namespace WinProvision.Platform.LanDistribution;

/// <summary>
/// Escrita em streaming com verificação de SHA-256. Os dados vão para um arquivo <c>.part-*</c> (nome gerado, nunca
/// vindo do peer) e só são movidos para o nome final depois da verificação.
/// </summary>
internal static class LanFileStore
{
    public const int BufferSize = 81920;

    public static string CreatePartPath(string directory) => Path.Combine(directory, $".part-{Guid.NewGuid():N}");

    /// <summary>Copia exatamente <paramref name="expectedSize"/> bytes para <paramref name="partPath"/> e devolve o SHA-256 em hex minúsculo.</summary>
    public static async Task<string> CopyWithHashAsync(Func<Memory<byte>, CancellationToken, ValueTask<int>> read, string partPath, long expectedSize, CancellationToken ct)
    {
        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using (var target = new FileStream(partPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan))
        {
            var buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
            try
            {
                var remaining = expectedSize;
                while (remaining > 0)
                {
                    var want = (int)Math.Min(buffer.Length, remaining);
                    var received = await read(buffer.AsMemory(0, want), ct).ConfigureAwait(false);
                    if (received == 0)
                        throw new EndOfStreamException("corpo incompleto");

                    hasher.AppendData(buffer.AsSpan(0, received));
                    await target.WriteAsync(buffer.AsMemory(0, received), ct).ConfigureAwait(false);
                    remaining -= received;
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        return Convert.ToHexString(hasher.GetHashAndReset()).ToLowerInvariant();
    }

    /// <summary>Move o arquivo parcial para <paramref name="fileName"/>, acrescentando " (n)" se já existir.</summary>
    public static string MoveToUniqueTarget(string partPath, string directory, string fileName)
    {
        var fullDirectory = Path.GetFullPath(directory) + Path.DirectorySeparatorChar;
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var extension = Path.GetExtension(fileName);

        for (var i = 0; i < 10_000; i++)
        {
            var candidate = Path.GetFullPath(Path.Combine(directory, i == 0 ? fileName : $"{stem} ({i}){extension}"));
            if (!candidate.StartsWith(fullDirectory, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("destino fora da pasta de recebimento.");
            if (File.Exists(candidate))
                continue;

            File.Move(partPath, candidate); // não sobrescreve: lança se o nome surgir em corrida
            return candidate;
        }

        throw new IOException("não há nome de destino disponível.");
    }

    public static void DeleteQuiet(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
