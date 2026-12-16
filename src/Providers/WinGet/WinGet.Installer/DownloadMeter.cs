// Progresso de download no formato do UniGetUI.PackageEngine.Operations.DownloadOperation — Copyright (c) 2025 Martí Climent — MIT License.
using System.Globalization;
using System.Text.RegularExpressions;
using WinProvision.Contracts.Operations;

namespace WinProvision.Providers.WinGet.Installer;

/// <summary>Lê "12.3 MB / 40 MB" da saída do winget e informa percentual, bytes e velocidade.</summary>
internal sealed partial class DownloadMeter(TimeProvider clock)
{
    private long _startTime;
    private long _startBytes = -1;

    public OperationProgress Read(string line)
    {
        var match = SizesPattern().Match(line);
        if (!match.Success
            || Bytes(match.Groups[1].Value, match.Groups[2].Value) is not { } done
            || Bytes(match.Groups[3].Value, match.Groups[4].Value) is not { } total
            || total <= 0)
        {
            return new OperationProgress("winget.download", Message: line);
        }

        if (_startBytes < 0 || done < _startBytes)
            (_startBytes, _startTime) = (done, clock.GetTimestamp());

        var seconds = clock.GetElapsedTime(_startTime).TotalSeconds;
        var speed = seconds >= 0.5 ? $" ({(done - _startBytes) / seconds / (1024 * 1024):0.0} MB/s)" : "";
        return new OperationProgress("winget.download", Math.Min(100, done * 100.0 / total),
            match.Value + speed, done, total);
    }

    private static long? Bytes(string number, string unit) =>
        double.TryParse(number.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? (long)(value * (unit.ToUpperInvariant() switch { "KB" => 1024d, "MB" => 1048576d, "GB" => 1073741824d, _ => 1d }))
            : null;

    [GeneratedRegex(@"(\d+(?:[.,]\d+)?)\s*([KMG]?B)\s*/\s*(\d+(?:[.,]\d+)?)\s*([KMG]?B)", RegexOptions.IgnoreCase)]
    private static partial Regex SizesPattern();
}
