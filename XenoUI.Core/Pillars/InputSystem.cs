using XenoUI.Core.Components.Enums;
using XenoUI.Core.Components.Primary;
using XenoUI.Core.Doddb;

namespace XenoUI.Core.Pillars;

/// <summary>
/// Handles touch/pointer dispatch — hit-tests against TransformComponent bounds
/// and toggles InteractionState for visual feedback via the Visual dirty flag.
/// Press/release only sets <see cref="LayoutDirtyFlags.Visual"/> — zero layout cost.
/// </summary>
public class InputSystem
{
    private int _pressedEntityId = -1;

    /// <summary>
    /// Hit-tests in reverse entity order (top-most-first Z-order).
    /// Marks the first matching clickable entity as <see cref="InteractionState.Pressed"/>
    /// and sets the <see cref="LayoutDirtyFlags.Visual"/> dirty flag — no layout recalc.
    /// </summary>
    /// <param name="logicalX">Touch X in logical (dp) coordinates.</param>
    /// <param name="logicalY">Touch Y in logical (dp) coordinates.</param>
    /// <param name="cache">The UI cache memory containing all entity data.</param>
    /// <param name="engine">The engine for dirty flag propagation.</param>
    public void OnPointerDown(float logicalX, float logicalY,
        XenoUICacheMemory cache, XenoEngine engine)
    {
        // Reverse iterate for top-most-first hit testing
        for (int i = cache.EntityCount - 1; i >= 0; i--)
        {
            ref var state = ref cache.EntityStates.Get(i);
            if (!state.IsAlive) continue;

            ref var interaction = ref cache.Interactions.Get(i);
            if (interaction.TapCallbackId < 0) continue; // not clickable

            ref var transform = ref cache.Transforms.Get(i);
            if (HitTest(logicalX, logicalY, ref transform))
            {
                _pressedEntityId = i;
                interaction.State = InteractionState.Pressed;
                engine.MarkDirty(i, LayoutDirtyFlags.Visual);
                return;
            }
        }
    }

    /// <summary>
    /// Resets pressed state to <see cref="InteractionState.Idle"/>.
    /// If pointer is still inside the pressed entity's bounds, fires the tap callback.
    /// Sets <see cref="LayoutDirtyFlags.Visual"/> — no layout recalc.
    /// </summary>
    /// <param name="logicalX">Touch X in logical (dp) coordinates.</param>
    /// <param name="logicalY">Touch Y in logical (dp) coordinates.</param>
    /// <param name="cache">The UI cache memory containing all entity data.</param>
    /// <param name="engine">The engine for dirty flag propagation.</param>
    public void OnPointerUp(float logicalX, float logicalY,
        XenoUICacheMemory cache, XenoEngine engine)
    {
        if (_pressedEntityId < 0) return;

        ref var interaction = ref cache.Interactions.Get(_pressedEntityId);
        interaction.State = InteractionState.Idle;
        engine.MarkDirty(_pressedEntityId, LayoutDirtyFlags.Visual);

        // Fire callback if pointer is still inside bounds
        ref var transform = ref cache.Transforms.Get(_pressedEntityId);
        if (HitTest(logicalX, logicalY, ref transform))
        {
            var callback = cache.Callbacks.Get(interaction.TapCallbackId);
            callback?.Invoke();
        }

        _pressedEntityId = -1;
    }

    private static bool HitTest(float x, float y, ref TransformComponent t)
        => x >= t.X && x <= t.X + t.Width
        && y >= t.Y && y <= t.Y + t.Height;
}
