using System.Globalization;
using Warehouse.ApiClient;
using Warehouse.ApiClient.Models;
using Warehouse.ApiClient.PickLists;
using Warehouse.Core.Actions;
using Warehouse.Core.Api;
using Warehouse.Core.Navigation;
using Warehouse.Core.Scanning;
using Warehouse.Core.Stock;

namespace Warehouse.Core.PickLists;

public sealed class PickListService(Func<SukiClient> client, IdempotentAction actions, IStockService stock) : IPickListService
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

    public Task<ActionResult<PickListSummary>> ClaimAsync(int listId, string? label = null, CancellationToken cancellationToken = default) =>
        actions.RunAsync($"claim:{listId}", "", label ?? $"your claim on pick list {listId}", async (key, ct) =>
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

    public Task<ActionResult<PickList>> PickAsync(int listId, int lineId, string barcode, int qty, ScanSource? source, string? label = null, CancellationToken cancellationToken = default)
    {
        var code = barcode.Trim();

        // The body is part of the action: the same code, quantity and source reuse the key, anything else is new.
        return actions.RunAsync($"pick:{listId}:{lineId}", PickBody(code, qty, source), label ?? $"a pick of {qty} on pick list {listId}", async (key, ct) =>
        {
            var picked = await client().PickLists[listId].Lines[lineId].Pick.PostAsync(
                new PickRequest { Barcode = code, Qty = qty, Source = Wire(source) },
                config => config.Headers.Add(SukiApi.IdempotencyKeyHeader, key), ct).ConfigureAwait(false);

            return PickList.From(picked?.Data ?? throw NoList("pick"));
        }, cancellationToken);
    }

    public Task<ActionResult<PickList>> UnpickAsync(int listId, int lineId, string? label = null, CancellationToken cancellationToken = default) =>
        actions.RunAsync($"unpick:{listId}:{lineId}", "", label ?? $"an unpick on pick list {listId}", async (key, ct) =>
        {
            var unpicked = await client().PickLists[listId].Lines[lineId].Unpick.PostAsync(
                config => config.Headers.Add(SukiApi.IdempotencyKeyHeader, key), ct).ConfigureAwait(false);

            return PickList.From(unpicked?.Data ?? throw NoList("unpick"));
        }, cancellationToken);

    public Task<ActionResult<PickList>> PackAsync(int orderId, string? label = null, CancellationToken cancellationToken = default) =>
        actions.RunAsync($"pack:{orderId}", "", label ?? $"packing order {orderId}", async (key, ct) =>
        {
            var packed = await client().Orders[orderId].Pack.PostAsync(
                config => config.Headers.Add(SukiApi.IdempotencyKeyHeader, key), ct).ConfigureAwait(false);

            return PickList.From(packed?.Data ?? throw NoList("pack"));
        }, cancellationToken);

    public Task<ActionResult<PickList>> UnpackAsync(int orderId, string? label = null, CancellationToken cancellationToken = default) =>
        actions.RunAsync($"unpack:{orderId}", "", label ?? $"unpacking order {orderId}", async (key, ct) =>
        {
            var unpacked = await client().Orders[orderId].Unpack.PostAsync(
                config => config.Headers.Add(SukiApi.IdempotencyKeyHeader, key), ct).ConfigureAwait(false);

            return PickList.From(unpacked?.Data ?? throw NoList("unpack"));
        }, cancellationToken);

    public async Task<ActionResult<Place>> ResendAsync(PendingAction action, CancellationToken cancellationToken = default)
    {
        // The same scope and body as the first time, so RunAsync finds the saved key and Suki replays.
        var parts = action.Scope.Split(':');
        var ids = parts.Skip(1).Select(p => int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0).ToArray();
        switch (parts[0], ids)
        {
            case ("claim", [var list]):
                return Then(await ClaimAsync(list, action.Label, cancellationToken).ConfigureAwait(false), _ => Place.Lists);
            case ("pick", [var list, var line]) when ParsePickBody(action.Body) is var (code, qty, source):
                return Then(await PickAsync(list, line, code, qty, source, action.Label, cancellationToken).ConfigureAwait(false), p => new Place(p.Id));
            case ("unpick", [var list, var line]):
                return Then(await UnpickAsync(list, line, action.Label, cancellationToken).ConfigureAwait(false), p => new Place(p.Id));
            case ("pack", [var order]):
                return Then(await PackAsync(order, action.Label, cancellationToken).ConfigureAwait(false), p => new Place(p.Id));
            case (StockService.Scope, []) when StockService.ParseBody(action.Body) is { } lines:
                return Then(await stock.CountAsync(lines, action.Label, cancellationToken).ConfigureAwait(false), _ => Place.Lists);
            case ("unpack", [var order]):
                return Then(await UnpackAsync(order, action.Label, cancellationToken).ConfigureAwait(false), p => new Place(p.Id));
            default:
                // Saved by a build that knew an action this one doesn't: it can't be sent as it was.
                await actions.DiscardAsync(action.Scope).ConfigureAwait(false);
                return new ActionResult<Place>(null, new ApiProblemException(
                    new ApiProblem(0, null, null, $"This version of the app can't send {action.Label}.", null, null), ErrorClass.Bug));
        }
    }

    /// <summary><c>code|qty|source</c>; a pick saved before 2B.2 is <c>code|qty</c>, and is sent again without a source.</summary>
    private static string PickBody(string code, int qty, ScanSource? source) =>
        $"{code}|{qty.ToString(CultureInfo.InvariantCulture)}" + (source is { } s ? $"|{s}" : "");

    private static (string Code, int Qty, ScanSource? Source)? ParsePickBody(string body)
    {
        ScanSource? source = null;
        var bar = body.LastIndexOf('|');
        if (bar > 0 && Enum.TryParse<ScanSource>(body.AsSpan(bar + 1), out var parsed) && Enum.IsDefined(parsed))
        {
            source = parsed;
            body = body[..bar];
            bar = body.LastIndexOf('|');
        }

        return bar > 0 && int.TryParse(body.AsSpan(bar + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var qty)
            ? (body[..bar], qty, source)
            : null;
    }

    private static PickSource? Wire(ScanSource? source) => source switch
    {
        ScanSource.Camera => PickSource.Camera,
        ScanSource.Wedge => PickSource.Wedge,
        ScanSource.Manual => PickSource.Manual,
        _ => null,
    };

    private static ActionResult<Place> Then<T>(ActionResult<T> result, Func<T, Place> place) =>
        new(result.Succeeded ? place(result.Value!) : null, result.Problem);

    private static ApiProblemException NoList(string answer) =>
        new(new ApiProblem(200, null, null, $"The {answer} answer had no pick list.", null, null), ErrorClass.Bug);
}
