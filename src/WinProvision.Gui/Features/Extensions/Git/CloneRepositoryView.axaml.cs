using Avalonia.Controls;
using WinProvision.Contracts.Git;
using WinProvision.Gui.Shared.Dialogs;
using WinProvision.Platform.Localization;

namespace WinProvision.Gui.Features.Extensions.Git;

public partial class CloneRepositoryView : UserControl
{
    public CloneRepositoryView() => InitializeComponent();

    /// <summary>Mostra o modal e devolve a pasta clonada, ou nulo quando o usuário desiste.</summary>
    public static async Task<string?> ShowAsync(GitRepositoriesView anchor, IGitWorkspaceService git,
        IGitHubRepoProvider gitHub)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        var model = new CloneRepositoryViewModel(git, gitHub,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "GitHub"))
        {
            PickFolder = () => anchor.PickFolderAsync(Localizer.T("Local folder:")),
            OpenFolder = anchor.OpenFolderAsync,
        };

        var result = await ModalDialog.ShowAsync<string?>(anchor, Localizer.T("Clone repository"), close =>
        {
            model.Close = close;
            return new CloneRepositoryView { DataContext = model };
        });
        // Dispensado pelo X, Esc ou clique fora: o clone em andamento não continua escondido.
        model.Abort();
        return result;
    }
}
