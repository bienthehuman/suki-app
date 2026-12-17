using Warehouse.Core.Navigation;
using Warehouse.Core.PickLists;
using Warehouse.Core.Scanning;
using Warehouse.Core.ViewModels.Auth;
using Warehouse.Core.ViewModels.Lists;
using Warehouse.Core.ViewModels.Picking;
using Warehouse.Core.ViewModels.Settings;

namespace Warehouse.Core.Tests.Journey;

/// <summary>
/// The pick journey against a real Suki, through the app's ViewModels (tests 2, 4, 5, 6, 7 and 8): log in, take a
/// list, pick every line, the first one's answer dropped and retried with the same key (test 6) and then
/// checked in the web app as a sales manager (test 2), the last one scanned by a keyboard wedge with no field
/// tapped and seen in the web app as a wedge scan (test 8), the session
/// ending part-way and login bringing the worker back (test 5), then pack and see <c>packed</c> in the web
/// app (test 4). Then unpack and unpick, and start again until a sales manager cancels the order in the web
/// app (test 7). A cancel can't be undone, so each run uses up one demo list; the next run finds another.
/// One test, because Suki allows 5 sign-ins a minute per email: this signs in twice and the login journeys twice.
/// </summary>
[Collection(RealSuki.Collection)]
public sealed class PickJourneyTests
{
    [JourneyFact]
    public async Task T2_T4_T5_T6_T7_T8_pick_every_line_retry_a_dropped_answer_resume_after_a_401_pack_cancel_and_the_web_app_shows_each_step()
    {
        var suki = new RealSuki();
        await SignInAsync(suki);

        var lists = suki.Get<MyPickListsViewModel>();
        await lists.AppearCommand.ExecuteAsync(null);
        var listId = await FindFreshListAsync(suki, lists);
        Assert.True(listId != 0, "Suki has no list of mine with nothing picked, and none to claim.");

        var list = await OpenListAsync(suki, listId);
        var lineIds = list.Lines.Select(l => l.Line.Id).ToList();
        using var web = await WebSession.SignInAsync(WebSession.SalesManagerEmail);

        // Pick every line in full. After the first, the shift's token "expires".
        for (var i = 0; i < lineIds.Count; i++)
        {
            if (i == 1)
            {
                await ExpireTheSessionAndComeBackAsync(suki, listId, lineIds[i]);
            }

            var line = await OpenLineAsync(suki, listId, lineIds[i]);
            var toPick = line.Line!.QtyToPick;
            if (i == 0)
            {
                // A wrong code is caught on the device and sends nothing (test 3's rule, end to end).
                line.Barcode = "NOT-A-REAL-CODE";
                line.CheckBarcodeCommand.Execute(null);
                Assert.NotNull(line.ScanWrong);

                // 2B.3: the cache doesn't know it, so Suki is asked, and has no such product.
                await line.Naming;
                Assert.Equal($"Wrong item: no product in Suki has that barcode. This line is {line.Line.Sku}.", line.ScanWrong);
            }

            if (i > 0 && i == lineIds.Count - 1)
            {
                // T8: the scanner types the code and Enter, and the line takes it with no field tapped.
                Assert.True(Wedge(suki, line.Line.Barcode));
                Assert.True(line.CanConfirm);
            }
            else
            {
                line.Barcode = line.Line.Barcode;
                line.CheckBarcodeCommand.Execute(null);
            }

            Assert.Equal(toPick, line.Quantity); // what is left (W5)
            if (i == 0)
            {
                await PickWithTheAnswerDroppedThenRetryAsync(suki, line);
            }
            else
            {
                await line.ConfirmPickCommand.ExecuteAsync(null);
            }

            Assert.True(line.Error is null, $"Line {i + 1} of {lineIds.Count} (id {lineIds[i]}, list {listId}): {line.Error}");
            Assert.Equal($"Picked {toPick} of {toPick}", line.Notice);
            Assert.True(line.ShowDone);

            if (i == 0)
            {
                // T2: the web app shows the pick on its next load, and the order is in picking. After
                // T6's dropped answers and Retry, once: a second pick of the whole line would have been
                // refused, and would show double here.
                var seen = await web.PickListAsync(listId);
                Assert.Equal(toPick, PickedOn(seen, lineIds[0]));
                Assert.Equal("picking", seen.GetProperty("order_status").GetString());
            }
        }

        // S4: Suki kept how each line was scanned, and the web app sees it: typed, and (T8) the wedge.
        var scanned = await web.PickListAsync(listId);
        Assert.Equal("manual", SourceOn(scanned, lineIds[0]));
        if (lineIds.Count > 1)
        {
            Assert.Equal("wedge", SourceOn(scanned, lineIds[^1]));
        }

        // T4: pack, after the confirm sheet, and the web app shows it packed.
        list = await OpenListAsync(suki, listId);
        Assert.True(list.CanPack);
        await list.PackCommand.ExecuteAsync(null);
        Assert.Null(list.ActionError);
        Assert.True(list.IsPacked);
        Assert.Contains(suki.Dialogs.Asked, q => q.StartsWith("Pack order ", StringComparison.Ordinal));

        Assert.Equal("packed", (await web.PickListAsync(listId)).GetProperty("order_status").GetString());

        // Put it back: unpack, then unpick every line (both after the confirm sheet). The web app sees
        // it in picking again with nothing picked, so the next run can use it.
        await list.UnpackCommand.ExecuteAsync(null);
        Assert.Null(list.ActionError);
        foreach (var lineId in lineIds)
        {
            var line = await OpenLineAsync(suki, listId, lineId);
            await line.UnpickCommand.ExecuteAsync(null);
            Assert.Null(line.Error);
            Assert.Equal(0, line.Line!.QtyPicked);
        }

        var after = await web.PickListAsync(listId);
        Assert.Equal("picking", after.GetProperty("order_status").GetString());
        Assert.All(after.GetProperty("lines").EnumerateArray(), l => Assert.Equal(0, l.GetProperty("qty_picked").GetInt32()));

        await CancelMidPickAsync(suki, lists, web, listId, list.List!.OrderId, lineIds[0]);

        await suki.Get<SettingsViewModel>().SignOutCommand.ExecuteAsync(null);
    }

    /// <summary>
    /// T7: the worker has the next item scanned when a sales manager cancels the order in the web app. Confirm
    /// pick gets 409 from Suki; the app says the order was cancelled, sends nothing more, and Back to my pick
    /// lists shows the lists without it.
    /// </summary>
    private static async Task CancelMidPickAsync(RealSuki suki, MyPickListsViewModel lists, WebSession web, int listId, int orderId, int lineId)
    {
        var line = await OpenLineAsync(suki, listId, lineId);
        line.Barcode = line.Line!.Barcode;
        line.CheckBarcodeCommand.Execute(null);
        Assert.True(line.CanConfirm);

        await web.CancelOrderAsync(orderId, "Customer called to cancel (warehouse journey, test 7)");
        await line.ConfirmPickCommand.ExecuteAsync(null);

        Assert.Equal(PickingText.Cancelled, line.Gone);
        Assert.Null(line.Error);
        Assert.False(line.ShowPickForm);
        Assert.Equal("cancelled", (await web.PickListAsync(listId)).GetProperty("order_status").GetString());

        await line.BackToListsCommand.ExecuteAsync(null);
        Assert.Equal(Routes.Lists, suki.Navigator.Routes[^1]);
        await lists.AppearCommand.ExecuteAsync(null);
        Assert.DoesNotContain(lists.Mine.Items, r => r.List.Id == listId);
    }

    /// <summary>
    /// T6: Suki records the pick, then every answer is cut off on the way back, the pipeline's retries too.
    /// The app offers Retry (nothing shown as picked yet); Retry sends the same key and Suki replays the
    /// first answer instead of picking again.
    /// </summary>
    private static async Task PickWithTheAnswerDroppedThenRetryAsync(RealSuki suki, PickLineViewModel line)
    {
        var from = suki.Drops.Sent.Count;
        suki.Drops.On = true;
        await line.ConfirmPickCommand.ExecuteAsync(null);
        suki.Drops.On = false;

        Assert.Equal(PickingText.NoConnection, line.RetryMessage);
        Assert.Equal(0, line.Line!.QtyPicked);

        await line.RetryCommand.ExecuteAsync(null);

        var picks = suki.Drops.Sent.Skip(from).Where(s => s.Path.EndsWith("/pick", StringComparison.Ordinal)).ToList();
        Assert.Equal([true, true, true, false], picks.Select(p => p.Dropped)); // three attempts dropped, then Retry
        Assert.Single(picks.Select(p => p.Key).Distinct());
        Assert.NotNull(picks[0].Key);
    }

    /// <summary>
    /// T5: the token stops working mid-pick (as at the end of a shift). The next request gets a real 401
    /// from Suki, the app goes to login, and signing in again rebuilds the list and line screens.
    /// </summary>
    private static async Task ExpireTheSessionAndComeBackAsync(RealSuki suki, int listId, int lineId)
    {
        await suki.Tokens.SetAsync("1|no-longer-valid");
        var before = suki.Navigator.Routes.Count;

        var line = await OpenLineAsync(suki, listId, lineId);

        Assert.Null(suki.Tokens.Token);
        Assert.Equal([Routes.Login], suki.Navigator.Routes.Skip(before));
        Assert.Null(line.Error);

        await SignInAsync(suki);
        Assert.Equal([Routes.Login, Routes.Lists, Routes.PickList(listId), Routes.PickLine(listId, lineId)], suki.Navigator.Routes.Skip(before));
    }

    private static async Task SignInAsync(RealSuki suki)
    {
        var login = suki.Get<LoginViewModel>();
        login.Load();
        login.Email = RealSuki.WarehouseEmail;
        login.Password = RealSuki.Password;
        await login.LoginCommand.ExecuteAsync(null);
        Assert.Null(login.Error);
    }

    /// <summary>A list of mine with nothing picked on any line, claimed from Unassigned if need be.</summary>
    private static async Task<int> FindFreshListAsync(RealSuki suki, MyPickListsViewModel lists)
    {
        var service = suki.Get<IPickListService>();
        foreach (var row in lists.Mine.Items)
        {
            var list = await service.GetAsync(row.List.Id);
            if (!list.Packed && list.Lines.All(l => l.QtyPicked == 0))
            {
                return list.Id;
            }
        }

        await lists.ShowUnassignedCommand.ExecuteAsync(null);
        if (lists.Unassigned.Items.FirstOrDefault() is not { } unassigned)
        {
            return 0;
        }

        await unassigned.ClaimCommand.ExecuteAsync(null);
        Assert.Null(lists.ClaimError);
        return unassigned.List.Id;
    }

    private static async Task<PickListViewModel> OpenListAsync(RealSuki suki, int listId)
    {
        var list = suki.Get<PickListViewModel>();
        list.ListId = listId;
        await list.AppearCommand.ExecuteAsync(null);
        Assert.Null(list.BlockingError);
        return list;
    }

    private static int PickedOn(System.Text.Json.JsonElement list, int lineId) =>
        list.GetProperty("lines").EnumerateArray().Single(l => l.GetProperty("id").GetInt32() == lineId).GetProperty("qty_picked").GetInt32();

    private static string? SourceOn(System.Text.Json.JsonElement list, int lineId) =>
        list.GetProperty("lines").EnumerateArray().Single(l => l.GetProperty("id").GetInt32() == lineId).GetProperty("pick_source").GetString();

    /// <summary>A scanner's burst: the characters back to back, then Enter. True when it was taken as a scan.</summary>
    private static bool Wedge(RealSuki suki, string code)
    {
        var wedge = suki.Get<KeyboardWedge>();
        foreach (var c in code)
        {
            wedge.Key(c);
        }

        return wedge.Enter();
    }

    private static async Task<PickLineViewModel> OpenLineAsync(RealSuki suki, int listId, int lineId)
    {
        var line = suki.Get<PickLineViewModel>();
        line.ListId = listId;
        line.LineId = lineId;
        await line.AppearCommand.ExecuteAsync(null);
        return line;
    }
}
