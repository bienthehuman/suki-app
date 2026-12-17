namespace Warehouse.Core.Auth;

/// <summary>
/// Told when Suki answers 401 to a signed-in request (the shift's token expired, it was revoked, or the
/// user was deactivated), after the token is cleared. Core's <see cref="SessionResume"/> keeps the screen to
/// come back to and goes to login (test 5).
/// </summary>
public interface ISessionExpiry
{
    Task SessionExpiredAsync();
}

/// <summary>The default: nothing to tell. The app registers its own.</summary>
public sealed class NoSessionExpiry : ISessionExpiry
{
    public Task SessionExpiredAsync() => Task.CompletedTask;
}
