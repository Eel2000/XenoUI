using CoreFoundation;
using Foundation;

namespace XenoUI.Native.IosHost;

/// <summary>Main-queue dispatcher. The flush callback is one cached delegate.</summary>
internal sealed class IosDispatcher : IUiDispatcher
{
    private readonly Action _flush = Reactive.Flush;

    public bool IsOnUiThread => NSThread.IsMain;

    public void Post(Action action) => DispatchQueue.MainQueue.DispatchAsync(action);

    public void ScheduleFlush() => DispatchQueue.MainQueue.DispatchAsync(_flush);
}
