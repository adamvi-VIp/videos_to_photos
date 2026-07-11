using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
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

    private async void OnRemoveVideoClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is VideoJobViewModel vm)
        {
            if (sender is Control control)
            {
                control.IsEnabled = false;
            }

            var row = FindAncestor<Grid>(fe);
            if (row is not null)
            {
                await PlayRemoveAnimationAsync(row);
            }

            ViewModel.RemoveVideoCommand.Execute(vm);
        }
    }

    private static Task PlayRemoveAnimationAsync(UIElement row)
    {
        var tcs = new TaskCompletionSource();

        if (row is not FrameworkElement element)
        {
            tcs.SetResult();
            return tcs.Task;
        }

        if (element.RenderTransform is not TranslateTransform)
        {
            element.RenderTransform = new TranslateTransform();
        }

        var storyboard = new Storyboard();

        var fadeOut = new DoubleAnimation
        {
            To = 0,
            Duration = TimeSpan.FromMilliseconds(170),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        Storyboard.SetTarget(fadeOut, element);
        Storyboard.SetTargetProperty(fadeOut, "Opacity");

        var slideOut = new DoubleAnimation
        {
            To = 24,
            Duration = TimeSpan.FromMilliseconds(170),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        Storyboard.SetTarget(slideOut, element);
        Storyboard.SetTargetProperty(slideOut, "(UIElement.RenderTransform).(TranslateTransform.X)");

        storyboard.Children.Add(fadeOut);
        storyboard.Children.Add(slideOut);
        storyboard.Completed += (_, _) => tcs.SetResult();
        storyboard.Begin();

        return tcs.Task;
    }

    private static T? FindAncestor<T>(DependencyObject? start) where T : DependencyObject
    {
        var current = start;
        while (current is not null)
        {
            if (current is T match)
            {
                return match;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return null;
    }

    private async void OnStartClick(object sender, RoutedEventArgs e)
    {
        if (!ViewModel.CanStart) return;
        if (ViewModel.ReplaceSourceVideos)
        {
            var confirmation = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = "Replace source videos?",
                Content = "After each video is converted successfully, the source video will be removed from the input folder. A temporary backup is kept for 7 days and can be restored with Revert.",
                PrimaryButtonText = "Replace videos",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Close
            };
            if (await confirmation.ShowAsync() != ContentDialogResult.Primary) return;
        }

        await ViewModel.StartCommand.ExecuteAsync(null);
    }

    private async void OnRevertClick(object sender, RoutedEventArgs e)
    {
        var confirmation = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Revert replaced videos?",
            Content = "This restores the temporary source-video backups and permanently deletes their generated photo folders and converted ZIP archives.",
            PrimaryButtonText = "Revert",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close
        };
        if (await confirmation.ShowAsync() == ContentDialogResult.Primary)
            await ViewModel.RevertCommand.ExecuteAsync(null);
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
