using WinProvision.Contracts.Gist;
using WinProvision.Contracts.Operations;
using WinProvision.Gui.Features.Settings;
using Xunit;

namespace WinProvision.Gui.Tests;

public sealed class GistBackupViewModelTests
{
    private readonly FakeGists _gists = new();
    private readonly List<GistBackupPayload> _restored = [];
    private bool _confirm = true;

    private GistBackupViewModel Build() => new(_gists, _ => Task.FromResult(_confirm), () => Task.CompletedTask,
        payload =>
        {
            _restored.Add(payload);
            return Task.CompletedTask;
        }, _ => { });

    [Fact]
    public async Task NewBackupIsBlockedUntilLoadedAndWhenAllSlotsAreUsed()
    {
        var vm = Build();
        Assert.False(vm.CreateCommand.CanExecute(null));

        await vm.RefreshAsync();
        for (var i = 0; i < GistBackupLimits.MaxGistBackupSlots; i++)
        {
            Assert.True(vm.CreateCommand.CanExecute(null));
            await vm.CreateCommand.ExecuteAsync(null);
        }

        Assert.Equal(3, vm.Slots.Count);
        Assert.False(vm.CreateCommand.CanExecute(null));
        await vm.Slots[0].DeleteCommand.ExecuteAsync(null);
        Assert.True(vm.CreateCommand.CanExecute(null));
    }

    [Fact]
    public async Task RestoreAndDeleteNeedConfirmation()
    {
        var vm = Build();
        await vm.RefreshAsync();
        await vm.CreateCommand.ExecuteAsync(null);

        _confirm = false;
        await vm.Slots[0].RestoreCommand.ExecuteAsync(null);
        await vm.Slots[0].DeleteCommand.ExecuteAsync(null);
        Assert.Empty(_restored);
        Assert.Single(_gists.Slots);

        _confirm = true;
        await vm.Slots[0].RestoreCommand.ExecuteAsync(null);
        Assert.Single(_restored);
    }

    private sealed class FakeGists : IGistBackupService
    {
        public List<GistBackupSlot> Slots { get; } = [];

        public Task<OperationResult<IReadOnlyList<GistBackupSlot>>> ListSlotsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok<IReadOnlyList<GistBackupSlot>>([.. Slots]));

        public Task<OperationResult<GistBackupSlot>> CreateBackupAsync(string name, GistBackupKind kind, CancellationToken cancellationToken = default)
        {
            var slot = new GistBackupSlot(Slots.Count + 1, "g", name, kind, DateTimeOffset.UnixEpoch, "2.0.0", 10, "");
            Slots.Add(slot);
            return Task.FromResult(OperationResults.Ok(slot));
        }

        public Task<OperationResult<GistBackupSlot>> UpdateSlotAsync(int slotNumber, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok(Slots[0]));

        public Task<OperationResult<GistBackupPayload>> RestoreSlotAsync(int slotNumber, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok(new GistBackupPayload(GistBackupKind.Collections, null, "{}")));

        public Task<OperationResult> DeleteSlotAsync(int slotNumber, CancellationToken cancellationToken = default)
        {
            Slots.RemoveAll(slot => slot.SlotNumber == slotNumber);
            return Task.FromResult(OperationResult.Ok());
        }
    }
}
