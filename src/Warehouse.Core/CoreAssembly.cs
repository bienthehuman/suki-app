namespace Warehouse.Core;

/// <summary>A handle on this assembly for tests and DI scanning.</summary>
public static class CoreAssembly
{
    public static System.Reflection.Assembly Value => typeof(CoreAssembly).Assembly;
}
