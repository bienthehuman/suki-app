using Warehouse.ApiClient.Models;

namespace Warehouse.Core.PickLists;

/// <summary>
/// One pick list with its lines, as the pick list and pick line screens show it. <paramref name="Cancelled"/>:
/// a manager cancelled the order, so Suki voided the list and nothing on it can change (test 7).
/// </summary>
public sealed record PickList(int Id, string OrderNumber, bool Started, IReadOnlyList<PickLine> Lines, int OrderId = 0, bool Packed = false, bool Cancelled = false)
{
    public int Units => Lines.Sum(l => l.QtyToPick);

    /// <summary>Every line picked and not packed yet: Pack is the next step.</summary>
    public bool ReadyToPack => AllPicked && !Packed;

    public int LinesDone => Lines.Count(l => l.IsDone);

    public bool AllPicked => Lines.Count > 0 && Lines.All(l => l.IsDone);

    public string Progress => $"{LinesDone} of {Lines.Count} {(Lines.Count == 1 ? "line" : "lines")} picked";

    public PickLine? Line(int lineId) => Lines.FirstOrDefault(l => l.Id == lineId);

    /// <summary>The first line still to pick after <paramref name="lineId"/>, wrapping round; null when all are done.</summary>
    public PickLine? NextToPick(int lineId)
    {
        var at = Lines.ToList().FindIndex(l => l.Id == lineId);
        return Lines.Skip(at + 1).Concat(Lines.Take(at + 1)).FirstOrDefault(l => !l.IsDone);
    }

    public static PickList From(PickListResource list) => new(
        list.Id ?? 0,
        list.OrderNumber ?? $"List {list.Id}",
        list.OrderStatus == OrderStatus.Picking,
        [.. (list.Lines ?? []).Select(PickLine.From)],
        list.OrderId ?? 0,
        list.OrderStatus == OrderStatus.Packed,
        list.Status == PickListStatus.Voided || list.OrderStatus == OrderStatus.Cancelled);
}

/// <summary>One line: what to take from the shelf, and how much of it Suki has recorded.</summary>
public sealed record PickLine(int Id, string Sku, string Barcode, string Name, string Unit, int QtyToPick, int QtyPicked)
{
    public int Left => Math.Max(0, QtyToPick - QtyPicked);

    public bool IsDone => QtyPicked >= QtyToPick;

    public bool IsStarted => QtyPicked > 0;

    /// <summary><c>picked / to pick</c>, as the line row shows it.</summary>
    public string Count => $"{QtyPicked} / {QtyToPick}";

    public string Status => IsDone ? "Picked" : IsStarted ? $"{Left} left" : "To pick";

    /// <summary>
    /// The quick check before anything is sent (FLOWS.md › Picking, step 5). Suki compares the same way,
    /// trimmed and upper-cased, and stays the judge: a match here only means the app will send it.
    /// </summary>
    public bool Matches(string? code) =>
        !string.IsNullOrWhiteSpace(code) && string.Equals(code.Trim().ToUpperInvariant(), Barcode, StringComparison.Ordinal);

    public static PickLine From(PickListLineResource line) => new(
        line.Id ?? 0,
        line.Sku ?? "",
        line.Barcode ?? "",
        line.Name ?? "",
        line.Unit ?? "",
        line.QtyToPick ?? 0,
        line.QtyPicked ?? 0);
}
