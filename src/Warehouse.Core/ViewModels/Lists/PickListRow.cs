using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Warehouse.Core.PickLists;

namespace Warehouse.Core.ViewModels.Lists;

/// <summary>One list on the screen. On the Unassigned tab it carries its own Claim button.</summary>
public sealed partial class PickListRow : ObservableObject
{
    public PickListRow(PickListSummary list, Func<PickListRow, Task>? claim)
    {
        List = list;
        CanClaim = claim is not null;
        ClaimCommand = new AsyncRelayCommand(() => claim?.Invoke(this) ?? Task.CompletedTask);
    }

    public PickListSummary List { get; }

    public bool CanClaim { get; }

    public IAsyncRelayCommand ClaimCommand { get; }

    public string ClaimDescription => $"Claim {List.OrderNumber}";
}
