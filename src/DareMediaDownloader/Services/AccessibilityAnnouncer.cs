using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace DareMediaDownloader.Services;

/// <summary>
/// Announces status updates to NVDA, JAWS, and Windows Narrator via UI Automation LiveRegionChanged events.
/// Supports toggling action announcements via F12 while always allowing explicit user queries (F9/F10/Ctrl+O/Ctrl+S).
/// </summary>
public sealed class AccessibilityAnnouncer
{
    private TextBlock? _liveRegionElement;
    public bool Enabled { get; set; } = true;

    public void AttachLiveRegion(TextBlock liveRegionElement)
    {
        _liveRegionElement = liveRegionElement;
    }

    public void Announce(string message, bool force = false)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        if (!Enabled && !force) return;

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher == null) return;

        dispatcher.BeginInvoke(() =>
        {
            if (_liveRegionElement == null) return;

            _liveRegionElement.Text = string.Empty;
            _liveRegionElement.Text = message;

            var peer = UIElementAutomationPeer.FromElement(_liveRegionElement)
                       ?? UIElementAutomationPeer.CreatePeerForElement(_liveRegionElement);
            peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        });
    }
}
