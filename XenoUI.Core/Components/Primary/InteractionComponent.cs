namespace XenoUI.Core.Components.Primary;

/// <summary>
/// Runtime interaction state — toggled by <see cref="Pillars.InputSystem"/>,
/// read by <see cref="Pillars.RenderSystem"/> for visual feedback.
/// </summary>
public enum InteractionState : byte
{
    Idle,
    Pressed,
    Hovered  // future: desktop / iPadOS pointer
}

/// <summary>
/// Unmanaged interaction descriptor stored in a <see cref="Memory.XenoSlab{T}"/>.
/// The actual Action delegate lives in the managed <see cref="Memory.CallbackTable"/>,
/// referenced by <see cref="TapCallbackId"/>.
/// </summary>
public struct InteractionComponent
{
    /// <summary>
    /// Index into <see cref="Doddb.XenoUICacheMemory.Callbacks"/>.
    /// -1 = this entity is not interactive.
    /// </summary>
    public int TapCallbackId;

    /// <summary>Logical hit-test gate independent from visual opacity.</summary>
    public bool IsEnabled;

    /// <summary>
    /// Current interaction state for visual feedback.
    /// Written by <see cref="Pillars.InputSystem"/>, read by <see cref="Pillars.RenderSystem"/>.
    /// </summary>
    public InteractionState State;
}
