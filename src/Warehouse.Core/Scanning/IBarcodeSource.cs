namespace Warehouse.Core.Scanning;

/// <summary>
/// The camera scanner: a full-screen page that returns the first code it reads (FLOWS.md › Scanning
/// sources). The keyboard wedge (2B.2) feeds the same ViewModel methods without a request.
/// </summary>
public interface IBarcodeSource
{
    /// <summary>False where there is no camera to scan with, e.g. a Windows packing station (decision W13).</summary>
    bool IsAvailable { get; }

    /// <summary>Asks for the camera permission if needed, then scans until a code is read or the worker cancels.</summary>
    Task<ScanResult> ScanAsync(CancellationToken cancellationToken = default);

    /// <summary>Opens this app's page in the system settings, where a denied camera permission is turned back on.</summary>
    void OpenAppSettings();
}

/// <summary>No camera: the barcode is typed.</summary>
public sealed class NoBarcodeSource : IBarcodeSource
{
    public bool IsAvailable => false;

    public Task<ScanResult> ScanAsync(CancellationToken cancellationToken = default) => Task.FromResult(new ScanResult(ScanStatus.Unavailable));

    public void OpenAppSettings()
    {
    }
}
