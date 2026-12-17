using System.Text.RegularExpressions;

namespace Warehouse.Core.Api;

/// <summary>
/// Crash reports (ARCHITECTURE.md › Crash reports, W14): Sentry in a release build given a DSN, nothing
/// otherwise. Crashes are caught by the platform adapter itself; Core reports what it alone knows is a
/// bug, a <see cref="ErrorClass.Bug"/> answer from Suki, with the error ID that finds it in Suki's log.
/// Never a request or response body, a token, or who is signed in.
/// </summary>
public interface ICrashReports
{
    /// <param name="bug">The Bug, its status, problem type and error ID.</param>
    /// <param name="method">The request's method, e.g. <c>POST</c>.</param>
    /// <param name="path">The request's path, without its query.</param>
    void Bug(ApiProblemException bug, string method, string path);
}

public sealed class NoCrashReports : ICrashReports
{
    public void Bug(ApiProblemException bug, string method, string path)
    {
    }
}

/// <summary>What a report says about a Bug, the same on every platform: grouped by where, not by which record.</summary>
public static partial class BugReport
{
    /// <summary><c>/api/v1/pick-lists/5/lines/52/pick</c> → <c>/api/v1/pick-lists/{id}/lines/{id}/pick</c>; a barcode is an id too.</summary>
    public static string Route(string path) => IdSegment().Replace(path, "/{id}");

    /// <summary>One line for the report's title, e.g. <c>500 server-error on POST /api/v1/pick-lists/{id}/claim</c>.</summary>
    public static string Title(ApiProblemException error, string method, string path) =>
        $"{error.Status?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "no status"}"
        + (error.Slug is null ? "" : $" {error.Slug}")
        + $" on {method} {Route(path)}";

    // A segment with a digit in it: an id, or a code like a barcode. v1 is the API's version, not an id.
    [GeneratedRegex(@"/(?!v\d+(?:/|$))[^/]*\d[^/]*")]
    private static partial Regex IdSegment();
}
