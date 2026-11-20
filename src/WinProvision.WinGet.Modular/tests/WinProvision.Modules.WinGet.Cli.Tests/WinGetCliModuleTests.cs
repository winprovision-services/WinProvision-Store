using WinProvision.Modules.WinGet.Cli;
using WinProvision.Packages.Contracts;
using Xunit;

namespace WinProvision.Modules.WinGet.Cli.Tests;

public sealed class WinGetCliModuleTests
{
    [Fact]
    public void Module_declares_documented_operations_and_does_not_default_unknown_operations()
    {
        var process = new FakeProcess();
        var module = new WinGetCliModule(process);

        Assert.Contains(module.Descriptor.Operations, item => item.Operation == PackageOperation.Search);
        Assert.Contains(module.Descriptor.Operations, item => item.Operation == PackageOperation.Repair);
        Assert.Equal(20, module.Descriptor.Operations.Count);
    }

    [Fact]
    public async Task Unsupported_option_is_returned_without_starting_a_process()
    {
        var process = new FakeProcess();
        var module = new WinGetCliModule(process);

        PackageOperationResult result = await module.ExecuteAsync(
            new PackageOperationRequest(PackageOperation.Search, Query: "query.synthetic", Options: [new("installer-path", "synthetic")]),
            null, CancellationToken.None);

        Assert.Equal(PackageResultCategory.UnsupportedOption, result.Category);
        Assert.Equal(0, process.CallCount);
    }

    [Fact]
    public async Task Install_builds_argument_tokens_from_synthetic_request_values()
    {
        var process = new FakeProcess();
        var module = new WinGetCliModule(process);
        var request = new PackageOperationRequest(PackageOperation.Install, PackageId: "pkg.synthetic.example",
            Options: [new("scope", "user"), new("silent", "true")]);

        PackageOperationResult result = await module.ExecuteAsync(request, null, CancellationToken.None);

        Assert.Equal(PackageResultCategory.Success, result.Category);
        Assert.Equal(new[] { "install", "--id", "pkg.synthetic.example", "--scope", "user", "--silent" }, process.LastArguments);
    }

    [Fact]
    public async Task Every_official_return_code_is_mapped_and_preserved()
    {
        var process = new FakeProcess();
        var module = new WinGetCliModule(process);

        foreach (WinGetCliModule.ReturnCodeEntry code in module.DocumentedReturnCodes)
        {
            process.ExitCode = checked((int)code.Decimal);
            PackageOperationResult result = await module.ExecuteAsync(
                new PackageOperationRequest(PackageOperation.Help), null, CancellationToken.None);

            Assert.Equal(WinGetCliModule.ParseCategory(code.Category), result.Category);
            Assert.Equal(code.Decimal, result.RawCode?.Value);
            Assert.Equal(code.Symbol, result.RawCode?.Symbol);
        }

        Assert.Equal(202, module.DocumentedReturnCodes.Count);
    }

    [Fact]
    public async Task Unlisted_exit_code_is_unknown_with_raw_value()
    {
        var process = new FakeProcess { ExitCode = 123456789 };
        var module = new WinGetCliModule(process);

        PackageOperationResult result = await module.ExecuteAsync(
            new PackageOperationRequest(PackageOperation.Help), null, CancellationToken.None);

        Assert.Equal(PackageResultCategory.Unknown, result.Category);
        Assert.Equal(123456789, result.RawCode?.Value);
    }

    private sealed class FakeProcess : ICommandProcessPort
    {
        public int ExitCode { get; set; }
        public int CallCount { get; private set; }
        public IReadOnlyList<string> LastArguments { get; private set; } = Array.Empty<string>();

        public ValueTask<ProcessCommandResult> RunAsync(IReadOnlyList<string> arguments,
            IProgress<ProcessCommandProgress>? progress, CancellationToken cancellationToken)
        {
            CallCount++;
            LastArguments = arguments.ToArray();
            return ValueTask.FromResult(new ProcessCommandResult(ExitCode, "output.synthetic", "error.synthetic"));
        }
    }
}
