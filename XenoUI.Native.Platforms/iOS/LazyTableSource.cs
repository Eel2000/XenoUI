using Foundation;
using UIKit;

namespace XenoUI.Native.IosHost;

/// <summary>
/// <c>UITableView</c> source for <c>LazyColumn</c>. Cells are dequeued and reused by
/// UIKit; a reused cell keeps its views and only re-binds its item state.
/// Rows size themselves with Auto Layout.
/// </summary>
internal sealed class LazyTableSource : UITableViewSource
{
    private const string CellId = "xeno-row";

    private readonly NativeBackend _backend;
    private readonly ILazyListSource _source;
    // Reference keys: NSObject.Equals would call isEqual: across the bridge.
    private readonly Dictionary<UITableViewCell, ILazyRow> _rows = new(ReferenceEqualityComparer.Instance);

    public LazyTableSource(NativeBackend backend, ILazyListSource source)
    {
        _backend = backend;
        _source = source;
    }

    public override nint RowsInSection(UITableView tableview, nint section) => _source.Count;

    public override UITableViewCell GetCell(UITableView tableView, NSIndexPath indexPath)
    {
        int position = (int)indexPath.Row;
        var cell = tableView.DequeueReusableCell(CellId);
        if (cell != null && _rows.TryGetValue(cell, out var recycled))
        {
            recycled.Bind(position);
            return cell;
        }

        cell = new UITableViewCell(UITableViewCellStyle.Default, CellId)
        {
            SelectionStyle = UITableViewCellSelectionStyle.None,
        };
        var row = _source.CreateRow(_backend, position);
        var view = (UIView)row.View;
        view.TranslatesAutoresizingMaskIntoConstraints = false;
        var content = cell.ContentView;
        content.AddSubview(view);

        var margins = content.LayoutMarginsGuide;
        var bottom = view.BottomAnchor.ConstraintEqualTo(margins.BottomAnchor);
        // The cell's own height constraint wins while UIKit measures.
        bottom.Priority = 999;
        NSLayoutConstraint.ActivateConstraints(
        [
            view.TopAnchor.ConstraintEqualTo(margins.TopAnchor),
            view.LeadingAnchor.ConstraintEqualTo(margins.LeadingAnchor),
            view.TrailingAnchor.ConstraintEqualTo(margins.TrailingAnchor),
            bottom,
        ]);

        _rows[cell] = row;
        return cell;
    }

    public void DisposeRows()
    {
        foreach (var row in _rows.Values)
            row.Dispose();
        _rows.Clear();
    }
}
