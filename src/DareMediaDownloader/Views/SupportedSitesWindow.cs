using DareMediaDownloader.Services;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace DareMediaDownloader.Views;

/// <summary>
/// Displays the full searchable list of sites supported by yt-dlp.
/// </summary>
public sealed class SupportedSitesWindow : Window
{
    public SupportedSitesWindow(IReadOnlyList<string> sites, LocalizationService loc)
    {
        Title = $"{loc["SupportedSitesTitle"]} ({sites.Count})";
        Width = 520;
        Height = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        AutomationProperties.SetName(this, Title);

        var grid = new Grid { Margin = new Thickness(16) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var filterBox = new TextBox { Margin = new Thickness(0, 4, 0, 10) };
        AutomationProperties.SetName(filterBox, loc["FavoritesFilterLabel"]);
        var lbl = new Label { Content = loc["FavoritesFilterLabel"], Target = filterBox };
        Grid.SetRow(lbl, 0);
        Grid.SetRow(filterBox, 1);

        var list = new ListBox { ItemsSource = sites, Margin = new Thickness(0, 0, 0, 12) };
        AutomationProperties.SetName(list, loc["SupportedSitesTitle"]);
        Grid.SetRow(list, 2);

        filterBox.TextChanged += (_, _) =>
        {
            var q = filterBox.Text.Trim();
            list.ItemsSource = string.IsNullOrWhiteSpace(q)
                ? sites
                : sites.Where(s => s.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        };

        var closeBtn = new Button { Content = loc["BtnClose"], IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right, MinWidth = 100 };
        Grid.SetRow(closeBtn, 3);

        grid.Children.Add(lbl);
        grid.Children.Add(filterBox);
        grid.Children.Add(list);
        grid.Children.Add(closeBtn);
        Content = grid;

        Loaded += (_, _) => filterBox.Focus();
    }
}
