using Warehouse.Core.Actions;
using Warehouse.Core.Navigation;
using Warehouse.Core.Scanning;

namespace Warehouse.Core.PickLists;

/// <summary>
/// The pick list calls. Each action takes a <c>label</c>, the action in the worker's words ("the pick of 6
/// bag of RICE-101 for SO-2026-000123"), kept with its key in case it has to be offered again later.
/// </summary>
public interface IPickListService
{
    Task<PickListPage> ListAsync(PickListFilter filter, string? cursor = null, CancellationToken cancellationToken = default);

    /// <summary>Takes an unassigned list. Idempotent: Retry after a dropped answer can't claim twice.</summary>
    Task<ActionResult<PickListSummary>> ClaimAsync(int listId, string? label = null, CancellationToken cancellationToken = default);

    /// <summary>One list with its lines and their barcodes. Fetched on every visit to its screen.</summary>
    Task<PickList> GetAsync(int listId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records <paramref name="qty"/> more picked on a line. The same barcode and quantity after a dropped
    /// answer reuse the key, so Suki counts them once; a changed quantity is a new action. The source says
    /// how the barcode was scanned (Suki S4); null sends none, as a pick saved before 2B.2 was sent.
    /// </summary>
    Task<ActionResult<PickList>> PickAsync(int listId, int lineId, string barcode, int qty, ScanSource? source, string? label = null, CancellationToken cancellationToken = default);

    /// <summary>Puts a line back to nothing picked (the correction for a pick, FLOWS.md › Correction paths).</summary>
    Task<ActionResult<PickList>> UnpickAsync(int listId, int lineId, string? label = null, CancellationToken cancellationToken = default);

    /// <summary>Marks a fully picked order packed (FLOWS.md › Picking, step 7). Suki answers with its pick list.</summary>
    Task<ActionResult<PickList>> PackAsync(int orderId, string? label = null, CancellationToken cancellationToken = default);

    /// <summary>Reopens a packed order to picking, the correction for a pack.</summary>
    Task<ActionResult<PickList>> UnpackAsync(int orderId, string? label = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sends a pending action again with its saved key (after the app was closed, say), so Suki replays the
    /// first answer if it got it. Succeeds with the place to reopen: the lists for a claim, else the pick list.
    /// </summary>
    Task<ActionResult<Place>> ResendAsync(PendingAction action, CancellationToken cancellationToken = default);
}
