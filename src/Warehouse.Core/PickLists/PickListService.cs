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

            return PickListSummary.From(claimed?.Data ?? throw NoList("claim"));
        }, cancellationToken);

    public async Task<PickList> GetAsync(int listId, CancellationToken cancellationToken = default)
    {
        var found = await client().PickLists[listId].GetAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        return PickList.From(found?.Data ?? throw NoList("list"));
    }

    public Task<ActionResult<PickList>> PickAsync(int listId, int lineId, string barcode, int qty, CancellationToken cancellationToken = default)
    {
        var code = barcode.Trim();

        // The body is part of the action: the same code and quantity reuse the key, anything else is new.
        return actions.RunAsync($"pick:{listId}:{lineId}", $"{code}|{qty}", async (key, ct) =>
        {
            var picked = await client().PickLists[listId].Lines[lineId].Pick.PostAsync(
                new PickRequest { Barcode = code, Qty = qty },
                config => config.Headers.Add(SukiApi.IdempotencyKeyHeader, key), ct).ConfigureAwait(false);

            return PickList.From(picked?.Data ?? throw NoList("pick"));
        }, cancellationToken);
    }

    public Task<ActionResult<PickList>> UnpickAsync(int listId, int lineId, CancellationToken cancellationToken = default) =>
        actions.RunAsync($"unpick:{listId}:{lineId}", "", async (key, ct) =>
        {
            var unpicked = await client().PickLists[listId].Lines[lineId].Unpick.PostAsync(
                config => config.Headers.Add(SukiApi.IdempotencyKeyHeader, key), ct).ConfigureAwait(false);

            return PickList.From(unpicked?.Data ?? throw NoList("unpick"));
        }, cancellationToken);

    public Task<ActionResult<PickList>> PackAsync(int orderId, CancellationToken cancellationToken = default) =>
        actions.RunAsync($"pack:{orderId}", "", async (key, ct) =>
        {
            var packed = await client().Orders[orderId].Pack.PostAsync(
                config => config.Headers.Add(SukiApi.IdempotencyKeyHeader, key), ct).ConfigureAwait(false);

            return PickList.From(packed?.Data ?? throw NoList("pack"));
        }, cancellationToken);

    public Task<ActionResult<PickList>> UnpackAsync(int orderId, CancellationToken cancellationToken = default) =>
        actions.RunAsync($"unpack:{orderId}", "", async (key, ct) =>
        {
            var unpacked = await client().Orders[orderId].Unpack.PostAsync(
                config => config.Headers.Add(SukiApi.IdempotencyKeyHeader, key), ct).ConfigureAwait(false);

            return PickList.From(unpacked?.Data ?? throw NoList("unpack"));
        }, cancellationToken);

    private static ApiProblemException NoList(string answer) =>
        new(new ApiProblem(200, null, null, $"The {answer} answer had no pick list.", null, null), ErrorClass.Bug);
}
