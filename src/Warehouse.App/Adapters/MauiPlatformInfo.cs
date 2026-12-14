using Warehouse.Core.Platform;

namespace Warehouse.App.Adapters;

public sealed class MauiPlatformInfo(IDeviceInfo device, IAppInfo app) : IPlatformInfo
{
    /// <summary>The model on a handheld; the computer's name at a packing station, which staff recognise.</summary>
    public string DeviceModel => device.Platform == DevicePlatform.WinUI ? device.Name : device.Model;

    public string AppVersion => app.VersionString;

    /// <summary>A local Suki (<c>make up</c> there) in Debug; the host's localhost is 10.0.2.2 from the emulator.</summary>
    public string? DefaultServerAddress =>
#if DEBUG
        device.Platform == DevicePlatform.Android ? "http://10.0.2.2:8280" : "http://localhost:8280";
#else
        null;
#endif
}
