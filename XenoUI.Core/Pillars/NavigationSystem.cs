using System;
using XenoUI.Core.Doddb;

namespace XenoUI.Core.Pillars;

/// <summary>
/// Unmanaged struct representing a single entry in the navigation backstack.
/// Stored safely in XenoDB.
/// </summary>
public unsafe struct RouteRecord
{
    public fixed char RouteName[64];

    public RouteRecord(string name)
    {
        var span = name.AsSpan();
        int length = Math.Min(64, span.Length);
        for (int i = 0; i < length; i++)
        {
            RouteName[i] = span[i];
        }
        if (length < 64)
        {
            RouteName[length] = '\0';
        }
    }

    public string GetName()
    {
        fixed (char* p = RouteName)
        {
            return new string(p);
        }
    }
}

/// <summary>
/// Manages page routing and the navigation backstack.
/// Automatically persists the route history to XenoDB for instant restoration.
/// </summary>
public class NavigationSystem
{
    private readonly XenoCollection<RouteRecord> _history;
    private readonly XenoEngine _engine;

    public NavigationSystem(XenoEngine engine)
    {
        _engine = engine;
        // 128 depth stack capacity
        _history = XenoDB.GetCollection<RouteRecord>("NavigationHistory", 128);
    }

    /// <summary>
    /// Gets the depth of the current navigation stack.
    /// </summary>
    public int StackSize => _history.Count;

    /// <summary>
    /// Gets the string name of the currently active route, or null if the stack is empty.
    /// </summary>
    public string? TopRoute => _history.Count > 0 ? _history[_history.Count - 1].GetName() : null;

    /// <summary>
    /// Restores the routing state from XenoDB (usually called on app launch).
    /// </summary>
    public void Restore()
    {
        if (_history.Count > 0)
        {
            // The DB already contains the restored state because it's memory mapped.
            // We just need to trigger the UI to render the top page.
            var topPage = _history[_history.Count - 1];
            Console.WriteLine($"Restored navigation to: {topPage.GetName()}");
        }
        else
        {
            // Default initial route
            Push("/home");
        }
    }

    /// <summary>
    /// Pushes a new route onto the stack and instantly persists it.
    /// </summary>
    public void Push(string routeName)
    {
        _engine.InputSystem.Reset();
        _history.Add(new RouteRecord(routeName));
        
        // TODO: Mount the XenoPage corresponding to routeName
        Console.WriteLine($"Navigated to: {routeName}");
    }

    /// <summary>
    /// Pops the top route from the stack and restores the previous page.
    /// </summary>
    /// <returns>True if a page was popped, False if at the root.</returns>
    public bool Pop()
    {
        if (_history.Count > 1)
        {
            _engine.InputSystem.Reset();
            _history.RemoveLast();
            var restoredRoute = _history[_history.Count - 1];
            Console.WriteLine($"Restored navigation to: {restoredRoute.GetName()}");
            return true;
        }

        return false;
    }
}
