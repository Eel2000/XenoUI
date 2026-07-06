using System;

namespace XenoUI.Core.Events;

/// <summary>
/// Emitted when the host OS receives an external URL launch 
/// (e.g., Android App Link / iOS Universal Link).
/// </summary>
public record DeepLinkReceivedEvent(Uri Url) : HostEvent;
