namespace XenoUI.Core.NativeTunnel;

/// <summary>Platform-neutral request for a bounded drawer edge gesture region.</summary>
public readonly record struct NativeDrawerGesturePolicy(bool Enabled, float EdgeWidth, bool FromRight);
