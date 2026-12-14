using Warehouse.Core.Actions;

namespace Warehouse.Core.PickLists;

public interface IPickListService
{
    Task<PickListPage> ListAsync(PickListFilter filter, string? cursor = null, CancellationToken cancellationToken = default);

    /// <summary>Takes an unassigned list. Idempotent: Retry after a dropped answer can't claim twice.</summary>
    Task<ActionResult<PickListSummary>> ClaimAsync(int listId, CancellationToken cancellationToken = default);
}
