using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace DareMediaDownloader.Services;

/// <summary>
/// Fixes WPF ContextMenu keyboard navigation for NVDA, JAWS, and Narrator.
/// Ensures that opening a ContextMenu via Apps key, Shift+F10, Enter, or a button
/// moves real keyboard focus into the popup menu and highlights the first enabled MenuItem,
/// so Up/Down/Right/Left arrows and Enter always work reliably.
/// </summary>
public static class AccessibleContextMenuHelper
{
    public static void OpenAccessible(ContextMenu menu, UIElement placementTarget, PlacementMode placement = PlacementMode.Bottom)
    {
        if (menu == null) return;

        menu.PlacementTarget = placementTarget;
        menu.Placement = placement;
        menu.Focusable = true;

        void OnOpened(object sender, RoutedEventArgs e)
        {
            menu.Opened -= OnOpened;
            menu.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                Keyboard.Focus(menu);
                var firstEnabled = FindFirstEnabledMenuItem(menu.Items);
                firstEnabled?.Focus();
            });
        }

        menu.Opened -= OnOpened;
        menu.Opened += OnOpened;
        menu.IsOpen = true;
    }

    public static MenuItem? FindFirstEnabledMenuItem(ItemCollection items)
    {
        foreach (var obj in items)
        {
            if (obj is MenuItem mi && mi.IsEnabled && mi.Visibility == Visibility.Visible)
                return mi;
        }
        return null;
    }

    /// <summary>
    /// Returns true if keyboard focus is currently inside a Menu, MenuItem, or ContextMenu popup,
    /// so global window key handlers never swallow arrow keys, Enter, or Escape meant for menus.
    /// </summary>
    public static bool IsMenuFocused()
    {
        var focused = Keyboard.FocusedElement as DependencyObject;
        while (focused != null)
        {
            if (focused is MenuItem or ContextMenu or Menu)
                return true;
            focused = LogicalTreeHelper.GetParent(focused);
        }
        return false;
    }
}
