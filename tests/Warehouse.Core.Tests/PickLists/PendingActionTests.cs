using System.Net;
using Warehouse.Core.Actions;
using Warehouse.Core.Api;
using Warehouse.Core.Navigation;
using Warehouse.Core.Tests.Support;
using Warehouse.Core.ViewModels.Auth;
using Warehouse.Core.ViewModels.Lists;
using Warehouse.Core.ViewModels.Picking;
using static Warehouse.Core.Tests.Support.SukiJson;

namespace Warehouse.Core.Tests.PickLists;

/// <summary>
/// Slice 2A.1: pending actions in SQLite (ARCHITECTURE.md › Local storage). An action Suki never answered
/// keeps its key on disk, so after the app is killed the lists screen offers it again, never sends it
/// without asking, and Retry sends the same key.
/// </summary>
[Collection(SqliteFiles.Collection)]
public sealed class PendingActionTests : IDisposable
{
    private const string Line1 = "4900000001";
    private const string Issued = """{"token":"1|abc","expires_at":"2026-12-14T16:00:00Z"}""";

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"warehouse-{Guid.NewGuid():N}.db3");

    public void Dispose()
    {
        SQLite.SQLiteAsyncConnection.ResetPool();
        File.Delete(_path);
    }

    [Fact]
    public async Task The_store_keeps_actions_on_disk_oldest_first_until_cleared()
    {
        var at = new DateTimeOffset(2026, 12, 15, 8, 0, 0, TimeSpan.Zero);
        await using (var store = new SqliteLocalStore(_path))
        {
            await store.SavePendingAsync(new PendingAction("pick:5:51", "k2", "4900000001|3", "the pick", at.AddMinutes(1)));
            await store.SavePendingAsync(new PendingAction("claim:5", "k1", "", "your claim", at));
            await store.SavePendingAsync(new PendingAction("pick:5:51", "k3", "4900000001|2", "the pick", at.AddMinutes(2))); // replaces
        }

        await using var reopened = new SqliteLocalStore(_path);
        var all = await reopened.ListPendingAsync();
        Assert.Equal(["claim:5", "pick:5:51"], all.Select(a => a.Scope));
        Assert.Equal(new PendingAction("pick:5:51", "k3", "4900000001|2", "the pick", at.AddMinutes(2)), await reopened.GetPendingAsync("pick:5:51"));

        await reopened.ClearPendingAsync("claim:5");
        Assert.Null(await reopened.GetPendingAsync("claim:5"));
        await reopened.ClearAllPendingAsync();
        Assert.Empty(await reopened.ListPendingAsync());
    }

    [Fact]
    public async Task A_retry_after_the_app_was_killed_sends_the_same_key()
    {
        var keys = new List<string>();
        await using (var before = new SqliteLocalStore(_path))
        {
            await new IdempotentAction(before, TimeProvider.System).RunAsync<int>("claim:5", "", "your claim", (key, _) =>
            {
                keys.Add(key);
                throw Problem(ErrorClass.Transient);
            });
        }

        await using var after = new SqliteLocalStore(_path);
        var result = await new IdempotentAction(after, TimeProvider.System).RunAsync("claim:5", "", "your claim", (key, _) =>
        {
            keys.Add(key);
            return Task.FromResult(1);
        });

        Assert.True(result.Succeeded);
        Assert.Equal(keys[0], keys[1]);
        Assert.Empty(await after.ListPendingAsync());
    }

    [Fact]
    public async Task An_action_older_than_a_shift_is_dropped_not_offered()
    {
        var store = new InMemoryLocalStore();
        var time = new ManualTime(new DateTimeOffset(2026, 12, 15, 6, 0, 0, TimeSpan.Zero));
        var actions = new IdempotentAction(store, time);
        await actions.RunAsync<int>("claim:5", "", "your claim", (_, _) => throw Problem(ErrorClass.Transient));
        time.Now = time.Now.AddHours(1);
        await actions.RunAsync<int>("claim:6", "", "your claim on SO-6", (_, _) => throw Problem(ErrorClass.Transient));

        time.Now = time.Now.AddHours(11.5); // claim:5 is 12.5 hours old, claim:6 11.5

        Assert.Equal(["claim:6"], (await actions.UnconfirmedAsync()).Select(a => a.Scope));
        Assert.Null(await store.GetPendingAsync("claim:5"));
    }

    [Fact]
    public async Task After_a_restart_the_lists_offer_the_unanswered_pick_and_Retry_sends_the_same_key()
    {
        // The first run: the pick is sent, and every answer is cut off (the connection drops each time).
        var first = new StubSuki()
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes")))
            .Answer(() => throw new HttpRequestException("The response ended prematurely."))
            .BuildApp(new SqliteLocalStore(_path));
        var line = await OpenLineAsync(first);
        line.Barcode = Line1;
        line.CheckBarcodeCommand.Execute(null);
        await line.ConfirmPickCommand.ExecuteAsync(null);

        Assert.Equal(PickingText.NoConnection, line.RetryMessage); // the warning banner, with Retry
        Assert.Null(line.ErrorMessage);
        var firstKey = first.Suki.Sent.Last().IdempotencyKey;

        // The app is killed. The next run opens on the lists, with the same token and the same disk.
        var second = new StubSuki()
            .Answer(HttpStatusCode.OK, Me)
            .Answer(HttpStatusCode.OK, Page(null, List(5, "SO-5", 7, "Wes")))
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", picked: 3, orderStatus: "picking")))
            .BuildApp(new SqliteLocalStore(_path));
        second.Suki.Tokens.Token = "1|abc";
        var lists = second.Get<MyPickListsViewModel>();
        await lists.AppearCommand.ExecuteAsync(null);

        Assert.Equal("Suki hasn't confirmed the pick of 3 pc of SKU-1 for SO-5. Tap Retry; it won't double-count.", lists.UnconfirmedText);
        Assert.Equal("Retry", lists.UnconfirmedRetryText);
        Assert.Equal("Discard", lists.UnconfirmedDiscardText);
        Assert.DoesNotContain(second.Suki.Sent, s => s.Path.EndsWith("/pick", StringComparison.Ordinal)); // never without asking

        await lists.RetryUnconfirmedCommand.ExecuteAsync(null);

        var resent = Assert.Single(second.Suki.Sent, s => s.Path.EndsWith("/pick", StringComparison.Ordinal));
        Assert.Equal(firstKey, resent.IdempotencyKey);
        Assert.Contains("\"barcode\":\"4900000001\"", resent.Body, StringComparison.Ordinal);
        Assert.Contains("\"qty\":3", resent.Body, StringComparison.Ordinal);
        Assert.Equal("Suki has confirmed the pick of 3 pc of SKU-1 for SO-5.", lists.Notice);
        Assert.Null(lists.UnconfirmedText);
        Assert.Equal(Routes.PickList(5), second.Navigator.Routes[^1]);
    }

    [Fact]
    public async Task Retry_with_no_connection_again_keeps_the_offer_and_says_so()
    {
        var app = await AppWithUnconfirmedClaimAsync(
            s => s.Answer(HttpStatusCode.OK, Me).Answer(HttpStatusCode.OK, Page(null)).Answer(HttpStatusCode.ServiceUnavailable));
        var lists = app.Get<MyPickListsViewModel>();
        await lists.AppearCommand.ExecuteAsync(null);

        await lists.RetryUnconfirmedCommand.ExecuteAsync(null);

        Assert.Equal("Still no connection. Suki hasn't confirmed your claim on SO-5. Tap Retry; it won't double-count.", lists.UnconfirmedText);
        Assert.Single((await app.Get<IdempotentAction>().UnconfirmedAsync()).Select(a => a.Scope));
    }

    [Fact]
    public async Task A_definite_no_to_the_retry_ends_it_and_says_why()
    {
        var app = await AppWithUnconfirmedClaimAsync(
            s => s.Answer(HttpStatusCode.OK, Me).Answer(HttpStatusCode.OK, Page(null))
                .Problem(409, "already-claimed", "Someone else claimed this list.").Answer(HttpStatusCode.OK, Page(null)));
        var lists = app.Get<MyPickListsViewModel>();
        await lists.AppearCommand.ExecuteAsync(null);

        await lists.RetryUnconfirmedCommand.ExecuteAsync(null);

        Assert.Equal("Suki didn't take your claim on SO-5: Someone else claimed this list.", lists.UnconfirmedError);
        Assert.Null(lists.UnconfirmedText);
        Assert.Empty(await app.Get<IdempotentAction>().UnconfirmedAsync());
    }

    [Fact]
    public async Task Discard_asks_first_and_then_stops_offering_it()
    {
        var app = await AppWithUnconfirmedClaimAsync(s => s.Answer(HttpStatusCode.OK, Me).Answer(HttpStatusCode.OK, Page(null)));
        var lists = app.Get<MyPickListsViewModel>();
        await lists.AppearCommand.ExecuteAsync(null);
        var sent = app.Suki.Sent.Count;

        app.Dialogs.Answer = false;
        await lists.DiscardUnconfirmedCommand.ExecuteAsync(null);
        Assert.NotNull(lists.UnconfirmedText);

        app.Dialogs.Answer = true;
        await lists.DiscardUnconfirmedCommand.ExecuteAsync(null);

        Assert.StartsWith("Discard it? The app stops offering your claim on SO-5.", app.Dialogs.Asked[^1], StringComparison.Ordinal);
        Assert.Null(lists.UnconfirmedText);
        Assert.Equal(sent, app.Suki.Sent.Count);
        Assert.Empty(await app.Get<IdempotentAction>().UnconfirmedAsync());
    }

    [Fact]
    public async Task Signing_out_forgets_the_unconfirmed_actions()
    {
        var app = await AppWithUnconfirmedClaimAsync(s => s.Answer(HttpStatusCode.NoContent));
        app.Suki.Tokens.Token = "1|abc";

        await app.Get<Warehouse.Core.Auth.IAuthService>().LogoutAsync();

        Assert.Empty(await app.Get<IdempotentAction>().UnconfirmedAsync());
    }

    [Theory]
    [InlineData("warehouse@suki.test", 1)]
    [InlineData("other@suki.test", 0)]
    public async Task Only_another_account_signing_in_forgets_them(string email, int left)
    {
        var app = await AppWithUnconfirmedClaimAsync(s => s.Answer(HttpStatusCode.Created, Issued));
        app.Settings.LastEmail = "warehouse@suki.test";
        var login = app.Get<LoginViewModel>();
        login.Load();
        login.Email = email;
        login.Password = "password";

        await login.LoginCommand.ExecuteAsync(null);

        Assert.Null(login.Error);
        Assert.Equal(left, (await app.Get<IdempotentAction>().UnconfirmedAsync()).Count);
    }

    /// <summary>An app whose claim on list 5 got no answer, with <paramref name="then"/> queued after it.</summary>
    private static async Task<StubSuki.App> AppWithUnconfirmedClaimAsync(Action<StubSuki> then)
    {
        // The pipeline's three attempts each get a 503; what comes after is the test's.
        var suki = new StubSuki().Answer(HttpStatusCode.ServiceUnavailable).Answer(HttpStatusCode.ServiceUnavailable).Answer(HttpStatusCode.ServiceUnavailable);
        then(suki);
        var app = suki.BuildApp();
        var result = await app.Get<Warehouse.Core.PickLists.IPickListService>().ClaimAsync(5, "your claim on SO-5");
        Assert.True(result.CanRetry);
        return app;
    }

    private static async Task<PickLineViewModel> OpenLineAsync(StubSuki.App app)
    {
        var line = app.Get<PickLineViewModel>();
        line.ListId = 5;
        line.LineId = 51;
        await line.AppearCommand.ExecuteAsync(null);
        return line;
    }

    private static ApiProblemException Problem(ErrorClass errorClass) => new(new ApiProblem(null, null, null, null, null, null), errorClass);

    private sealed class ManualTime(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
