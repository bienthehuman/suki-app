using Warehouse.Core.Settings;

namespace Warehouse.Core.Scanning;

/// <summary>
/// What the device can do for scan feedback: a beep and a vibration, nothing more. The patterns, and the
/// Sound and Vibration switches in Settings, are <see cref="ScanFeedback"/>'s.
/// </summary>
public interface IFeedbackDevice
{
    /// <summary>False where the app makes no sound: Windows stations, whose scanner beeps (decision W29).</summary>
    bool CanBeep { get; }

    bool CanVibrate { get; }

    /// <summary>One short high beep, or one low negative-acknowledge tone.</summary>
    void Beep(bool wrong);

    void Vibrate(TimeSpan length);
}

public sealed class NoFeedbackDevice : IFeedbackDevice
{
    public bool CanBeep => false;

    public bool CanVibrate => false;

    public void Beep(bool wrong)
    {
    }

    public void Vibrate(TimeSpan length)
    {
    }
}

/// <summary>
/// Scan feedback (DESIGN_SYSTEM.md › Scan feedback): one short beep and pulse for a match; two low beeps and
/// two long pulses for a wrong item. Each half stays off when its switch in Settings is off. The flash and
/// the words on the page are never switched off, so turning both off loses nothing a worker needs.
/// </summary>
public sealed class ScanFeedback(IFeedbackDevice device, IAppSettings settings, TimeProvider time) : IFeedback
{
    public static readonly TimeSpan MatchPulse = TimeSpan.FromMilliseconds(80);
    public static readonly TimeSpan WrongPulse = TimeSpan.FromMilliseconds(400);
    public static readonly TimeSpan WrongGap = TimeSpan.FromMilliseconds(550);

    public void Match() => Signal(wrong: false, MatchPulse);

    /// <summary>The second beep and pulse follow after <see cref="WrongGap"/>, without holding up the screen.</summary>
    public void Wrong() => _ = TwiceAsync();

    private async Task TwiceAsync()
    {
        Signal(wrong: true, WrongPulse);
        await Task.Delay(WrongGap, time).ConfigureAwait(false);
        Signal(wrong: true, WrongPulse);
    }

    private void Signal(bool wrong, TimeSpan pulse)
    {
        if (settings.Sound && device.CanBeep)
        {
            device.Beep(wrong);
        }

        if (settings.Vibration && device.CanVibrate)
        {
            device.Vibrate(pulse);
        }
    }
}
