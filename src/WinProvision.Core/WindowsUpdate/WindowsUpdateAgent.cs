// Scripts e leitura de resultado portados de UniGetUI.Extensions.Drivers (DriverScripts/DriverUpdateService) —
// Copyright (c) 2025 Martí Climent — MIT License. Ver THIRD-PARTY-NOTICES.md (BLOCO-63).
// API oficial: Windows Update Agent — https://learn.microsoft.com/windows/win32/api/wuapi/
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using WinProvision.Contracts.Extensions;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Diagnostics;
using WinProvision.Core.Elevation;
using WinProvision.Core.Process;

namespace WinProvision.Core.WindowsUpdate;

internal sealed record WuaPayload
{
    public List<WindowsUpdateItem>? Updates { get; init; }
    public List<WindowsUpdateItemResult>? Results { get; init; }
    public bool RebootRequired { get; init; }
    public string? Error { get; init; }
    public int HResult { get; init; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(WuaPayload))]
internal sealed partial class WuaJsonContext : JsonSerializerContext;

/// <summary>
/// Cliente do Windows Update Agent para um critério de <c>IUpdateSearcher::Search</c>. O COM roda em um
/// PowerShell efêmero (sem interop COM no processo, compatível com NativeAOT): nada fica residente.
/// A busca não exige administrador; a instalação passa pelo WinProvision Elevator.
/// </summary>
/// <param name="criteria">Critério de busca, por exemplo <c>IsInstalled=0 and Type='Driver' and IsHidden=0</c>.</param>
/// <param name="runner">Executor de processos compartilhado.</param>
/// <param name="elevation">Único caminho de elevação.</param>
/// <param name="details">PowerShell que redefine <c>Add-Details($update, $item)</c>, ou vazio.</param>
public sealed class WindowsUpdateAgent(
    string criteria,
    IProcessRunner runner,
    IElevationService elevation,
    string details = "")
{
    internal const string OutputMarker = "WINPROVISION-WUA:";

    private static readonly TimeSpan ScanTimeout = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan InstallTimeout = TimeSpan.FromHours(4);

    private static string PowerShellPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");

    private const string Prelude = """
        $ErrorActionPreference = 'Stop'
        $ProgressPreference = 'SilentlyContinue'
        function Emit($value) {
            $json = ConvertTo-Json -InputObject $value -Depth 5 -Compress
            $json = [regex]::Replace($json, '[^\x00-\x7F]', { param($m) '\u{0:x4}' -f [int][char]$m.Value })
            [Console]::Out.WriteLine('WINPROVISION-WUA:' + $json)
        }
        function Get-ComError($ex) {
            while ($ex.InnerException -and -not ($ex -is [System.Runtime.InteropServices.COMException])) { $ex = $ex.InnerException }
            return $ex
        }
        function Add-Details($update, $item) { }

        """;

    private const string SearchBody = """
        $session = New-Object -ComObject Microsoft.Update.Session
        $session.ClientApplicationID = 'WinProvision'
        $found = $session.CreateUpdateSearcher().Search($Criteria).Updates

        """;

    private const string ScanBody = """
        $updates = @()
        foreach ($update in $found) {
            $item = [ordered]@{
                id = [string]$update.Identity.UpdateID
                title = [string]$update.Title
                description = [string]$update.Description
                kb = (@($update.KBArticleIDs | ForEach-Object { "KB$_" }) -join ', ')
                severity = [string]$update.MsrcSeverity
                size = [int64]$update.MaxDownloadSize
                rebootBehavior = [int]$update.InstallationBehavior.RebootBehavior
                supportUrl = [string]$update.SupportUrl
                eulaAccepted = [bool]$update.EulaAccepted
                optional = [bool]$update.BrowseOnly
                categories = @($update.Categories | ForEach-Object { [string]$_.CategoryID })
            }
            Add-Details $update $item
            $updates += $item
        }
        $pending = $false
        try { $pending = [bool](New-Object -ComObject Microsoft.Update.SystemInfo).RebootRequired } catch { }
        Emit ([ordered]@{ updates = $updates; rebootRequired = $pending })
        """;

    private const string InstallBody = """
        $results = @()
        $seen = @{}
        $toDownload = New-Object -ComObject Microsoft.Update.UpdateColl
        foreach ($update in $found) {
            $id = [string]$update.Identity.UpdateID
            if ($Ids -notcontains $id) { continue }
            $seen[$id] = $true
            if (-not $update.EulaAccepted) { $results += [ordered]@{ id = $id; resultCode = 101 }; continue }
            [void]$toDownload.Add($update)
        }
        foreach ($id in $Ids) { if (-not $seen.ContainsKey($id)) { $results += [ordered]@{ id = $id; resultCode = 100 } } }
        $rebootRequired = $false
        if ($toDownload.Count -gt 0) {
            if ($session.CreateUpdateInstaller().IsBusy) { throw 'O Windows Update esta ocupado com outra instalacao.' }
            $downloader = $session.CreateUpdateDownloader()
            $downloader.Updates = $toDownload
            $download = $downloader.Download()
            $shared = New-Object -ComObject Microsoft.Update.UpdateColl
            $batches = @()
            for ($i = 0; $i -lt $toDownload.Count; $i++) {
                $update = $toDownload.Item($i)
                if (-not $update.IsDownloaded) {
                    $results += [ordered]@{ id = [string]$update.Identity.UpdateID; resultCode = 102; hResult = [int]$download.GetUpdateResult($i).HResult }
                } elseif ([int]$update.InstallationBehavior.Impact -eq 2) {
                    # Impacto 2: exige instalacao exclusiva.
                    $alone = New-Object -ComObject Microsoft.Update.UpdateColl
                    [void]$alone.Add($update)
                    $batches += ,$alone
                } else {
                    [void]$shared.Add($update)
                }
            }
            if ($shared.Count -gt 0) { $batches = @(,$shared) + $batches }
            foreach ($batch in $batches) {
                try {
                    $installer = $session.CreateUpdateInstaller()
                    $installer.Updates = $batch
                    try { $installer.ForceQuiet = $true } catch { }
                    $install = $installer.Install()
                    if ($install.RebootRequired) { $rebootRequired = $true }
                    for ($i = 0; $i -lt $batch.Count; $i++) {
                        $one = $install.GetUpdateResult($i)
                        $results += [ordered]@{ id = [string]$batch.Item($i).Identity.UpdateID; resultCode = [int]$one.ResultCode; hResult = [int]$one.HResult; rebootRequired = [bool]$one.RebootRequired }
                    }
                } catch {
                    $failure = Get-ComError $_.Exception
                    for ($i = 0; $i -lt $batch.Count; $i++) {
                        $results += [ordered]@{ id = [string]$batch.Item($i).Identity.UpdateID; resultCode = 4; hResult = [int]$failure.HResult }
                    }
                }
            }
        }
        Emit ([ordered]@{ results = $results; rebootRequired = $rebootRequired })
        """;

    internal string BuildScanScript() => Build("", ScanBody);

    internal string BuildInstallScript(IEnumerable<string> updateIds)
    {
        // Só GUIDs entram no script: nada vindo de fora vira código.
        var ids = updateIds.Select(id => $"'{Guid.Parse(id):D}'").ToList();
        if (ids.Count == 0)
            throw new ArgumentException("Nenhuma atualização informada.", nameof(updateIds));
        return Build($"$Ids = @({string.Join(", ", ids)})\n", InstallBody);
    }

    private string Build(string variables, string body) =>
        $"{Prelude}{details}\n$Criteria = '{criteria.Replace("'", "''", StringComparison.Ordinal)}'\n{variables}"
        + $"try {{\n{SearchBody}{body}\n}} catch {{\n    $ex = Get-ComError $_.Exception\n"
        + "    Emit ([ordered]@{ error = [string]$ex.Message; hResult = [int]$ex.HResult })\n}\n";

    public async Task<OperationResult<WindowsUpdateScan>> ScanAsync(CancellationToken cancellationToken = default)
    {
        var run = await RunAsync(PowerShellPath, Arguments(BuildScanScript()), ScanTimeout, cancellationToken)
            .ConfigureAwait(false);
        if (run.Value is not { } payload)
            return new OperationResult<WindowsUpdateScan>(run.Status, null, run.ErrorCode, run.Message, run.NativeExitCode);

        IReadOnlyList<WindowsUpdateItem> updates =
            [.. (payload.Updates ?? []).Where(update => update.Id.Length > 0).DistinctBy(update => update.Id)];
        return OperationResults.Ok(new WindowsUpdateScan(updates, payload.RebootRequired));
    }

    public async Task<OperationResult<WindowsUpdateInstallReport>> InstallAsync(IReadOnlyCollection<string> updateIds)
    {
        ArgumentNullException.ThrowIfNull(updateIds);
        if (updateIds.Count == 0)
            return OperationResults.Ok(new WindowsUpdateInstallReport([], false));

        var command = await elevation.PrepareAsync(PowerShellPath, Arguments(BuildInstallScript(updateIds)))
            .ConfigureAwait(false);
        if (command.Value is not { } elevated)
            return OperationResults.Fail<WindowsUpdateInstallReport>(command.ErrorCode, command.Message ?? "Elevação negada.");

        // Sem cancelamento: interromper uma instalação em andamento pode deixar o sistema inconsistente.
        var run = await RunAsync(elevated.FileName, elevated.Arguments, InstallTimeout, CancellationToken.None)
            .ConfigureAwait(false);
        if (run.Value is not { } payload)
            return new OperationResult<WindowsUpdateInstallReport>(run.Status, null, run.ErrorCode, run.Message, run.NativeExitCode);

        var results = payload.Results ?? [];
        return OperationResults.Ok(new WindowsUpdateInstallReport(
            results, payload.RebootRequired || results.Any(result => result.RebootRequired)));
    }

    private static string[] Arguments(string script) =>
    [
        "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass",
        "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(script)),
    ];

    private async Task<OperationResult<WuaPayload>> RunAsync(
        string fileName, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken)
    {
        try
        {
            var output = await runner.RunAsync(new ProcessRunOptions(fileName, arguments, Timeout: timeout), cancellationToken)
                .ConfigureAwait(false);
            return Parse(output);
        }
        catch (OperationCanceledException)
        {
            return OperationResults.Cancelled<WuaPayload>("Verificação cancelada.");
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return OperationResults.Fail<WuaPayload>(OperationErrorCode.ProcessLaunchFailed, ex.Message);
        }
    }

    internal static OperationResult<WuaPayload> Parse(ProcessRunResult output)
    {
        if (output.TimedOut)
            return OperationResults.Fail<WuaPayload>(OperationErrorCode.Timeout, "O Windows Update não respondeu no tempo limite.");

        var line = output.StandardOutput.Split('\n').Select(text => text.Trim())
            .LastOrDefault(text => text.StartsWith(OutputMarker, StringComparison.Ordinal));
        WuaPayload? payload = null;
        try
        {
            if (line is not null)
                payload = JsonSerializer.Deserialize(line[OutputMarker.Length..], WuaJsonContext.Default.WuaPayload);
        }
        catch (JsonException ex)
        {
            AppLog.Warn($"Resposta ilegível do Windows Update: {ex.Message}");
        }

        if (payload is null)
        {
            AppLog.Error($"Windows Update sem resultado (código {output.ExitCode}): {output.StandardError.Trim()}");
            return OperationResults.Fail<WuaPayload>(OperationErrorCode.ProcessNonZeroExit,
                "O Windows Update não devolveu um resultado. Verifique se a permissão de administrador foi concedida.",
                output.ExitCode);
        }

        if (payload.Error is null)
            return OperationResults.Ok(payload);

        var (code, hint) = Classify(payload.HResult);
        AppLog.Error($"Windows Update falhou com 0x{payload.HResult:X8}: {payload.Error}");
        return OperationResults.Fail<WuaPayload>(code, $"{hint ?? payload.Error} (0x{payload.HResult:X8})", payload.HResult);
    }

    private static (OperationErrorCode Code, string? Hint) Classify(int hResult) => unchecked((uint)hResult) switch
    {
        0x8024402C or 0x80072EE7 or 0x80072EFD or 0x80072EE2 or 0x80240438 or 0x8024401B =>
            (OperationErrorCode.NetworkUnavailable, "Sem acesso ao serviço Windows Update."),
        0x8024002E or 0x80240025 => (OperationErrorCode.NotSupported, "O Windows Update está desativado por política."),
        0x8024001E or 0x80070422 or 0x8024A000 => (OperationErrorCode.ProviderUnavailable, "O serviço Windows Update não está disponível."),
        0x80070005 or 0x80240044 => (OperationErrorCode.ElevationRequired, "Acesso negado pelo Windows Update."),
        _ => (OperationErrorCode.Unknown, null),
    };
}
