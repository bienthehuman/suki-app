using Warehouse.ApiClient.Models;

namespace Warehouse.Core.PickLists;

public enum PickListFilter
{
    /// <summary><c>assigned=me&amp;status=open</c>.</summary>
    Mine,

    /// <summary><c>assigned=none&amp;status=open</c>: voided lists stay out.</summary>
    Unassigned,
}

/// <summary>A pick list as the lists screen shows it: no prices (Suki D8), counts worked out once.</summary>
public sealed record PickListSummary(
    int Id,
    string OrderNumber,
    bool Started,
    int Lines,
    int UnitsToPick,
    int UnitsPicked,
    string? AssigneeName)
{
    public bool IsAssigned => AssigneeName is not null;

    public string Contents => $"{Lines} {(Lines == 1 ? "line" : "lines")} · {UnitsToPick} {(UnitsToPick == 1 ? "unit" : "units")}";

    public string Progress => UnitsPicked == 0 ? "Not started" : $"{UnitsPicked} of {UnitsToPick} picked";

    public static PickListSummary From(PickListResource list)
    {
        var lines = list.Lines ?? [];
        return new PickListSummary(
            list.Id ?? 0,
            list.OrderNumber ?? $"List {list.Id}",
            list.OrderStatus == OrderStatus.Picking,
            lines.Count,
            lines.Sum(l => l.QtyToPick ?? 0),
            lines.Sum(l => l.QtyPicked ?? 0),
            list.AssigneeName);
    }
}

/// <summary>One page of lists, and the cursor for the next (Suki's cursor pagination).</summary>
public sealed record PickListPage(IReadOnlyList<PickListSummary> Lists, string? NextCursor);
