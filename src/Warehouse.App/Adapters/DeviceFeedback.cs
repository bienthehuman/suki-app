using Warehouse.Core.Scanning;

namespace Warehouse.App.Adapters;

/// <summary>
/// Scan feedback a worker can't miss (DESIGN_SYSTEM.md › Scan feedback): a beep and a vibration with every
/// flash. Android's tone generator gives the beeps. Windows stations stay silent: their USB scanner beeps on
/// each read, and the flash says match or wrong item (decision W29). A device without a vibrator just beeps.
/// </summary>
public sealed class DeviceFeedback(IVibration vibration) : IFeedback
{
    public void Match()
    {
        Beep(wrong: false);
        Vibrate(TimeSpan.FromMilliseconds(80));
    }

    /// <summary>Two low beeps and two long pulses, together.</summary>
    public void Wrong() => _ = TwiceAsync();

    private async Task TwiceAsync()
    {
        Beep(wrong: true);
        Vibrate(TimeSpan.FromMilliseconds(400));
        await Task.Delay(550);
        Beep(wrong: true);
        Vibrate(TimeSpan.FromMilliseconds(400));
    }

    private void Vibrate(TimeSpan length)
    {
        try
        {
            if (vibration.IsSupported)
            {
                vibration.Vibrate(length);
            }
        }
        catch (FeatureNotSupportedException)
        {
        }
    }

#if ANDROID
    private static readonly Lazy<Android.Media.ToneGenerator?> _tones = new(() =>
    {
        try
        {
            return new Android.Media.ToneGenerator(Android.Media.Stream.Notification, 90);
        }
        catch (Java.Lang.RuntimeException)
        {
            return null; // no audio: the flash and vibration still say it
        }
    });

    private static void Beep(bool wrong)
    {
        // One short high beep for a match; the low negative-acknowledge tone, played twice, for a wrong item.
        if (wrong)
        {
            _tones.Value?.StartTone(Android.Media.Tone.PropNack, 250);
        }
        else
        {
            _tones.Value?.StartTone(Android.Media.Tone.PropBeep, 120);
        }
    }
#else
    private static void Beep(bool wrong)
    {
    }
#endif
}
