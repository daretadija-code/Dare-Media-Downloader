using DareMediaDownloader.Services;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace DareMediaDownloader.Views;

/// <summary>
/// Accessible single-input dialog for "Go to position..." (Ctrl+F), New/Rename Video List, Mastodon instance, etc.
/// </summary>
public sealed class TextPromptWindow : Window
{
    private readonly TextBox _inputBox;
    public string ResultText { get; private set; } = string.Empty;

    public TextPromptWindow(string title, string promptLabel, string initialValue, string okText, string cancelText)
    {
        Title = title;
        Width = 440;
        Height = 185;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        AutomationProperties.SetName(this, title);

        var grid = new Grid { Margin = new Thickness(16) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _inputBox = new TextBox { Text = initialValue ?? string.Empty, Margin = new Thickness(0, 6, 0, 12) };
        AutomationProperties.SetName(_inputBox, promptLabel);

        var lbl = new Label { Content = promptLabel, Target = _inputBox };
        Grid.SetRow(lbl, 0);
        Grid.SetRow(_inputBox, 1);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var okBtn = new Button { Content = okText, IsDefault = true, MinWidth = 90 };
        var cancelBtn = new Button { Content = cancelText, IsCancel = true, MinWidth = 90, Margin = new Thickness(8, 0, 0, 0) };
        okBtn.Click += (_, _) => { ResultText = _inputBox.Text.Trim(); DialogResult = true; };
        buttons.Children.Add(okBtn);
        buttons.Children.Add(cancelBtn);
        Grid.SetRow(buttons, 3);

        grid.Children.Add(lbl);
        grid.Children.Add(_inputBox);
        grid.Children.Add(buttons);
        Content = grid;

        Loaded += (_, _) => { _inputBox.Focus(); _inputBox.SelectAll(); };
    }

    public static int? ShowGoToPosition(Window owner, LocalizationService loc, int maxCount)
    {
        var prompt = string.Format(loc["GoToPositionPrompt"], maxCount);
        var dlg = new TextPromptWindow(loc["GoToPositionTitle"], prompt, "1", loc["BtnOk"], loc["BtnCancel"])
        {
            Owner = owner
        };
        if (dlg.ShowDialog() == true && int.TryParse(dlg.ResultText, out int pos) && pos >= 1 && pos <= maxCount)
            return pos - 1;
        return null;
    }

    public static string? ShowTextPrompt(Window owner, string title, string label, string initialValue, LocalizationService loc)
    {
        var dlg = new TextPromptWindow(title, label, initialValue, loc["BtnOk"], loc["BtnCancel"])
        {
            Owner = owner
        };
        return dlg.ShowDialog() == true ? dlg.ResultText : null;
    }
}
