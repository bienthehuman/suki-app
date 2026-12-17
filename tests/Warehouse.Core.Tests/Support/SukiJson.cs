namespace Warehouse.Core.Tests.Support;

/// <summary>Bodies shaped like Suki's PickListResource and its cursor pages.</summary>
public static class SukiJson
{
    public static string List(int id, string order, int? assignedTo = null, string? assignee = null, int lines = 2, int qty = 3, int picked = 0, string orderStatus = "approved", string status = "open") =>
        $$"""
        {"id":{{id}},"order_id":{{id + 100}},"order_number":"{{order}}","order_status":"{{orderStatus}}","warehouse_id":1,"status":"{{status}}",
         "assigned_to":{{(assignedTo is null ? "null" : assignedTo)}},"assignee_name":{{(assignee is null ? "null" : $"\"{assignee}\"")}},
         "lines":[{{string.Join(",", Enumerable.Range(1, lines).Select(l =>
            $$"""{"id":{{(id * 10) + l}},"product_id":{{l}},"sku":"SKU-{{l}}","name":"Item {{l}}","barcode":"490000000{{l}}","unit":"pc","qty_to_pick":{{qty}},"qty_picked":{{(l == 1 ? picked : 0)}}}"""))}}]}
        """;

    public static string Page(string? next, params string[] lists) =>
        "{\"data\":[" + string.Join(",", lists) + "],\"meta\":{\"limit\":25,\"next_cursor\":"
        + (next is null ? "null" : $"\"{next}\"") + ",\"prev_cursor\":null}}";

    public static string One(string list) => "{\"data\":" + list + "}";

    public const string Me = """{"data":{"id":7,"name":"Wes Warehouse","email":"warehouse@suki.test","role":"warehouse","warehouse_id":1,"customer_id":null,"permissions":[]}}""";
}
