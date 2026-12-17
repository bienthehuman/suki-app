using Warehouse.Core.Scanning;

namespace Warehouse.App.Adapters;

/// <summary>
/// The beep and the vibration for scan feedback; the patterns and the Settings switches are Core's
/// <see cref="ScanFeedback"/>. Android's tone generator gives the beeps. Windows stations stay silent: their
/// USB scanner beeps on each read, and the flash says match or wrong item (decision W29).
/// </summary>
public sealed class DeviceFeedback(IVibration vibration) : IFeedbackDevice
{
#if ANDROID
    public bool CanBeep => true;
#else
    public bool CanBeep => false;
#endif

    public bool CanVibrate
    {
        get
        {
            try
            {
                return vibration.IsSupported;
            }
            catch (FeatureNotSupportedException)
            {
                return false;
            }
        }
    }

    public void Vibrate(TimeSpan length)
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

    /// <summary>One short high beep for a match; the low negative-acknowledge tone for a wrong item.</summary>
    public void Beep(bool wrong)
    {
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
    public void Beep(bool wrong)
    {
    }
#endif
}
