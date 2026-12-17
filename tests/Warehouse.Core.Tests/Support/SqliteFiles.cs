namespace Warehouse.Core.Tests.Support;

/// <summary>
/// Test classes that open SQLite files run one at a time: each resets sqlite-net's connection pool when it
/// finishes, which would close another class's connections mid-test.
/// </summary>
[CollectionDefinition(Collection)]
public sealed class SqliteFiles
{
    public const string Collection = "SQLite files";
}
