using DareMediaDownloader.Services;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace DareMediaDownloader.Views;

/// <summary>
/// Displays the structured multi-source engine overview (including honest DRM limits)
/// alongside the full searchable list of yt-dlp extractors.
/// </summary>
public sealed class SupportedSitesWindow : Window
{
    public SupportedSitesWindow(IReadOnlyList<string> sites, LocalizationService loc)
    {
        Title = $"{loc["SupportedSitesTitle"]} ({sites.Count})";
        Width = 680;
        Height = 600;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        AutomationProperties.SetName(this, Title);

        var grid = new Grid { Margin = new Thickness(16) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var sb = new StringBuilder();
        foreach (var entry in MediaSourceDetector.GetSupportedSourcesSummary())
        {
            sb.AppendLine($"• {entry.Category} [{entry.Engine}]");
            sb.AppendLine($"  {entry.Platforms}");
            sb.AppendLine($"  {entry.Notes}");
            sb.AppendLine();
        }

        var summaryBox = new TextBox
        {
            Text = sb.ToString().Trim(),
            IsReadOnly = true,
            IsReadOnlyCaretVisible = true,
            TextWrapping = TextWrapping.Wrap,
            Height = 190,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Margin = new Thickness(0, 0, 0, 10)
        };
        AutomationProperties.SetName(summaryBox, loc["SupportedSourcesEnginesHeader"]);
        Grid.SetRow(summaryBox, 0);

        var filterBox = new TextBox { Margin = new Thickness(0, 4, 0, 10) };
        AutomationProperties.SetName(filterBox, loc["FavoritesFilterLabel"]);
        var lbl = new Label { Content = $"{loc["FavoritesFilterLabel"]} ({sites.Count})", Target = filterBox };
        Grid.SetRow(lbl, 1);
        Grid.SetRow(filterBox, 2);

        var list = new ListBox { ItemsSource = sites, Margin = new Thickness(0, 0, 0, 12) };
        AutomationProperties.SetName(list, loc["SupportedSitesTitle"]);
        Grid.SetRow(list, 3);

        filterBox.TextChanged += (_, _) =>
        {
            var q = filterBox.Text.Trim();
            list.ItemsSource = string.IsNullOrWhiteSpace(q)
                ? sites
                : sites.Where(s => s.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        };

        var closeBtn = new Button { Content = loc["BtnClose"], IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right, MinWidth = 100 };
        Grid.SetRow(closeBtn, 4);

        grid.Children.Add(summaryBox);
        grid.Children.Add(lbl);
        grid.Children.Add(filterBox);
        grid.Children.Add(list);
        grid.Children.Add(closeBtn);
        Content = grid;

        Loaded += (_, _) => filterBox.Focus();
    }
}
