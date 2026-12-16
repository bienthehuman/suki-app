namespace Warehouse.Core.Scanning;

/// <summary>
/// The keyboard wedge (FLOWS.md › Scanning sources): a handheld's built-in scanner or a station's USB scanner
/// "types" the code and presses Enter. The platform hands every key the window sees to <see cref="Key"/> and
/// <see cref="Enter"/>, whatever has focus, so a scan works without tapping a field first (test 8).
/// Characters that arrive more than <see cref="MaxGap"/> apart are a person typing, not a scan.
/// </summary>
/// <remarks>
/// The screen on view takes the scans with <see cref="Listen"/>. The last to listen gets them, until it
/// stops: a screen pushed on top takes over, and the one under it has them back when it closes.
/// </remarks>
public sealed class KeyboardWedge(TimeProvider time)
{
    /// <summary>A scanner sends its characters a few milliseconds apart; a fast typist is 80 ms or more.</summary>
    public static readonly TimeSpan MaxGap = TimeSpan.FromMilliseconds(50);

    /// <summary>Shorter bursts are keys pressed together, not a label (EAN-13 labels are 13 characters).</summary>
    public const int MinLength = 4;

    private readonly System.Text.StringBuilder _burst = new();
    private readonly List<Listener> _listeners = [];
    private long _last;

    /// <summary>Sends this screen's scans to <paramref name="receive"/> until the result is disposed.</summary>
    public IDisposable Listen(Func<Scan, Task> receive)
    {
        var listener = new Listener(this, receive);
        _listeners.Add(listener);
        return listener;
    }

    /// <summary>A printable character the window received.</summary>
    public void Key(char character)
    {
        if (char.IsControl(character))
        {
            return;
        }

        if (_burst.Length > 0 && TooSlow())
        {
            _burst.Clear();
        }

        _burst.Append(character);
        _last = time.GetTimestamp();
    }

    /// <summary>
    /// Enter. True when it ended a scan, which went to the screen on view: the platform then swallows the
    /// Enter, so it doesn't also press the button that has focus.
    /// </summary>
    public bool Enter()
    {
        var code = _burst.ToString();
        var fast = _burst.Length > 0 && !TooSlow();
        _burst.Clear();
        if (!fast || code.Length < MinLength || _listeners.Count == 0)
        {
            return false;
        }

        _ = _listeners[^1].Receive(new Scan(code, ScanSource.Wedge));
        return true;
    }

    private bool TooSlow() => time.GetElapsedTime(_last) > MaxGap;

    private sealed class Listener(KeyboardWedge wedge, Func<Scan, Task> receive) : IDisposable
    {
        public Func<Scan, Task> Receive { get; } = receive;

        public void Dispose() => wedge._listeners.Remove(this);
    }
}
