using Android.OS;

namespace XenoUI.Native.AndroidHost;

/// <summary>Main-looper dispatcher. The flush callback is one cached runnable: no allocation per update.</summary>
internal sealed class AndroidDispatcher : IUiDispatcher
{
    private readonly Handler _handler = new(Looper.MainLooper!);
    private readonly Java.Lang.Runnable _flush = new(Reactive.Flush);

    public bool IsOnUiThread => Looper.MainLooper!.IsCurrentThread;

    public void Post(Action action) => _handler.Post(action);

    public void ScheduleFlush() => _handler.Post(_flush);
}
