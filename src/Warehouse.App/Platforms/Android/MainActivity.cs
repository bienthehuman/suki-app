using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Warehouse.Core.Scanning;

namespace Warehouse.App;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    /// <summary>
    /// A handheld's built-in scanner in keyboard mode types into the activity (FLOWS.md › Scanning sources).
    /// Every key goes to the <see cref="KeyboardWedge"/> before any view has it, so a scan is read whatever
    /// has focus; the Enter that ends a scan is swallowed.
    /// </summary>
    public override bool DispatchKeyEvent(KeyEvent? e)
    {
        if (e is { Action: KeyEventActions.Down } && IPlatformApplication.Current?.Services.GetService<KeyboardWedge>() is { } wedge)
        {
            if (e.KeyCode is Keycode.Enter or Keycode.NumpadEnter)
            {
                if (wedge.Enter())
                {
                    return true;
                }
            }
            else if (e.UnicodeChar > 0)
            {
                wedge.Key((char)e.UnicodeChar);
            }
        }

        return base.DispatchKeyEvent(e);
    }
}
