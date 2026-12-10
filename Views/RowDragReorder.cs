using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace PriceListTool.Views;

/// <summary>행 드롭 요청: Dragged 행을 Target 행의 앞(After=false) 또는 뒤(After=true)로 옮긴다</summary>
public sealed class RowDropRequest
{
    public object Dragged { get; init; } = null!;
    public object Target { get; init; } = null!;
    public bool After { get; init; }
    /// <summary>열 정렬이 적용되지 않은 기본 순서인지 (정렬 중에는 위치 이동 불가)</summary>
    public bool IsDefaultOrder { get; init; }
}

/// <summary>DataGrid 행 드래그 이동.
/// - IsHandle=True 인 요소(예: '행위치변경' 버튼)를 잡고 끌면 그 행 전체가 이동한다
/// - 놓을 때 DropCommand에 RowDropRequest를 전달한다 (실제 순서 저장은 ViewModel이 담당)
/// - 끄는 동안 놓일 위치에 파란 줄이 표시된다</summary>
public static class RowDragReorder
{
    private const string Format = "PriceListTool.RowDrag";

    public static readonly DependencyProperty DropCommandProperty =
        DependencyProperty.RegisterAttached("DropCommand", typeof(ICommand), typeof(RowDragReorder),
            new PropertyMetadata(null, OnDropCommandChanged));

    public static ICommand? GetDropCommand(DependencyObject d) => (ICommand?)d.GetValue(DropCommandProperty);
    public static void SetDropCommand(DependencyObject d, ICommand? v) => d.SetValue(DropCommandProperty, v);

    public static readonly DependencyProperty IsHandleProperty =
        DependencyProperty.RegisterAttached("IsHandle", typeof(bool), typeof(RowDragReorder), new PropertyMetadata(false));

    public static bool GetIsHandle(DependencyObject d) => (bool)d.GetValue(IsHandleProperty);
    public static void SetIsHandle(DependencyObject d, bool v) => d.SetValue(IsHandleProperty, v);

    private static void OnDropCommandChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not DataGrid g || e.OldValue != null || e.NewValue == null) return;

        g.AllowDrop = true;
        object? dragItem = null;
        var start = new Point();
        LineAdorner? adorner = null;
        AdornerLayer? layer = null;

        void ShowAdorner(DataGridRow row, bool after)
        {
            layer ??= AdornerLayer.GetAdornerLayer(g);
            if (layer == null) return;
            if (adorner == null)
            {
                adorner = new LineAdorner(g);
                layer.Add(adorner);
            }
            adorner.SetY(row.TranslatePoint(new Point(0, after ? row.ActualHeight : 0), g).Y);
        }

        void RemoveAdorner()
        {
            if (adorner != null && layer != null) layer.Remove(adorner);
            adorner = null;
        }

        g.PreviewMouseLeftButtonDown += (s, a) =>
        {
            dragItem = null;
            if (a.OriginalSource is not DependencyObject src || !IsInsideHandle(src, g)) return;
            var row = FindAncestor<DataGridRow>(src);
            if (row?.Item == null) return;
            dragItem = row.Item;
            start = a.GetPosition(g);
        };
        g.PreviewMouseLeftButtonUp += (s, a) => dragItem = null;

        g.PreviewMouseMove += (s, a) =>
        {
            if (dragItem == null || a.LeftButton != MouseButtonState.Pressed) return;
            var p = a.GetPosition(g);
            if (Math.Abs(p.Y - start.Y) < SystemParameters.MinimumVerticalDragDistance &&
                Math.Abs(p.X - start.X) < SystemParameters.MinimumHorizontalDragDistance) return;

            var item = dragItem;
            dragItem = null;
            try { DragDrop.DoDragDrop(g, new DataObject(Format, item), DragDropEffects.Move); }
            finally { RemoveAdorner(); }
        };

        g.DragOver += (s, a) =>
        {
            a.Handled = true;
            if (!a.Data.GetDataPresent(Format)) { a.Effects = DragDropEffects.None; return; }
            var pos = a.GetPosition(g);
            var (row, after) = Locate(g, pos);
            if (row == null)
            {
                a.Effects = DragDropEffects.None;
                RemoveAdorner();
            }
            else
            {
                a.Effects = DragDropEffects.Move;
                ShowAdorner(row, after);
            }
            AutoScroll(g, pos);
        };

        g.DragLeave += (s, a) => RemoveAdorner();

        g.Drop += (s, a) =>
        {
            a.Handled = true;
            RemoveAdorner();
            if (!a.Data.GetDataPresent(Format)) return;
            var dragged = a.Data.GetData(Format);
            var (row, after) = Locate(g, a.GetPosition(g));
            if (dragged == null || row?.Item == null || ReferenceEquals(row.Item, dragged)) return;

            var cmd = GetDropCommand(g);
            if (cmd == null) return;
            var isDefault = CollectionViewSource.GetDefaultView(g.ItemsSource) is not ListCollectionView v ||
                            (v.CustomSort == null && v.SortDescriptions.Count == 0);
            var req = new RowDropRequest { Dragged = dragged, Target = row.Item, After = after, IsDefaultOrder = isDefault };
            if (cmd.CanExecute(req)) cmd.Execute(req);
        };
    }

    private static (DataGridRow? Row, bool After) Locate(DataGrid g, Point pos)
    {
        var hit = VisualTreeHelper.HitTest(g, pos)?.VisualHit;
        var row = hit == null ? null : FindAncestor<DataGridRow>(hit);
        if (row != null)
        {
            var p = g.TranslatePoint(pos, row);
            return (row, p.Y > row.ActualHeight / 2);
        }
        // 마지막 행 아래 빈 공간에 놓으면 맨 뒤로
        if (g.Items.Count > 0 && g.ItemContainerGenerator.ContainerFromIndex(g.Items.Count - 1) is DataGridRow last && last.IsVisible)
        {
            var bottom = last.TranslatePoint(new Point(0, last.ActualHeight), g).Y;
            if (pos.Y > bottom && pos.Y < g.ActualHeight) return (last, true);
        }
        return (null, false);
    }

    private static void AutoScroll(DataGrid g, Point pos)
    {
        var sv = FindChild<ScrollViewer>(g);
        if (sv == null) return;
        if (pos.Y < 36) sv.LineUp();
        else if (pos.Y > g.ActualHeight - 24) sv.LineDown();
    }

    private static bool IsInsideHandle(DependencyObject d, DependencyObject stop)
    {
        for (DependencyObject? cur = d; cur != null && !ReferenceEquals(cur, stop); cur = Parent(cur))
            if (GetIsHandle(cur)) return true;
        return false;
    }

    private static DependencyObject? Parent(DependencyObject d) =>
        d is Visual || d is System.Windows.Media.Media3D.Visual3D
            ? VisualTreeHelper.GetParent(d)
            : LogicalTreeHelper.GetParent(d);

    private static T? FindAncestor<T>(DependencyObject? d) where T : DependencyObject
    {
        while (d != null)
        {
            if (d is T t) return t;
            d = Parent(d);
        }
        return null;
    }

    private static T? FindChild<T>(DependencyObject root) where T : DependencyObject
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T t) return t;
            var r = FindChild<T>(child);
            if (r != null) return r;
        }
        return null;
    }

    private sealed class LineAdorner : Adorner
    {
        private double _y;

        public LineAdorner(UIElement element) : base(element) => IsHitTestVisible = false;

        public void SetY(double y)
        {
            _y = y;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            var pen = new Pen(new SolidColorBrush(Color.FromRgb(0x25, 0x63, 0xEB)), 2);
            dc.DrawLine(pen, new Point(0, _y), new Point(AdornedElement.RenderSize.Width, _y));
        }
    }
}
