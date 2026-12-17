using Warehouse.Core.Api;

namespace Warehouse.Core.Actions;

/// <summary>
/// How a user action ended. A failure carries the problem; <see cref="CanRetry"/> says the key was kept,
/// so tapping Retry sends the same action again and Suki can't count it twice.
/// </summary>
public sealed record ActionResult<T>(T? Value, ApiProblemException? Problem)
{
    public bool Succeeded => Problem is null;

    public bool CanRetry => Problem?.Class is ErrorClass.Transient or ErrorClass.Auth;
}
