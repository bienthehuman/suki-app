using System.Text.RegularExpressions;
using Warehouse.Core.Tests.Support;

namespace Warehouse.Core.Tests.Architecture;

/// <summary>
/// CONVENTIONS.md: every POST goes through IdempotentAction. In Core's source, each generated-client
/// <c>PostAsync</c> call must sit inside an <c>actions.RunAsync</c> and put its key on the request. Login
/// is the one exception (RELIABILITY.md › Which calls retry).
/// </summary>
public sealed partial class IdempotentPostTests
{
    private static readonly string[] _exempt = ["Auth/AuthService.cs"];

    [Fact]
    public void Every_post_in_Core_carries_the_key_of_an_idempotent_action()
    {
        var core = RepoRoot.File("src/Warehouse.Core");
        var offenders =
            from file in Directory.EnumerateFiles(core, "*.cs", SearchOption.AllDirectories)
            let relative = Path.GetRelativePath(core, file).Replace('\\', '/')
            where !relative.StartsWith("obj/", StringComparison.Ordinal) && !relative.StartsWith("bin/", StringComparison.Ordinal)
            where !_exempt.Contains(relative)
            let source = File.ReadAllText(file)
            let posts = Post().Count(source)
            where posts > 0
            let wrapped = Wrapped().Count(source)
            where wrapped < posts
            select $"{relative}: {posts} PostAsync, {wrapped} inside RunAsync with the key";

        Assert.Empty(offenders);
    }

    [Fact]
    public void The_rule_accepts_a_wrapped_post_with_a_type_argument()
    {
        const string wrapped = """
            actions.RunAsync<IReadOnlyList<CountMovement>>(Scope, Body(lines), label, async (key, ct) =>
            {
                var posted = await client().StockCounts.PostAsync(body, config => config.Headers.Add(SukiApi.IdempotencyKeyHeader, key), ct);
            """;

        Assert.Equal(1, Wrapped().Count(wrapped));
    }

    [Fact]
    public void The_rule_finds_a_post_without_a_key()
    {
        const string bare = "await client().PickLists[id].Claim.PostAsync(cancellationToken: ct);";

        Assert.Equal(1, Post().Count(bare));
        Assert.Equal(0, Wrapped().Count(bare));
    }

    [GeneratedRegex(@"\.PostAsync\(")]
    private static partial Regex Post();

    // actions.RunAsync(..., async (key, ct) => { ... .PostAsync(config => config.Headers.Add(SukiApi.IdempotencyKeyHeader, key) ...
    // A type argument is allowed: actions.RunAsync<IReadOnlyList<CountMovement>>(...).
    [GeneratedRegex(@"RunAsync(?:<[^(;]*?>)?\([^;]*?\(key, ct\) =>[\s\S]*?\.PostAsync\(\s*(?:[^;]*?,\s*)?config => config\.Headers\.Add\(SukiApi\.IdempotencyKeyHeader, key\)")]
    private static partial Regex Wrapped();
}
