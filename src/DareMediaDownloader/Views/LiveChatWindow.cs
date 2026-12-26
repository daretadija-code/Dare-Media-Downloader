using DareMediaDownloader.Services;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace DareMediaDownloader.Views;

/// <summary>
/// TCA-style YouTube Live Chat Reader with real-time messages, output format choice, and screen-reader speech toggle.
/// </summary>
public sealed class LiveChatWindow : Window
{
    private readonly LiveChatService _service = new();
    private readonly LocalizationService _loc;
    private readonly AccessibilityAnnouncer _announcer;
    private readonly TextBox _urlBox;
    private readonly ComboBox _formatCombo;
    private readonly CheckBox _speakCheck;
    private readonly Button _toggleBtn;
    private readonly ListBox _messagesList;
    private readonly TextBlock _statusText;
    private readonly ObservableCollection<string> _messages = [];
    private CancellationTokenSource? _cts;

    public LiveChatWindow(LocalizationService loc, AccessibilityAnnouncer announcer, string? initialUrl = null)
    {
        _loc = loc;
        _announcer = announcer;

        Title = loc["LiveChatTitle"];
        Width = 680;
        Height = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        AutomationProperties.SetName(this, Title);

        var grid = new Grid { Margin = new Thickness(16) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _urlBox = new TextBox { Text = initialUrl ?? string.Empty, Margin = new Thickness(0, 4, 0, 8) };
        AutomationProperties.SetName(_urlBox, loc["LiveChatUrlLabel"]);
        var lblUrl = new Label { Content = loc["LiveChatUrlLabel"], Target = _urlBox };
        Grid.SetRow(lblUrl, 0);
        Grid.SetRow(_urlBox, 1);

        var optRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        _formatCombo = new ComboBox
        {
            ItemsSource = new[]
            {
                "Message only",
                "Author and message",
                "Date and message",
                "Date, author and message",
                "Message and author",
                "Message and date",
                "Message, author and date",
                "Message, date and author"
            },
            SelectedIndex = 1,
            Width = 240,
            Margin = new Thickness(0, 0, 12, 0)
        };
        AutomationProperties.SetName(_formatCombo, loc["LiveChatFormatLabel"]);
        _speakCheck = new CheckBox { Content = loc["LiveChatSpeakCheck"], IsChecked = true, VerticalAlignment = VerticalAlignment.Center };
        optRow.Children.Add(_formatCombo);
        optRow.Children.Add(_speakCheck);
        Grid.SetRow(optRow, 2);

        _messagesList = new ListBox { ItemsSource = _messages, Margin = new Thickness(0, 4, 0, 8) };
        AutomationProperties.SetName(_messagesList, loc["LiveChatMessagesLabel"]);
        var lblMsg = new Label { Content = loc["LiveChatMessagesLabel"], Target = _messagesList };
        Grid.SetRow(lblMsg, 3);
        Grid.SetRow(_messagesList, 4);

        _statusText = new TextBlock { Text = loc["StatusReady"], Margin = new Thickness(0, 0, 0, 8) };
        Grid.SetRow(_statusText, 5);

        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        _toggleBtn = new Button { Content = loc["LiveChatStart"], IsDefault = true, MinWidth = 140, Margin = new Thickness(0, 0, 8, 0) };
        _toggleBtn.Click += (_, _) => ToggleMonitoring();
        var closeBtn = new Button { Content = loc["BtnClose"], IsCancel = true, MinWidth = 100 };
        btns.Children.Add(_toggleBtn);
        btns.Children.Add(closeBtn);
        Grid.SetRow(btns, 6);

        grid.Children.Add(lblUrl);
        grid.Children.Add(_urlBox);
        grid.Children.Add(optRow);
        grid.Children.Add(lblMsg);
        grid.Children.Add(_messagesList);
        grid.Children.Add(_statusText);
        grid.Children.Add(btns);
        Content = grid;

        Closed += (_, _) => StopMonitoring();
        Loaded += (_, _) => _urlBox.Focus();
    }

    private void ToggleMonitoring()
    {
        if (_cts != null)
        {
            StopMonitoring();
            return;
        }

        var url = _urlBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(url))
        {
            _statusText.Text = _loc["ErrorUrlRequired"];
            return;
        }

        _cts = new CancellationTokenSource();
        _toggleBtn.Content = _loc["LiveChatStop"];
        var token = _cts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                await _service.MonitorAsync(
                    url,
                    msg => Dispatcher.BeginInvoke(() =>
                    {
                        var formatted = LiveChatService.FormatMessage(msg, _formatCombo.SelectedIndex);
                        _messages.Add(formatted);
                        if (_messages.Count > 500) _messages.RemoveAt(0);
                        if (_speakCheck.IsChecked == true)
                            _announcer.Announce(formatted, force: true);
                    }),
                    st => Dispatcher.BeginInvoke(() => _statusText.Text = st),
                    token);
            }
            catch (Exception ex)
            {
                Dispatcher.BeginInvoke(() => _statusText.Text = ex.Message);
            }
            finally
            {
                Dispatcher.BeginInvoke(StopMonitoring);
            }
        });
    }

    private void StopMonitoring()
    {
        if (_cts != null)
        {
            try { _cts.Cancel(); _cts.Dispose(); } catch { }
            _cts = null;
        }
        _toggleBtn.Content = _loc["LiveChatStart"];
    }
}
