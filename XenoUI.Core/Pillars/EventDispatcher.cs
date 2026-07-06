using System;
using System.Threading.Tasks;
using XenoUI.Core.Events;
using XenoUI.Core.Doddb;

namespace XenoUI.Core.Pillars;

/// <summary>
/// The central gateway for all Host OS to XenoUI communication.
/// Routes native events (like back presses or lifecycle changes) into the framework's async pipeline.
/// </summary>
public class EventDispatcher
{
    private readonly XenoEngine _engine;

    public EventDispatcher(XenoEngine engine)
    {
        _engine = engine;
    }

    /// <summary>
    /// Posts a host event to XenoUI asynchronously.
    /// </summary>
    /// <param name="hostEvent">The event from the native platform (e.g. Android/iOS).</param>
    /// <returns>True if XenoUI consumed the event; False if the native OS should handle it natively.</returns>
    public async ValueTask<bool> PostAsync(HostEvent hostEvent)
    {
        // Route based on event type
        return hostEvent switch
        {
            BackRequestedEvent backEvent => await HandleBackRequestedAsync(backEvent),
            LifecycleEvent lifecycleEvent => await HandleLifecycleAsync(lifecycleEvent),
            DeepLinkReceivedEvent deepLinkEvent => await HandleDeepLinkAsync(deepLinkEvent),
            _ => false
        };
    }

    private async ValueTask<bool> HandleBackRequestedAsync(BackRequestedEvent backEvent)
    {
        // V1 Routing Pipeline:
        // 1. Overlay System (Dropdowns, Snackbars)
        // 2. Modal System (Dialogs)
        
        // 3. Navigation System (Pop pages)
        if (_engine.NavigationSystem.Pop())
        {
            return true;
        }
        
        // Return false to let the host OS exit the app (since we are at the root page)
        return false;
    }

    private async ValueTask<bool> HandleLifecycleAsync(LifecycleEvent lifecycleEvent)
    {
        if (lifecycleEvent.State == LifecycleState.Started)
        {
            _engine.NavigationSystem.Restore();
        }
        else if (lifecycleEvent.State == LifecycleState.Backgrounded)
        {
            // Flush memory mapped databases explicitly if needed
            XenoDB.FlushAll();
        }

        return true; // We consume all lifecycle events
    }

    private async ValueTask<bool> HandleDeepLinkAsync(DeepLinkReceivedEvent deepLinkEvent)
    {
        // TODO: Route resolver
        return true;
    }
}
