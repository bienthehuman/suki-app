using Warehouse.ApiClient;
using Warehouse.ApiClient.Models;
using Warehouse.ApiClient.PickLists;
using Warehouse.Core.Actions;
using Warehouse.Core.Api;

namespace Warehouse.Core.PickLists;

public sealed class PickListService(Func<SukiClient> client, IdempotentAction actions) : IPickListService
{
    public const int PageSize = 25;

    public async Task<PickListPage> ListAsync(PickListFilter filter, string? cursor = null, CancellationToken cancellationToken = default)
    {
        var page = await client().PickLists.GetAsync(config =>
        {
            config.QueryParameters.Assigned = filter == PickListFilter.Mine ? GetAssignedQueryParameterType.Me : GetAssignedQueryParameterType.None;
            config.QueryParameters.Status = PickListStatus.Open;
            config.QueryParameters.Limit = PageSize;
            config.QueryParameters.Cursor = cursor;
        }, cancellationToken).ConfigureAwait(false);

        return new PickListPage([.. (page?.Data ?? []).Select(PickListSummary.From)], page?.Meta?.NextCursor);
    }

    public Task<ActionResult<PickListSummary>> ClaimAsync(int listId, CancellationToken cancellationToken = default) =>
        actions.RunAsync($"claim:{listId}", "", async (key, ct) =>
        {
            var claimed = await client().PickLists[listId].Claim.PostAsync(
                config => config.Headers.Add(SukiApi.IdempotencyKeyHeader, key), ct).ConfigureAwait(false);

            return PickListSummary.From(claimed?.Data ?? throw new ApiProblemException(
                new ApiProblem(200, null, null, "The claim answer had no pick list.", null, null), ErrorClass.Bug));
        }, cancellationToken);
}
