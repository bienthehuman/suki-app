namespace Warehouse.Core.Platform;

/// <summary>Facts about the device and build that only the platform knows.</summary>
public interface IPlatformInfo
{
    /// <summary>The device model, e.g. "Pixel 8" or "Windows PC", for the device name.</summary>
    string DeviceModel { get; }

    /// <summary>The display version, e.g. "0.1.0".</summary>
    string AppVersion { get; }

    /// <summary>
    /// What to fill in when no server is set yet: a local Suki in Debug builds (<c>10.0.2.2</c> from the
    /// Android emulator), nothing in Release.
    /// </summary>
    string? DefaultServerAddress { get; }
}
