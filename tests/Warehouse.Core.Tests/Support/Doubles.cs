using Warehouse.Core.Auth;
using Warehouse.Core.Navigation;
using Warehouse.Core.Platform;
using Warehouse.Core.Scanning;
using Warehouse.Core.Settings;

namespace Warehouse.Core.Tests.Support;

public sealed class InMemoryAppSettings : IAppSettings
{
    public string? ServerAddress { get; set; }

    public string? LastEmail { get; set; }

    public string InstallId { get; set; } = "3f9a0c1e5b7d4e2a";
}

public sealed class FakePlatform : IPlatformInfo
{
    public string DeviceModel { get; set; } = "Pixel 8";

    public string AppVersion { get; set; } = "0.1.0";

    public string? DefaultServerAddress { get; set; } = "http://10.0.2.2:8280";
}

public sealed class RecordingNavigator : INavigator
{
    public List<string> Routes { get; } = [];

    public Task GoToAsync(string route)
    {
        Routes.Add(route);
        return Task.CompletedTask;
    }
}

/// <summary>Answers every confirm sheet with <see cref="Answer"/>, and records what it was asked.</summary>
public sealed class ScriptedDialogs : IDialogs
{
    public bool Answer { get; set; } = true;

    public List<string> Asked { get; } = [];

    public Task<bool> ConfirmAsync(string title, string message, string accept, string cancel)
    {
        Asked.Add($"{title} {message}");
        return Task.FromResult(Answer);
    }
}

public sealed class RecordingSessionExpiry : ISessionExpiry
{
    public int Count { get; private set; }

    public Task SessionExpiredAsync()
    {
        Count++;
        return Task.CompletedTask;
    }
}

/// <summary>Whether the display is being kept on, and every change.</summary>
public sealed class RecordingScreenAwake : IScreenAwake
{
    public List<bool> Changes { get; } = [];

    public bool IsOn => Changes.Count > 0 && Changes[^1];

    public void KeepOn(bool keepOn) => Changes.Add(keepOn);
}

/// <summary>The camera, answering each scan from a queue the test fills, and counting the settings visits.</summary>
public sealed class ScriptedScanner : IBarcodeSource
{
    public Queue<ScanResult> Results { get; } = new();

    public bool IsAvailable { get; set; } = true;

    public int SettingsOpened { get; private set; }

    public Task<ScanResult> ScanAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Results.Count > 0 ? Results.Dequeue() : ScanResult.Cancelled);

    public void OpenAppSettings() => SettingsOpened++;
}

/// <summary>Every sound-and-vibration call, as "match" or "wrong".</summary>
public sealed class RecordingFeedback : IFeedback
{
    public List<string> Calls { get; } = [];

    public void Match() => Calls.Add("match");

    public void Wrong() => Calls.Add("wrong");
}
