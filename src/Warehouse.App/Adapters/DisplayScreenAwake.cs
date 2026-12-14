using Warehouse.Core.Platform;

namespace Warehouse.App.Adapters;

/// <summary><c>DeviceDisplay.KeepScreenOn</c>, set on the UI thread.</summary>
public sealed class DisplayScreenAwake(IDeviceDisplay display) : IScreenAwake
{
    public void KeepOn(bool keepOn) => MainThread.BeginInvokeOnMainThread(() => display.KeepScreenOn = keepOn);
}
