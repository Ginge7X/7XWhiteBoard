using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace ReferenceDesk;
public sealed record AssetCardData(LibraryStore Store, Asset Asset, double Width);

public sealed class AssetCardPresenter : ContentControl
{
    public static readonly DependencyProperty CardProperty = DependencyProperty.Register(nameof(Card), typeof(AssetCardData),
        typeof(AssetCardPresenter), new PropertyMetadata(null, (element, args) =>
        {
            ((AssetCardPresenter)element).Content = args.NewValue is AssetCardData model ? new AssetCard(model.Store, model.Asset, model.Width) : null;
        }));
    public AssetCardData? Card { get => (AssetCardData?)GetValue(CardProperty); set => SetValue(CardProperty, value); }
}

public sealed class AssetCard : StackPanel
{
    readonly Image image;
    CancellationTokenSource? thumbnailRequest;
    public AssetCard(LibraryStore store, Asset asset, double width)
    {
        Width = width; string kind = MediaKind.Of(asset);
        var accent = (SolidColorBrush)new BrushConverter().ConvertFromString(kind == "VIDEO" ? "#7EB9E7" : kind == "GIF" ? "#C6A3E8" : "#BACA9A")!;
        var poster = new Grid { Height = width * .75, Background = new SolidColorBrush(Color.FromRgb(24, 25, 30)), ClipToBounds = true };
        image = new Image { Stretch = Stretch.Uniform }; poster.Children.Add(image);
        poster.Children.Add(new TextBlock { Text = kind == "VIDEO" ? "▶" : kind == "GIF" ? "↻" : "◇", FontSize = 28, Opacity = .65, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = accent, IsHitTestVisible = false });
        // The badge stays legible even when all three types use an identical poster.
        poster.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(235, 22, 30, 32)), CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(4), Padding = new Thickness(5, 2, 5, 2), Child = new TextBlock { Text = kind == "VIDEO" ? "▶ VIDEO" : kind == "GIF" ? "↻ GIF" : "▧ IMAGE", Foreground = accent, FontSize = 10, FontWeight = FontWeights.SemiBold } });
        if (kind == "VIDEO") poster.Children.Add(new Border { Height = 3, Background = accent, VerticalAlignment = VerticalAlignment.Bottom, Opacity = .8 });
        if (kind == "GIF") poster.Children.Add(new TextBlock { Text = "动图", Foreground = accent, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(5), FontSize = 10 });
        Children.Add(poster);
        if (kind == "GIF")
        {
            var gif = new GifImage(store.PathFor(asset), 360) { Stretch = Stretch.Uniform, IsHitTestVisible = false }; poster.Children.Insert(1, gif);
            MouseEnter += (_, _) => gif.Activate(); MouseLeave += (_, _) => gif.Dispose();
        }
        Children.Add(new TextBlock { Text = (asset.Favorite ? "★ " : "") + asset.Name, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(2, 7, 2, 3), ToolTip = asset.Name });
        Children.Add(new TextBlock { Text = $"{kind} · {asset.Size / 1024.0:N0} KB", FontSize = 10, Foreground = accent });
        Loaded += async (_, _) =>
        {
            thumbnailRequest?.Cancel();
            thumbnailRequest?.Dispose();
            thumbnailRequest = new CancellationTokenSource();
            var token = thumbnailRequest.Token;
            int level = ImageLod.Level(width * VisualTreeHelper.GetDpi(this).DpiScaleX);
            var source = await ThumbnailService.Load(store, asset, level, token);
            if (token.IsCancellationRequested || !IsLoaded) return;
            image.Source = source;
            if (poster.Children.OfType<TextBlock>().FirstOrDefault() is { } glyph)
                glyph.Visibility = source != null && kind == "IMAGE" ? Visibility.Collapsed : Visibility.Visible;
        };
        Unloaded += (_, _) => { thumbnailRequest?.Cancel(); thumbnailRequest?.Dispose(); thumbnailRequest = null; image.Source = null; };
    }
}
