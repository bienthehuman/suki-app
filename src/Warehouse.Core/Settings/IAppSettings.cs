namespace Warehouse.Core.Settings;

/// <summary>
/// Plain settings kept in <c>Preferences</c> on the device (docs/ARCHITECTURE.md). Never the token:
/// that is <see cref="Auth.ITokenStore"/>.
/// </summary>
public interface IAppSettings
{
    /// <summary>What the user typed for the server, as entered; <see cref="ServerAddress"/> reads it.</summary>
    string? ServerAddress { get; set; }

    /// <summary>The last email that signed in, so the login screen can fill it in.</summary>
    string? LastEmail { get; set; }

    /// <summary>A random ID made on first launch and kept for the life of the install (decision W10).</summary>
    string InstallId { get; }

    /// <summary>Settings › Theme. System until picked.</summary>
    ThemeChoice Theme { get; set; }

    /// <summary>Settings › Sound: the scan beeps. On until switched off.</summary>
    bool Sound { get; set; }

    /// <summary>Settings › Vibration: the scan pulses. On until switched off.</summary>
    bool Vibration { get; set; }

    /// <summary>
    /// Where the worker last was, kept by <see cref="Navigation.Workplace"/> so a launch after Android ended
    /// the process can reopen it (2C.3). Its own format; null when there's nothing to reopen.
    /// </summary>
    string? Place { get; set; }
}
