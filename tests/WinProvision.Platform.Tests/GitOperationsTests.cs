using WinProvision.Contracts.Git;
using WinProvision.Contracts.Operations;
using WinProvision.Extensions.GitRepositories;
using WinProvision.Extensions.GitRepositories.Operations;
using Xunit;

namespace WinProvision.Platform.Tests;

public sealed class GitOperationsTests
{
    [Fact]
    public void StatusPorcelainV2ViraResumo()
    {
        const string output = """
            # branch.oid abc
            # branch.head feat/x
            # branch.upstream origin/feat/x
            # branch.ab +2 -1
            1 .M N... 100644 100644 100644 a b src/com espaço.cs
            1 A. N... 000000 100644 100644 a b novo.json
            2 R. N... 100644 100644 100644 a b R100 depois.txt	antes.txt
            u UU N... 100644 100644 100644 100644 a b c conflito.txt
            ? solto.txt
            """;

        var summary = GitStatusReader.Parse("x:/r", "r", output);

        Assert.Equal(("feat/x", "origin/feat/x", 2, 1), (summary.Branch, summary.Upstream, summary.Ahead, summary.Behind));
        Assert.Equal(
        [
            new("src/com espaço.cs", GitChangeKind.Modified, false, true),
            new("novo.json", GitChangeKind.Added, true, false),
            new("depois.txt", GitChangeKind.Renamed, true, false, "antes.txt"),
            new("conflito.txt", GitChangeKind.Conflicted, true, true),
            new("solto.txt", GitChangeKind.Untracked, false, true),
        ], summary.Changes);
        Assert.Null(GitStatusReader.Parse("x", "x", "# branch.head (detached)").Branch);
    }

    [Fact]
    public void CommitSemMensagemSemArquivoOuComConflitoERecusado()
    {
        GitFileChange file = new("a", GitChangeKind.Modified, false, true);
        foreach (GitCommitRequest request in new GitCommitRequest[]
        {
            new("r", "  ", [file]),
            new("r", "msg", []),
            new("r", "msg", [file with { Kind = GitChangeKind.Conflicted }]),
        })
        {
            Assert.Equal(OperationErrorCode.InvalidArgument, GitCommitOperation.Validate(request)!.ErrorCode);
        }

        Assert.Null(GitCommitOperation.Validate(new("r", "msg", [file])));
    }

    [Fact]
    public void MensagensNaoLevamCredenciais() =>
        Assert.Equal("fatal: https://***@github.com/a/b ***",
            GitFailures.Redact("fatal: https://user:segredo@github.com/a/b ghp_0123456789abcdef"));

    [Fact]
    public async Task CommitSoLevaOsMarcadosPushEnviaELimpezaApagaSoMesclados()
    {
        var root = Directory.CreateTempSubdirectory("wp-git-ops-");
        try
        {
            var git = new GitRunner();
            string remote = Path.Combine(root.FullName, "remoto.git"), clone = Path.Combine(root.FullName, "clone");
            async Task Run(string folder, params string[] arguments)
            {
                var result = await git.RunAsync(folder, arguments);
                Assert.True(result.Success, result.Output);
            }

            await Run(root.FullName, "init", "--bare", "-b", "main", remote);
            await Run(root.FullName, "clone", remote, clone);
            await Run(clone, "config", "user.name", "t");
            await Run(clone, "config", "user.email", "t@example.invalid");
            await Run(clone, "config", "commit.gpgsign", "false");
            await Run(clone, "switch", "-c", "main");
            File.WriteAllText(Path.Combine(clone, "apagar.txt"), "1");
            File.WriteAllText(Path.Combine(clone, "fora.txt"), "1");
            await Run(clone, "add", "-A");
            await Run(clone, "commit", "-m", "inicio");

            var status = new GitStatusReader(git);
            var sync = new GitSyncOperation(git, status);
            Assert.True((await sync.PushAsync(clone)).IsSuccess);
            await Run(clone, "remote", "set-head", "origin", "main");
            await Run(clone, "branch", "mesclado");

            await Run(clone, "rm", "-q", "apagar.txt");
            File.WriteAllText(Path.Combine(clone, "fora.txt"), "2");
            await Run(clone, "add", "fora.txt");
            File.WriteAllText(Path.Combine(clone, "novo [1].txt"), "n");
            var before = await status.ReadAsync(clone);

            var commit = await new GitCommitOperation(git, sync).CommitAsync(new(clone, "feat: x",
                [.. before.Changes.Where(change => change.Path != "fora.txt")], Push: true));

            Assert.True(commit.IsSuccess, commit.Message);
            var after = await status.ReadAsync(clone);
            Assert.Equal("fora.txt", Assert.Single(after.Changes).Path);
            Assert.Equal((0, 0), (after.Ahead, after.Behind));

            var cleanup = new GitBranchCleanup(new GitRepositoryService(git));
            var preview = await cleanup.PreviewAsync(clone);
            Assert.Equal("mesclado", Assert.Single(preview).Name);
            Assert.Equal(1, (await cleanup.CleanupAsync([.. preview, new(clone, GitCleanupKind.MergedBranch, "main")])).Value);
            Assert.True((await sync.PullAsync(clone)).IsSuccess);
        }
        finally
        {
            foreach (var file in root.EnumerateFiles("*", SearchOption.AllDirectories))
                file.Attributes = FileAttributes.Normal;
            root.Delete(recursive: true);
        }
    }
}
