using WinProvision.Contracts.Git;
using WinProvision.Contracts.Operations;
using WinProvision.Extensions.GitRepositories.Operations;
using Xunit;

namespace WinProvision.Platform.Tests;

public sealed class GitCloneTests
{
    [Theory]
    [InlineData("https://github.com/a/Repo.git", true)]
    [InlineData("http://host.local/a/Repo", true)]
    [InlineData("ssh://git@host:22/a/Repo.git", true)]
    [InlineData("git@github.com:a/Repo.git", true)]
    [InlineData("--upload-pack=calc", false)]
    [InlineData("ext::sh -c calc", false)]
    [InlineData("file:///c:/x", false)]
    [InlineData("git@-oProxyCommand=x:a", false)]
    [InlineData("https://github.com/", false)]
    public void SoAceitaUrlsConhecidas(string url, bool valid) => Assert.Equal(valid, GitCloneOperation.IsValidUrl(url));

    [Fact]
    public void DestinoENomeDoRepositorioEPastaOcupadaERecusada()
    {
        var root = Directory.CreateTempSubdirectory("wp-git-plan-");
        try
        {
            var request = new GitCloneRequest("git@github.com:a/Repo.git", root.FullName);
            var plan = GitCloneOperation.Plan(request);
            Assert.True(plan.IsValid);
            Assert.Equal(Path.Combine(root.FullName, "Repo"), plan.Destination);

            Directory.CreateDirectory(plan.Destination!);
            Assert.Equal((true, true), (GitCloneOperation.Plan(request).IsValid, GitCloneOperation.Plan(request).DestinationExists));
            File.WriteAllText(Path.Combine(plan.Destination!, "x"), "");
            Assert.False(GitCloneOperation.Plan(request).IsValid);
            Assert.False(GitCloneOperation.Plan(request with { ParentFolder = "relativa" }).IsValid);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task ProgressoEReportadoECancelamentoApagaOParcial()
    {
        var root = Directory.CreateTempSubdirectory("wp-git-clone-");
        try
        {
            var destination = Path.Combine(root.FullName, "Repo");
            var runner = new FakeRunner((request, onLine) =>
            {
                Assert.Equal(["clone", "--progress", "--recurse-submodules", "--", "https://h/a/Repo.git", destination],
                    request.Arguments);
                Directory.CreateDirectory(Path.Combine(destination, ".git"));
                var file = Path.Combine(destination, ".git", "pack");
                File.WriteAllText(file, "x");
                File.SetAttributes(file, FileAttributes.ReadOnly);
                onLine(new("Receiving objects:  45% (9/20)", true));
                return OperationResults.Cancelled<int>();
            });
            var steps = new List<OperationProgress>();

            var result = await new GitCloneOperation(runner).CloneAsync(
                new("https://h/a/Repo.git", root.FullName, Submodules: true), new Inline(steps.Add));

            Assert.Equal(OperationStatus.Cancelled, result.Status);
            Assert.False(Directory.Exists(destination));
            Assert.Equal(("Receiving objects", 45d), (steps[0].Stage, steps[0].Percentage));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private sealed class Inline(Action<OperationProgress> report) : IProgress<OperationProgress>
    {
        public void Report(OperationProgress value) => report(value);
    }

    private sealed class FakeRunner(Func<GitProcessRequest, Action<GitOutputLine>, OperationResult<int>> run) : IGitProcessRunner
    {
        public Task<OperationResult<int>> RunAsync(GitProcessRequest request, Action<GitOutputLine>? onLine = null,
            CancellationToken cancellationToken = default) => Task.FromResult(run(request, onLine!));
    }
}
