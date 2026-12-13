using System.Xml.Linq;
using Warehouse.Core;
using Warehouse.Core.Tests.Support;

namespace Warehouse.Core.Tests.Architecture;

/// <summary>
/// ADR 0003: dependencies point one way, App → Core → ApiClient, and Core never references MAUI.
/// </summary>
public sealed class DependencyRuleTests
{
    [Fact]
    public void Core_assembly_references_no_maui_assembly()
    {
        var maui = CoreAssembly.Value.GetReferencedAssemblies()
            .Where(a => a.Name!.StartsWith("Microsoft.Maui", StringComparison.Ordinal))
            .Select(a => a.Name);

        Assert.Empty(maui);
    }

    [Fact]
    public void Core_project_has_no_maui_package_and_no_reference_to_the_app()
    {
        var refs = References("src/Warehouse.Core/Warehouse.Core.csproj");

        Assert.DoesNotContain(refs, r => r.Contains("Maui", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(refs, r => r.Contains("Warehouse.App", StringComparison.Ordinal));
        Assert.DoesNotContain(refs, r => r.Contains("UseMaui", StringComparison.Ordinal));
    }

    [Fact]
    public void ApiClient_project_references_neither_core_nor_the_app()
    {
        var refs = References("src/Warehouse.ApiClient/Warehouse.ApiClient.csproj");

        Assert.DoesNotContain(refs, r => r.Contains("Warehouse.", StringComparison.Ordinal));
        Assert.DoesNotContain(refs, r => r.Contains("Maui", StringComparison.OrdinalIgnoreCase));
    }

    private static string[] References(string relativePath)
    {
        var project = XDocument.Load(RepoRoot.File(relativePath));
        var useMaui = project.Descendants("UseMaui").Any() ? ["UseMaui"] : Array.Empty<string>();

        return
        [
            .. project.Descendants("PackageReference").Select(e => (string?)e.Attribute("Include") ?? ""),
            .. project.Descendants("ProjectReference").Select(e => (string?)e.Attribute("Include") ?? ""),
            .. useMaui,
        ];
    }
}
