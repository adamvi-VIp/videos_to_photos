using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using VideosToPhotos.Core.Models;

namespace VideosToPhotos.App.Views;

public sealed partial class FramePreviewControl : UserControl
{
    public static readonly DependencyProperty ResultProperty =
        DependencyProperty.Register(nameof(Result), typeof(VideoProcessingResult), typeof(FramePreviewControl),
            new PropertyMetadata(null, OnResultChanged));

    public VideoProcessingResult? Result
    {
        get => (VideoProcessingResult?)GetValue(ResultProperty);
        set => SetValue(ResultProperty, value);
    }

    public FramePreviewControl()
    {
        InitializeComponent();
    }

    private static void OnResultChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FramePreviewControl ctrl)
            ctrl.Populate((VideoProcessingResult?)e.NewValue);
    }

    private void Populate(VideoProcessingResult? result)
    {
        FrameItemsControl.Items.Clear();
        if (result is null) return;

        foreach (var frame in result.Frames)
        {
            var outer = new Border
            {
                Margin = new Thickness(4),
                CornerRadius = new CornerRadius(6),
                Width = 200,
                BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderBrush = new SolidColorBrush(Microsoft.UI.Colors.Gray),
            };

            var panel = new StackPanel();

            // Thumbnail
            if (File.Exists(frame.FilePath))
            {
                var img = new Image
                {
                    Stretch = Microsoft.UI.Xaml.Media.Stretch.UniformToFill,
                    Height = 112
                };
                img.Source = new BitmapImage(new Uri(frame.FilePath));
                panel.Children.Add(img);
            }

            // Info labels
            var info = new StackPanel { Padding = new Thickness(8, 4, 8, 8) };

            var typeLabel = new TextBlock
            {
                Text = frame.Candidate.Type.ToString(),
                FontSize = 11,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(255, 108, 99, 255)),
            };

            var tsLabel = new TextBlock
            {
                Text = $"⏱ {frame.Candidate.TimestampSeconds:0.00}s",
                FontSize = 11,
            };

            var qLabel = new TextBlock
            {
                Text = $"Q: {frame.Candidate.QualityScore:P0}",
                FontSize = 11,
            };

            info.Children.Add(typeLabel);
            info.Children.Add(tsLabel);
            info.Children.Add(qLabel);
            panel.Children.Add(info);
            outer.Child = panel;
            FrameItemsControl.Items.Add(outer);
        }
    }
}
