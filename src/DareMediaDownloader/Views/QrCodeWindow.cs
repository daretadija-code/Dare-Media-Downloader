using DareMediaDownloader.Services;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace DareMediaDownloader.Views;

/// <summary>
/// Displays a scannable QR Code for opening a video, playlist, or channel URL on a mobile device.
/// </summary>
public sealed class QrCodeWindow : Window
{
    public QrCodeWindow(string url, LocalizationService loc)
    {
        Title = loc["QrCodeTitle"];
        Width = 420;
        Height = 470;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        AutomationProperties.SetName(this, loc["QrCodeTitle"]);

        var stack = new StackPanel { Margin = new Thickness(16), HorizontalAlignment = HorizontalAlignment.Center };

        var img = new Image
        {
            Source = QrCodeGeneratorService.GenerateBitmap(url, 7),
            Width = 300,
            Height = 300,
            Stretch = Stretch.Uniform,
            Margin = new Thickness(0, 0, 0, 12)
        };
        AutomationProperties.SetName(img, $"{loc["QrCodeTitle"]}: {url}");
        stack.Children.Add(img);

        var urlBox = new TextBox
        {
            Text = url,
            IsReadOnly = true,
            Width = 360,
            Margin = new Thickness(0, 0, 0, 12)
        };
        AutomationProperties.SetName(urlBox, "URL");
        stack.Children.Add(urlBox);

        var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        var copyBtn = new Button { Content = loc["CtxCopyLink"], MinWidth = 120 };
        copyBtn.Click += (_, _) => Clipboard.SetText(url);
        var closeBtn = new Button { Content = loc["BtnClose"], IsCancel = true, MinWidth = 100, Margin = new Thickness(8, 0, 0, 0) };
        btnRow.Children.Add(copyBtn);
        btnRow.Children.Add(closeBtn);
        stack.Children.Add(btnRow);

        Content = stack;
        Loaded += (_, _) => closeBtn.Focus();
    }
}
