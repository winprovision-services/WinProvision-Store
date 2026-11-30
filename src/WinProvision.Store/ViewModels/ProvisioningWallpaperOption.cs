using CommunityToolkit.Mvvm.ComponentModel;

namespace WinProvision.Store.ViewModels;

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class ProvisioningWallpaperOption(string id, string fileName, string url, long sizeBytes, string? etag, bool isLocalChoice = false) : ObservableObject
{
    public string Id { get; } = id;
    private string _fileName = fileName;
    public string FileName { get => _fileName; private set => SetProperty(ref _fileName, value); }
    public string Description => IsLocalChoice ? "Usar uma imagem deste computador" : $"{SizeBytes / 1024 / 1024} MB";
    public string Url { get; } = url;
    public long SizeBytes { get; } = sizeBytes;
    public string? ETag { get; } = etag;
    public bool IsLocalChoice { get; } = isLocalChoice;
    [ObservableProperty] public partial bool IsSelected { get; set; }

    internal void UpdateLocalChoiceLabel(string value)
    {
        if (IsLocalChoice) FileName = value;
    }
}
