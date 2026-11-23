using WinProvision.Modules.WinGet.Cli;
using WinProvision.Adapters.WinGet.Cli.Process;
using WinProvision.Orchestration.Packages.Execution;
using WinProvision.Orchestration.Packages.Fallback;
using WinProvision.Orchestration.Packages.Privilege;
using WinProvision.Orchestration.Packages.Selection;
using WinProvision.Packages.Contracts;
using System.Text.Json;
using Xunit;

namespace WinProvision.Modules.WinGet.Cli.Tests;

public sealed class WinGetCliModuleTests
{
    [Fact]
    public async Task Catalog_cause_requires_an_explicit_engine_treatment()
    {
        using var catalog = JsonDocument.Parse(File.ReadAllText(
            Path.Combine(AppContext.BaseDirectory, "winget-causas-v1.29.380.json")));
        foreach (JsonElement entry in catalog.RootElement.GetProperty("entries").EnumerateArray())
        {
            Assert.False(string.IsNullOrWhiteSpace(entry.GetProperty("emission").GetProperty("file").GetString()));
            Assert.True(entry.GetProperty("emission").GetProperty("line").GetInt32() > 0);
            if (entry.GetProperty("hresult").ValueKind == JsonValueKind.Null)
            {
                Assert.False(string.IsNullOrWhiteSpace(entry.GetProperty("observabilityLimit").GetString()));
                continue;
            }

            uint code = Convert.ToUInt32(entry.GetProperty("hresult").GetString(), 16);
            var expected = Enum.Parse<PackageResultCategory>(entry.GetProperty("expectedCategory").GetProperty("cli").GetString()!);
            Assert.NotEqual(PackageResultCategory.Unknown, expected);
            var module = new WinGetCliModule(new FakeProcess { ExitCode = unchecked((int)code) });
            foreach (var value in entry.GetProperty("operations").EnumerateArray())
            {
                var operation = Enum.Parse<PackageOperation>(value.GetString()!, ignoreCase: true);
                var result = await module.ExecuteAsync(new(operation, PackageId: "package.synthetic"),
                    null, CancellationToken.None);
                Assert.Equal(expected, result.Category);
                Assert.Equal(unchecked((int)code), result.RawCode?.Value);
            }
        }
    }


    [Fact]
    public void Module_declares_documented_operations_and_does_not_default_unknown_operations()
    {
        var process = new FakeProcess();
        var module = new WinGetCliModule(process);

        Assert.Contains(module.Descriptor.Operations, item => item.Operation == PackageOperation.Search);
        Assert.Contains(module.Descriptor.Operations, item => item.Operation == PackageOperation.Repair);
        Assert.Contains(module.Descriptor.Operations, item => item.Operation == PackageOperation.Dscv3);
        Assert.Contains(module.Descriptor.Operations, item => item.Operation == PackageOperation.Mcp);
        Assert.Equal(Enum.GetValues<PackageOperation>(), module.Descriptor.Operations.Select(item => item.Operation).Order());
        PackageOperationDescriptor settings = Assert.Single(module.Descriptor.Operations,
            item => item.Operation == PackageOperation.Settings);
        PackageActionDescriptor set = Assert.Single(settings.Actions!, item => item.Name == "set");
        Assert.Equal(new[] { "setting", "value" }, set.RequiredOptions.OrderBy(name => name));
        Assert.True(settings.Actions!.Count >= 3);
        Assert.Contains(module.Descriptor.Operations.Single(item => item.Operation == PackageOperation.Export).Options,
            option => option.Name == "output" && option.StructuredOutput == StructuredOutputKind.JsonFile);
        Assert.Contains(module.Descriptor.Operations.Single(item => item.Operation == PackageOperation.Dscv3).Options,
            option => option.Name == "output" && option.StructuredOutput == StructuredOutputKind.JsonDirectory);
        Assert.Equal(PackagePrivilegeRequirement.DoesNotRequireElevation,
            module.Descriptor.Operations.Single(item => item.Operation == PackageOperation.Search).PrivilegeRequirement);
        Assert.Equal(PackagePrivilegeRequirement.DependsOnRequest,
            module.Descriptor.Operations.Single(item => item.Operation == PackageOperation.Install).PrivilegeRequirement);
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

    public static IEnumerable<object[]> OfficialReturnCodes =>
        new WinGetCliModule(new FakeProcess()).DocumentedReturnCodes
            .Select(code => new object[] { checked((int)code.Decimal), code.Symbol, code.Category });

    [Fact]
    public void Official_return_code_table_is_nonempty()
    {
        Assert.NotEmpty(OfficialReturnCodes);
    }

    [Theory]
    [MemberData(nameof(OfficialReturnCodes))]
    public async Task Every_official_return_code_has_an_individual_mapping_case(int exitCode, string symbol, string category)
    {
        var process = new FakeProcess();
        var module = new WinGetCliModule(process);
        process.ExitCode = exitCode;
        PackageOperationResult result = await module.ExecuteAsync(
            new PackageOperationRequest(PackageOperation.Help), null, CancellationToken.None);

        Assert.Equal(WinGetCliModule.ParseCategory(category), result.Category);
        Assert.Equal(exitCode, result.RawCode?.Value);
        Assert.Equal(symbol, result.RawCode?.Symbol);
        var evidence = module.DocumentedReturnCodes.Single(entry => entry.Decimal == exitCode);
        Assert.False(string.IsNullOrWhiteSpace(evidence.Category));
        Assert.Equal(evidence.OperationStarted, result.OperationStarted);
        if (evidence.OperationStarted != PackageOperationStarted.Unknown)
        {
            Assert.NotNull(evidence.StageSource);
            Assert.NotNull(evidence.StageSymbol);
        }
    }

    [Theory]
    [InlineData(-1978335205, PackageResultCategory.PolicyBlocked, PackageOperationStarted.Unknown)]
    [InlineData(-1978335204, PackageResultCategory.PolicyBlocked, PackageOperationStarted.Unknown)]
    [InlineData(-1978335174, PackageResultCategory.PolicyBlocked, PackageOperationStarted.Unknown)]
    [InlineData(-1978335146, PackageResultCategory.PrivilegeContextProhibited, PackageOperationStarted.No)]
    [InlineData(-1978335107, PackageResultCategory.PrivilegeContextProhibited, PackageOperationStarted.Unknown)]
    [InlineData(-1978334961, PackageResultCategory.PolicyBlocked, PackageOperationStarted.Yes)]
    [InlineData(-1978334956, PackageResultCategory.NoApplicableUpgrade, PackageOperationStarted.Unknown)]
    public async Task Privilege_and_policy_results_preserve_proven_request_stage(
        int exitCode, PackageResultCategory category, PackageOperationStarted stage)
    {
        var module = new WinGetCliModule(new FakeProcess { ExitCode = exitCode });
        var request = new PackageOperationRequest(PackageOperation.Install, PackageId: "pkg.synthetic.example");
        PackageOperationResult result = await module.ExecuteAsync(request, null, CancellationToken.None);

        Assert.Equal(category, result.Category);
        Assert.Equal(stage, result.OperationStarted);
        Assert.Equal(exitCode, result.RawCode?.Value);
    }

    [Theory]
    [InlineData(PackageOperation.Install, 1, false, PackageOperationStarted.No)]
    [InlineData(PackageOperation.Upgrade, 1, false, PackageOperationStarted.No)]
    [InlineData(PackageOperation.Install, 2, false, PackageOperationStarted.Unknown)]
    [InlineData(PackageOperation.Upgrade, 2, false, PackageOperationStarted.Unknown)]
    [InlineData(PackageOperation.Upgrade, 0, true, PackageOperationStarted.Unknown)]
    [InlineData(PackageOperation.Uninstall, 1, false, PackageOperationStarted.Unknown)]
    [InlineData(PackageOperation.Source, 0, false, PackageOperationStarted.Unknown)]
    public async Task Admin_required_is_before_start_only_for_single_package_install_and_upgrade(
        PackageOperation operation, int packageCount, bool all, PackageOperationStarted expected)
    {
        const int exitCode = unchecked((int)0x8A150019);
        var process = new FakeProcess { ExitCode = exitCode };
        var module = new WinGetCliModule(process);
        string[] arguments = Enumerable.Range(1, packageCount).Select(index => $"package{index}.synthetic").ToArray();
        var request = new PackageOperationRequest(operation, Arguments: arguments,
            Action: operation == PackageOperation.Source ? "update" : null,
            Options: all ? [new("all", "true")] : []);

        PackageOperationResult result = await module.ExecuteAsync(request, null, CancellationToken.None);

        Assert.Equal(PackageResultCategory.PrivilegeInsufficient, result.Category);
        Assert.Equal(expected, result.OperationStarted);
        Assert.Equal(exitCode, result.RawCode?.Value);
    }

    [Theory]
    [InlineData(PackageOperation.Hash, "C:/synthetic.manifest", "hash", "--file", "C:/synthetic.manifest")]
    [InlineData(PackageOperation.Validate, "C:/synthetic.manifest", "validate", "--manifest", "C:/synthetic.manifest")]
    public async Task File_commands_use_documented_named_input_option(PackageOperation operation,
        string query, string command, string option, string path)
    {
        var process = new FakeProcess();
        var module = new WinGetCliModule(process);

        await module.ExecuteAsync(new PackageOperationRequest(operation, Query: query), null, CancellationToken.None);

        Assert.Equal(new[] { command, option, path }, process.LastArguments);
    }

    [Fact]
    public async Task Source_actions_reject_options_not_documented_for_the_selected_action()
    {
        var process = new FakeProcess();
        var module = new WinGetCliModule(process);

        PackageOperationResult result = await module.ExecuteAsync(new PackageOperationRequest(
            PackageOperation.Source, Action: "list", Options: [new("trust-level", "trusted")]),
            null, CancellationToken.None);

        Assert.Equal(PackageResultCategory.UnsupportedOption, result.Category);
        Assert.Equal(0, process.CallCount);
    }

    [Theory]
    [InlineData("set", "telemetry", "disabled", new[] { "settings", "set", "--setting", "telemetry", "--value", "disabled" })]
    [InlineData("reset", "telemetry", null, new[] { "settings", "reset", "--setting", "telemetry" })]
    public async Task Action_and_options_are_represented_by_the_general_request(string action, string first,
        string? second, string[] expected)
    {
        var process = new FakeProcess();
        var module = new WinGetCliModule(process);
        PackageOption[] options = second is null ? [new("setting", first)] : [new("setting", first), new("value", second)];

        PackageOperationResult result = await module.ExecuteAsync(new PackageOperationRequest(
            PackageOperation.Settings, Action: action, Options: options), null, CancellationToken.None);

        Assert.Equal(PackageResultCategory.Success, result.Category);
        Assert.Equal(expected, process.LastArguments);
    }

    [Fact]
    public async Task Settings_reset_all_uses_the_documented_alternative_requirement_group()
    {
        var process = new FakeProcess();
        var module = new WinGetCliModule(process);

        PackageOperationResult result = await module.ExecuteAsync(new PackageOperationRequest(
            PackageOperation.Settings, Action: "reset", Options: [new("all", "true")]), null, CancellationToken.None);

        Assert.Equal(PackageResultCategory.Success, result.Category);
        Assert.Equal(new[] { "settings", "reset", "--all" }, process.LastArguments);
    }

    [Fact]
    public async Task Pin_reset_accepts_the_documented_source_and_force_options()
    {
        var process = new FakeProcess();
        var module = new WinGetCliModule(process);

        PackageOperationResult result = await module.ExecuteAsync(new PackageOperationRequest(
            PackageOperation.Pin, Action: "reset", Source: "source.synthetic", Options: [new("force", "true")]),
            null, CancellationToken.None);

        Assert.Equal(PackageResultCategory.Success, result.Category);
        Assert.Equal(new[] { "pin", "reset", "--source", "source.synthetic", "--force" }, process.LastArguments);
    }

    [Theory]
    [InlineData(PackageOperation.Mcp, null, "enable", "disable")]
    [InlineData(PackageOperation.Dscv3, "package", "get", "set")]
    public async Task Descriptor_rejects_mutually_exclusive_action_options(
        PackageOperation operation, string? action, string first, string second)
    {
        var process = new FakeProcess();
        var module = new WinGetCliModule(process);

        PackageOperationResult result = await module.ExecuteAsync(new PackageOperationRequest(operation,
            Action: action, Options: [new(first, "true"), new(second, "true")]), null, CancellationToken.None);

        Assert.Equal(PackageResultCategory.InvalidRequest, result.Category);
        Assert.Equal(0, process.CallCount);
    }

    [Fact]
    public async Task Action_requires_options_declared_by_the_action_descriptor()
    {
        var process = new FakeProcess();
        var module = new WinGetCliModule(process);

        PackageOperationResult result = await module.ExecuteAsync(new PackageOperationRequest(
            PackageOperation.Settings, Action: "set"), null, CancellationToken.None);

        Assert.Equal(PackageResultCategory.InvalidRequest, result.Category);
        Assert.Equal(0, process.CallCount);
    }

    [Fact]
    public async Task Structured_output_path_is_passed_to_the_process_port_and_returned_as_json_data()
    {
        var process = new FakeProcess
        {
            StructuredData = JsonDocument.Parse("{\"Sources\":[]}").RootElement.Clone()
        };
        var module = new WinGetCliModule(process);

        PackageOperationResult result = await module.ExecuteAsync(new PackageOperationRequest(
            PackageOperation.Export, Options: [new("output", "C:/synthetic-output.json")]), null, CancellationToken.None);

        Assert.Equal("C:/synthetic-output.json", process.LastStructuredOutputPath);
        Assert.Equal(StructuredOutputKind.JsonFile, process.LastStructuredOutputKind);
        Assert.Equal(JsonValueKind.Object, result.StructuredData?.ValueKind);
        Assert.Equal("[]", result.StructuredData?.GetProperty("Sources").GetRawText());
    }

    [Fact]
    public async Task Dscv3_returns_structured_files_from_its_output_directory()
    {
        var process = new FakeProcess
        {
            StructuredFiles = [new StructuredJsonFile("resource.json",
                JsonDocument.Parse("{\"resource\":\"synthetic\"}").RootElement.Clone())]
        };
        var module = new WinGetCliModule(process);
        PackageOperationResult result = await module.ExecuteAsync(new PackageOperationRequest(
            PackageOperation.Dscv3, Options:
            [new("manifest", "true"), new("output", "C:/synthetic-output")]), null, CancellationToken.None);

        Assert.Equal(StructuredOutputKind.JsonDirectory, process.LastStructuredOutputKind);
        Assert.Equal("C:/synthetic-output", process.LastStructuredOutputPath);
        Assert.Equal("resource.json", Assert.Single(result.StructuredFiles!).RelativePath);
    }

    [Fact]
    public async Task Process_adapter_reads_structured_json_with_generated_metadata()
    {
        string path = Path.Combine(Path.GetTempPath(), $"winget-output-{Guid.NewGuid():N}.json");
        try
        {
            await File.WriteAllTextAsync(path, "{\"Items\":[{\"Id\":\"pkg.synthetic.example\"}]}");
            (JsonElement? result, _) = await WinGetProcessAdapter.ReadStructuredOutputAsync(path,
                StructuredOutputKind.JsonFile, CancellationToken.None);
            Assert.Equal("pkg.synthetic.example", result?.GetProperty("Items")[0].GetProperty("Id").GetString());
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Process_adapter_reads_all_json_files_in_a_structured_directory()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"winget-output-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        string nested = Path.Combine(directory, "subdir");
        Directory.CreateDirectory(nested);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "a.json"), "{\"kind\":\"first\"}");
            await File.WriteAllTextAsync(Path.Combine(nested, "b.json"), "{\"kind\":\"second\"}");
            (JsonElement? data, IReadOnlyList<StructuredJsonFile>? files) =
                await WinGetProcessAdapter.ReadStructuredOutputAsync(directory, StructuredOutputKind.JsonDirectory,
                    CancellationToken.None);
            Assert.Null(data);
            Assert.NotNull(files);
            Assert.Equal(new[] { "a.json", Path.Combine("subdir", "b.json") },
                files.Select(file => file.RelativePath));
            Assert.Equal(new[] { "first", "second" },
                files.Select(file => file.Data.GetProperty("kind").GetString()));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData(PackageOperation.Configure, "validate", "file", "C:/synthetic.configuration.dsc.yaml",
        new[] { "configure", "validate", "--file", "C:/synthetic.configuration.dsc.yaml" })]
    [InlineData(PackageOperation.Dscv3, "package", "get", "true",
        new[] { "dscv3", "package", "--get" })]
    [InlineData(PackageOperation.Mcp, null, "enable", "true", new[] { "mcp", "--enable" })]
    public async Task Documented_action_operations_build_tokens_from_general_request_fields(
        PackageOperation operation, string? action, string option, string value, string[] expected)
    {
        var process = new FakeProcess();
        var module = new WinGetCliModule(process);

        PackageOperationResult result = await module.ExecuteAsync(new PackageOperationRequest(
            operation, Action: action, Options: [new(option, value)]), null, CancellationToken.None);

        Assert.Equal(PackageResultCategory.Success, result.Category);
        Assert.Equal(expected, process.LastArguments);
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

    [Fact]
    public async Task Unstaged_process_port_failure_preserves_unknown_start()
    {
        var process = new FakeProcess { Failure = new InvalidOperationException("synthetic process start failure") };
        var module = new WinGetCliModule(process);
        PackageOperationResult result = await module.ExecuteAsync(
            new PackageOperationRequest(PackageOperation.Search, Query: "query.synthetic"), null, CancellationToken.None);
        Assert.Equal(PackageResultCategory.EngineFailure, result.Category);
        Assert.Equal(PackageOperationStarted.Unknown, result.OperationStarted);
    }

    [Fact]
    public async Task Cli_dynamic_privilege_preflight_remains_unknown_without_documented_structured_preflight()
    {
        var process = new FakeProcess();
        var module = new WinGetCliModule(process);
        PackageOperationRequirements requirements = await module.EvaluateRequirementsAsync(
            new PackageOperationRequest(PackageOperation.Install, PackageId: "pkg.synthetic.example"), CancellationToken.None);
        Assert.Equal(PackageOperationEffect.ChangesState, requirements.Effect);
        Assert.Equal(PackagePrivilegeRequirement.Unknown, requirements.PrivilegeRequirement);
        Assert.Equal(0, process.CallCount);
    }

    [Theory]
    [InlineData(PackageOperation.Version, "--version", false)]
    [InlineData(PackageOperation.Version, "--version", true)]
    [InlineData(PackageOperation.Info, "--info", false)]
    [InlineData(PackageOperation.Info, "--info", true)]
    public async Task Engine_information_preserves_version_without_requiring_a_localized_title(PackageOperation operation, string argument, bool hasChannel)
    {
        var version = new Version(3, 2, 1);
        string? channel = hasChannel ? "preview" : null;
        string suffix = channel is null ? string.Empty : $"-{channel}";
        string title = operation == PackageOperation.Info ? $"{Guid.NewGuid()} " : string.Empty;
        var process = new FakeProcess { StandardOutput = $"{title}v{version}{suffix}{Environment.NewLine}" };
        var module = new WinGetCliModule(process);

        PackageOperationResult result = await module.ExecuteAsync(
            new PackageOperationRequest(operation), null, CancellationToken.None);

        Assert.Equal([argument], process.LastArguments);
        Assert.Equal(PackageResultCategory.Success, result.Category);
        Assert.Equal(new PackageEngineInformation(version, channel), result.EngineInformation);
    }

    [Theory]
    [InlineData(PackageOperation.Info, null, "--info")]
    [InlineData(PackageOperation.Source, "list", "source")]
    [InlineData(PackageOperation.Search, null, "search")]
    [InlineData(PackageOperation.Show, null, "show")]
    [InlineData(PackageOperation.List, null, "list")]
    [InlineData(PackageOperation.Export, null, "export")]
    [InlineData(PackageOperation.Hash, null, "hash")]
    [InlineData(PackageOperation.Validate, null, "validate")]
    [InlineData(PackageOperation.Features, null, "features")]
    public async Task Read_descriptor_matches_command_and_declares_first_stable_version(
        PackageOperation operation, string? action, string command)
    {
        var process = new FakeProcess();
        var module = new WinGetCliModule(process);
        PackageOperationDescriptor descriptor = module.Descriptor.Operations.Single(item => item.Operation == operation);
        PackageOption[] required = descriptor.Options.Where(option => option.Required)
            .Select(option => new PackageOption(option.Name, Path.GetRandomFileName())).ToArray();

        PackageOperationResult result = await module.ExecuteAsync(
            new PackageOperationRequest(operation, Action: action, Options: required), null, CancellationToken.None);

        Assert.Equal(PackageResultCategory.Success, result.Category);
        Assert.Equal(command, process.LastArguments[0]);
        Assert.Equal(new Version(1, 0, 11451), descriptor.SinceVersion);
        if (action is not null)
        {
            Assert.Equal(action, process.LastArguments[1]);
            var actionDescriptor = Assert.Single(descriptor.Actions!, item => item.Name == action);
            Assert.Equal(descriptor.SinceVersion, actionDescriptor.SinceVersion);
            Assert.Equal(PackageOperationEffect.ReadOnly, actionDescriptor.Effect);
        }
    }

    [Fact]
    public async Task List_passes_documented_repeatable_sort_options_in_order()
    {
        var process = new FakeProcess();
        var module = new WinGetCliModule(process);
        PackageOperationResult result = await module.ExecuteAsync(
            new PackageOperationRequest(PackageOperation.List, Options: [new("sort", "name"), new("sort", "id")]),
            null, CancellationToken.None);

        Assert.Equal(PackageResultCategory.Success, result.Category);
        Assert.Equal(["list", "--sort", "name", "--sort", "id"], process.LastArguments);
    }

    [Fact]
    public async Task Export_requires_output_before_starting_the_process()
    {
        var process = new FakeProcess();
        var module = new WinGetCliModule(process);
        PackageOperationResult result = await module.ExecuteAsync(
            new PackageOperationRequest(PackageOperation.Export), null, CancellationToken.None);

        Assert.Equal(PackageMessageKey.RequiredOptionMissing, result.DiagnosticKey);
        Assert.Equal(0, process.CallCount);
    }

    [Fact]
    public async Task Return_code_table_covers_every_code_in_the_pinned_official_document()
    {
        var process = new FakeProcess();
        var module = new WinGetCliModule(process);
        using Stream fixture = typeof(WinGetCliModuleTests).Assembly.GetManifestResourceStream(
            $"{typeof(WinGetCliModuleTests).Namespace}.OfficialReturnCodes.tsv")!;
        using var reader = new StreamReader(fixture);
        Assert.StartsWith("# https://raw.githubusercontent.com/microsoft/winget-cli/", await reader.ReadLineAsync());
        var official = new HashSet<int>();
        while (await reader.ReadLineAsync() is { } row)
        {
            string[] fields = row.Split('\t');
            process.ExitCode = int.Parse(fields[0], System.Globalization.CultureInfo.InvariantCulture);
            Assert.True(official.Add(process.ExitCode));
            PackageOperationResult result = await module.ExecuteAsync(
                new(PackageOperation.Search), null, CancellationToken.None);
            Assert.Equal(new RawResultCode(RawResultDomain.ProcessExitCode, process.ExitCode, fields[1]), result.RawCode);
        }

        Assert.NotEmpty(official);
        Assert.True(official.SetEquals(module.DocumentedReturnCodes.Select(entry => (int)entry.Decimal)));
    }

    [Theory]
    [InlineData("set", 2)]
    [InlineData("reset", 1)]
    public async Task Settings_accepts_official_positional_arguments_and_declares_privilege(string action, int count)
    {
        string[] arguments = Enumerable.Range(0, count).Select(_ => Guid.NewGuid().ToString()).ToArray();
        var process = new FakeProcess();
        var module = new WinGetCliModule(process);
        var request = new PackageOperationRequest(PackageOperation.Settings, Action: action, Arguments: arguments);

        PackageOperationRequirements requirements = await module.EvaluateRequirementsAsync(request, CancellationToken.None);
        PackageOperationResult result = await module.ExecuteAsync(request, null, CancellationToken.None);

        Assert.Equal(PackagePrivilegeRequirement.RequiresElevation, requirements.PrivilegeRequirement);
        Assert.Equal(PackageOperationEffect.ChangesState, requirements.Effect);
        Assert.Equal(PackageResultCategory.Success, result.Category);
        Assert.Equal(["settings", action, .. arguments], process.LastArguments);
    }

    [Fact]
    public async Task Edit_source_takes_a_value_for_explicit()
    {
        var process = new FakeProcess();
        var module = new WinGetCliModule(process);
        string source = Guid.NewGuid().ToString();
        var request = new PackageOperationRequest(PackageOperation.Source, Action: "edit",
            Options: [new("name", source), new("explicit", "false")]);

        PackageOperationResult result = await module.ExecuteAsync(request, null, CancellationToken.None);

        Assert.Equal(PackageResultCategory.Success, result.Category);
        Assert.Equal(["source", "edit", "--name", source, "--explicit", "false"], process.LastArguments);
    }

    [Theory]
    [InlineData(PackageOperation.Error, "error", null, "input")]
    [InlineData(PackageOperation.Complete, "complete", null, "word commandline position")]
    [InlineData(PackageOperation.Experimental, "experimental", null, "")]
    [InlineData(PackageOperation.Font, "font", "list", "family")]
    [InlineData(PackageOperation.Resume, "resume", null, "resume-id")]
    public async Task Additional_root_commands_use_the_pinned_argument_contract(
        PackageOperation operation, string command, string? action, string optionNames)
    {
        var process = new FakeProcess();
        var module = new WinGetCliModule(process);
        PackageOption[] options = optionNames.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(name => new PackageOption(name, Guid.NewGuid().ToString())).ToArray();
        var request = new PackageOperationRequest(operation, Action: action, Options: options);

        PackageOperationResult result = await module.ExecuteAsync(request, null, CancellationToken.None);

        Assert.Equal(PackageResultCategory.Success, result.Category);
        string[] expected = [command, .. action is null ? [] : new[] { action },
            .. options.SelectMany(option => new[] { $"--{option.Name}", option.Value })];
        Assert.Equal(expected, process.LastArguments);
    }

    [Fact]
    public async Task Dscv3_passes_input_and_requests_structured_stdout()
    {
        var process = new FakeProcess();
        var module = new WinGetCliModule(process);
        JsonElement input = JsonDocument.Parse("{}").RootElement.Clone();
        var request = new PackageOperationRequest(PackageOperation.Dscv3, Action: "package",
            Options: [new("get", "true")], InputData: input);

        PackageOperationResult result = await module.ExecuteAsync(request, null, CancellationToken.None);

        Assert.Equal(PackageResultCategory.Success, result.Category);
        Assert.Equal(input.GetRawText(), process.LastInput?.GetRawText());
        Assert.Equal(StructuredOutputKind.JsonLines, process.LastStructuredOutputKind);
    }

    [Theory]
    [InlineData(PackageOperation.Install, "install")]
    [InlineData(PackageOperation.Upgrade, "upgrade")]
    [InlineData(PackageOperation.Uninstall, "uninstall")]
    public async Task Mutation_commands_preserve_multiple_positional_queries(PackageOperation operation, string command)
    {
        var process = new FakeProcess();
        var module = new WinGetCliModule(process);
        string[] queries = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid().ToString()).ToArray();

        PackageOperationResult result = await module.ExecuteAsync(
            new(operation, Query: queries[0], Arguments: queries[1..]), null, CancellationToken.None);

        Assert.Equal(PackageResultCategory.Success, result.Category);
        Assert.Equal([command, .. queries], process.LastArguments);
    }

    [Theory]
    [InlineData(PackageOperation.Install, "install")]
    [InlineData(PackageOperation.Upgrade, "upgrade")]
    public async Task D4_elevated_retry_has_no_resume_or_checkpoint_arguments(PackageOperation operation, string command)
    {
        var normal = new FakeProcess { ExitCode = unchecked((int)0x8A150019) };
        var elevated = new FakeProcess();
        var ports = new RetryPorts(new WinGetCliModule(normal), new WinGetCliModule(elevated));
        var coordinator = new PackageCoordinator(ports, ports, ports, ports, new PackageFallbackPolicy(),
            ["synthetic"], engineInformation: ports);

        var result = await coordinator.ExecuteAsync(new(operation, Arguments: ["pkg.synthetic.example"]), null,
            CancellationToken.None);

        Assert.Equal(PackageResultCategory.Success, result.Result?.Category);
        Assert.Equal(1, normal.CallCount);
        Assert.Equal(1, elevated.CallCount);
        // Exact argv also rejects resume, checkpoint flags, aliases, and any checkpoint ID.
        Assert.Equal(new[] { command, "pkg.synthetic.example", "--source", "winget" }, elevated.LastArguments);
    }

    private sealed class RetryPorts(WinGetCliModule normal, WinGetCliModule elevated, bool simulateComFailure = false)
        : IPackageDescriptorReader, IPackageModuleInvoker, IPackageScopePolicy, IPackageExecutionPort, IPackageEngineInformationReader
    {
        public string? ComSource { get; private set; }

        public ValueTask<IReadOnlyList<PackageModuleRegistration>> ReadAsync(PackageOperation operation,
            CancellationToken cancellationToken) =>
            ValueTask.FromResult<IReadOnlyList<PackageModuleRegistration>>(simulateComFailure
                ? [new("com", normal.Descriptor, AllowInfrastructureFallback: true), new("cli", normal.Descriptor)]
                : [new("synthetic", normal.Descriptor)]);

        public ValueTask<PackageEngineInformation?> ReadAsync(string registrationKey, PackageEngineTarget? target,
            CancellationToken cancellationToken) =>
            ValueTask.FromResult<PackageEngineInformation?>(new(new Version(1, 29, 380)));

        public ValueTask<PackageOperationRequirements> EvaluateRequirementsAsync(string registrationKey,
            PackageOperationRequest request, CancellationToken cancellationToken) =>
            normal.EvaluateRequirementsAsync(request, cancellationToken);

        public ValueTask<PackageOperationResult> ExecuteAsync(string registrationKey, PackageOperationRequest request,
            IProgress<PackageProgress>? progress, CancellationToken cancellationToken)
        {
            if (registrationKey != "com")
                return normal.ExecuteAsync(request, progress, cancellationToken);
            ComSource = request.Source;
            return ValueTask.FromResult(new PackageOperationResult(PackageResultCategory.EngineFailure,
                OperationStarted: PackageOperationStarted.No));
        }

        public ValueTask<bool> RequiresElevationAsync(PackageOperationRequest request, PackageInstallerDescriptor? installer,
            CancellationToken cancellationToken) => ValueTask.FromResult(false);

        public async ValueTask<PackageExecutionResponse> ExecuteAsync(PackageExecutionRequest request,
            IProgress<PackageExecutionProgress>? progress, CancellationToken cancellationToken) =>
            new(request.CorrelationId, await elevated.ExecuteAsync(request.Operation, null, cancellationToken));
    }

    [Theory]
    [InlineData(1, null, false, PackageResultCategory.Success)]
    [InlineData(2, null, false, PackageResultCategory.AmbiguousMatch)]
    [InlineData(2, "second.synthetic", false, PackageResultCategory.Success)]
    [InlineData(2, "second.synthetic", true, PackageResultCategory.Success)]
    [InlineData(2, null, true, PackageResultCategory.Success)]
    public async Task Install_uses_requested_source_and_returns_ambiguous_candidates(
        int sources, string? source, bool fallback, PackageResultCategory expected)
    {
        const string id = "package.synthetic";
        var request = new PackageOperationRequest(PackageOperation.Install, PackageId: id, Source: source);
        var process = new SourceAwareProcess(sources, id);
        var cli = new WinGetCliModule(process);
        PackageOperationResult result;
        string? expectedSource = source ?? (fallback ? "winget" : null);
        if (fallback)
        {
            var ports = new RetryPorts(cli, cli, simulateComFailure: true);
            var coordinator = new PackageCoordinator(ports, ports, ports, ports, new PackageFallbackPolicy(),
                ["com", "cli"], engineInformation: ports);
            PackageCoordinatorResult outcome = await coordinator.ExecuteAsync(request, null, CancellationToken.None);
            Assert.Equal("cli", outcome.RegistrationKey);
            Assert.Equal(expectedSource, ports.ComSource);
            result = Assert.IsType<PackageOperationResult>(outcome.Result);
        }
        else
        {
            result = await cli.ExecuteAsync(request, null, CancellationToken.None);
        }

        Assert.Equal(expected, result.Category);
        Assert.Equal(expectedSource, process.ReceivedSource);
        if (expected == PackageResultCategory.AmbiguousMatch)
        {
            Assert.Equal(unchecked((int)0x8A150016), result.RawCode?.Value);
            JsonElement[] candidates = result.StructuredData!.Value.EnumerateArray().ToArray();
            Assert.Equal(new[] { "winget", "second.synthetic" },
                candidates.Select(row => row.GetProperty("Source").GetString()));
            Assert.All(candidates, row =>
            {
                Assert.Equal("Synthetic Package", row.GetProperty("Name").GetString());
                Assert.Equal(id, row.GetProperty("Id").GetString());
            });
        }
    }

    [Theory]
    [InlineData("Nome                 ID                Origem")]
    [InlineData("Name                 ID                Source")]
    public async Task Candidate_display_ignores_language_and_progress(string header)
    {
        const string id = "package.synthetic";
        var process = new FakeProcess
        {
            ExitCode = unchecked((int)0x8A150016),
            StandardOutput = $"-\r\\\r  50%\r\n{header}\n----------------------------------------------\n" +
                $"Aplicação de teste  {id} one.synthetic\n" +
                $"Aplicação de teste  {id} two.synthetic\n"
        };

        var result = await new WinGetCliModule(process).ExecuteAsync(
            new(PackageOperation.Install, PackageId: id), null, CancellationToken.None);

        Assert.Equal(PackageResultCategory.AmbiguousMatch, result.Category);
        Assert.Equal(new[] { "one.synthetic", "two.synthetic" },
            result.StructuredData!.Value.EnumerateArray().Select(row => row.GetProperty("Source").GetString()));
    }

    private sealed class SourceAwareProcess(int sources, string id) : ICommandProcessPort
    {
        public string? ReceivedSource { get; private set; }

        public ValueTask<ProcessCommandResult> RunAsync(IReadOnlyList<string> arguments, string? structuredOutputPath,
            StructuredOutputKind structuredOutputKind, IProgress<ProcessCommandProgress>? progress,
            CancellationToken cancellationToken, JsonElement? inputData = null)
        {
            int sourceIndex = Array.IndexOf(arguments.ToArray(), "--source");
            ReceivedSource = sourceIndex >= 0 ? arguments[sourceIndex + 1] : null;
            return ValueTask.FromResult(sources > 1 && ReceivedSource is null
                ? new ProcessCommandResult(unchecked((int)0x8A150016),
                    $"Nome              ID                Origem\n------------------------------------------------\n" +
                    $"Synthetic Package {id} winget\nSynthetic Package {id} second.synthetic\n", "")
                : new ProcessCommandResult(0, "", ""));
        }
    }

    private sealed class FakeProcess : ICommandProcessPort
    {
        public int ExitCode { get; set; }
        public string StandardOutput { get; set; } = "output.synthetic";
        public JsonElement? StructuredData { get; set; }
        public IReadOnlyList<StructuredJsonFile>? StructuredFiles { get; set; }
        public int CallCount { get; private set; }
        public IReadOnlyList<string> LastArguments { get; private set; } = Array.Empty<string>();
        public string? LastStructuredOutputPath { get; private set; }
        public StructuredOutputKind LastStructuredOutputKind { get; private set; }
        public JsonElement? LastInput { get; private set; }
        public Exception? Failure { get; set; }

        public ValueTask<ProcessCommandResult> RunAsync(IReadOnlyList<string> arguments, string? structuredOutputPath,
            StructuredOutputKind structuredOutputKind,
            IProgress<ProcessCommandProgress>? progress, CancellationToken cancellationToken, JsonElement? inputData = null)
        {
            if (Failure is not null) throw Failure;
            CallCount++;
            LastArguments = arguments.ToArray();
            LastStructuredOutputPath = structuredOutputPath;
            LastStructuredOutputKind = structuredOutputKind;
            LastInput = inputData;
            return ValueTask.FromResult(new ProcessCommandResult(ExitCode, StandardOutput, "error.synthetic",
                StructuredData, StructuredFiles));
        }
    }
}
