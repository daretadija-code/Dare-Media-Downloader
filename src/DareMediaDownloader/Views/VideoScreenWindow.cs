using DareMediaDownloader.Services;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DareMediaDownloader.Views;

/// <summary>
/// TCA-style F11 Video Screen window. Hosts a MediaElement visual surface while forwarding F1-F12 playback keys
/// and closing cleanly on Escape or deactivation without stopping playback.
/// </summary>
public sealed class VideoScreenWindow : Window
{
    private readonly Action<Key> _onFunctionKey;
    private readonly Grid _hostGrid;

    public VideoScreenWindow(string title, LocalizationService loc, Action<Key> onFunctionKey)
    {
        _onFunctionKey = onFunctionKey;
        Title = $"{loc["VideoScreenTitle"]} — {title}";
        Width = 960;
        Height = 540;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Brushes.Black;
        AutomationProperties.SetName(this, Title);

        _hostGrid = new Grid { Background = Brushes.Black };
        Content = _hostGrid;

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape || e.Key == Key.F11)
            {
                Close();
                e.Handled = true;
                return;
            }
            if (e.Key is >= Key.F1 and <= Key.F12)
            {
                _onFunctionKey(e.Key);
                if (e.Key == Key.F4) Close();
                e.Handled = true;
            }
        };
    }

    public void AttachVisual(UIElement element)
    {
        _hostGrid.Children.Clear();
        _hostGrid.Children.Add(element);
    }

    public void DetachVisual(UIElement element)
    {
        _hostGrid.Children.Remove(element);
    }
}
