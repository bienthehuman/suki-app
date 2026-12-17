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
/// back to after a 401 and login (test 5). Kept in memory: restoring after the app is killed waits for
/// the pending actions in SQLite (2A.1).
/// </summary>
public sealed class Workplace
{
    private readonly Lock _gate = new();
    private (Place Place, string? Email)? _resume;

    public Place Current { get; private set; } = Place.Lists;

    public void Visit(Place place)
    {
        lock (_gate)
        {
            Current = place;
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
    /// After login: where to go back to. Only for the same account; someone else signing in on the device
    /// starts at the lists.
    /// </summary>
    public Place TakeResume(string email)
    {
        lock (_gate)
        {
            var resume = _resume;
            _resume = null;
            return resume is { } held && string.Equals(held.Email, email, StringComparison.OrdinalIgnoreCase) ? held.Place : Place.Lists;
        }
    }

    /// <summary>On sign-out: nothing to come back to.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _resume = null;
            Current = Place.Lists;
        }
    }
}
