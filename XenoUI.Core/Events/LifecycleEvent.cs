namespace XenoUI.Core.Events;

public enum LifecycleState 
{ 
    Started, 
    Activated, 
    Deactivated, 
    Backgrounded 
}

/// <summary>
/// Emitted when the host application's foreground/background state changes.
/// </summary>
public record LifecycleEvent(LifecycleState State) : HostEvent;
