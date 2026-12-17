using WinProvision.Contracts.Operations;

namespace WinProvision.Platform.LanDistribution;

/// <summary>Soma os bytes transferidos e avisa no máximo a cada 200 ms (sempre no último bloco).</summary>
internal sealed class LanProgress(IProgress<OperationProgress>? sink, string stage, long total)
{
    private const long IntervalMs = 200;

    private long _done;
    private long _last;

    public void Add(int bytes)
    {
        _done += bytes;
        var now = Environment.TickCount64;
        if (sink is null || bytes == 0 || (_done < total && now - _last < IntervalMs))
            return;

        _last = now;
        var percentage = total > 0 ? Math.Min(100, _done * 100d / total) : 100;
        sink.Report(new OperationProgress(stage, percentage, BytesProcessed: _done, TotalBytes: total));
    }
}

/// <summary>Repassa a leitura do arquivo enviado, contando os bytes. Não é dono do arquivo.</summary>
internal sealed class LanProgressStream(Stream inner, LanProgress progress) : Stream
{
    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => inner.Length;

    public override long Position
    {
        get => inner.Position;
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        var read = inner.Read(buffer, offset, count);
        progress.Add(read);
        return read;
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var read = await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        progress.Add(read);
        return read;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
