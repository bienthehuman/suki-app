using Warehouse.Core.Actions;
using Warehouse.Core.Auth;
using Warehouse.Core.Settings;

namespace Warehouse.Core.Navigation;

/// <summary>
/// Where the app opens (FLOWS.md › Interruptions, 2C.3). Android may end the process while the app is in
/// the background; opening it again returns the worker to the list and line they were on, each fetched again
/// by its screen, as after a 401 (test 5). Not signed in, login opens, and signing in as the same person
/// returns there. An action Suki never confirmed comes first: the app opens on the lists, where it's offered.
/// </summary>
public sealed class Launch(IAuthService auth, Workplace workplace, IdempotentAction actions, IAppSettings settings, INavigator navigator)
{
    public async Task OpenAsync(CancellationToken cancellationToken = default)
    {
        // The Retry banner is on the lists; a reopened line on top would hide it (W23).
        var unconfirmed = await actions.UnconfirmedAsync(cancellationToken);
        if (unconfirmed.Count == 0)
        {
            workplace.HoldSaved();
        }

        if (!await auth.IsSignedInAsync(cancellationToken))
        {
            return; // login is the first screen
        }

        foreach (var route in workplace.TakeResume(settings.LastEmail).Routes)
        {
            await navigator.GoToAsync(route);
        }
    }
}
