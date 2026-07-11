using Microsoft.UI.Xaml.Controls;
using VideosToPhotos.App.ViewModels;

namespace VideosToPhotos.App.Views;

public sealed partial class SettingsFlyout : ContentDialog
{
    public SettingsViewModel ViewModel { get; }

    public SettingsFlyout(SettingsViewModel vm)
    {
        ViewModel = vm;
        InitializeComponent();
    }
}
