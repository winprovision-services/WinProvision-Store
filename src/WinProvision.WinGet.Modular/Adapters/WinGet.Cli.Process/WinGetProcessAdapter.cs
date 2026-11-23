using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using WinProvision.Packages.Contracts;

namespace WinProvision.Adapters.WinGet.Cli.Process;

public sealed partial class WinGetProcessAdapter : ICommandProcessPort
{
    public async ValueTask<ProcessCommandResult> RunAsync(IReadOnlyList<string> arguments, string? structuredOutputPath,
        StructuredOutputKind structuredOutputKind,
        IProgress<ProcessCommandProgress>? progress, CancellationToken cancellationToken, JsonElement? inputData = null)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        cancellationToken.ThrowIfCancellationRequested();

        var startInfo = new ProcessStartInfo("winget.exe")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            RedirectStandardInput = inputData is not null,
            CreateNoWindow = true
        };
        foreach (string argument in arguments)
            startInfo.ArgumentList.Add(argument);

        using var process = new System.Diagnostics.Process { StartInfo = startInfo, EnableRaisingEvents = true };
        if (!process.Start())
            throw new InvalidOperationException("The WinGet process could not be started.");

        var standardOutput = new StringBuilder();
        var standardError = new StringBuilder();
        Task outputTask = ReadLinesAsync(process.StandardOutput, standardOutput, isError: false, progress, cancellationToken);
        Task errorTask = ReadLinesAsync(process.StandardError, standardError, isError: true, progress, cancellationToken);

        try
        {
            Task inputTask = inputData is { } input ? WriteInputAsync(process.StandardInput, input, cancellationToken) : Task.CompletedTask;
            await Task.WhenAll(process.WaitForExitAsync(cancellationToken), inputTask, outputTask, errorTask).ConfigureAwait(false);
            (JsonElement? structuredData, IReadOnlyList<StructuredJsonFile>? structuredFiles) =
                structuredOutputKind == StructuredOutputKind.JsonLines && process.ExitCode == 0
                    ? (ReadJsonLines(standardOutput.ToString()), null)
                : structuredOutputPath is null || structuredOutputKind == StructuredOutputKind.None
                    ? (null, null)
                    : await ReadStructuredOutputAsync(structuredOutputPath, structuredOutputKind, cancellationToken).ConfigureAwait(false);
            return new ProcessCommandResult(process.ExitCode, standardOutput.ToString(), standardError.ToString(),
                structuredData, structuredFiles);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
            throw;
        }
    }

    private static async Task WriteInputAsync(StreamWriter writer, JsonElement input, CancellationToken cancellationToken)
    {
        await using (writer)
            await writer.WriteAsync(input.GetRawText().AsMemory(), cancellationToken).ConfigureAwait(false);
    }

    private static JsonElement? ReadJsonLines(string output)
    {
        if (string.IsNullOrWhiteSpace(output)) return null;
        try
        {
            return JsonSerializer.Deserialize(output, ProcessJsonContext.Default.JsonElement);
        }
        catch (JsonException)
        {
            var rows = new List<JsonElement>();
            foreach (string line in output.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries))
                rows.Add(JsonSerializer.Deserialize(line, ProcessJsonContext.Default.JsonElement));
            return JsonSerializer.SerializeToElement(rows, ProcessJsonContext.Default.ListJsonElement);
        }
    }

    internal static async ValueTask<(JsonElement? Data, IReadOnlyList<StructuredJsonFile>? Files)> ReadStructuredOutputAsync(
        string path, StructuredOutputKind kind, CancellationToken cancellationToken)
    {
        if (kind == StructuredOutputKind.JsonFile)
        {
            if (!File.Exists(path)) return (null, null);
            await using FileStream output = File.OpenRead(path);
            JsonElement? data = await JsonSerializer.DeserializeAsync(output, ProcessJsonContext.Default.JsonElement,
                cancellationToken).ConfigureAwait(false);
            return (data, null);
        }
        if (kind != StructuredOutputKind.JsonDirectory || !Directory.Exists(path)) return (null, null);

        var files = new List<StructuredJsonFile>();
        foreach (string file in Directory.GetFiles(path, "*.json", SearchOption.AllDirectories)
                     .OrderBy(file => Path.GetRelativePath(path, file), StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            await using FileStream input = File.OpenRead(file);
            JsonElement data = (await JsonSerializer.DeserializeAsync(input, ProcessJsonContext.Default.JsonElement,
                cancellationToken).ConfigureAwait(false)).Clone();
            files.Add(new StructuredJsonFile(Path.GetRelativePath(path, file), data));
        }
        return (null, files);
    }

    private static async Task ReadLinesAsync(StreamReader reader, StringBuilder output, bool isError,
        IProgress<ProcessCommandProgress>? progress, CancellationToken cancellationToken, JsonElement? inputData = null)
    {
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            output.AppendLine(line);
            if (isError)
                progress?.Report(new ProcessCommandProgress(null, line));
            else
                progress?.Report(new ProcessCommandProgress(line, null));
        }
    }

    [JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
    [JsonSerializable(typeof(JsonElement))]
    [JsonSerializable(typeof(List<JsonElement>))]
    private sealed partial class ProcessJsonContext : JsonSerializerContext;
}
