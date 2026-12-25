using DareMediaDownloader.Services;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Input;

namespace DareMediaDownloader.Views;

public partial class LicenseWindow : Window
{
    public bool Accepted { get; private set; }

    public LicenseWindow(LocalizationService loc, bool requireAcceptance = false)
    {
        InitializeComponent();
        DataContext = loc;
        LicenseTextBox.Text = LoadLicenseText();
        CancelButton.Content = requireAcceptance ? loc["BtnDeclineExit"] : loc["BtnClose"];
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        LicenseTextBox.Focus();
        LicenseTextBox.CaretIndex = 0;
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Guarantee Alt+A always activates "I Agree" cleanly for keyboard / NVDA / JAWS users
        if (Keyboard.Modifiers == ModifierKeys.Alt && (e.SystemKey == Key.A || e.Key == Key.A))
        {
            AcceptAndClose();
            e.Handled = true;
        }
    }

    private void AgreeButton_Click(object sender, RoutedEventArgs e) => AcceptAndClose();

    private void AcceptAndClose()
    {
        Accepted = true;
        DialogResult = true;
        Close();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        Accepted = false;
        DialogResult = false;
        Close();
    }

    private void EmailButton_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo($"mailto:{UpdateCheckService.AuthorEmail}") { UseShellExecute = true }); } catch { }
    }

    private void TelegramButton_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(UpdateCheckService.AuthorTelegramUrl) { UseShellExecute = true }); } catch { }
    }

    public static string LoadLicenseText()
    {
        try
        {
            var asm = Assembly.GetExecutingAssembly();
            using var stream = asm.GetManifestResourceStream("DareMediaDownloader.LICENSE");
            if (stream != null)
            {
                using var reader = new StreamReader(stream);
                return reader.ReadToEnd();
            }
        }
        catch { }

        return "Dare Media Downloader 4.0\nCopyright (C) 2026 Darko Tadić\nLicense: GNU GPL-3.0-only\nhttps://www.gnu.org/licenses/gpl-3.0.txt";
    }
}
