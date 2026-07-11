using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using VideosToPhotos.App.Views;

namespace VideosToPhotos.App;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        // Set content first so the window has something to show
        Content = new MainPage();
        Title = "Videos to Photos";

        // Size the window
        try
        {
            var settings = App.AppSettings;
            var w = settings.WindowWidth > 400 ? (int)settings.WindowWidth : 1280;
            var h = settings.WindowHeight > 300 ? (int)settings.WindowHeight : 800;
            AppWindow.Resize(new Windows.Graphics.SizeInt32(w, h));
        }
        catch { /* ignore resize errors, window will use default size */ }

        // Extend content into title bar (optional cosmetic — don't let it crash)
        SetupTitleBar();

        AppWindow.Closing += OnClosing;
    }

    private void SetupTitleBar()
    {
        try
        {
            ExtendsContentIntoTitleBar = true;
            // Tall mode makes the system X/min/max buttons fill the full 52 px title
            // bar height so they don't overlap custom content at the 32 px mark.
            AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        }
        catch { /* ignore on systems that don't support it */ }
    }

    private void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        try
        {
            var size = AppWindow.Size;
            App.AppSettings.WindowWidth = size.Width;
            App.AppSettings.WindowHeight = size.Height;
            VideosToPhotos.Core.Settings.SettingsStore.Save(App.AppSettings);
        }
        catch { }
    }
}
