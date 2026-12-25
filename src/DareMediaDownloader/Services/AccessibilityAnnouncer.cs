using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace DareMediaDownloader.Services;

/// <summary>
/// Announces status updates to NVDA, JAWS, and Windows Narrator via UI Automation LiveRegionChanged events.
/// </summary>
public sealed class AccessibilityAnnouncer
{
    private TextBlock? _liveRegionElement;

    public void AttachLiveRegion(TextBlock liveRegionElement)
    {
        _liveRegionElement = liveRegionElement;
    }

    public void Announce(string message)
    {
        if (string.IsNullOrWhiteSpace(message)) return;

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher == null) return;

        dispatcher.BeginInvoke(() =>
        {
            if (_liveRegionElement == null) return;

            // Force change even if the same text is announced twice
            _liveRegionElement.Text = string.Empty;
            _liveRegionElement.Text = message;

            var peer = UIElementAutomationPeer.FromElement(_liveRegionElement)
                       ?? UIElementAutomationPeer.CreatePeerForElement(_liveRegionElement);
            peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        });
    }
}
