using Android.Views;
using Android.Widget;

namespace XenoUI.Native.AndroidHost;

/// <summary>
/// <c>ListView</c> adapter for <c>LazyColumn</c>. A row's views are created once;
/// when the <c>ListView</c> recycles a row (<c>convertView</c>), only its item state
/// changes, which updates the few native properties bound to it.
/// </summary>
internal sealed class LazyListAdapter : BaseAdapter
{
    private readonly NativeBackend _backend;
    private readonly ILazyListSource _source;
    // Reference keys: Java.Lang.Object.Equals/GetHashCode would cross JNI.
    private readonly Dictionary<View, ILazyRow> _rows = new(ReferenceEqualityComparer.Instance);

    public LazyListAdapter(NativeBackend backend, ILazyListSource source)
    {
        _backend = backend;
        _source = source;
    }

    public override int Count => _source.Count;

    public override bool HasStableIds => true;

    public override Java.Lang.Object? GetItem(int position) => null;

    public override long GetItemId(int position) => _source.GetItemId(position);

    public override View? GetView(int position, View? convertView, ViewGroup? parent)
    {
        if (convertView != null && _rows.TryGetValue(convertView, out var recycled))
        {
            recycled.Bind(position);
            return convertView;
        }

        var row = _source.CreateRow(_backend, position);
        var view = (View)row.View;
        _rows[view] = row;
        return view;
    }

    public void DisposeRows()
    {
        foreach (var row in _rows.Values)
            row.Dispose();
        _rows.Clear();
    }
}
