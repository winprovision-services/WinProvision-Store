using WinProvision.Gui.Features.Shortcuts;
using Xunit;

namespace WinProvision.Gui.Tests;

public sealed class ShortcutManagementTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wp-shortcuts-" + Guid.NewGuid().ToString("N"));

    public ShortcutManagementTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private string StorePath => Path.Combine(_root, "verdicts.json");

    private string Lnk(string name)
    {
        var path = Path.Combine(_root, name + ".lnk");
        File.WriteAllText(path, "x");
        return path;
    }

    [Fact]
    public void VerdictsSurviveRestartAndUnknownRemovesThem()
    {
        var a = Path.Combine(_root, "a.lnk");
        var store = new ShortcutVerdictStore(StorePath);
        store.Set(a, ShortcutVerdict.Delete);
        store.Set(Path.Combine(_root, "b.lnk"), ShortcutVerdict.Maintain);

        var reloaded = new ShortcutVerdictStore(StorePath);
        Assert.Equal(ShortcutVerdict.Delete, reloaded.Get(a.ToUpperInvariant()));
        Assert.Equal(ShortcutVerdict.Maintain, reloaded.Get(Path.Combine(_root, "b.lnk")));

        reloaded.Set(a, ShortcutVerdict.Unknown);
        Assert.Equal(ShortcutVerdict.Unknown, new ShortcutVerdictStore(StorePath).Get(a));
    }

    [Fact]
    public void CorruptFileMeansNoDecisions()
    {
        File.WriteAllText(StorePath, "{ não é json");
        Assert.Equal(ShortcutVerdict.Unknown, new ShortcutVerdictStore(StorePath).Get("x.lnk"));
    }

    [Fact]
    public void DecideFollowsTheUniGetUiRules()
    {
        var store = new ShortcutVerdictStore(StorePath);
        store.Set("manter.lnk", ShortcutVerdict.Maintain);
        store.Set("excluir.lnk", ShortcutVerdict.Delete);
        HashSet<string> before = ["antigo.lnk", "manter.lnk", "excluir.lnk"];
        string[] current = ["manter.lnk", "excluir.lnk", "antigo.lnk", "novo.lnk"];

        var (delete, ask) = ShortcutWatcher.Decide(current, before, store, autoDelete: false);

        Assert.Equal(["excluir.lnk"], delete);
        Assert.Equal(["novo.lnk"], ask);
    }

    [Fact]
    public void AutoDeleteDeletesNewShortcutsAndRemembersIt()
    {
        var store = new ShortcutVerdictStore(StorePath);

        var (delete, ask) = ShortcutWatcher.Decide(["novo.lnk"], new HashSet<string>(), store, autoDelete: true);

        Assert.Equal(["novo.lnk"], delete);
        Assert.Empty(ask);
        Assert.Equal(ShortcutVerdict.Delete, store.Get("novo.lnk"));
    }

    [Fact]
    public void BuildListsDesktopShortcutsAndApplyDeletesMarkedOnes()
    {
        var keep = Lnk("manter");
        var drop = Lnk("excluir");
        var untouched = Lnk("intacto");
        var store = new ShortcutVerdictStore(StorePath);
        store.Set(keep, ShortcutVerdict.Delete);

        var entries = ShortcutManager.Build(ShortcutKind.Desktop, store, scan: (_, _) => [keep, drop, untouched]);
        Assert.Equal(3, entries.Count);
        entries.Single(e => e.Path == keep).IsDeletable = false;
        entries.Single(e => e.Path == drop).IsDeletable = true;

        var failed = ShortcutManager.Apply(store, entries);

        Assert.Empty(failed);
        Assert.Equal(ShortcutVerdict.Maintain, store.Get(keep));
        Assert.Equal(ShortcutVerdict.Delete, store.Get(drop));
        Assert.Equal(ShortcutVerdict.Unknown, store.Get(untouched));
        Assert.True(File.Exists(keep));
        Assert.False(File.Exists(drop));
        Assert.True(File.Exists(untouched));
    }

    [Fact]
    public void ForgettingAnEntryReturnsItToUnknownWithoutDeletingIt()
    {
        var path = Lnk("esquecer");
        var store = new ShortcutVerdictStore(StorePath);
        store.Set(path, ShortcutVerdict.Delete);
        var entries = ShortcutManager.Build(ShortcutKind.Desktop, store, scan: (_, _) => [path]);
        entries[0].Forgotten = true;

        ShortcutManager.Apply(store, entries);

        Assert.Equal(ShortcutVerdict.Unknown, store.Get(path));
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void StartMenuListsOnlyDecidedShortcutsUnlessShowingAll()
    {
        var decided = Lnk("decidido");
        var other = Lnk("outro");
        var store = new ShortcutVerdictStore(StorePath);
        store.Set(decided, ShortcutVerdict.Maintain);

        var tracked = ShortcutManager.Build(ShortcutKind.StartMenu, store, showAll: false, scan: (_, _) => [decided, other]);
        var all = ShortcutManager.Build(ShortcutKind.StartMenu, store, showAll: true, scan: (_, _) => [decided, other]);

        Assert.Equal([decided], tracked.Select(e => e.Path));
        Assert.Equal(2, all.Count);
    }

    [Fact]
    public void ApplyReportsShortcutsThatCouldNotBeDeleted()
    {
        var path = Lnk("preso");
        var store = new ShortcutVerdictStore(StorePath);
        var entries = ShortcutManager.Build(ShortcutKind.Desktop, store, scan: (_, _) => [path]);
        entries[0].IsDeletable = true;

        var failed = ShortcutManager.Apply(store, entries, delete: paths => paths);

        Assert.Equal([path], failed);
    }
}
