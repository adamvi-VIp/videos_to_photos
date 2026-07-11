using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.UI.Windowing;
using VideosToPhotos.App.ViewModels;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace VideosToPhotos.App.Views;

public sealed partial class MainPage : Page
{
    private AppWindowTitleBar? _windowTitleBar;

    public MainViewModel ViewModel => App.MainViewModel;

    public MainPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        SizeChanged += (_, _) => UpdateTitleBarPadding();

        ViewModel.LogMessages.CollectionChanged += (_, _) =>
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                LogScrollViewer?.ChangeView(null, double.MaxValue, null, disableAnimation: true);
            });
        };
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        ViewModel.SetDispatcher(DispatcherQueue);
        await ViewModel.RunFfmpegHealthCheckAsync();

        if (ViewModel.Videos.Count == 0 && Directory.Exists(ViewModel.InputFolder))
        {
            await ViewModel.AddFolderAsync(ViewModel.InputFolder);
        }

        if (App.MainAppWindow is { } window)
        {
            _windowTitleBar = window.AppWindow.TitleBar;
            UpdateTitleBarPadding();
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _windowTitleBar = null;
    }

    private void UpdateTitleBarPadding()
    {
        if (_windowTitleBar is null) return;
        var scale = XamlRoot?.RasterizationScale ?? 1.0;
        RightTitleBarPadding.Width = new GridLength(_windowTitleBar.RightInset / scale);
    }

    // ── Remove video ─────────────────────────────────────────────────────────

    private void OnRemoveVideoClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is VideoJobViewModel vm)
        {
            ViewModel.RemoveVideoCommand.Execute(vm);
        }
    }

    // ── Folder pickers ────────────────────────────────────────────────────────

    private async void OnBrowseInput(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker();
        InitializeWithWindow.Initialize(picker, GetWindowHandle());
        picker.SuggestedStartLocation = PickerLocationId.Desktop;
        picker.FileTypeFilter.Add("*");

        var folder = await picker.PickSingleFolderAsync();
        if (folder is not null)
        {
            ViewModel.InputFolder = folder.Path;
            await ViewModel.AddFolderAsync(folder.Path);
        }
    }

    private async void OnBrowseOutput(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker();
        InitializeWithWindow.Initialize(picker, GetWindowHandle());
        picker.SuggestedStartLocation = PickerLocationId.Desktop;
        picker.FileTypeFilter.Add("*");

        var folder = await picker.PickSingleFolderAsync();
        if (folder is not null)
        {
            ViewModel.OutputFolder = folder.Path;
        }
    }

    // ── Drag and drop ─────────────────────────────────────────────────────────

    private void OnDragOver(object sender, DragEventArgs e)
    {
        if (e.DataView.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.StorageItems))
        {
            e.AcceptedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Copy;
            e.DragUIOverride.Caption = "Add to queue";
        }
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.StorageItems))
            return;

        var items = await e.DataView.GetStorageItemsAsync();
        var filePaths = new List<string>();

        foreach (var item in items)
        {
            if (item is StorageFolder folder)
            {
                await ViewModel.AddFolderAsync(folder.Path);
            }
            else if (item is StorageFile file)
            {
                filePaths.Add(file.Path);
            }
        }

        if (filePaths.Count > 0)
        {
            ViewModel.AddVideoFiles(filePaths);
        }
    }

    // ── Settings ──────────────────────────────────────────────────────────────

    private async void OnSettingsClick(object sender, RoutedEventArgs e)
    {
        var flyout = new SettingsFlyout(ViewModel.Settings) { XamlRoot = XamlRoot };
        await flyout.ShowAsync();
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private nint GetWindowHandle()
    {
        var window = App.MainAppWindow;
        if (window is null) return nint.Zero;
        return WindowNative.GetWindowHandle(window);
    }
}
