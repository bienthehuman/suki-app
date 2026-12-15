using Warehouse.Core.Scanning;

namespace Warehouse.App.Controls;

/// <summary>
/// The full-screen scan flash (DESIGN_SYSTEM.md › Scan feedback): Accent for 300 ms on a match, Danger for
/// 600 ms on a wrong item. A solid colour shown and hidden, not an animation, so it suits reduced motion
/// too. It lets taps through, and the text on the page says the same thing for anyone who can't see it.
/// </summary>
public sealed class ScanFlashOverlay : BoxView
{
    private int _shown;

    public ScanFlashOverlay()
    {
        InputTransparent = true;
        IsVisible = false;
        Opacity = 0.85;
        ZIndex = 100;
    }

    public async void Show(ScanFlash flash)
    {
        if (flash == ScanFlash.None)
        {
            return;
        }

        var token = flash == ScanFlash.Match ? "Accent" : "Danger";
        this.SetAppThemeColor(ColorProperty, Token($"{token}Light"), Token($"{token}Dark"));
        var mine = ++_shown;
        IsVisible = true;
        await Task.Delay(flash == ScanFlash.Match ? 300 : 600);

        // A newer flash owns the overlay now; let it hide itself.
        if (mine == _shown)
        {
            IsVisible = false;
        }
    }

    private static Color Token(string key) => (Color)Application.Current!.Resources[key];
}
