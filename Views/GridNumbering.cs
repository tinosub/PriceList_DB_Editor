using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;

namespace PriceListTool.Views;

/// <summary>DataGrid 공통 기능
/// 1) No. 열: 행(항목)에 고정된 번호. 정렬/필터를 해도 번호는 그 행을 따라다니고, No. 헤더를 누르면 원래 순서로 돌아간다
/// 2) 모든 열 제목: 필터 단추(▾) → 정렬 / 값 검색 / 값 선택(체크). 필터 창은 모서리를 끌어 크기 조절 가능
/// 3) 열 폭은 XAML의 별(*) 비율 그대로 창 크기에 비례해 움직인다 (픽셀 고정 없음).
///    마지막 열의 오른쪽 구분자만 드래그 불가</summary>
public static class GridNumbering
{
    private const string NoSortKey = "__no";
    private const double FilterFont = 11;

    // ---------------- 첨부 속성 ----------------
    public static readonly DependencyProperty EnabledProperty =
        DependencyProperty.RegisterAttached("Enabled", typeof(bool), typeof(GridNumbering),
            new PropertyMetadata(false, OnEnabledChanged));

    public static bool GetEnabled(DependencyObject d) => (bool)d.GetValue(EnabledProperty);
    public static void SetEnabled(DependencyObject d, bool v) => d.SetValue(EnabledProperty, v);

    public static readonly DependencyProperty HasFilterProperty =
        DependencyProperty.RegisterAttached("HasFilter", typeof(bool), typeof(GridNumbering), new PropertyMetadata(false));

    public static bool GetHasFilter(DependencyObject d) => (bool)d.GetValue(HasFilterProperty);
    public static void SetHasFilter(DependencyObject d, bool v) => d.SetValue(HasFilterProperty, v);

    public static readonly DependencyProperty IsFilteredProperty =
        DependencyProperty.RegisterAttached("IsFiltered", typeof(bool), typeof(GridNumbering), new PropertyMetadata(false));

    public static bool GetIsFiltered(DependencyObject d) => (bool)d.GetValue(IsFilteredProperty);
    public static void SetIsFiltered(DependencyObject d, bool v) => d.SetValue(IsFilteredProperty, v);

    public static readonly DependencyProperty IsFilterButtonProperty =
        DependencyProperty.RegisterAttached("IsFilterButton", typeof(bool), typeof(GridNumbering),
            new PropertyMetadata(false, OnIsFilterButtonChanged));

    public static bool GetIsFilterButton(DependencyObject d) => (bool)d.GetValue(IsFilterButtonProperty);
    public static void SetIsFilterButton(DependencyObject d, bool v) => d.SetValue(IsFilterButtonProperty, v);

    // ---------------- 상태 ----------------
    private sealed class GridState
    {
        public INotifyCollectionChanged? Source;
        public NotifyCollectionChangedEventHandler? Handler;
        public readonly Dictionary<DataGridColumn, HashSet<string>> Excluded = new();
        public DataGridColumn? SortColumn;
    }

    private static readonly ConditionalWeakTable<DataGrid, GridState> States = new();
    private static readonly ConditionalWeakTable<object, StrongBox<int>> Numbers = new();

    // ---------------- 활성화 ----------------
    private static void OnEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not DataGrid g || !(bool)e.NewValue) return;
        States.GetOrCreateValue(g);

        g.LoadingRow += (s, a) =>
        {
            if (a.Row.Item != null && !Numbers.TryGetValue(a.Row.Item, out _)) Renumber(g);
            a.Row.Header = NumberText(a.Row.Item);
        };
        g.Sorting += OnSorting;
        g.Loaded += (s, a) => Setup(g);
        g.IsVisibleChanged += (s, a) => { if (g.IsVisible) Setup(g); };

        DependencyPropertyDescriptor.FromProperty(ItemsControl.ItemsSourceProperty, typeof(DataGrid))
            ?.AddValueChanged(g, (s, a) => OnItemsSourceChanged(g));
        OnItemsSourceChanged(g);
    }

    private static void OnItemsSourceChanged(DataGrid g)
    {
        var st = States.GetOrCreateValue(g);
        if (st.Source != null && st.Handler != null) st.Source.CollectionChanged -= st.Handler;

        st.Source = g.ItemsSource as INotifyCollectionChanged;
        st.Handler = (s, a) => { Renumber(g); RefreshHeaders(g); };
        if (st.Source != null) st.Source.CollectionChanged += st.Handler;

        st.Excluded.Clear();
        st.SortColumn = null;
        foreach (var c in g.Columns)
        {
            SetIsFiltered(c, false);
            c.SortDirection = null;
        }
        Renumber(g);
    }

    // ---------------- 고정 번호 ----------------
    /// <summary>원본 컬렉션의 순서대로 번호를 매긴다. 이후 정렬/필터는 번호를 바꾸지 않는다.</summary>
    private static void Renumber(DataGrid g)
    {
        if (g.ItemsSource == null) return;
        var n = 1;
        foreach (var item in g.ItemsSource)
        {
            if (item == null) continue;
            if (Numbers.TryGetValue(item, out var box)) box.Value = n;
            else Numbers.Add(item, new StrongBox<int>(n));
            n++;
        }
    }

    private static string NumberText(object? item) =>
        item != null && Numbers.TryGetValue(item, out var b) ? b.Value.ToString() : "";

    private static int NumberInt(object? item) =>
        item != null && Numbers.TryGetValue(item, out var b) ? b.Value : int.MaxValue;

    private static void RefreshHeaders(DataGrid g)
    {
        g.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            for (int i = 0; i < g.Items.Count; i++)
                if (g.ItemContainerGenerator.ContainerFromIndex(i) is DataGridRow r)
                    r.Header = NumberText(r.Item);
        }));
    }

    // ---------------- 열 설정 ----------------
    private static bool IsNumberColumn(DataGridColumn c) =>
        c is DataGridTemplateColumn t && t.CellTemplate != null &&
        ReferenceEquals(t.CellTemplate, Application.Current?.TryFindResource("RowNoTemplate"));

    private static DataGridColumn? LastColumn(DataGrid g)
    {
        DataGridColumn? last = null;
        foreach (var c in g.Columns)
            if (c.Visibility == Visibility.Visible && (last == null || c.DisplayIndex > last.DisplayIndex))
                last = c;
        return last;
    }

    private static void Setup(DataGrid g)
    {
        g.CanUserReorderColumns = false;
        g.CanUserSortColumns = true;
        g.CanUserResizeColumns = true; // 모든 열 폭 조절 가능 (맨 오른쪽 열의 오른쪽 벽만 고정)

        foreach (var c in g.Columns)
        {
            if (IsNumberColumn(c))
            {
                c.SortMemberPath = NoSortKey;
                c.CanUserSort = true;
                SetHasFilter(c, false);
            }
            else if (c is DataGridBoundColumn && c is not DataGridCheckBoxColumn)
            {
                if (string.IsNullOrEmpty(c.SortMemberPath)) c.SortMemberPath = GetPath(c);
                c.CanUserSort = true;
                SetHasFilter(c, true);
            }
            else
            {
                c.CanUserSort = false;
                SetHasFilter(c, false);
            }
        }

        // 구분선 드래그는 아래 '열 폭 조절' 코드가 직접 처리한다 (맨 왼쪽/맨 오른쪽 벽만 고정)
        foreach (var c in g.Columns) c.CanUserResize = true;

        g.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => HideFiller(g)));
    }

    /// <summary>열이 없는 헤더(남는 폭/스크롤바 위 필러)는 보이지 않게 한다</summary>
    private static void HideFiller(DataGrid g)
    {
        foreach (var h in FindChildren<DataGridColumnHeader>(g))
        {
            if (h.Column == null)
            {
                h.Opacity = 0;
                h.IsHitTestVisible = false;
            }
        }
    }

    // ---------------- 정렬 ----------------
    private static void OnSorting(object? sender, DataGridSortingEventArgs e)
    {
        if (sender is not DataGrid g) return;
        e.Handled = true; // 기본 정렬 대신 자체 정렬 사용

        var st = States.GetOrCreateValue(g);
        var dir = ReferenceEquals(st.SortColumn, e.Column) && e.Column.SortDirection == ListSortDirection.Ascending
            ? ListSortDirection.Descending
            : ListSortDirection.Ascending;
        ApplySort(g, e.Column, dir);
    }

    private static void ApplySort(DataGrid g, DataGridColumn col, ListSortDirection dir)
    {
        if (g.ItemsSource == null) return;
        if (CollectionViewSource.GetDefaultView(g.ItemsSource) is not ListCollectionView view) return;

        var st = States.GetOrCreateValue(g);
        st.SortColumn = col;
        foreach (var c in g.Columns) c.SortDirection = ReferenceEquals(c, col) ? dir : null;
        view.CustomSort = new ColumnComparer(GetPath(col), IsNumberColumn(col), dir == ListSortDirection.Descending);
    }

    private static void ClearSort(DataGrid g)
    {
        if (g.ItemsSource == null) return;
        if (CollectionViewSource.GetDefaultView(g.ItemsSource) is ListCollectionView view) view.CustomSort = null;
        var st = States.GetOrCreateValue(g);
        st.SortColumn = null;
        foreach (var c in g.Columns) c.SortDirection = null;
    }

    private sealed class ColumnComparer : IComparer
    {
        private readonly string _path;
        private readonly bool _byNumber;
        private readonly bool _desc;

        public ColumnComparer(string path, bool byNumber, bool desc)
        {
            _path = path;
            _byNumber = byNumber;
            _desc = desc;
        }

        public int Compare(object? x, object? y)
        {
            var nx = NumberInt(x);
            var ny = NumberInt(y);
            var r = _byNumber ? nx.CompareTo(ny) : CompareValues(GetValue(x, _path), GetValue(y, _path));
            if (_desc) r = -r;
            return r != 0 ? r : nx.CompareTo(ny); // 같은 값이면 번호순
        }
    }

    // ---------------- 값 읽기/비교 ----------------
    private static string GetPath(DataGridColumn col)
    {
        if (col is DataGridBoundColumn b && b.Binding is Binding bd && bd.Path != null)
            return bd.Path.Path ?? "";
        return col.SortMemberPath ?? "";
    }

    private static object? GetValue(object? item, string path)
    {
        if (item == null || string.IsNullOrEmpty(path)) return null;
        object? cur = item;
        foreach (var part in path.Split('.'))
        {
            if (cur == null) return null;
            var pi = cur.GetType().GetProperty(part, BindingFlags.Public | BindingFlags.Instance);
            if (pi == null) return null;
            cur = pi.GetValue(cur);
        }
        return cur;
    }

    private static string DisplayText(object? v) => v?.ToString() ?? "";

    private static int CompareValues(object? a, object? b)
    {
        if (a == null && b == null) return 0;
        if (a == null) return -1;
        if (b == null) return 1;

        if (a is string sa && b is string sb)
        {
            if (double.TryParse(sa, NumberStyles.Float, CultureInfo.InvariantCulture, out var da) &&
                double.TryParse(sb, NumberStyles.Float, CultureInfo.InvariantCulture, out var db))
                return da.CompareTo(db);
            return string.Compare(sa, sb, StringComparison.CurrentCultureIgnoreCase);
        }
        if (a is IComparable ca && a.GetType() == b.GetType()) return ca.CompareTo(b);
        return string.Compare(a.ToString(), b.ToString(), StringComparison.CurrentCultureIgnoreCase);
    }

    // ---------------- 필터 ----------------
    private static void ApplyFilter(DataGrid g)
    {
        if (g.ItemsSource == null) return;
        var view = CollectionViewSource.GetDefaultView(g.ItemsSource);
        if (view == null) return;

        var st = States.GetOrCreateValue(g);
        var specs = new List<(string Path, HashSet<string> Set)>();
        foreach (var c in g.Columns)
        {
            var active = st.Excluded.TryGetValue(c, out var set) && set.Count > 0;
            SetIsFiltered(c, active);
            if (active) specs.Add((GetPath(c), set!));
        }

        if (specs.Count == 0)
        {
            view.Filter = null;
        }
        else
        {
            view.Filter = item =>
            {
                foreach (var sp in specs)
                    if (sp.Set.Contains(DisplayText(GetValue(item, sp.Path)))) return false;
                return true;
            };
        }
    }

    private sealed class FilterItem : INotifyPropertyChanged
    {
        private bool _isChecked;
        public string Text { get; init; } = "";
        public int Count { get; init; }
        public string Label => string.IsNullOrEmpty(Text) ? $"(빈 값)  [{Count}]" : $"{Text}  [{Count}]";

        public bool IsChecked
        {
            get => _isChecked;
            set
            {
                if (_isChecked == value) return;
                _isChecked = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    private static SolidColorBrush Rgb(string hex) => (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;

    private static void OnIsFilterButtonChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is Button b && (bool)e.NewValue) b.Click += OnFilterButtonClick;
    }

    private static void OnFilterButtonClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not Button b) return;
        var header = FindAncestor<DataGridColumnHeader>(b);
        var g = FindAncestor<DataGrid>(header);
        if (header?.Column == null || g == null) return;
        ShowFilterWindow(g, header.Column, b);
    }

    /// <summary>필터 창: 테두리 없는 작은 창. 모서리/가장자리를 끌어 크기를 바꿀 수 있고, 바깥을 누르거나 Esc로 닫힘</summary>
    private static void ShowFilterWindow(DataGrid g, DataGridColumn col, FrameworkElement target)
    {
        if (g.ItemsSource == null) return;
        var st = States.GetOrCreateValue(g);
        var path = GetPath(col);

        // 열의 값 목록(원본 전체 기준) + 개수
        var counts = new Dictionary<string, int>();
        foreach (var item in g.ItemsSource)
        {
            if (item == null) continue;
            var t = DisplayText(GetValue(item, path));
            counts[t] = counts.TryGetValue(t, out var cnt) ? cnt + 1 : 1;
        }
        st.Excluded.TryGetValue(col, out var excluded);
        var keys = counts.Keys.ToList();
        keys.Sort((a, b) => CompareValues(a, b));
        var items = keys.Select(k => new FilterItem
        {
            Text = k,
            Count = counts[k],
            IsChecked = excluded == null || !excluded.Contains(k)
        }).ToList();

        var win = new Window
        {
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.CanResize,
            ShowInTaskbar = false,
            Owner = Window.GetWindow(target),
            Width = 300,
            Height = 480,
            MinWidth = 230,
            MinHeight = 300,
            Background = Brushes.White,
            BorderBrush = Rgb("#D9DDE3"),          // 그리드 외곽선(배경 보더)과 같은 연회색
            BorderThickness = new Thickness(1),
            WindowStartupLocation = WindowStartupLocation.Manual,
            FontSize = FilterFont,
            FontWeight = FontWeights.Normal
        };
        WindowChrome.SetWindowChrome(win, new WindowChrome
        {
            CaptionHeight = 0,
            ResizeBorderThickness = new Thickness(6),
            GlassFrameThickness = new Thickness(0),
            UseAeroCaptionButtons = false
        });

        // 열 제목 단추 바로 아래에 위치
        var pt = target.PointToScreen(new Point(0, target.ActualHeight));
        var src = PresentationSource.FromVisual(target);
        if (src?.CompositionTarget != null) pt = src.CompositionTarget.TransformFromDevice.Transform(pt);
        win.Left = pt.X;
        win.Top = pt.Y + 2;
        var wa = SystemParameters.WorkArea;
        if (win.Left + win.Width > wa.Right) win.Left = Math.Max(wa.Left, wa.Right - win.Width);
        if (win.Top + win.Height > wa.Bottom) win.Top = Math.Max(wa.Top, wa.Bottom - win.Height);

        var closing = false;
        void CloseWin()
        {
            if (closing) return;
            closing = true;
            win.Close();
        }
        win.Deactivated += (s, a) => CloseWin();
        win.PreviewKeyDown += (s, a) => { if (a.Key == Key.Escape) CloseWin(); };

        Button Cmd(string text, Action act, bool primary = false)
        {
            var btn = new Button
            {
                Content = text,
                FontSize = FilterFont,
                FontWeight = FontWeights.Normal,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 1, 0, 1),
                Padding = new Thickness(10, 3, 10, 3)
            };
            if (primary)
            {
                btn.Background = Rgb("#2563EB");
                btn.Foreground = Brushes.White;
                btn.HorizontalContentAlignment = HorizontalAlignment.Center;
            }
            btn.Click += (s, a) => { CloseWin(); act(); };
            return btn;
        }

        var grid = new Grid();
        for (int i = 0; i < 6; i++)
            grid.RowDefinitions.Add(new RowDefinition
            {
                Height = i == 4 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto
            });

        // 0: 정렬
        var sortPanel = new StackPanel();
        sortPanel.Children.Add(Cmd("▲  오름차순 정렬", () => ApplySort(g, col, ListSortDirection.Ascending)));
        sortPanel.Children.Add(Cmd("▼  내림차순 정렬", () => ApplySort(g, col, ListSortDirection.Descending)));
        sortPanel.Children.Add(Cmd("정렬 해제 (No. 순서로)", () => ClearSort(g)));
        Grid.SetRow(sortPanel, 0);
        grid.Children.Add(sortPanel);

        // 1: 구분선
        var sep = new Border { Height = 1, Background = Rgb("#E5E7EB"), Margin = new Thickness(0, 6, 0, 6) };
        Grid.SetRow(sep, 1);
        grid.Children.Add(sep);

        // 2: 값 검색
        var searchPanel = new StackPanel();
        searchPanel.Children.Add(new TextBlock
        {
            Text = "값 검색", FontSize = FilterFont, FontWeight = FontWeights.Normal,
            Foreground = Rgb("#6B7280"), Margin = new Thickness(2, 0, 0, 2)
        });
        var search = new TextBox
        {
            FontSize = FilterFont, FontWeight = FontWeights.Normal, MinHeight = 26,
            Padding = new Thickness(6, 3, 6, 3), Margin = new Thickness(0, 0, 0, 6)
        };
        searchPanel.Children.Add(search);
        Grid.SetRow(searchPanel, 2);
        grid.Children.Add(searchPanel);

        // 3: 모두 선택
        var all = new CheckBox
        {
            Content = "(모두 선택)", FontSize = FilterFont, FontWeight = FontWeights.Normal,
            MinWidth = 0, MinHeight = 0, Margin = new Thickness(2, 0, 0, 2)
        };
        Grid.SetRow(all, 3);
        grid.Children.Add(all);

        // 4: 값 목록 (창을 키우면 더 많이 보임)
        var cb = new FrameworkElementFactory(typeof(CheckBox));
        cb.SetBinding(ContentControl.ContentProperty, new Binding(nameof(FilterItem.Label)));
        cb.SetBinding(ToggleButton.IsCheckedProperty, new Binding(nameof(FilterItem.IsChecked)) { Mode = BindingMode.TwoWay });
        cb.SetValue(Control.FontSizeProperty, FilterFont);
        cb.SetValue(Control.FontWeightProperty, FontWeights.Normal);
        cb.SetValue(FrameworkElement.MinWidthProperty, 0.0);
        cb.SetValue(FrameworkElement.MinHeightProperty, 0.0);
        cb.SetValue(FrameworkElement.MarginProperty, new Thickness(4, 2, 4, 2));

        var itemStyle = new Style(typeof(ListBoxItem));
        var itemTemplate = new ControlTemplate(typeof(ListBoxItem)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) };
        itemStyle.Setters.Add(new Setter(Control.TemplateProperty, itemTemplate));
        itemStyle.Setters.Add(new Setter(UIElement.FocusableProperty, false));

        var list = new ListBox
        {
            ItemsSource = items,
            ItemTemplate = new DataTemplate { VisualTree = cb },
            ItemContainerStyle = itemStyle,
            BorderThickness = new Thickness(1),
            BorderBrush = Rgb("#E5E7EB"),
            Background = Brushes.White
        };
        Grid.SetRow(list, 4);
        grid.Children.Add(list);

        bool Visible(FilterItem i) =>
            string.IsNullOrWhiteSpace(search.Text) ||
            i.Text.Contains(search.Text.Trim(), StringComparison.OrdinalIgnoreCase);

        var busy = false;
        void RefreshAllState()
        {
            if (busy) return;
            var vis = items.Where(Visible).ToList();
            all.IsChecked = vis.Count > 0 && vis.All(i => i.IsChecked);
        }

        var lv = CollectionViewSource.GetDefaultView(items);
        lv.Filter = o => Visible((FilterItem)o);
        search.TextChanged += (s, a) => { lv.Refresh(); RefreshAllState(); };
        foreach (var it in items) it.PropertyChanged += (s, a) => RefreshAllState();
        all.Click += (s, a) =>
        {
            var v = all.IsChecked == true;
            busy = true;
            foreach (var it in items.Where(Visible)) it.IsChecked = v;
            busy = false;
            RefreshAllState();
        };
        RefreshAllState();

        void ApplyOk()
        {
            var q = search.Text.Trim();
            var searching = q.Length > 0;
            var ex = new HashSet<string>();
            foreach (var it in items)
            {
                // 검색어가 있으면 검색에 걸린 항목 중 체크된 것만 표시
                var vis = !searching || it.Text.Contains(q, StringComparison.OrdinalIgnoreCase);
                if (!(vis && it.IsChecked)) ex.Add(it.Text);
            }
            if (ex.Count == 0) st.Excluded.Remove(col); else st.Excluded[col] = ex;
            ApplyFilter(g);
        }

        search.KeyDown += (s, a) =>
        {
            if (a.Key == Key.Enter) { CloseWin(); ApplyOk(); }
        };

        // 5: 버튼
        var btnRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 8, 0, 0)
        };
        var clear = Cmd("필터 해제", () => { st.Excluded.Remove(col); ApplyFilter(g); });
        clear.HorizontalContentAlignment = HorizontalAlignment.Center;
        btnRow.Children.Add(clear);
        btnRow.Children.Add(Cmd("확인", ApplyOk, primary: true));
        Grid.SetRow(btnRow, 5);
        grid.Children.Add(btnRow);

        // 테두리는 Window.BorderBrush가 담당 -> 안쪽 Border는 선 없음
        win.Content = new Border
        {
            Background = Brushes.White,
            Padding = new Thickness(8),
            Child = grid
        };
        win.Loaded += (s, a) => search.Focus();
        win.Show();
    }

    // ---------------- 열 폭 조절 (구분선 드래그) ----------------
    // 열 제목 템플릿의 왼쪽/오른쪽 손잡이(Thumb)를 직접 처리한다.
    // - 인접한 두 열(왼쪽 열, 오른쪽 열)의 폭을 합계는 그대로 두고 맞바꾼다 -> 맨 왼쪽/맨 오른쪽 벽은 움직이지 않는다
    // - 두 열이 모두 별(*) 폭이면 별 비율만 바꿔서 창 크기에 비례해 움직이는 성질을 유지한다
    // - 맨 왼쪽 열의 왼쪽 손잡이, 맨 오른쪽 열의 오른쪽 손잡이만 숨긴다 (그 외 모든 구분선은 드래그 가능)
    private const double MinColWidth = 24;

    public static readonly DependencyProperty ResizeSideProperty =
        DependencyProperty.RegisterAttached("ResizeSide", typeof(string), typeof(GridNumbering),
            new PropertyMetadata(null, OnResizeSideChanged));

    public static string? GetResizeSide(DependencyObject d) => (string?)d.GetValue(ResizeSideProperty);
    public static void SetResizeSide(DependencyObject d, string? v) => d.SetValue(ResizeSideProperty, v);

    private sealed class DragState
    {
        public DataGridColumn Left = null!;
        public DataGridColumn Right = null!;
        public double StartL, StartR, Unit = 1, Total;
    }

    private static readonly ConditionalWeakTable<Thumb, DragState> Drags = new();

    private static void OnResizeSideChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Thumb t || e.NewValue == null) return;
        t.DragStarted += OnGripStarted;
        t.DragDelta += OnGripDelta;
        t.Loaded += (s, a) => UpdateGripVisibility(t);
    }

    private static (DataGridColumn? Left, DataGridColumn? Right) Neighbors(DataGrid g, DataGridColumn col, bool isLeftGrip)
    {
        var vis = g.Columns.Where(c => c.Visibility == Visibility.Visible).OrderBy(c => c.DisplayIndex).ToList();
        var i = vis.IndexOf(col);
        if (i < 0) return (null, null);
        if (isLeftGrip) return i == 0 ? (null, null) : (vis[i - 1], col);
        return i == vis.Count - 1 ? (null, null) : (col, vis[i + 1]);
    }

    private static void UpdateGripVisibility(Thumb t)
    {
        var header = FindAncestor<DataGridColumnHeader>(t);
        var g = FindAncestor<DataGrid>(header);
        if (header?.Column == null || g == null) { t.Visibility = Visibility.Collapsed; return; }
        var (l, r) = Neighbors(g, header.Column, GetResizeSide(t) == "Left");
        t.Visibility = l != null && r != null ? Visibility.Visible : Visibility.Collapsed;
    }

    private static void OnGripStarted(object sender, DragStartedEventArgs e)
    {
        if (sender is not Thumb t) return;
        var header = FindAncestor<DataGridColumnHeader>(t);
        var g = FindAncestor<DataGrid>(header);
        if (header?.Column == null || g == null) return;
        var (l, r) = Neighbors(g, header.Column, GetResizeSide(t) == "Left");
        if (l == null || r == null) { Drags.Remove(t); return; }

        var stars = g.Columns.Where(c => c.Visibility == Visibility.Visible && c.Width.IsStar).ToList();
        var starSum = stars.Sum(c => c.Width.Value);
        var actualSum = stars.Sum(c => c.ActualWidth);
        Drags.AddOrUpdate(t, new DragState
        {
            Left = l,
            Right = r,
            StartL = l.ActualWidth,
            StartR = r.ActualWidth,
            Unit = starSum > 0 && actualSum > 0 ? actualSum / starSum : 1
        });
    }

    private static void OnGripDelta(object sender, DragDeltaEventArgs e)
    {
        if (sender is not Thumb t || !Drags.TryGetValue(t, out var st)) return;

        st.Total += e.HorizontalChange;
        var lo = Math.Max(Math.Max(st.Left.MinWidth, MinColWidth) - st.StartL, double.MinValue); // 가장 크게 줄일 수 있는 값(음수)
        var hi = st.StartR - Math.Max(st.Right.MinWidth, MinColWidth);                            // 가장 크게 늘릴 수 있는 값
        if (lo > 0) lo = 0;
        if (hi < 0) hi = 0;
        var d = Math.Min(Math.Max(st.Total, lo), hi);

        var nl = st.StartL + d;
        var nr = st.StartR - d;
        var lStar = st.Left.Width.IsStar;
        var rStar = st.Right.Width.IsStar;
        if (lStar && rStar)
        {
            st.Left.Width = new DataGridLength(nl / st.Unit, DataGridLengthUnitType.Star);
            st.Right.Width = new DataGridLength(nr / st.Unit, DataGridLengthUnitType.Star);
        }
        else
        {
            if (!lStar) st.Left.Width = new DataGridLength(nl);
            if (!rStar) st.Right.Width = new DataGridLength(nr);
        }
    }

    // ---------------- 유틸 ----------------
    private static T? FindAncestor<T>(DependencyObject? d) where T : DependencyObject
    {
        while (d != null)
        {
            if (d is T t) return t;
            d = VisualTreeHelper.GetParent(d);
        }
        return null;
    }

    private static IEnumerable<T> FindChildren<T>(DependencyObject root) where T : DependencyObject
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T t) yield return t;
            foreach (var d in FindChildren<T>(child)) yield return d;
        }
    }
}
