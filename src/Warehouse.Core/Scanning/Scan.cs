namespace Warehouse.Core.Scanning;

/// <summary>Where a code came from (FLOWS.md › Scanning sources). Sent to Suki with the pick (S4, decision W19).</summary>
public enum ScanSource
{
    Camera,
    Wedge,
    Manual,
}

/// <summary>One code read or typed. The picking ViewModels take these, whatever produced them.</summary>
public sealed record Scan(string Code, ScanSource Source);

public enum ScanStatus
{
    /// <summary>A code was read.</summary>
    Scanned,

    /// <summary>The worker closed the scanner.</summary>
    Cancelled,

    /// <summary>No camera permission: explain, offer the app's settings and typing the code.</summary>
    PermissionDenied,

    /// <summary>No camera on this device (a Windows station), or it failed to start.</summary>
    Unavailable,
}

public sealed record ScanResult(ScanStatus Status, string? Code = null)
{
    public static ScanResult Cancelled { get; } = new(ScanStatus.Cancelled);

    public static ScanResult Read(string code) => new(ScanStatus.Scanned, code);
}
