namespace Warehouse.Core.Scanning;

/// <summary>
/// Sound and vibration for a scan (DESIGN_SYSTEM.md › Scan feedback). The colour flash is the page's, from
/// <see cref="ScanFlash"/>: feedback is never colour alone.
/// </summary>
public interface IFeedback
{
    /// <summary>One short beep, one short pulse.</summary>
    void Match();

    /// <summary>Two low beeps, two long pulses.</summary>
    void Wrong();
}

public sealed class NoFeedback : IFeedback
{
    public void Match()
    {
    }

    public void Wrong()
    {
    }
}

/// <summary>The full-screen flash the page shows after a scan: Accent for 300 ms, Danger for 600 ms.</summary>
public enum ScanFlash
{
    None,
    Match,
    Wrong,
}
