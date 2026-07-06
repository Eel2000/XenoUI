namespace XenoUI.Core.Events;

/// <summary>
/// Emitted when the host OS requests a back navigation 
/// (e.g., Android hardware back button, iOS swipe back).
/// </summary>
public record BackRequestedEvent : HostEvent;
