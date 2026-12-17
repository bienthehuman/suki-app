using System.Globalization;
using Warehouse.Core.Actions;
using Warehouse.Core.Settings;

namespace Warehouse.Core.Navigation;

/// <summary>Where the worker is: on the lists, in a pick list, or on one of its lines.</summary>
public sealed record Place(int? ListId = null, int? LineId = null)
{
    public static Place Lists { get; } = new();

    /// <summary>The routes that rebuild this place from the lists, one push at a time, so each page gets its parameters.</summary>
    public IReadOnlyList<string> Routes => (ListId, LineId) switch
    {
        ({ } list, { } line) => [Navigation.Routes.Lists, Navigation.Routes.PickList(list), Navigation.Routes.PickLine(list, line)],
        ({ } list, null) => [Navigation.Routes.Lists, Navigation.Routes.PickList(list)],
        _ => [Navigation.Routes.Lists],
    };
}

/// <summary>
/// The screen the worker is on, saved on every visit (ARCHITECTURE.md › Screen state), and the one to go
/// back to after a 401 and login (test 5). It is also kept on the device, with who was signed in and when,
/// so a launch after Android ended the process in the background reopens it (<see cref="Launch"/>, 2C.3).
/// </summary>
public sealed class Workplace(IAppSettings settings, TimeProvider time)
{
    /// <summary>A place older than this isn't reopened: one shift, like an unconfirmed action (W46).</summary>
    public static readonly TimeSpan MaxAge = IdempotentAction.MaxAge;

    private readonly Lock _gate = new();
    private (Place Place, string? Email)? _resume;

    public Place Current { get; private set; } = Place.Lists;

    public void Visit(Place place)
    {
        lock (_gate)
        {
            Current = place;
            settings.Place = Format(place, settings.LastEmail, time.GetUtcNow());
        }
    }

    /// <summary>The session ended: keep where the worker was, for whoever signed in as.</summary>
    public void Hold(string? email)
    {
        lock (_gate)
        {
            // Several requests can fail at once; the first keeps the place.
            _resume ??= (Current, email);
        }
    }

    /// <summary>
    /// At launch: the place kept on the device from the last run, held as after a 401, if it's from this
    /// shift. Signed in, the app goes straight back; otherwise signing in again as the same person does.
    /// </summary>
    public void HoldSaved()
    {
        lock (_gate)
        {
            if (Parse(settings.Place) is { } saved && time.GetUtcNow() - saved.At <= MaxAge)
            {
                _resume ??= (saved.Place, saved.Email);
            }
        }
    }

    /// <summary>
    /// After login: where to go back to. Only for the same account; someone else signing in on the device
    /// starts at the lists.
    /// </summary>
    public Place TakeResume(string? email)
    {
        lock (_gate)
        {
            var resume = _resume;
            _resume = null;
            return resume is { } held && email is not null && string.Equals(held.Email, email, StringComparison.OrdinalIgnoreCase) ? held.Place : Place.Lists;
        }
    }

    /// <summary>On sign-out: nothing to come back to, now or after a restart.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _resume = null;
            Current = Place.Lists;
            settings.Place = null;
        }
    }

    /// <summary><c>list/line/unix-seconds/email</c>, e.g. <c>5/52/1797600000/warehouse@suki.test</c>; the line may be empty.</summary>
    public static string Format(Place place, string? email, DateTimeOffset at) =>
        string.Create(CultureInfo.InvariantCulture, $"{place.ListId}/{place.LineId}/{at.ToUnixTimeSeconds()}/{email}");

    public static (Place Place, string? Email, DateTimeOffset At)? Parse(string? saved)
    {
        var parts = saved?.Split('/', 4);
        if (parts is not { Length: 4 } || !long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
        {
            return null;
        }

        var list = int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var l) ? l : (int?)null;
        var line = int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : (int?)null;
        if (list is null && line is not null)
        {
            return null;
        }

        return (new Place(list, line), parts[3].Length == 0 ? null : parts[3], DateTimeOffset.FromUnixTimeSeconds(seconds));
    }
}
