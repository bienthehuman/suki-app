namespace Warehouse.Core.Navigation;

/// <summary>The confirm sheet (docs/DESIGN_SYSTEM.md › Components). It names the thing it acts on.</summary>
public interface IDialogs
{
    Task<bool> ConfirmAsync(string title, string message, string accept, string cancel);
}
