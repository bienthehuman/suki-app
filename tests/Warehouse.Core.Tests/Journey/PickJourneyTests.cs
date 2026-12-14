using Warehouse.Core.Navigation;
using Warehouse.Core.ViewModels.Auth;
using Warehouse.Core.ViewModels.Lists;
using Warehouse.Core.ViewModels.Picking;

namespace Warehouse.Core.Tests.Journey;

/// <summary>
/// Test 2 (slice 1.2), driven through the app's ViewModels against a real Suki: pick a line with its
/// barcode, and a sales manager in the web app sees the pick on the next load. The line is then unpicked,
/// which checks the correction path and leaves the demo data as it was.
/// </summary>
public sealed class PickJourneyTests
{
    [JourneyFact]
    public async Task T2_a_matching_barcode_and_Confirm_pick_update_the_line_and_the_web_app_shows_it()
    {
        var suki = new RealSuki();
        var login = suki.Get<LoginViewModel>();
        login.Load();
        login.Email = RealSuki.WarehouseEmail;
        login.Password = RealSuki.Password;
        await login.LoginCommand.ExecuteAsync(null);
        Assert.Null(login.Error);

        // A list of mine with a line nothing has been picked from; claim one if there's none.
        var lists = suki.Get<MyPickListsViewModel>();
        await lists.AppearCommand.ExecuteAsync(null);
        var (listId, lineId) = await FindUnpickedLineAsync(suki, lists.Mine.Items);
        if (listId == 0)
        {
            await lists.ShowUnassignedCommand.ExecuteAsync(null);
            var unassigned = lists.Unassigned.Items.FirstOrDefault();
            Assert.True(unassigned is not null, "Suki has no list of mine with an unpicked line, and none to claim.");
            await unassigned.ClaimCommand.ExecuteAsync(null);
            Assert.Null(lists.ClaimError);
            (listId, lineId) = await FindUnpickedLineAsync(suki, lists.Mine.Items);
        }

        Assert.NotEqual(0, listId);

        // Open the list, then the line, as the taps would.
        var list = suki.Get<PickListViewModel>();
        list.ListId = listId;
        await list.AppearCommand.ExecuteAsync(null);
        await list.Lines.Single(l => l.Line.Id == lineId).OpenCommand.ExecuteAsync(null);
        Assert.Equal(Routes.PickLine(listId, lineId), suki.Navigator.Routes[^1]);

        var line = suki.Get<PickLineViewModel>();
        line.ListId = listId;
        line.LineId = lineId;
        await line.AppearCommand.ExecuteAsync(null);
        Assert.Null(line.Error);
        var toPick = line.Line!.QtyToPick;

        // A wrong code is caught on the device, then the right one.
        line.Barcode = "NOT-A-REAL-CODE";
        line.CheckBarcodeCommand.Execute(null);
        Assert.NotNull(line.ScanWrong);

        line.Barcode = line.Line.Barcode;
        line.CheckBarcodeCommand.Execute(null);
        Assert.True(line.CanConfirm);
        line.Quantity = 1;

        await line.ConfirmPickCommand.ExecuteAsync(null);

        Assert.Null(line.Error);
        Assert.Equal(1, line.Line!.QtyPicked);
        Assert.Equal($"Picked 1 of {toPick}", line.Notice);

        // The web app, as a sales manager: one load shows the pick.
        using (var web = await WebSession.SignInAsync(WebSession.SalesManagerEmail))
        {
            Assert.Equal(1, PickedOn(await web.PickListAsync(listId), lineId));
            Assert.Equal("picking", (await web.PickListAsync(listId)).GetProperty("order_status").GetString());

            // The correction: unpick, after the confirm sheet. The web app sees the line back at 0.
            await line.UnpickCommand.ExecuteAsync(null);
            Assert.Null(line.Error);
            Assert.Equal(0, line.Line!.QtyPicked);
            Assert.Single(suki.Dialogs.Asked, q => q.StartsWith("Unpick ", StringComparison.Ordinal));
            Assert.Equal(0, PickedOn(await web.PickListAsync(listId), lineId));
        }

        await lists.SignOutCommand.ExecuteAsync(null);
        Assert.Null(suki.Tokens.Token);
    }

    private static async Task<(int ListId, int LineId)> FindUnpickedLineAsync(RealSuki suki, IEnumerable<PickListRow> mine)
    {
        foreach (var row in mine)
        {
            var list = await suki.Get<Core.PickLists.IPickListService>().GetAsync(row.List.Id);
            if (list.Lines.FirstOrDefault(l => l.QtyPicked == 0) is { } line)
            {
                return (list.Id, line.Id);
            }
        }

        return (0, 0);
    }

    private static int PickedOn(System.Text.Json.JsonElement list, int lineId) =>
        list.GetProperty("lines").EnumerateArray().Single(l => l.GetProperty("id").GetInt32() == lineId).GetProperty("qty_picked").GetInt32();
}
