namespace Warehouse.Core.Platform;

/// <summary>
/// The <c>device_name</c> a token is issued under: the model plus the first 8 characters of the install
/// ID (decision W10), e.g. "Pixel 8 (3f9a0c1e)". Suki keeps one token per device name, so logging in
/// again on this device replaces its token; another device gets its own.
/// </summary>
public static class DeviceName
{
    /// <summary>Suki's limit on <c>device_name</c> (DeviceTokenRequest).</summary>
    public const int MaxLength = 100;

    public static string For(string? model, string installId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(installId);

        var suffix = $" ({installId[..Math.Min(8, installId.Length)]})";
        var name = string.IsNullOrWhiteSpace(model) ? "Device" : model.Trim();

        return name[..Math.Min(name.Length, MaxLength - suffix.Length)] + suffix;
    }
}
