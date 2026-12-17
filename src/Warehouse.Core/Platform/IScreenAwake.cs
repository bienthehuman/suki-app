namespace Warehouse.Core.Platform;

/// <summary>Keeps the display on while a pick list is open (FLOWS.md › Device concerns). <c>DeviceDisplay.KeepScreenOn</c> in the app.</summary>
public interface IScreenAwake
{
    void KeepOn(bool keepOn);
}

public sealed class NoScreenAwake : IScreenAwake
{
    public void KeepOn(bool keepOn)
    {
    }
}

/// <summary>
/// Counts the screens that want the display on, so going from the pick list to a line, whichever page's
/// appear and disappear come first, never lets it sleep in between.
/// </summary>
public sealed class KeepAwake(IScreenAwake screen)
{
    private readonly Lock _gate = new();
    private int _holds;

    public bool IsOn
    {
        get
        {
            lock (_gate)
            {
                return _holds > 0;
            }
        }
    }

    public IDisposable Hold()
    {
        lock (_gate)
        {
            if (_holds++ == 0)
            {
                screen.KeepOn(true);
            }
        }

        return new Release(this);
    }

    private void Let()
    {
        lock (_gate)
        {
            if (--_holds == 0)
            {
                screen.KeepOn(false);
            }
        }
    }

    private sealed class Release(KeepAwake owner) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                owner.Let();
            }
        }
    }
}
