using Warehouse.Core.Actions;
using Warehouse.Core.Api;

namespace Warehouse.Core.Tests.PickLists;

/// <summary>RELIABILITY.md › One key per user action.</summary>
public sealed class IdempotentActionTests
{
    private readonly InMemoryLocalStore _store = new();
    private readonly List<string> _keys = [];

    [Fact]
    public async Task A_retry_after_no_answer_sends_the_same_key()
    {
        var action = new IdempotentAction(_store, TimeProvider.System);

        var first = await action.RunAsync("claim:1", "", "your claim", Fail(ErrorClass.Transient));
        var retry = await action.RunAsync("claim:1", "", "your claim", Succeed);

        Assert.True(first.CanRetry);
        Assert.True(retry.Succeeded);
        Assert.Equal(_keys[0], _keys[1]);
        Assert.Null(await _store.GetPendingAsync("claim:1"));
    }

    [Fact]
    public async Task A_session_that_expired_keeps_the_key_for_after_login()
    {
        var action = new IdempotentAction(_store, TimeProvider.System);

        await action.RunAsync("claim:1", "", "your claim", Fail(ErrorClass.Auth));
        await action.RunAsync("claim:1", "", "your claim", Succeed);

        Assert.Equal(_keys[0], _keys[1]);
    }

    [Theory]
    [InlineData(ErrorClass.Rejected)]
    [InlineData(ErrorClass.Gone)]
    [InlineData(ErrorClass.Bug)]
    public async Task A_definite_no_ends_the_action_so_the_next_tap_has_a_new_key(ErrorClass definite)
    {
        var action = new IdempotentAction(_store, TimeProvider.System);

        var no = await action.RunAsync("claim:1", "", "your claim", Fail(definite));
        await action.RunAsync("claim:1", "", "your claim", Succeed);

        Assert.False(no.CanRetry);
        Assert.NotEqual(_keys[0], _keys[1]);
    }

    [Fact]
    public async Task After_a_success_the_next_tap_is_a_new_action()
    {
        var action = new IdempotentAction(_store, TimeProvider.System);

        await action.RunAsync("claim:1", "", "your claim", Succeed);
        await action.RunAsync("claim:1", "", "your claim", Succeed);

        Assert.NotEqual(_keys[0], _keys[1]);
    }

    [Fact]
    public async Task A_changed_body_is_a_new_action_with_a_new_key()
    {
        var action = new IdempotentAction(_store, TimeProvider.System);

        await action.RunAsync("pick:1:2", """{"qty":6}""", "the pick", Fail(ErrorClass.Transient));
        await action.RunAsync("pick:1:2", """{"qty":5}""", "the pick", Succeed);

        Assert.NotEqual(_keys[0], _keys[1]);
    }

    [Fact]
    public async Task Different_scopes_have_different_keys()
    {
        var action = new IdempotentAction(_store, TimeProvider.System);

        await action.RunAsync("claim:1", "", "your claim", Fail(ErrorClass.Transient));
        await action.RunAsync("claim:2", "", "your claim", Fail(ErrorClass.Transient));

        Assert.NotEqual(_keys[0], _keys[1]);
    }

    private Task<int> Succeed(string key, CancellationToken ct)
    {
        _keys.Add(key);
        return Task.FromResult(1);
    }

    private Func<string, CancellationToken, Task<int>> Fail(ErrorClass errorClass) => (key, _) =>
    {
        _keys.Add(key);
        throw new ApiProblemException(new ApiProblem(null, null, null, null, null, null), errorClass);
    };
}
