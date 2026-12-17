using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Warehouse.Core.Scanning;
using Windows.Foundation;
using Windows.System;

namespace Warehouse.App;

/// <summary>
/// Hands every key the window sees to the <see cref="KeyboardWedge"/>, whatever has focus, so a USB
/// scanner's code is read without clicking a field first (test 8). The Enter that ends a scan is swallowed,
/// so it doesn't also press the focused button.
/// </summary>
public static class WedgeKeys
{
    public static void Attach(Microsoft.UI.Xaml.Window window)
    {
        // The window's content is set after it is created; hook it the first time it is shown.
        var attached = false;
        window.Activated += (_, _) =>
        {
            if (attached || window.Content is not UIElement root)
            {
                return;
            }

            attached = true;
            root.AddHandler(UIElement.CharacterReceivedEvent, new TypedEventHandler<UIElement, CharacterReceivedRoutedEventArgs>(OnCharacter), handledEventsToo: true);
            root.PreviewKeyDown += OnPreviewKeyDown;
        };
    }

    private static KeyboardWedge? Wedge => IPlatformApplication.Current?.Services.GetService<KeyboardWedge>();

    private static void OnCharacter(UIElement sender, CharacterReceivedRoutedEventArgs e) => Wedge?.Key(e.Character);

    private static void OnPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter && Wedge?.Enter() == true)
        {
            e.Handled = true;
        }
    }
}
