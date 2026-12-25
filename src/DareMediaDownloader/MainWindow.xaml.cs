using DareMediaDownloader.Models;
using DareMediaDownloader.Services;
using DareMediaDownloader.ViewModels;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DareMediaDownloader;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly AccessibilityAnnouncer _announcer;

    public MainWindow()
    {
        InitializeComponent();

        var paths = new PortablePathService();
        var database = new DatabaseService(paths.DatabasePath);
        var ytDlp = new YtDlpService(paths);
        _announcer = new AccessibilityAnnouncer();
        _announcer.AttachLiveRegion(LiveStatusTextBlock);

        _viewModel = new MainViewModel(paths, database, ytDlp, _announcer);
        DataContext = _viewModel;
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.EnsureLicenseAccepted(this))
        {
            Close();
            return;
        }

        await _viewModel.InitializeAsync();
        QuickInputBox.Focus();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F1)
        {
            _viewModel.SelectedTabIndex = 11; // Help & About
            e.Handled = true;
            return;
        }

        if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.N)
        {
            _viewModel.SelectedTabIndex = 9; // What's New / Changelog
            e.Handled = true;
            return;
        }

        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.D1: case Key.NumPad1: _viewModel.SelectedTabIndex = 0; e.Handled = true; break;
                case Key.D2: case Key.NumPad2: _viewModel.SelectedTabIndex = 1; e.Handled = true; break;
                case Key.D3: case Key.NumPad3: _viewModel.SelectedTabIndex = 2; e.Handled = true; break;
                case Key.D4: case Key.NumPad4: _viewModel.SelectedTabIndex = 3; e.Handled = true; break;
                case Key.D5: case Key.NumPad5: _viewModel.SelectedTabIndex = 4; e.Handled = true; break;
                case Key.D6: case Key.NumPad6: _viewModel.SelectedTabIndex = 5; e.Handled = true; break;
                case Key.D7: case Key.NumPad7: _viewModel.SelectedTabIndex = 6; e.Handled = true; break;
                case Key.D8: case Key.NumPad8: _viewModel.SelectedTabIndex = 7; e.Handled = true; break;
                case Key.D9: case Key.NumPad9: _viewModel.SelectedTabIndex = 8; e.Handled = true; break;
                case Key.D0: case Key.NumPad0: _viewModel.SelectedTabIndex = 10; e.Handled = true; break;
                case Key.F:
                    FocusSearch();
                    e.Handled = true;
                    break;
            }
        }
    }

    private void FocusSearch()
    {
        _viewModel.SelectedTabIndex = 1;
        Dispatcher.BeginInvoke(() =>
        {
            SearchQueryBox.Focus();
            SearchQueryBox.SelectAll();
        });
    }

    private void FocusSearchButton_Click(object sender, RoutedEventArgs e) => FocusSearch();

    private void MenuGoTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi && int.TryParse(mi.Tag?.ToString(), out int idx))
        {
            _viewModel.SelectedTabIndex = idx;
        }
    }

    private void MenuExit_Click(object sender, RoutedEventArgs e) => Close();

    private void QuickInputBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _viewModel.QuickSearchCommand.CanExecute(null))
        {
            _viewModel.QuickSearchCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void SearchQueryBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _viewModel.SearchCommand.CanExecute(null))
        {
            _viewModel.SearchCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void PlaylistInputBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _viewModel.LoadPlaylistCommand.CanExecute(null))
        {
            _viewModel.LoadPlaylistCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void SelectableList_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space && sender is ListView lv && lv.SelectedItem is MediaSearchResult item)
        {
            item.IsSelected = !item.IsSelected;
            _announcer.Announce(item.IsSelected ? $"+ {item.Title}" : $"- {item.Title}");
            e.Handled = true;
        }
    }
}
