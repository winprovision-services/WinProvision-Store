using WinProvision.Platform.Localization;
using WinProvision.Providers.Provisioning.Orchestrator;

namespace WinProvision.Gui.Features.Provisioning;

/// <summary>Um perfil da biblioteca: embutido no app ou lido de um arquivo .json.</summary>
public sealed class ProfileEntry(string key, ProvisioningProfile profile, string path)
{
    public string Key { get; } = key;

    public ProvisioningProfile Profile { get; set; } = profile;

    /// <summary>Arquivo onde "Salvar" grava; vazio quando não há pasta de perfis.</summary>
    public string Path { get; set; } = path;

    public string Name => string.IsNullOrWhiteSpace(Profile.Name) ? Key : Profile.Name;
}

/// <summary>Uma aplicação de perfil já feita.</summary>
public sealed record ProfileRun(string When, string Profile, string Result);

/// <summary>Perfis embutidos; um arquivo de mesmo nome na pasta de perfis os substitui.</summary>
public static class BuiltInProfiles
{
    public const string Developer = "dev-fullstack";
    public const string Essentials = "pos-formatacao";
    public const string Office = "escritorio-office";

    public static IReadOnlyList<(string Key, ProvisioningProfile Profile)> Create(ProfileOffice? office) =>
    [
        (Developer, new ProvisioningProfile(
            ProvisioningProfile.CurrentSchemaVersion,
            Packages:
            [
                .. Winget(
                    "Microsoft.DotNet.SDK.10", "Git.Git", "Microsoft.VisualStudioCode", "Microsoft.WindowsTerminal",
                    "Microsoft.PowerShell", "GitHub.cli", "OpenJS.NodeJS.LTS", "Python.Python.3.13",
                    "Docker.DockerDesktop", "Postman.Postman", "DBeaver.DBeaver.Community", "Microsoft.Azure.StorageExplorer",
                    "JanDeDobbeleer.OhMyPosh", "7zip.7zip"),
                new ProfilePackage("pwsh", "posh-git"),
                new ProfilePackage("pwsh", "Terminal-Icons"),
                new ProfilePackage("pwsh", "PSReadLine"),
            ],
            Name: "Dev Fullstack (.NET 10 + Git + VS Code)")),
        (Essentials, new ProvisioningProfile(
            ProvisioningProfile.CurrentSchemaVersion,
            Tweaks:
            [
                Explorer("mostrar-extensoes", "HideFileExt", 0),
                Explorer("abrir-este-computador", "LaunchTo", 1),
            ],
            Packages: Winget(
                "7zip.7zip", "Google.Chrome", "VideoLAN.VLC", "Microsoft.PowerToys", "Mozilla.Firefox",
                "Notepad++.Notepad++", "Adobe.Acrobat.Reader.64-bit", "Microsoft.WindowsTerminal", "ShareX.ShareX"),
            Name: Localizer.T("Essential post-format setup"))),
        (Office, new ProvisioningProfile(
            ProvisioningProfile.CurrentSchemaVersion,
            Office: office,
            Packages: Winget(
                "7zip.7zip", "Google.Chrome", "Adobe.Acrobat.Reader.64-bit", "Microsoft.Teams", "Zoom.Zoom",
                "Notepad++.Notepad++"),
            Name: Localizer.T("Office + Office ODT"))),
    ];

    private static List<ProfilePackage> Winget(params string[] ids) =>
        [.. ids.Select(id => new ProfilePackage("winget", id))];

    private static ProfileTweak Explorer(string id, string value, int data) =>
        new(id, "User", @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", value, data);
}
