using System.Reflection;
using Warehouse.Core.Api;

namespace Warehouse.App.Adapters;

/// <summary>
/// Crash reports in Sentry (ARCHITECTURE.md › Crash reports, W14). Crashes are caught by Sentry.Maui
/// itself; this reports Suki's Bug answers, tagged with the error ID that finds the request in Suki's log.
/// Only in a release build given a DSN (<see cref="Dsn"/>).
/// </summary>
public sealed class SentryCrashReports : ICrashReports
{
    /// <summary>The DSN the build was given (<c>-p:SentryDsn=</c>), or null: then nothing is reported.</summary>
    public static string? Dsn { get; } = typeof(SentryCrashReports).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(a => a.Key == "SentryDsn")?.Value is { Length: > 0 } dsn ? dsn : null;

    /// <summary>Sentry's options: nothing that says who the worker is or what they sent.</summary>
    public static void Configure(Sentry.Maui.SentryMauiOptions options)
    {
        options.Dsn = Dsn;
        options.SendDefaultPii = false;
        options.AttachScreenshot = false;
        options.IncludeTextInBreadcrumbs = false;
        options.IncludeTitleInBreadcrumbs = false;
        options.SetBeforeSend(e =>
        {
            // The device's and the PC's names are often a person's ("Ana's phone").
            e.Contexts.Device.Name = null;
            e.ServerName = null;
            e.User = new SentryUser();
            return e;
        });
    }

    public void Bug(ApiProblemException bug, string method, string path) =>
        SentrySdk.CaptureMessage(BugReport.Title(bug, method, path), scope =>
        {
            scope.Level = SentryLevel.Error;
            scope.SetFingerprint(["suki-bug", method, bug.Status?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "", bug.Slug ?? "", BugReport.Route(path)]);
            scope.SetTag("error_id", bug.Problem.ErrorId ?? "none");
            scope.SetTag("status", bug.Status?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "none");
            scope.SetTag("problem", bug.Slug ?? "none");
            scope.SetTag("route", $"{method} {BugReport.Route(path)}");
        });
}
