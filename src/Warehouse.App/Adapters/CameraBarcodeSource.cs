using Warehouse.App.Views;
using Warehouse.Core.Scanning;

namespace Warehouse.App.Adapters;

/// <summary>
/// The camera, on Android (decision W13: Windows stations use a wedge scanner). Asks for the permission the
/// first time Scan is tapped; a denial is reported, never thrown, so the screen can explain and offer typing.
/// </summary>
public sealed class CameraBarcodeSource(IAppInfo appInfo) : IBarcodeSource
{
    public bool IsAvailable => true;

    public async Task<ScanResult> ScanAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await MainThread.InvokeOnMainThreadAsync(async () =>
            {
                var status = await Permissions.CheckStatusAsync<Permissions.Camera>();
                if (status != PermissionStatus.Granted)
                {
                    status = await Permissions.RequestAsync<Permissions.Camera>();
                }

                if (status != PermissionStatus.Granted)
                {
                    return new ScanResult(ScanStatus.PermissionDenied);
                }

                var page = new ScannerPage();
                await Shell.Current.Navigation.PushModalAsync(page, animated: false);
                using (cancellationToken.Register(() => MainThread.BeginInvokeOnMainThread(() => _ = page.Navigation.PopModalAsync(false))))
                {
                    var code = await page.Result;
                    return code is null ? ScanResult.Cancelled : ScanResult.Read(code);
                }
            });
        }
        catch (Exception e) when (e is FeatureNotSupportedException or PermissionException or InvalidOperationException)
        {
            return new ScanResult(ScanStatus.Unavailable);
        }
    }

    public void OpenAppSettings() => appInfo.ShowSettingsUI();
}
