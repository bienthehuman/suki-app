namespace Warehouse.Core.Platform;

/// <summary>
/// The app coming back to the foreground (RELIABILITY.md › Stale data): the screen on view fetches its
/// data again, because a manager may have cancelled or reassigned the list meanwhile. The host calls
/// <see cref="Resume"/>; MAUI doesn't fire a page's OnAppearing on resume.
/// </summary>
public sealed class AppLifecycle
{
    public event EventHandler? Resumed;

    public void Resume() => Resumed?.Invoke(this, EventArgs.Empty);
}
