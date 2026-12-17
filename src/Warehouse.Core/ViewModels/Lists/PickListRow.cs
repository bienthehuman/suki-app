using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Warehouse.Core.PickLists;

namespace Warehouse.Core.ViewModels.Lists;

/// <summary>
/// One list on the screen. On Mine the whole row opens the list; on Unassigned it carries its own Claim
/// button, and opens nothing until it's claimed.
/// </summary>
public sealed partial class PickListRow : ObservableObject
{
    public PickListRow(PickListSummary list, Func<PickListRow, Task>? claim, Func<PickListRow, Task>? open = null)
    {
        List = list;
        CanClaim = claim is not null;
        CanOpen = open is not null;
        ClaimCommand = new AsyncRelayCommand(() => claim?.Invoke(this) ?? Task.CompletedTask);
        OpenCommand = new AsyncRelayCommand(() => open?.Invoke(this) ?? Task.CompletedTask);
    }

    public bool CanOpen { get; }

    public IAsyncRelayCommand OpenCommand { get; }

    public string RowDescription => $"{(CanOpen ? "Open " : "")}{List.OrderNumber}, {List.Contents}, {List.Progress}";

    public PickListSummary List { get; }

    public bool CanClaim { get; }

    public IAsyncRelayCommand ClaimCommand { get; }

    public string ClaimDescription => $"Claim {List.OrderNumber}";
}
