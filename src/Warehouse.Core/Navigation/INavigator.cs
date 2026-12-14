namespace Warehouse.Core.Navigation;

/// <summary>Moves between screens. Shell in the app; a recorder in tests.</summary>
public interface INavigator
{
    Task GoToAsync(string route);
}
