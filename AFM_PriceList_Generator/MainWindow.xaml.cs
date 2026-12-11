using AFMSpecificationTool.Models;
using AFMSpecificationTool.Services;
using System.Collections.ObjectModel;
using Microsoft.Win32;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace AFMSpecificationTool;

public partial class MainWindow : Window
{
    private readonly SourceDbService _source = new();
    private readonly ObservableCollection<SpecificationLine> _lines = new();
    private readonly ICollectionView _linesView;
    private bool _showSelectedOnly;
    private bool _categoryView;
    private string? _activeCategoryLabel;
    private string _databasePath = "";
    private string _groupName = "";
    private string _equipmentName = "";
    private string _noteContent = "";
    private readonly ObservableCollection<NoteAttachment> _noteAttachments = new();
    private NoteWindow? _noteWindow;
    private DocumentHeaderWindow? _documentHeaderWindow;
    private string _customer = "";
    private bool _includeCustomer;
    private string _project = "";
    private bool _includeProject;
    private string _referenceNo = "";
    private bool _includeReferenceNo;
    private string _preparedBy = "";
    private bool _includePreparedBy;
    private string _delivery = "";
    private bool _includeDelivery;
    private string _payment = "";
    private bool _includePayment;
    private string _warrantPeriod = "";
    private bool _includeWarrantPeriod;
    private string _validity = "";
    private bool _includeValidity;
    private bool _includeEquipment;
    private string? _projectFilePath;

    private int? _currentEquipmentId;
    private readonly Dictionary<int, List<SpecificationLine>> _equipmentLines = new();
    private readonly Stack<Dictionary<int, Dictionary<int, double?>>> _undoStack = new();
    private const int MaxUndoHistory = 50;
    private Dictionary<int, Dictionary<int, double?>> _lastState = new();
    private bool _suspendHistory;
    private readonly Dictionary<FrameworkElement, double> _baseFontSizes = new();
    private double _fontScale = 1.0;
    private System.Windows.Threading.DispatcherTimer? _autosaveTimer;

    private string AutosavePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AFMSpecificationTool", "autosave.json");

    private sealed class AutosaveState
    {
        public string DatabasePath { get; set; } = "";
        public Dictionary<int, List<SpecificationLine>> EquipmentLines { get; set; } = new();
    }

    public MainWindow()
    {
        InitializeComponent();
        _linesView = System.Windows.Data.CollectionViewSource.GetDefaultView(_lines);
        _linesView.Filter = item =>
        {
            if (item is not SpecificationLine line) return false;
            if (_showSelectedOnly && !line.HasQuantity) return false;
            return !_categoryView || string.Equals(line.CategoryLabel, _activeCategoryLabel, StringComparison.Ordinal);
        };
        PartsGrid.ItemsSource = _linesView;
        foreach (var line in _lines) line.PropertyChanged += (_, _) => UpdateCount();
        _autosaveTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(900)
        };
        _autosaveTimer.Tick += (_, _) =>
        {
            _autosaveTimer.Stop();
            SaveAutosave();
        };
        TryConnectDefaultDatabase();
        UpdateCount();
    }

    private void TryConnectDefaultDatabase()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "pricelist.db"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "pricelist.db"))
        };
        var found = candidates.FirstOrDefault(File.Exists);
        if (found is not null) LoadDatabase(found, false);
    }

    private void ConnectDatabase_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Select Price Database", Filter = "SQLite DB (*.db;*.sqlite)|*.db;*.sqlite|All Files (*.*)|*.*" };
        if (dialog.ShowDialog() == true) LoadDatabase(dialog.FileName, true);
    }

    private void LoadDatabase(string path, bool report)
    {
        try
        {
            _source.SetDatabase(path);
            _databasePath = Path.GetFullPath(path);
            GroupCombo.ItemsSource = _source.GetGroups();
            GroupCombo.SelectedIndex = -1;
            EquipmentCombo.ItemsSource = null;
            _lines.Clear();
            StatusText.Text = $"Connected to read-only database: {_databasePath}";
            if (report) MessageBox.Show("Database connected. The source database is open in read-only mode.", "Database Connection", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            StatusText.Text = "Database connection failed";
            MessageBox.Show(ex.Message, "Database Connection Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void GroupCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (GroupCombo.SelectedItem is not EquipmentGroupItem group) return;
        _groupName = group.Name;
        EquipmentCombo.ItemsSource = _source.GetEquipments(group.Id);
        EquipmentCombo.SelectedIndex = -1;
        _lines.Clear();
        _equipmentName = "";
        UpdateDocumentHeaderEquipment();
        UpdateCount();
    }

    private void EquipmentCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (EquipmentCombo.SelectedItem is not EquipmentItem equipment) return;
        _equipmentName = equipment.Name;
        var items = _source.GetParts(equipment.Id);
        _lines.Clear();
        foreach (var item in items)
        {
            item.PropertyChanged += (_, args) => Line_PropertyChanged(equipment.Id, args);
            _lines.Add(item);
        }
        _currentEquipmentId = equipment.Id;
        _equipmentLines[equipment.Id] = _lines.ToList();
        RefreshCategoryTabs();
        _lastState = CaptureState();
        UpdateDocumentHeaderEquipment();
        StatusText.Text = $"Loaded equipment list: {items.Count} items";
        UpdateCount();
    }

    private void SelectAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var line in _lines.Where(x => !x.IsFixed && !x.Quantity.HasValue)) line.Quantity = 1;
        UpdateCount();
    }

    private void ClearSelection_Click(object sender, RoutedEventArgs e)
    {
        foreach (var line in _lines.Where(x => !x.IsFixed)) line.Quantity = null;
        UpdateCount();
    }

    private SpecificationProject BuildProject() => new()
    {
        Customer = _customer,
        IncludeCustomer = _includeCustomer,
        ProjectName = _project,
        IncludeProjectName = _includeProject,
        ReferenceNo = _referenceNo,
        IncludeReferenceNo = _includeReferenceNo,
        PreparedBy = _preparedBy,
        IncludePreparedBy = _includePreparedBy,
        Delivery = _delivery,
        IncludeDelivery = _includeDelivery,
        Payment = _payment,
        IncludePayment = _includePayment,
        WarrantPeriod = _warrantPeriod,
        IncludeWarrantPeriod = _includeWarrantPeriod,
        Validity = _validity,
        IncludeValidity = _includeValidity,
        Notes = "",
        NoteContent = _noteWindow?.NoteContent ?? _noteContent,
        NoteAttachments = _noteAttachments.ToList(),
        SourceDatabase = _databasePath,
        GroupName = _groupName,
        IncludeGroupName = _includeEquipment,
        EquipmentName = _equipmentName,
        IncludeEquipmentName = _includeEquipment,
        UpdatedAt = DateTime.Now,
        Lines = _lines.Select(x => new SpecificationLine
        {
            PartId = x.PartId, PartNo = x.PartNo, PartName = x.PartName,
            Category = x.Category, CategoryLabel = x.CategoryLabel,
            SelectionCode = x.SelectionCode, Description = x.Description,
            SortOrder = x.SortOrder, IsFixed = x.IsFixed, Quantity = x.Quantity
        }).ToList()
    };

    private void ApplyProject(SpecificationProject project)
    {
        _customer = project.Customer ?? "";
        _project = project.ProjectName ?? "";
        _referenceNo = project.ReferenceNo ?? "";
        _preparedBy = project.PreparedBy ?? "";
        _includeCustomer = project.IncludeCustomer;
        _includeProject = project.IncludeProjectName;
        _includeReferenceNo = project.IncludeReferenceNo;
        _includePreparedBy = project.IncludePreparedBy;
        _delivery = project.Delivery ?? "";
        _includeDelivery = project.IncludeDelivery;
        _payment = project.Payment ?? "";
        _includePayment = project.IncludePayment;
        _warrantPeriod = project.WarrantPeriod ?? "";
        _includeWarrantPeriod = project.IncludeWarrantPeriod;
        _validity = project.Validity ?? "";
        _includeValidity = project.IncludeValidity;
        _includeEquipment = project.IncludeEquipmentName;
        UpdateDocumentHeaderSummary();
        _noteContent = !string.IsNullOrWhiteSpace(project.NoteContent) ? project.NoteContent : project.NoteMarkdown ?? project.Notes ?? "";
        _noteAttachments.Clear();
        foreach (var attachment in project.NoteAttachments ?? new List<NoteAttachment>())
        {
            attachment.LocalPath = string.IsNullOrWhiteSpace(attachment.RelativePath) || string.IsNullOrWhiteSpace(_projectFilePath)
                ? ""
                : Path.GetFullPath(Path.Combine(Path.GetDirectoryName(_projectFilePath)!, attachment.RelativePath));
            _noteAttachments.Add(attachment);
        }
        if (_noteWindow is not null) _noteWindow.SetNote(_noteContent, _noteAttachments);
        _groupName = project.GroupName;
        _equipmentName = project.EquipmentName;
        if (_documentHeaderWindow is not null)
        {
            _documentHeaderWindow.SetValues(
                _customer, _includeCustomer,
                _project, _includeProject,
                _referenceNo, _includeReferenceNo,
                _preparedBy, _includePreparedBy,
                _delivery, _includeDelivery,
                _payment, _includePayment,
                _warrantPeriod, _includeWarrantPeriod,
                _validity, _includeValidity,
                GetEquipmentHeaderText(), _includeEquipment);
        }
        UpdateDocumentHeaderEquipment();
        _lines.Clear();
        foreach (var line in project.Lines)
        {
            if (line.IsFixed || string.Equals(line.SelectionCode, "v", StringComparison.OrdinalIgnoreCase))
                line.SetInitialQuantity(null);
            line.PropertyChanged += (_, _) => UpdateCount();
            _lines.Add(line);
        }
        RefreshCategoryTabs();
        UpdateCount();
    }

    private void SaveProject_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { Filter = "ParkSystems Project (*.afmspec.json)|*.afmspec.json", FileName = "ParkSystems_Project.afmspec.json" };
        if (dialog.ShowDialog() != true) return;
        try
        {
            var project = BuildProject();
            SaveNoteAttachments(dialog.FileName, project.NoteAttachments);
            File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(project, new JsonSerializerOptions { WriteIndented = true }));
            _projectFilePath = dialog.FileName;
            StatusText.Text = $"Project saved: {dialog.FileName}";
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Save Error", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void OpenProject_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "ParkSystems Project (*.afmspec.json)|*.afmspec.json|JSON (*.json)|*.json" };
        if (dialog.ShowDialog() != true) return;
        try
        {
            var project = JsonSerializer.Deserialize<SpecificationProject>(File.ReadAllText(dialog.FileName))
                ?? throw new InvalidDataException("The project file could not be read.");
            _projectFilePath = dialog.FileName;
            ApplyProject(project);
            StatusText.Text = $"Project opened: {dialog.FileName}";
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Open Error", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private bool ValidateForExport()
    {
        if (_includeCustomer && string.IsNullOrWhiteSpace(_customer))
        {
            MessageBox.Show("Enter a customer name before exporting.", "Input Required", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        if (!_lines.Any(x => x.Included))
        {
            MessageBox.Show("Select at least one item to include in the final document.", "Input Required", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        if (_lines.Any(x => x.Included && !x.IsFixed && (!x.Quantity.HasValue || x.Quantity.Value <= 0)))
        {
            MessageBox.Show("The quantity of each selected item must be greater than zero.", "Input Required", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        return true;
    }

    private void ExportExcel_Click(object sender, RoutedEventArgs e)
    {
        if (!ValidateForExport()) return;
        var dialog = new SaveFileDialog { Filter = "Excel Workbook (*.xlsx)|*.xlsx", FileName = "ParkSystems_PriceList.xlsx" };
        if (dialog.ShowDialog() != true) return;
        try
        {
            DocumentExportService.ExportExcel(BuildProject(), dialog.FileName, _groupName, _equipmentName);
            StatusText.Text = $"XLSX export completed: {dialog.FileName}";
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "XLSX Export Error", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void ExportPdf_Click(object sender, RoutedEventArgs e)
    {
        if (!ValidateForExport()) return;
        var dialog = new SaveFileDialog { Filter = "PDF Document (*.pdf)|*.pdf", FileName = "ParkSystems_PriceList.pdf" };
        if (dialog.ShowDialog() != true) return;
        try
        {
            DocumentExportService.ExportPdf(BuildProject(), dialog.FileName, _groupName, _equipmentName);
            StatusText.Text = $"PDF export completed: {dialog.FileName}";
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "PDF Export Error", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void ResetSelection_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show("All editable quantities will be reset.", "Confirm Reset",
            MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        PushUndoState();
        _suspendHistory = true;
        var allLines = _equipmentLines.Values.SelectMany(lines => lines)
            .Concat(_lines)
            .Distinct()
            .Where(line => !line.IsFixed);
        foreach (var line in allLines)
            line.Quantity = line.SelectionCode == "1" ? 1 : null;
        _suspendHistory = false;
        _lastState = CaptureState();
        SaveAutosave();
        UpdateCount();
        PartsGrid.Items.Refresh();
    }

    private void PartsGrid_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var editor = FindVisualParent<System.Windows.Controls.TextBox>(e.OriginalSource as DependencyObject);

        if (e.Key == Key.Escape)
        {
            PartsGrid.CancelEdit(DataGridEditingUnit.Cell);
            PartsGrid.CancelEdit(DataGridEditingUnit.Row);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Enter)
        {
            var editingCell = FindVisualParent<DataGridCell>(e.OriginalSource as DependencyObject);
            var editingLine = editor?.DataContext as SpecificationLine
                ?? editingCell?.DataContext as SpecificationLine
                ?? PartsGrid.CurrentItem as SpecificationLine;

            if (editingLine is not null && !editingLine.IsFixed)
            {
                if (editor is not null)
                {
                    if (string.IsNullOrWhiteSpace(editor.Text))
                    {
                        // An empty TextBox value is not reliably converted to nullable double
                        // by the LostFocus binding. Clear the model explicitly before commit.
                        editingLine.Quantity = null;
                    }
                    else
                    {
                        editor.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)?.UpdateSource();
                    }
                }
            }

            PartsGrid.CommitEdit(DataGridEditingUnit.Cell, true);
            PartsGrid.CommitEdit(DataGridEditingUnit.Row, true);
            QueueFilterRefresh();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Z && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            UndoLastChange();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Delete && editor is null)
        {
            var cell = FindVisualParent<DataGridCell>(e.OriginalSource as DependencyObject);
            if (cell?.Column.Header?.ToString() == "Qty"
                && cell.DataContext is SpecificationLine line
                && !line.IsFixed)
            {
                PartsGrid.CurrentCell = new DataGridCellInfo(line, cell.Column);
                PartsGrid.BeginEdit();
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    var textBox = FindVisualChild<System.Windows.Controls.TextBox>(cell);
                    if (textBox is null) return;
                    textBox.Clear();
                    textBox.Focus();
                }), System.Windows.Threading.DispatcherPriority.Input);
            }
            e.Handled = true;
        }
    }

    private void Line_PropertyChanged(int equipmentId, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SpecificationLine.Quantity) || _suspendHistory) return;
        PushUndoState();
        _lastState = CaptureState();
        ScheduleAutosave();
        UpdateCount();
    }

    private void ScheduleAutosave()
    {
        if (_autosaveTimer is null) return;
        _autosaveTimer.Stop();
        _autosaveTimer.Start();
    }

    private void PushUndoState()
    {
        if (_undoStack.Count >= MaxUndoHistory)
        {
            var retained = _undoStack.Take(MaxUndoHistory - 1).Reverse().ToList();
            _undoStack.Clear();
            foreach (var state in retained) _undoStack.Push(state);
        }

        _undoStack.Push(_lastState.ToDictionary(
            item => item.Key,
            item => new Dictionary<int, double?>(item.Value)));
    }

    private Dictionary<int, Dictionary<int, double?>> CaptureState()
    {
        var state = _equipmentLines.ToDictionary(
            equipment => equipment.Key,
            equipment => equipment.Value.ToDictionary(line => line.PartId, line => line.Quantity));
        if (!_currentEquipmentId.HasValue && _lines.Count > 0)
            state[-1] = _lines.ToDictionary(line => line.PartId, line => line.Quantity);
        return state;
    }

    private void UndoLastChange()
    {
        if (_undoStack.Count == 0) return;
        var previous = _undoStack.Pop();
        _suspendHistory = true;
        foreach (var equipment in previous)
        {
            var lines = equipment.Key == -1
                ? _lines.ToList()
                : _equipmentLines.TryGetValue(equipment.Key, out var cached) ? cached : new List<SpecificationLine>();
            foreach (var line in lines)
                if (equipment.Value.TryGetValue(line.PartId, out var quantity) && !line.IsFixed)
                    line.Quantity = quantity;
        }
        _suspendHistory = false;
        _lastState = CaptureState();
        SaveAutosave();
        UpdateCount();
        PartsGrid.Items.Refresh();
    }

    private void SaveAutosave()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(AutosavePath)!);
            var state = new AutosaveState { DatabasePath = _databasePath, EquipmentLines = _equipmentLines };
            File.WriteAllText(AutosavePath, JsonSerializer.Serialize(state));
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Autosave failed: {ex.Message}";
        }
    }

    private void LoadAutosave()
    {
        try
        {
            if (!File.Exists(AutosavePath)) return;
            var state = JsonSerializer.Deserialize<AutosaveState>(File.ReadAllText(AutosavePath));
            if (state is null || !string.Equals(state.DatabasePath, _databasePath, StringComparison.OrdinalIgnoreCase)) return;
            foreach (var pair in state.EquipmentLines)
            {
                _equipmentLines[pair.Key] = pair.Value;
                foreach (var line in pair.Value)
                    line.PropertyChanged += (_, args) => Line_PropertyChanged(pair.Key, args);
            }
        }
        catch
        {
            _equipmentLines.Clear();
        }
    }

    private void PartsGrid_LoadingRow(object sender, System.Windows.Controls.DataGridRowEventArgs e)
    {
        var index = PartsGrid.ItemContainerGenerator.IndexFromContainer(e.Row);
        var hasCategoryBoundary = index > 0
            && index < PartsGrid.Items.Count
            && !string.Equals(
                ((SpecificationLine)PartsGrid.Items[index - 1]).CategoryLabel,
                ((SpecificationLine)PartsGrid.Items[index]).CategoryLabel,
                StringComparison.Ordinal);

        e.Row.BorderBrush = new System.Windows.Media.SolidColorBrush(
            System.Windows.Media.Color.FromRgb(156, 163, 175));
        e.Row.BorderThickness = new Thickness(0, hasCategoryBoundary ? 3 : 0, 0, 1);
    }

    private void PartsGrid_Loaded(object sender, RoutedEventArgs e)
    {
        // Keep font scaling work out of the per-row virtualization path.
        ApplyFontScaleToTree(PartsGrid);
    }

    private void PartsGrid_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var cell = FindVisualParent<DataGridCell>(e.OriginalSource as DependencyObject);

        if (cell is not null
            && !PartsGrid.CurrentCell.Equals(new DataGridCellInfo(cell.DataContext, cell.Column)))
        {
            PartsGrid.CommitEdit(DataGridEditingUnit.Cell, true);
            PartsGrid.CommitEdit(DataGridEditingUnit.Row, true);
            QueueFilterRefresh();
        }

        if (cell?.Column.Header?.ToString() != "Qty"
            || cell.DataContext is not SpecificationLine line
            || line.IsFixed)
            return;

        if (FindVisualParent<System.Windows.Controls.TextBox>(e.OriginalSource as DependencyObject) is not null)
            return;

        Dispatcher.BeginInvoke(new Action(() =>
        {
            PartsGrid.CurrentCell = new DataGridCellInfo(line, cell.Column);
            PartsGrid.BeginEdit();
            var editor = FindVisualChild<System.Windows.Controls.TextBox>(cell);
            if (editor is null) return;
            editor.Focus();
            editor.SelectAll();
        }), System.Windows.Threading.DispatcherPriority.Input);
    }

    private void PartsGrid_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) != ModifierKeys.Control)
            return;

        ChangeFontScale(e.Delta > 0 ? 0.1 : -0.1);
        e.Handled = true;
    }

    private void FontSmaller_Click(object sender, RoutedEventArgs e) => ChangeFontScale(-0.1);
    private void FontLarger_Click(object sender, RoutedEventArgs e) => ChangeFontScale(0.1);

    private void ChangeFontScale(double delta)
    {
        _fontScale = Math.Clamp(Math.Round(_fontScale + delta, 2), 0.7, 1.6);
        FontScaleText.Text = $"{_fontScale:P0}";
        PartsGrid.FontSize = 11 * _fontScale;
        ApplyFontScaleToTree(PartsGrid);
    }

    private void ApplyFontScaleToTree(DependencyObject root)
    {
        var visited = new HashSet<DependencyObject>();
        ApplyFontScaleRecursive(root, visited);
    }

    private void ApplyFontScaleRecursive(DependencyObject element, HashSet<DependencyObject> visited)
    {
        if (!visited.Add(element)) return;
        if (element is FrameworkElement frameworkElement)
        {
            var currentFontSize = GetFontSize(frameworkElement);
            if (currentFontSize.HasValue)
            {
                if (!_baseFontSizes.ContainsKey(frameworkElement))
                    _baseFontSizes[frameworkElement] = currentFontSize.Value / _fontScale;

                SetFontSize(frameworkElement, _baseFontSizes[frameworkElement] * _fontScale);
            }
        }

        if (element is System.Windows.Media.Visual || element is System.Windows.Media.Media3D.Visual3D)
        {
            var count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(element);
            for (var i = 0; i < count; i++)
                ApplyFontScaleRecursive(System.Windows.Media.VisualTreeHelper.GetChild(element, i), visited);
        }

        foreach (var child in System.Windows.LogicalTreeHelper.GetChildren(element).OfType<DependencyObject>())
            ApplyFontScaleRecursive(child, visited);
    }

    private static double? GetFontSize(FrameworkElement element) => element switch
    {
        Control control => control.FontSize,
        TextBlock textBlock => textBlock.FontSize,
        _ => null
    };

    private static void SetFontSize(FrameworkElement element, double value)
    {
        switch (element)
        {
            case Control control:
                control.FontSize = value;
                break;
            case TextBlock textBlock:
                textBlock.FontSize = value;
                break;
        }
    }

    private static T? FindVisualChild<T>(DependencyObject? parent) where T : DependencyObject =>
        FindVisualChildren<T>(parent).FirstOrDefault();

    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject? parent) where T : DependencyObject
    {
        if (parent is null) yield break;
        var count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent);
        for (var i = 0; i < count; i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
            if (child is T match) yield return match;
            foreach (var descendant in FindVisualChildren<T>(child))
                yield return descendant;
        }
    }

    private static T? FindVisualParent<T>(DependencyObject? child) where T : DependencyObject
    {
        while (child is not null)
        {
            if (child is T target) return target;
            child = System.Windows.Media.VisualTreeHelper.GetParent(child);
        }
        return null;
    }

    private void RefreshCategoryTabs()
    {
        var previous = _activeCategoryLabel;
        var categories = _lines.OrderBy(line => line.SortOrder).ThenBy(line => line.PartId)
            .Select(line => line.CategoryLabel ?? "")
            .Distinct(StringComparer.Ordinal).ToList();
        CategoryTagsPanel.Children.Clear();
        if (categories.Count == 0)
        {
            _activeCategoryLabel = null;
        }
        else
        {
            _activeCategoryLabel = categories.FirstOrDefault(category => string.Equals(category, previous, StringComparison.Ordinal)) ?? categories[0];
            foreach (var category in categories)
            {
                var tag = new Button
                {
                    Content = new TextBlock { Text = string.IsNullOrWhiteSpace(category) ? "Uncategorized" : category, TextWrapping = TextWrapping.Wrap, MaxWidth = 450 },
                    Tag = category,
                    FontSize = 11,
                    Padding = new Thickness(10, 5, 10, 5),
                    Margin = new Thickness(0, 0, 6, 6),
                    MaxWidth = 480,
                    MinHeight = 28,
                    ToolTip = string.IsNullOrWhiteSpace(category) ? "Uncategorized" : category,
                    BorderThickness = new Thickness(1),
                    BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(209, 213, 219)),
                    Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(243, 244, 246)),
                    Foreground = System.Windows.Media.Brushes.Black
                };
                tag.Click += CategoryTag_Click;
                CategoryTagsPanel.Children.Add(tag);
            }
            UpdateCategoryTagStyles();
        }
        _linesView.Refresh();
    }

    private void ViewMode_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized) return;
        _categoryView = CategoryViewRadio.IsChecked == true;
        CategoryTagsPanel.Visibility = _categoryView ? Visibility.Visible : Visibility.Collapsed;
        CategoryColumn.Visibility = _categoryView ? Visibility.Collapsed : Visibility.Visible;
        _linesView.Refresh();
    }

    private void CategoryTag_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button tag || tag.Tag is not string category) return;
        _activeCategoryLabel = category;
        UpdateCategoryTagStyles();
        _linesView.Refresh();
    }

    private void UpdateCategoryTagStyles()
    {
        foreach (var child in CategoryTagsPanel.Children)
        {
            if (child is not Button tag || tag.Tag is not string category) continue;
            var selected = string.Equals(category, _activeCategoryLabel, StringComparison.Ordinal);
            tag.Background = new System.Windows.Media.SolidColorBrush(selected
                ? System.Windows.Media.Color.FromRgb(219, 234, 254)
                : System.Windows.Media.Color.FromRgb(243, 244, 246));
            tag.BorderBrush = new System.Windows.Media.SolidColorBrush(selected
                ? System.Windows.Media.Color.FromRgb(59, 130, 246)
                : System.Windows.Media.Color.FromRgb(209, 213, 219));
            tag.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
        }
    }

    private void OpenDocumentHeader_Click(object sender, RoutedEventArgs e)
    {
        if (_documentHeaderWindow is null)
        {
            _documentHeaderWindow = new DocumentHeaderWindow();
            _documentHeaderWindow.Owner = this;
            _documentHeaderWindow.Confirmed += DocumentHeaderWindow_Confirmed;
            _documentHeaderWindow.Closed += (_, _) => _documentHeaderWindow = null;
            _documentHeaderWindow.SetValues(
                _customer, _includeCustomer,
                _project, _includeProject,
                _referenceNo, _includeReferenceNo,
                _preparedBy, _includePreparedBy,
                _delivery, _includeDelivery,
                _payment, _includePayment,
                _warrantPeriod, _includeWarrantPeriod,
                _validity, _includeValidity,
                GetEquipmentHeaderText(), _includeEquipment);
        }
        else
        {
            _documentHeaderWindow.SetEquipmentText(GetEquipmentHeaderText());
        }

        _documentHeaderWindow.Show();
        _documentHeaderWindow.Activate();
    }

    private void DocumentHeaderWindow_Confirmed(object? sender, EventArgs e)
    {
        if (sender is not DocumentHeaderWindow window) return;
        _customer = window.Customer;
        _includeCustomer = window.IncludeCustomer;
        _project = window.Project;
        _includeProject = window.IncludeProject;
        _referenceNo = window.ReferenceNo;
        _includeReferenceNo = window.IncludeReferenceNo;
        _preparedBy = window.PreparedBy;
        _includePreparedBy = window.IncludePreparedBy;
        _delivery = window.Delivery;
        _includeDelivery = window.IncludeDelivery;
        _payment = window.Payment;
        _includePayment = window.IncludePayment;
        _warrantPeriod = window.WarrantPeriod;
        _includeWarrantPeriod = window.IncludeWarrantPeriod;
        _validity = window.Validity;
        _includeValidity = window.IncludeValidity;
        _includeEquipment = window.IncludeEquipment;
        UpdateDocumentHeaderSummary();
    }

    private string GetEquipmentHeaderText() =>
        string.IsNullOrWhiteSpace(_equipmentName) ? "" :
        string.IsNullOrWhiteSpace(_groupName) ? _equipmentName : $"{_groupName} / {_equipmentName}";

    private void UpdateDocumentHeaderEquipment()
    {
        if (_documentHeaderWindow is not null)
            _documentHeaderWindow.SetEquipmentText(GetEquipmentHeaderText());
    }

    private void UpdateDocumentHeaderSummary()
    {
        var active = new List<string>();
        if (_includeCustomer) active.Add("Customer");
        if (_includeProject) active.Add("Project");
        if (_includeReferenceNo) active.Add("Ref. No.");
        if (_includePreparedBy) active.Add("Prepared");
        if (_includeDelivery) active.Add("Delivery");
        if (_includePayment) active.Add("Payment");
        if (_includeWarrantPeriod) active.Add("Warrant Period");
        if (_includeValidity) active.Add("Validity");
        if (_includeEquipment) active.Add("Equipment");
        DocumentHeaderSummary.Text = string.Join(" · ", active);
    }

    private void OpenNote_Click(object sender, RoutedEventArgs e)
    {
        if (_noteWindow is null)
        {
            _noteWindow = new NoteWindow(_noteContent, _noteAttachments);
            _noteWindow.Owner = this;
            _noteWindow.Closed += (_, _) => _noteWindow = null;
        }
        _noteWindow.Show();
        _noteWindow.Activate();
    }

    private static void SaveNoteAttachments(string projectPath, List<NoteAttachment> attachments)
    {
        var projectDirectory = Path.GetDirectoryName(Path.GetFullPath(projectPath))!;
        var attachmentDirectoryName = Path.GetFileName(projectPath) + ".attachments";
        var attachmentDirectory = Path.Combine(projectDirectory, attachmentDirectoryName);
        Directory.CreateDirectory(attachmentDirectory);
        foreach (var attachment in attachments)
        {
            if (string.IsNullOrWhiteSpace(attachment.LocalPath) || !File.Exists(attachment.LocalPath))
                continue;
            var extension = Path.GetExtension(attachment.LocalPath);
            var storedName = $"{Guid.NewGuid():N}{extension}";
            File.Copy(attachment.LocalPath, Path.Combine(attachmentDirectory, storedName), true);
            attachment.RelativePath = Path.Combine(attachmentDirectoryName, storedName);
        }
    }

    private void ToggleSelectedOnly_Click(object sender, RoutedEventArgs e)
    {
        _showSelectedOnly = !_showSelectedOnly;
        SelectedOnlyButton.Content = _showSelectedOnly ? "Show All" : "Show Selected Only";
        _linesView.Refresh();
    }

    private void ClearQuantity_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is SpecificationLine line && !line.IsFixed)
        {
            line.Quantity = null;
            QueueFilterRefresh();
        }
    }

    private void PartsGrid_CellEditEnding(object sender, System.Windows.Controls.DataGridCellEditEndingEventArgs e)
    {
        QueueFilterRefresh();
    }

    private void QueueFilterRefresh()
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_linesView is IEditableCollectionView editableView
                && (editableView.IsEditingItem || editableView.IsAddingNew))
                return;

            if (_showSelectedOnly) _linesView.Refresh();
            UpdateCount();
        }), System.Windows.Threading.DispatcherPriority.ContextIdle);
    }

    private void UpdateCount()
    {
        CountText.Text = $"Included {_lines.Count(x => x.Included)} / Total {_lines.Count}";
    }
}