using Warehouse.Core.Actions;

namespace Warehouse.Core.PickLists;

public interface IPickListService
{
    Task<PickListPage> ListAsync(PickListFilter filter, string? cursor = null, CancellationToken cancellationToken = default);

    /// <summary>Takes an unassigned list. Idempotent: Retry after a dropped answer can't claim twice.</summary>
    Task<ActionResult<PickListSummary>> ClaimAsync(int listId, CancellationToken cancellationToken = default);

    /// <summary>One list with its lines and their barcodes. Fetched on every visit to its screen.</summary>
    Task<PickList> GetAsync(int listId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records <paramref name="qty"/> more picked on a line. The same barcode and quantity after a dropped
    /// answer reuse the key, so Suki counts them once; a changed quantity is a new action.
    /// </summary>
    Task<ActionResult<PickList>> PickAsync(int listId, int lineId, string barcode, int qty, CancellationToken cancellationToken = default);

    /// <summary>Puts a line back to nothing picked (the correction for a pick, FLOWS.md › Correction paths).</summary>
    Task<ActionResult<PickList>> UnpickAsync(int listId, int lineId, CancellationToken cancellationToken = default);

    /// <summary>Marks a fully picked order packed (FLOWS.md › Picking, step 7). Suki answers with its pick list.</summary>
    Task<ActionResult<PickList>> PackAsync(int orderId, CancellationToken cancellationToken = default);

    /// <summary>Reopens a packed order to picking, the correction for a pack.</summary>
    Task<ActionResult<PickList>> UnpackAsync(int orderId, CancellationToken cancellationToken = default);
}
