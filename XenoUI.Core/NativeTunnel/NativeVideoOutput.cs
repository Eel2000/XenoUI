namespace XenoUI.Core.NativeTunnel;

/// <summary>Reference native-overlay output, not a GPU image composable by Skia.</summary>
public interface INativeVideoOutputCapability : INativeCapability
{
    void Present(in NativeVideoPlacement placement);
}

/// <summary>Physical surface pixels. Default means hidden; handle includes generation.</summary>
public readonly record struct NativeVideoPlacement(MediaHandle Handle, float X, float Y,
    float Width, float Height, bool HasClip = false, float ClipX = 0, float ClipY = 0,
    float ClipWidth = 0, float ClipHeight = 0)
{
    public bool IsVisible => Handle.IsValid && Width > 0 && Height > 0;
}

/// <summary>One bounded render-to-control mailbox; never calls native or app code.</summary>
public sealed class NativeVideoPlacementMailbox
{
    private readonly object _gate = new();
    private NativeVideoPlacement _value;
    public bool Publish(in NativeVideoPlacement value)
    {
        lock (_gate)
        {
            if (_value == value) return false;
            _value = value;
            return true;
        }
    }
    public NativeVideoPlacement Read() { lock (_gate) return _value; }
}
