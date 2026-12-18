using WinProvision.Gui.Shared.Controls;
using Xunit;

namespace WinProvision.Gui.Tests;

public sealed class VirtualizingWrapPanelTests
{
    [Theory]
    [InlineData(1000, 3, 0, 500, 0, 24)]      // topo: 7 linhas visíveis + 1 de folga
    [InlineData(1000, 3, 1000, 1500, 33, 63)] // meio: uma linha de folga de cada lado
    [InlineData(10, 3, 0, 500, 0, 10)]        // lista curta
    [InlineData(1000, 3, 0, 0, 0, 0)]         // sem área visível
    public void VisibleRange_cobre_so_o_que_aparece(int count, int columns, double top, double bottom, int first, int end) =>
        Assert.Equal((first, end), VirtualizingWrapPanel.VisibleRange(count, columns, 78, top, bottom));
}
