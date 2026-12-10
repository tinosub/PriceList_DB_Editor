using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PriceListTool.Data;
using PriceListTool.Models;
using PriceListTool.Views;

namespace PriceListTool.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private const string AllGroupsLabel = "전체";

    /// <summary>작업용 DB 사본 경로 (모든 편집은 여기에 반영되고, '저장'을 눌러야 원본 파일에 기록됨)</summary>
    private readonly string _dbPath;
    private string _filePath;
    private readonly string _tempDir;
    public string DbPath => _dbPath;

    // =========================================================================
    // 저장 / 다른 이름으로 저장 / 저장 안 된 변경 표시
    // =========================================================================
    [ObservableProperty]
    private bool _isDirty;

    partial void OnIsDirtyChanged(bool value) => OnPropertyChanged(nameof(WindowTitle));

    public string WindowTitle => $"PriceList Configurator - {Path.GetFileName(_filePath)}{(IsDirty ? " *" : "")}";

    private void OnDataChanged() => IsDirty = true;

    private static void CopyDb(string from, string to)
    {
        using var src = new SqliteConnection($"Data Source={from};Pooling=False");
        using var dst = new SqliteConnection($"Data Source={to};Pooling=False");
        src.Open();
        dst.Open();
        src.BackupDatabase(dst);
    }

    private static void CopyDbWithRetry(string from, string to)
    {
        for (var i = 0; ; i++)
        {
            try { CopyDb(from, to); return; }
            catch (SqliteException) when (i < 4) { Thread.Sleep(150); }
        }
    }

    /// <summary>현재 작업 내용을 원본 DB 파일에 저장 (이전 파일은 .bak으로 보관). 창 닫기 시에도 사용</summary>
    public bool TrySaveCurrent()
    {
        try
        {
            FlushPendingBlockEdits(); // '저장 (공유 부품 전체 반영)'을 안 눌렀어도 문구 수정분을 먼저 DB에 반영
            if (File.Exists(_filePath)) File.Copy(_filePath, _filePath + ".bak", true);
            SqliteConnection.ClearAllPools();
            CopyDbWithRetry(_dbPath, _filePath);
            SqliteConnection.ClearAllPools();
            IsDirty = false;
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show($"저장 중 오류가 발생했습니다.\n\n{ex.Message}", "오류", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
    }

    /// <summary>상세 패널에서 수정했지만 '저장 (공유 부품 전체 반영)'을 누르지 않은 문구가 있는지</summary>
    public bool HasPendingBlockEdits => SelectedPartBlocks.Any(b => b.IsTextDirty);

    /// <summary>저장 안 된 문구 수정분을 DB 작업본에 반영 (공유 블록은 공유 부품 전체에 반영됨). 반영한 블록 수를 돌려준다.</summary>
    private int FlushPendingBlockEdits()
    {
        var dirty = SelectedPartBlocks.Where(b => b.IsTextDirty).ToList();
        if (dirty.Count == 0) return 0;

        var targetPartId = SelectedPartRow?.PartId;
        var undoItems = new List<(string Label, int BlockId, string? OldText)>();
        using (var ctx = CreateContext())
        {
            foreach (var row in dirty)
            {
                var block = ctx.DescriptionBlocks.FirstOrDefault(b => b.Id == row.Block.Id);
                if (block == null) continue;
                var oldText = block.RawText;
                ChangeLogService.Log(ctx, "DescriptionBlock", block.Id.ToString(), "RawText", oldText, row.Text);
                block.RawText = row.Text;
                undoItems.Add((row.ItemLabel, block.Id, oldText));
            }
            ctx.SaveChanges();
        }
        foreach (var row in dirty) row.MarkSaved();

        foreach (var (label, blockId, oldText) in undoItems)
        {
            PushUndo($"'{label}' 블록 텍스트 변경", async () =>
            {
                using var uctx = CreateContext();
                var b = await uctx.DescriptionBlocks.FirstOrDefaultAsync(x => x.Id == blockId);
                if (b != null)
                {
                    b.RawText = oldText;
                    await uctx.SaveChangesAsync();
                }
                if (SelectedPartRow?.PartId == targetPartId) await LoadDescriptionBlocksAsync(SelectedPartRow);
            });
        }
        return dirty.Count;
    }

    [RelayCommand]
    private void Save()
    {
        var pending = HasPendingBlockEdits;
        if (TrySaveCurrent())
            StatusMessage = pending
                ? $"수정 중이던 문구까지 포함해 저장했습니다: {_filePath}"
                : $"저장했습니다: {_filePath}";
    }

    [RelayCommand]
    private void SaveAs()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "현재 DB 다른 이름으로 저장",
            Filter = "SQLite DB (*.db)|*.db|모든 파일 (*.*)|*.*",
            DefaultExt = ".db",
            FileName = Path.GetFileName(_filePath),
            InitialDirectory = Path.GetDirectoryName(_filePath),
            OverwritePrompt = true
        };
        if (dlg.ShowDialog(Application.Current.MainWindow) != true) return;

        try
        {
            FlushPendingBlockEdits();
            SqliteConnection.ClearAllPools();
            CopyDbWithRetry(_dbPath, dlg.FileName);
            SqliteConnection.ClearAllPools();
            _filePath = dlg.FileName;
            IsDirty = false;
            OnPropertyChanged(nameof(WindowTitle));
            StatusMessage = $"다른 이름으로 저장했습니다: {_filePath}";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"저장 중 오류가 발생했습니다.\n\n{ex.Message}", "오류", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    public void Cleanup()
    {
        PriceListContext.DataChanged -= OnDataChanged;
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_tempDir, true); } catch { /* 임시 폴더 정리 실패는 무시 */ }
    }

    // =========================================================================
    // 파트 그룹
    // =========================================================================
    public ObservableCollection<EquipmentGroup> EquipmentGroups { get; } = new();

    [ObservableProperty]
    private EquipmentGroup? _selectedGroup;

    private Dictionary<int, string> _groupNames = new();
    private Dictionary<int, string> _groupTypes = new();

    public bool IsEquipmentGroup => SelectedGroup?.GroupType == GroupTypes.Equipment;
    public bool IsCantileverGroup => SelectedGroup?.GroupType == GroupTypes.Cantilever;
    public bool IsSampleGroup => SelectedGroup?.GroupType == GroupTypes.Sample;

    private void RaiseGroupTypeProps()
    {
        OnPropertyChanged(nameof(IsEquipmentGroup));
        OnPropertyChanged(nameof(IsCantileverGroup));
        OnPropertyChanged(nameof(IsSampleGroup));
    }

    partial void OnSelectedGroupChanged(EquipmentGroup? value)
    {
        RaiseGroupTypeProps();
        _ = LoadGroupContentAsync();
    }

    private async Task LoadGroupContentAsync()
    {
        ClearAllRowSelections();
        await ReloadEquipmentsAsync();
        await ReloadGroupPartsAsync();
        await LoadEditorPartsAsync(); // 장비/부품 편집창을 열어 둔 채 그룹을 바꿔도 목록이 따라가도록
    }

    // ---- 장비형 그룹 ----
    public ObservableCollection<Equipment> Equipments { get; } = new();

    [ObservableProperty]
    private Equipment? _selectedEquipment;

    public ObservableCollection<PartRowViewModel> IncludedParts { get; } = new();
    public ObservableCollection<PartRowViewModel> AvailableParts { get; } = new();

    private List<PartRowViewModel> _allIncludedParts = new();
    private List<PartRowViewModel> _allAvailableParts = new();

    [ObservableProperty]
    private string _includedFilterText = "";

    [ObservableProperty]
    private string _availableFilterText = "";

    partial void OnIncludedFilterTextChanged(string value) => ApplyIncludedFilter();
    partial void OnAvailableFilterTextChanged(string value) => ApplyAvailableFilter();

    [RelayCommand]
    private void ClearIncludedFilter() => IncludedFilterText = "";

    [RelayCommand]
    private void ClearAvailableFilter() => AvailableFilterText = "";

    private static bool Matches(string? haystack, string needle) =>
        !string.IsNullOrEmpty(haystack) && haystack.Contains(needle, StringComparison.OrdinalIgnoreCase);

    private void ApplyIncludedFilter()
    {
        IncludedParts.Clear();
        var q = string.IsNullOrWhiteSpace(IncludedFilterText) ? null : IncludedFilterText.Trim();
        foreach (var row in _allIncludedParts)
        {
            if (q == null || Matches(row.PartNo, q) || Matches(row.PartName, q) || Matches(row.CategoryLabel, q))
                IncludedParts.Add(row);
        }
    }

    private void ApplyAvailableFilter()
    {
        AvailableParts.Clear();
        var q = string.IsNullOrWhiteSpace(AvailableFilterText) ? null : AvailableFilterText.Trim();
        foreach (var row in _allAvailableParts)
        {
            if (q == null || Matches(row.PartNo, q) || Matches(row.PartName, q) || Matches(row.CategoryLabel, q))
                AvailableParts.Add(row);
        }
    }

    // ---- 캔틸레버형 그룹 ----
    public ObservableCollection<CantileverRowViewModel> CantileverRows { get; } = new();
    private List<CantileverRowViewModel> _allCantileverRows = new();

    [ObservableProperty]
    private string _cantileverFilterText = "";

    [ObservableProperty]
    private CantileverRowViewModel? _selectedCantileverRow;

    partial void OnCantileverFilterTextChanged(string value) => ApplyCantileverFilter();

    private void ApplyCantileverFilter()
    {
        var selId = SelectedCantileverRow?.Part.Id;
        var q = string.IsNullOrWhiteSpace(CantileverFilterText) ? null : CantileverFilterText.Trim();
        _isSyncingSelection = true;
        try
        {
            CantileverRows.Clear();
            foreach (var r in _allCantileverRows)
            {
                if (q == null || Matches(r.Part.PartNo, q) || Matches(r.Part.PartName, q) ||
                    Matches(r.Part.Category, q) || Matches(r.MountType, q) || Matches(r.Glue, q))
                    CantileverRows.Add(r);
            }
            if (selId != null) SelectedCantileverRow = CantileverRows.FirstOrDefault(r => r.Part.Id == selId);
        }
        finally { _isSyncingSelection = false; }
    }

    // ---- 샘플형 그룹 ----
    public ObservableCollection<Part> SampleRows { get; } = new();
    private List<Part> _allSampleParts = new();

    [ObservableProperty]
    private string _sampleFilterText = "";

    [ObservableProperty]
    private Part? _selectedSamplePart;

    partial void OnSampleFilterTextChanged(string value) => ApplySampleFilter();

    private void ApplySampleFilter()
    {
        var selId = SelectedSamplePart?.Id;
        var q = string.IsNullOrWhiteSpace(SampleFilterText) ? null : SampleFilterText.Trim();
        _isSyncingSelection = true;
        try
        {
            SampleRows.Clear();
            foreach (var p in _allSampleParts)
            {
                if (q == null || Matches(p.PartNo, q) || Matches(p.PartName, q) || Matches(p.Category, q))
                    SampleRows.Add(p);
            }
            if (selId != null) SelectedSamplePart = SampleRows.FirstOrDefault(p => p.Id == selId);
        }
        finally { _isSyncingSelection = false; }
    }

    // =========================================================================
    // 선택 동기화 (여러 목록이 상세 패널 하나를 공유)
    // =========================================================================
    private bool _isSyncingSelection;

    [ObservableProperty]
    private PartRowViewModel? _selectedIncludedRow;

    [ObservableProperty]
    private PartRowViewModel? _selectedAvailableRow;

    [ObservableProperty]
    private PartRowViewModel? _selectedPartRow;

    public ObservableCollection<DescriptionBlockRowViewModel> SelectedPartBlocks { get; } = new();

    /// <summary>상세 패널의 '카테고리 / 구성 구분' 편집 행 (자기 자신: 현재 장비와의 연결 하나만)</summary>
    public ObservableCollection<PartEquipmentCategoryRowViewModel> SelectedPartEquipmentCategories { get; } = new();

    [ObservableProperty]
    private bool _hasEquipmentCategories;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLinkNote))]
    private string _equipmentLinkNote = "";

    public bool HasLinkNote => !string.IsNullOrEmpty(EquipmentLinkNote);


    // ---- 부품 기본 정보 편집 (캔틸레버/샘플) ----
    [ObservableProperty]
    private bool _isBasicInfoEditable;

    [ObservableProperty]
    private string? _editCategory;

    [ObservableProperty]
    private string? _editPartNo;

    [ObservableProperty]
    private string? _editPartName;

    [ObservableProperty]
    private string? _cantileverType;

    [ObservableProperty]
    private string? _cantileverGlue;

    [ObservableProperty]
    private int? _cantileverProbeQty;

    [ObservableProperty]
    private string _statusMessage = "";

    private void ClearOtherSelections(string keep)
    {
        _isSyncingSelection = true;
        if (keep != "inc") SelectedIncludedRow = null;
        if (keep != "avail") SelectedAvailableRow = null;
        if (keep != "cant") SelectedCantileverRow = null;
        if (keep != "sample") SelectedSamplePart = null;
        _isSyncingSelection = false;
    }

    private void ClearAllRowSelections()
    {
        ClearOtherSelections("");
        SelectedPartRow = null;
    }

    partial void OnSelectedIncludedRowChanged(PartRowViewModel? value)
    {
        if (_isSyncingSelection) return;
        ClearOtherSelections("inc");
        SelectedPartRow = value;
    }

    partial void OnSelectedAvailableRowChanged(PartRowViewModel? value)
    {
        if (_isSyncingSelection) return;
        ClearOtherSelections("avail");
        SelectedPartRow = value;
    }

    partial void OnSelectedCantileverRowChanged(CantileverRowViewModel? value)
    {
        if (_isSyncingSelection) return;
        ClearOtherSelections("cant");
        SelectedPartRow = value == null ? null : new PartRowViewModel(value.Part, null);
    }

    partial void OnSelectedSamplePartChanged(Part? value)
    {
        if (_isSyncingSelection) return;
        ClearOtherSelections("sample");
        SelectedPartRow = value == null ? null : new PartRowViewModel(value, null);
    }

    partial void OnSelectedPartRowChanged(PartRowViewModel? value)
    {
        _ = LoadDescriptionBlocksAsync(value);
        _ = LoadPartInfoAsync(value);
        _ = LoadPartEquipmentCategoriesAsync(value);
        RaiseKindProps();
    }

    // =========================================================================
    // 실행취소(Undo) / 다시실행(Redo)
    // =========================================================================
    private readonly Stack<(string Description, Func<Task> Undo)> _undoStack = new();
    private readonly Stack<(string Description, string Snapshot)> _redoStack = new();

    private void PushUndo(string description, Func<Task> undo)
    {
        _undoStack.Push((description, undo));
        ClearRedo(); // 새 작업을 하면 다시실행 목록은 비움
    }

    private void ClearRedo()
    {
        foreach (var (_, snap) in _redoStack) TryDelete(snap);
        _redoStack.Clear();
    }

    private void ClearHistory()
    {
        _undoStack.Clear();
        ClearRedo();
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch { /* 무시 */ }
    }

    /// <summary>현재 DB 상태를 임시 파일로 보관 (복잡한 작업의 실행취소/다시실행에 사용)</summary>
    private string TakeSnapshot()
    {
        var path = Path.Combine(_tempDir, $"snap_{Guid.NewGuid():N}.db");
        CopyDbWithRetry(_dbPath, path);
        return path;
    }

    private async Task RestoreSnapshotAsync(string snapshotPath)
    {
        SqliteConnection.ClearAllPools();
        CopyDbWithRetry(snapshotPath, _dbPath);
        SqliteConnection.ClearAllPools();
        IsDirty = true;
        await ReloadAllAsync();
    }

    private async Task ReloadAllAsync()
    {
        await LoadGroupsAsync(SelectedGroup?.Id);
        await ApplyAllPartsFilterAsync();
        await LoadEditorPartsAsync();
    }

    [RelayCommand]
    private async Task UndoAsync()
    {
        if (_undoStack.Count == 0)
        {
            StatusMessage = "되돌릴 작업이 없습니다.";
            return;
        }
        var (description, undo) = _undoStack.Pop();
        var after = TakeSnapshot(); // 되돌리기 직전 상태 = 다시실행 시 돌아올 상태
        await undo();
        _redoStack.Push((description, after));
        IsDirty = true;
        StatusMessage = $"실행취소: {description}";
    }

    [RelayCommand]
    private async Task RedoAsync()
    {
        if (_redoStack.Count == 0)
        {
            StatusMessage = "다시 실행할 작업이 없습니다.";
            return;
        }
        var (description, snap) = _redoStack.Pop();
        var before = TakeSnapshot();
        await RestoreSnapshotAsync(snap);
        TryDelete(snap);
        _undoStack.Push((description, async () => await RestoreSnapshotAsync(before)));
        StatusMessage = $"다시 실행: {description}";
    }

    // =========================================================================
    // 생성자 / 초기화
    // =========================================================================
    public MainViewModel(string workDbPath, string filePath, string tempDir)
    {
        _dbPath = workDbPath;
        _filePath = filePath;
        _tempDir = tempDir;
        PriceListContext.DataChanged += OnDataChanged;
        _ = InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        await LoadGroupsAsync();
        await ApplyAllPartsFilterAsync();
    }

    private PriceListContext CreateContext() => new(_dbPath);

    private static Window? ActiveWindow() =>
        Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? Application.Current.MainWindow;

    // =========================================================================
    // 파트 그룹 로딩 / 편집
    // =========================================================================

    private async Task LoadGroupsAsync(int? keepGroupId = null)
    {
        using var ctx = CreateContext();
        var groups = await ctx.EquipmentGroups.OrderBy(g => g.SortOrder).ThenBy(g => g.Id).ToListAsync();
        _groupNames = groups.ToDictionary(g => g.Id, g => g.Name);
        _groupTypes = groups.ToDictionary(g => g.Id, g => g.GroupType);

        var keepFilter = SelectedGroupFilter;
        GroupFilterOptions.Clear();
        GroupFilterOptions.Add(AllGroupsLabel);
        foreach (var g in groups) GroupFilterOptions.Add(g.Name);
        SelectedGroupFilter = !string.IsNullOrEmpty(keepFilter) && GroupFilterOptions.Contains(keepFilter)
            ? keepFilter : AllGroupsLabel;

        var prevId = keepGroupId ?? SelectedGroup?.Id;
        EquipmentGroups.Clear();
        foreach (var g in groups) EquipmentGroups.Add(g);
        SelectedGroup = EquipmentGroups.FirstOrDefault(g => g.Id == prevId) ?? EquipmentGroups.FirstOrDefault();
    }

    [RelayCommand]
    private async Task OpenGroupEditorAsync()
    {
        if (_groupEditorWindow != null) { _groupEditorWindow.Activate(); return; }
        var win = new EquipmentGroupEditWindow(CreateContext) { Owner = Application.Current.MainWindow };
        _groupEditorWindow = win;
        var groupEditResult = await PopupHelper.ShowAsync(win);
        _groupEditorWindow = null;
        if (groupEditResult == true)
        {
            // 그룹 구조가 바뀌므로 이전 작업 기록은 비움 (스냅샷 복원과 충돌 방지)
            ClearHistory();
            await LoadGroupsAsync(SelectedGroup?.Id);
            await ApplyAllPartsFilterAsync();
            StatusMessage = "파트 그룹을 저장했습니다. (실행취소 기록은 초기화됨)";
        }
    }

    private string GroupDisplayOf(Part p)
    {
        if (p.GroupId != null && _groupNames.TryGetValue(p.GroupId.Value, out var n)) return n;
        return "(미분류)";
    }

    private int? FirstGroupIdOfType(string type) =>
        EquipmentGroups.Where(g => g.GroupType == type).Select(g => (int?)g.Id).FirstOrDefault();

    private async Task ReloadEquipmentsAsync(int? keepEquipmentId = null)
    {
        Equipments.Clear();
        if (SelectedGroup == null || !IsEquipmentGroup)
        {
            SelectedEquipment = null;
            return;
        }
        var gid = SelectedGroup.Id;
        using var ctx = CreateContext();
        var list = await ctx.Equipments.Where(e => e.GroupId == gid).OrderBy(e => e.SortOrder).ToListAsync();
        foreach (var e in list) Equipments.Add(e);
        SelectedEquipment = keepEquipmentId == null ? null : Equipments.FirstOrDefault(e => e.Id == keepEquipmentId);
    }

    /// <summary>캔틸레버형/샘플형 그룹의 부품 목록을 DB에서 다시 읽는다</summary>
    private async Task ReloadGroupPartsAsync(int? selectPartId = null)
    {
        ClearAllRowSelections();
        var group = SelectedGroup;
        _allCantileverRows = new List<CantileverRowViewModel>();
        _allSampleParts = new List<Part>();

        if (group != null && group.GroupType != GroupTypes.Equipment)
        {
            var gid = group.Id;
            using var ctx = CreateContext();
            if (group.GroupType == GroupTypes.Cantilever)
            {
                var parts = await ctx.Parts.Include(p => p.CantileverExt)
                    .Where(p => p.GroupId == gid && p.PartKind == "Cantilever")
                    .OrderBy(p => p.Category).ThenBy(p => p.PartNo)
                    .ToListAsync();
                foreach (var p in parts) p.GroupDisplay = GroupDisplayOf(p);
                _allCantileverRows = parts.Select(p => new CantileverRowViewModel(p)).ToList();
            }
            else
            {
                var parts = await ctx.Parts
                    .Where(p => p.GroupId == gid)
                    .OrderBy(p => p.Category).ThenBy(p => p.PartNo)
                    .ToListAsync();
                foreach (var p in parts) p.GroupDisplay = GroupDisplayOf(p);
                _allSampleParts = parts;
            }
        }

        ApplyCantileverFilter();
        ApplySampleFilter();

        if (selectPartId != null)
        {
            if (IsCantileverGroup) SelectedCantileverRow = CantileverRows.FirstOrDefault(r => r.Part.Id == selectPartId);
            else if (IsSampleGroup) SelectedSamplePart = SampleRows.FirstOrDefault(p => p.Id == selectPartId);
        }
    }

    /// <summary>부품이 추가/삭제/복구/수정된 뒤 현재 화면들을 새로 고침 (keepPartId가 있으면 그 부품 선택을 유지)</summary>
    private async Task RefreshAfterPartChangeAsync(int? keepPartId = null)
    {
        if (IsEquipmentGroup)
        {
            if (SelectedEquipment != null)
            {
                await LoadPartsForEquipmentAsync(SelectedEquipment);
                if (keepPartId != null)
                {
                    var inc = IncludedParts.FirstOrDefault(r => r.PartId == keepPartId);
                    if (inc != null) SelectedIncludedRow = inc;
                    else
                    {
                        var av = AvailableParts.FirstOrDefault(r => r.PartId == keepPartId);
                        if (av != null) SelectedAvailableRow = av;
                    }
                }
            }
        }
        else
        {
            await ReloadGroupPartsAsync(keepPartId);
        }
        await ApplyAllPartsFilterAsync();
        await LoadEditorPartsAsync();
    }

    // =========================================================================
    // 탭: [장비별 보기 / 모든 품목 보기]
    // =========================================================================

    [ObservableProperty]
    private int _activeTabIndex;

    public bool IsAllItemsView => ActiveTabIndex == 1;

    public ObservableCollection<Part> AllParts { get; } = new();

    [ObservableProperty]
    private string _allPartsFilterText = "";

    [ObservableProperty]
    private Part? _selectedAllPartsRow;

    public ObservableCollection<string> GroupFilterOptions { get; } = new();

    [ObservableProperty]
    private string _selectedGroupFilter = AllGroupsLabel;

    partial void OnSelectedGroupFilterChanged(string value)
    {
        if (string.IsNullOrEmpty(value)) return;
        _ = ApplyAllPartsFilterAsync();
    }

    partial void OnAllPartsFilterTextChanged(string value) => _ = ApplyAllPartsFilterAsync();

    [RelayCommand]
    private void ClearAllPartsFilter() => AllPartsFilterText = "";

    private async Task ApplyAllPartsFilterAsync()
    {
        var q = string.IsNullOrWhiteSpace(AllPartsFilterText) ? null : AllPartsFilterText.Trim();
        var groupFilter = SelectedGroupFilter;

        using var ctx = CreateContext();
        IQueryable<Part> query = ctx.Parts;

        if (!string.IsNullOrEmpty(groupFilter) && groupFilter != AllGroupsLabel)
        {
            var gid = _groupNames.FirstOrDefault(kv => kv.Value == groupFilter).Key;
            query = query.Where(p => p.GroupId == gid);
        }

        if (q != null)
        {
            var pattern = $"%{q}%";
            query = query.Where(p =>
                EF.Functions.Like(p.PartName, pattern) ||
                ctx.PartDescriptionLinks.Any(l => l.PartId == p.Id &&
                    ((l.Block!.ItemLabel != null && EF.Functions.Like(l.Block.ItemLabel, pattern)) ||
                     (l.Block.RawText != null && EF.Functions.Like(l.Block.RawText, pattern)))));
        }

        var results = await query.OrderBy(p => p.GroupId).ThenBy(p => p.PartName).ToListAsync();
        AllParts.Clear();
        foreach (var p in results)
        {
            p.GroupDisplay = GroupDisplayOf(p);
            AllParts.Add(p);
        }
    }

    partial void OnSelectedAllPartsRowChanged(Part? value)
    {
        if (value == null) return;
        ClearOtherSelections("");
        SelectedPartRow = new PartRowViewModel(value, null);
    }

    // =========================================================================
    // 장비형 그룹: 장비별 부품 로딩
    // =========================================================================

    partial void OnSelectedEquipmentChanged(Equipment? value)
    {
        _ = LoadPartsForEquipmentAsync(value);
    }

    private async Task LoadPartsForEquipmentAsync(Equipment? equipment)
    {
        _allIncludedParts.Clear();
        _allAvailableParts.Clear();
        IncludedParts.Clear();
        AvailableParts.Clear();
        SelectedPartBlocks.Clear();
        ClearAllRowSelections();
        if (equipment == null) return;

        var gid = equipment.GroupId;
        using var ctx = CreateContext();

        var included = await ctx.PartEquipmentLinks
            .Include(l => l.Part)
            .Where(l => l.EquipmentId == equipment.Id)
            .OrderBy(l => l.SortOrder ?? int.MaxValue)
            .ThenBy(l => l.Part!.OrigPnRow)
            .ToListAsync();

        _allIncludedParts = included.Select(link => new PartRowViewModel(link.Part!, link)).ToList();

        var includedPartIds = included.Select(l => l.PartId).ToHashSet();
        var available = await ctx.Parts
            .Where(p => p.PartKind == "System" && p.GroupId == gid && !includedPartIds.Contains(p.Id))
            .OrderBy(p => p.Category).ThenBy(p => p.PartName)
            .ToListAsync();

        _allAvailableParts = available.Select(p => new PartRowViewModel(p, null)).ToList();

        ApplyIncludedFilter();
        ApplyAvailableFilter();
    }

    private void ApplyCategoryToIncludedRow(int equipmentId, int partId, string? label)
    {
        if (SelectedEquipment?.Id != equipmentId) return;
        var row = _allIncludedParts.FirstOrDefault(r => r.PartId == partId);
        if (row != null) row.CategoryLabel = label;
    }

    private async Task LoadDescriptionBlocksAsync(PartRowViewModel? row)
    {
        SelectedPartBlocks.Clear();
        if (row == null) return;

        using var ctx = CreateContext();
        var links = await ctx.PartDescriptionLinks
            .Include(l => l.Block)
            .Where(l => l.PartId == row.PartId)
            .OrderBy(l => l.SortOrder)
            .ToListAsync();

        foreach (var link in links)
        {
            var sharedCount = await ctx.PartDescriptionLinks
                .Where(l => l.BlockId == link.BlockId && l.PartId != row.PartId)
                .Select(l => l.PartId)
                .Distinct()
                .CountAsync();

            SelectedPartBlocks.Add(new DescriptionBlockRowViewModel(link.Block!, link.SortOrder, sharedCount));
        }
    }

    // =========================================================================
    // 부품 기본 정보 (캔틸레버: 카테고리/품번/품명/Mount/Probe/Glue, 샘플: 카테고리/품번/품명)
    // =========================================================================

    private async Task LoadPartInfoAsync(PartRowViewModel? row)
    {
        EditCategory = null;
        EditPartNo = null;
        EditPartName = null;
        CantileverType = null;
        CantileverGlue = null;
        CantileverProbeQty = null;
        IsBasicInfoEditable = false;
        if (row == null) return;

        var part = row.Part;
        var isCant = part.PartKind == "Cantilever";
        var isSample = part.GroupId != null &&
                       _groupTypes.TryGetValue(part.GroupId.Value, out var t) && t == GroupTypes.Sample;
        IsBasicInfoEditable = isCant || isSample;
        if (!IsBasicInfoEditable) return;

        EditCategory = part.Category;
        EditPartNo = part.PartNo;
        EditPartName = part.PartName;
        if (!isCant) return;

        using var ctx = CreateContext();
        var ext = await ctx.CantileverPartExts.FirstOrDefaultAsync(x => x.PartId == row.PartId);
        if (ext == null) return;

        CantileverType = ext.Type;
        CantileverGlue = ext.Glue;
        CantileverProbeQty = ext.ProbeQty;
    }

    private static string? Norm(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private sealed record PartInfoSnapshot(string? Cat, string? No, string Name, string? Type, string? Glue, int? Probe);

    [RelayCommand]
    private async Task SavePartInfoAsync()
    {
        var row = SelectedPartRow;
        if (row == null || !IsBasicInfoEditable) return;
        var partId = row.PartId;
        var partKind = row.Part.PartKind;
        var isCant = partKind == "Cantilever";

        var newName = (EditPartName ?? "").Trim();
        if (newName.Length == 0)
        {
            StatusMessage = "품명을 입력하세요.";
            return;
        }
        var newCat = Norm(EditCategory);
        var newNo = Norm(EditPartNo);

        if (newNo != null)
        {
            using var dctx = CreateContext();
            var dup = await dctx.Parts.AnyAsync(p => p.Id != partId && p.PartKind == partKind && p.PartNo == newNo);
            if (dup)
            {
                StatusMessage = $"이미 같은 품번 '{newNo}'이(가) 존재합니다.";
                return;
            }
        }

        var old = await PersistPartInfoAsync(partId, newCat, newNo, newName,
            isCant ? CantileverType : null, isCant ? CantileverGlue : null, isCant ? CantileverProbeQty : null, true);
        if (old == null) return;

        StatusMessage = $"'{newName}' 정보를 저장했습니다.";
        PushUndo($"'{newName}' 정보 변경", async () =>
        {
            await PersistPartInfoAsync(partId, old.Cat, old.No, old.Name, old.Type, old.Glue, old.Probe, true);
            if (SelectedPartRow?.PartId == partId) await LoadPartInfoAsync(SelectedPartRow);
        });
    }

    private async Task<PartInfoSnapshot?> PersistPartInfoAsync(int partId, string? cat, string? no, string name,
        string? type, string? glue, int? probe, bool log)
    {
        using var ctx = CreateContext();
        var part = await ctx.Parts.Include(p => p.CantileverExt).FirstOrDefaultAsync(p => p.Id == partId);
        if (part == null) return null;

        var isCant = part.PartKind == "Cantilever";
        var snap = new PartInfoSnapshot(part.Category, part.PartNo, part.PartName,
            part.CantileverExt?.Type, part.CantileverExt?.Glue, part.CantileverExt?.ProbeQty);

        if (log)
        {
            var key = partId.ToString();
            ChangeLogService.Log(ctx, "Part", key, "Category", snap.Cat, cat);
            ChangeLogService.Log(ctx, "Part", key, "PartNo", snap.No, no);
            ChangeLogService.Log(ctx, "Part", key, "PartName", snap.Name, name);
            if (isCant)
            {
                ChangeLogService.Log(ctx, "Part", key, "Mount", snap.Type, type);
                ChangeLogService.Log(ctx, "Part", key, "Glue", snap.Glue, glue);
                ChangeLogService.Log(ctx, "Part", key, "ProbeQty", snap.Probe?.ToString(), probe?.ToString());
            }
        }

        part.Category = cat;
        part.PartNo = no;
        part.PartName = name;
        if (isCant)
        {
            var ext = part.CantileverExt;
            if (ext == null)
            {
                ext = new CantileverPartExt { PartId = partId };
                ctx.CantileverPartExts.Add(ext);
            }
            ext.Type = type;
            ext.Glue = glue;
            ext.ProbeQty = probe;
        }
        await ctx.SaveChangesAsync();

        ApplyPartInfoToMemory(partId, cat, no, name, isCant, type, glue, probe);
        return snap;
    }

    /// <summary>화면에 떠 있는 모든 목록(좌측 그리드 포함)에 변경 내용을 즉시 반영</summary>
    private void ApplyPartInfoToMemory(int partId, string? cat, string? no, string name,
        bool isCant, string? type, string? glue, int? probe)
    {
        void Upd(Part p)
        {
            if (p.Id != partId) return;
            p.Category = cat;
            p.PartNo = no;
            p.PartName = name;
        }

        foreach (var r in _allCantileverRows)
        {
            Upd(r.Part);
            if (isCant && r.Part.Id == partId)
            {
                r.MountType = type;
                r.Glue = glue;
                r.ProbeQty = probe;
            }
        }
        foreach (var p in _allSampleParts) Upd(p);
        foreach (var p in AllParts) Upd(p);
        foreach (var p in EditorParts) Upd(p);
        foreach (var r in _allIncludedParts) Upd(r.Part);
        foreach (var r in _allAvailableParts) Upd(r.Part);
        if (SelectedPartRow != null) Upd(SelectedPartRow.Part);
    }

    // =========================================================================
    // 캔틸레버형/샘플형 그룹: 신규 / 삭제
    // =========================================================================

    [RelayCommand]
    private async Task AddGroupPartAsync()
    {
        if (SelectedGroup == null || IsEquipmentGroup) return;
        var gid = SelectedGroup.Id;
        var isCant = IsCantileverGroup;

        CantileverFilterText = "";
        SampleFilterText = "";

        using var ctx = CreateContext();
        var part = new Part
        {
            PartKind = isCant ? "Cantilever" : "System",
            PartName = isCant ? "새 캔틸레버" : "새 샘플",
            GroupId = gid
        };
        ctx.Parts.Add(part);
        await ctx.SaveChangesAsync();
        var partId = part.Id;
        if (isCant)
        {
            ctx.CantileverPartExts.Add(new CantileverPartExt { PartId = partId });
            await ctx.SaveChangesAsync();
        }
        ChangeLogService.Log(ctx, "Part", partId.ToString(), "Created", null, part.PartName);
        await ctx.SaveChangesAsync();

        StatusMessage = "새 항목을 추가했습니다. 오른쪽 '상세'에서 정보를 입력하고 저장하세요.";
        PushUndo($"새 항목 추가", async () =>
        {
            using var uctx = CreateContext();
            var p = await uctx.Parts.FirstOrDefaultAsync(x => x.Id == partId);
            if (p != null)
            {
                uctx.Parts.Remove(p);
                await uctx.SaveChangesAsync();
            }
            await RefreshAfterPartChangeAsync();
        });

        await ReloadGroupPartsAsync(partId);
        await ApplyAllPartsFilterAsync();
    }

    [RelayCommand]
    private async Task DeleteSelectedGroupPartAsync()
    {
        var row = SelectedPartRow;
        if (row == null)
        {
            StatusMessage = "삭제할 항목을 먼저 선택하세요.";
            return;
        }
        await DeletePartByIdAsync(row.PartId, row.PartName, row.PartNo);
    }

    // =========================================================================
    // 부품 구분(타이틀 색상): 개발품 / 부분 구매품 / 구매품 - DB 전역
    // =========================================================================

    private int CurrentKind => SelectedPartRow?.Part.TitleColorKind ?? 0;

    public bool IsDevKind
    {
        get => CurrentKind == 0;
        set { if (value) _ = SetTitleColorKindAsync(0); }
    }

    public bool IsPartialKind
    {
        get => CurrentKind == 1;
        set { if (value) _ = SetTitleColorKindAsync(1); }
    }

    public bool IsPurchasedKind
    {
        get => CurrentKind == 2;
        set { if (value) _ = SetTitleColorKindAsync(2); }
    }

    private void RaiseKindProps()
    {
        OnPropertyChanged(nameof(IsDevKind));
        OnPropertyChanged(nameof(IsPartialKind));
        OnPropertyChanged(nameof(IsPurchasedKind));
    }

    private static string KindName(int k) => k == 1 ? "부분 구매품" : k == 2 ? "구매품" : "개발품";

    private async Task SetTitleColorKindAsync(int kind)
    {
        var row = SelectedPartRow;
        if (row == null) return;
        var partId = row.PartId;
        var old = row.Part.TitleColorKind;
        if (old == kind) return;
        var partName = row.PartName;

        await PersistTitleColorKindAsync(partId, kind, old);
        StatusMessage = $"'{partName}'을(를) '{KindName(kind)}'(으)로 지정했습니다.";
        PushUndo($"'{partName}' 구분 변경", async () => await PersistTitleColorKindAsync(partId, old, kind));
    }

    private async Task PersistTitleColorKindAsync(int partId, int kind, int previous)
    {
        using var ctx = CreateContext();
        var part = await ctx.Parts.FirstOrDefaultAsync(p => p.Id == partId);
        if (part == null) return;
        part.TitleColorKind = kind;
        ChangeLogService.Log(ctx, "Part", partId.ToString(), "TitleColorKind", previous.ToString(), kind.ToString());
        await ctx.SaveChangesAsync();

        PropagateTitleKind(partId, kind);
        RaiseKindProps();
    }

    private void PropagateTitleKind(int partId, int kind)
    {
        foreach (var r in _allIncludedParts) if (r.PartId == partId) r.Part.TitleColorKind = kind;
        foreach (var r in _allAvailableParts) if (r.PartId == partId) r.Part.TitleColorKind = kind;
        foreach (var r in _allCantileverRows) if (r.Part.Id == partId) r.Part.TitleColorKind = kind;
        foreach (var p in _allSampleParts) if (p.Id == partId) p.TitleColorKind = kind;
        foreach (var p in AllParts) if (p.Id == partId) p.TitleColorKind = kind;
        foreach (var p in EditorParts) if (p.Id == partId) p.TitleColorKind = kind;
        if (SelectedPartRow?.PartId == partId) SelectedPartRow.Part.TitleColorKind = kind;
    }

    // =========================================================================
    // 장비별 부품 조합 (포함/제외/카테고리명)
    // =========================================================================

    [RelayCommand]
    private async Task IncludePartAsync(PartRowViewModel? row)
    {
        if (row == null) { StatusMessage = "추가할 항목을 먼저 선택하세요."; return; }
        if (SelectedEquipment == null) return;
        var equipmentId = SelectedEquipment.Id;
        var partId = row.PartId;

        using var ctx = CreateContext();
        var exists = await ctx.PartEquipmentLinks
            .AnyAsync(l => l.PartId == partId && l.EquipmentId == equipmentId);
        if (exists) return;

        var maxSort = await ctx.PartEquipmentLinks
            .Where(l => l.EquipmentId == equipmentId)
            .Select(l => l.SortOrder)
            .MaxAsync() ?? -1;

        ctx.PartEquipmentLinks.Add(new PartEquipmentLink
        {
            PartId = partId,
            EquipmentId = equipmentId,
            CategoryLabel = row.CategoryLabel ?? row.Part.Category,
            SelectionCode = "0",
            SortOrder = maxSort + 1
        });
        ChangeLogService.Log(ctx, "PartEquipmentLink", $"{partId}:{equipmentId}",
            "Included", "false", "true");
        await ctx.SaveChangesAsync();

        StatusMessage = $"{row.PartName} 을(를) {SelectedEquipment.Name}에 추가했습니다.";
        PushUndo($"'{row.PartName}' 추가", async () =>
        {
            using var uctx = CreateContext();
            var link = await uctx.PartEquipmentLinks
                .FirstOrDefaultAsync(l => l.PartId == partId && l.EquipmentId == equipmentId);
            if (link != null)
            {
                uctx.PartEquipmentLinks.Remove(link);
                await uctx.SaveChangesAsync();
            }
            if (SelectedEquipment?.Id == equipmentId) await LoadPartsForEquipmentAsync(SelectedEquipment);
        });
        await LoadPartsForEquipmentAsync(SelectedEquipment);
    }

    [RelayCommand]
    private async Task ExcludePartAsync(PartRowViewModel? row)
    {
        if (row == null) { StatusMessage = "제외할 항목을 먼저 선택하세요."; return; }
        if (SelectedEquipment == null) return;
        var equipmentId = SelectedEquipment.Id;
        var partId = row.PartId;

        using var ctx = CreateContext();
        var link = await ctx.PartEquipmentLinks
            .FirstOrDefaultAsync(l => l.PartId == partId && l.EquipmentId == equipmentId);
        if (link == null) return;

        var prevCategoryLabel = link.CategoryLabel;
        var prevSelectionCode = link.SelectionCode;
        var prevSortOrder = link.SortOrder;

        ctx.PartEquipmentLinks.Remove(link);
        ChangeLogService.Log(ctx, "PartEquipmentLink", $"{partId}:{equipmentId}",
            "Included", "true", "false");
        await ctx.SaveChangesAsync();

        StatusMessage = $"{row.PartName} 을(를) {SelectedEquipment.Name}에서 제외했습니다.";
        PushUndo($"'{row.PartName}' 제외", async () =>
        {
            using var uctx = CreateContext();
            var stillExists = await uctx.PartEquipmentLinks
                .AnyAsync(l => l.PartId == partId && l.EquipmentId == equipmentId);
            if (!stillExists)
            {
                uctx.PartEquipmentLinks.Add(new PartEquipmentLink
                {
                    PartId = partId,
                    EquipmentId = equipmentId,
                    CategoryLabel = prevCategoryLabel,
                    SelectionCode = prevSelectionCode,
                    SortOrder = prevSortOrder
                });
                await uctx.SaveChangesAsync();
            }
            if (SelectedEquipment?.Id == equipmentId) await LoadPartsForEquipmentAsync(SelectedEquipment);
        });
        await LoadPartsForEquipmentAsync(SelectedEquipment);
    }

    // =========================================================================
    // '포함된 부품' 순서 이동
    // =========================================================================

    /// <summary>'행위치변경'을 잡고 끌어서 놓았을 때: Dragged 행을 Target 행의 앞/뒤로 이동 (검색/필터 중에도 전체 순서 기준)</summary>
    [RelayCommand]
    private async Task MoveIncludedPartToAsync(RowDropRequest? request)
    {
        if (request == null || SelectedEquipment == null) return;
        if (request.Dragged is not PartRowViewModel dragged || request.Target is not PartRowViewModel target) return;
        if (dragged.PartId == target.PartId) return;
        if (!request.IsDefaultOrder)
        {
            StatusMessage = "열 정렬이 적용된 상태에서는 행 위치를 바꿀 수 없습니다. 열 제목 ▾ 의 '정렬 해제' 후 다시 시도하세요.";
            return;
        }

        var equipmentId = SelectedEquipment.Id;
        var partId = dragged.PartId;
        var partName = dragged.PartName;
        try
        {
            var oldOrders = await ReorderPartEquipmentAsync(equipmentId, partId, target.PartId, request.After);
            if (oldOrders == null) return; // 위치 변화 없음

            PushUndo($"'{partName}' 순서 변경", async () =>
            {
                await RestorePartEquipmentOrderAsync(equipmentId, oldOrders);
                if (SelectedEquipment?.Id == equipmentId)
                {
                    await LoadPartsForEquipmentAsync(SelectedEquipment);
                    SelectedIncludedRow = IncludedParts.FirstOrDefault(r => r.PartId == partId);
                }
            });

            await LoadPartsForEquipmentAsync(SelectedEquipment);
            SelectedIncludedRow = IncludedParts.FirstOrDefault(r => r.PartId == partId);
            StatusMessage = string.IsNullOrWhiteSpace(IncludedFilterText)
                ? $"'{partName}' 행 위치를 변경했습니다."
                : $"'{partName}' 행 위치를 변경했습니다. (검색 중에는 숨겨진 항목을 포함한 전체 순서 기준으로 이동합니다)";
        }
        catch (Exception ex)
        {
            StatusMessage = $"순서 변경 중 오류: {ex.Message}";
            MessageBox.Show(StatusMessage, "오류", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>이동 전 SortOrder(원본 값)를 돌려준다. 위치가 그대로면 null</summary>
    private async Task<Dictionary<int, int?>?> ReorderPartEquipmentAsync(int equipmentId, int partId, int targetPartId, bool after)
    {
        using var ctx = CreateContext();
        var links = await ctx.PartEquipmentLinks
            .Include(l => l.Part)
            .Where(l => l.EquipmentId == equipmentId)
            .OrderBy(l => l.SortOrder ?? int.MaxValue)
            .ThenBy(l => l.Part!.OrigPnRow)
            .ToListAsync();

        var moving = links.FirstOrDefault(l => l.PartId == partId);
        var target = links.FirstOrDefault(l => l.PartId == targetPartId);
        if (moving == null || target == null) return null;

        var old = links.ToDictionary(l => l.PartId, l => l.SortOrder);
        var oldIdx = links.IndexOf(moving);
        links.Remove(moving);
        var idx = links.IndexOf(target);
        var newIdx = after ? idx + 1 : idx;
        if (newIdx == oldIdx && old.Values.All(v => v != null)) return null;

        links.Insert(newIdx, moving);
        for (int i = 0; i < links.Count; i++) links[i].SortOrder = i;
        await ctx.SaveChangesAsync();
        return old;
    }

    private async Task RestorePartEquipmentOrderAsync(int equipmentId, Dictionary<int, int?> orders)
    {
        using var ctx = CreateContext();
        var links = await ctx.PartEquipmentLinks.Where(l => l.EquipmentId == equipmentId).ToListAsync();
        foreach (var l in links)
            if (orders.TryGetValue(l.PartId, out var o)) l.SortOrder = o;
        await ctx.SaveChangesAsync();
    }

    // =========================================================================
    // 부품 삭제
    // =========================================================================

    [RelayCommand]
    private async Task DeletePartAsync(PartRowViewModel? row)
    {
        if (row == null) { StatusMessage = "삭제할 항목을 먼저 선택하세요."; return; }
        await DeletePartByIdAsync(row.PartId, row.PartName, row.PartNo);
    }

    [RelayCommand]
    private async Task DeletePartFromAllPartsAsync(Part? part)
    {
        if (part == null) { StatusMessage = "삭제할 항목을 먼저 선택하세요."; return; }
        var displayNo = string.IsNullOrWhiteSpace(part.PartNo) ? "(품번없음)" : part.PartNo;
        await DeletePartByIdAsync(part.Id, part.PartName, displayNo);
    }

    private async Task DeletePartByIdAsync(int partId, string partNameForConfirm, string partNoForConfirm)
    {
        var confirm = MessageBox.Show(
            $"'{partNameForConfirm}' (품번: {partNoForConfirm})을(를) DB에서 완전히 삭제할까요?\n연결된 설명 블록 연결과 장비 포함 정보도 함께 삭제됩니다.\n(바로 Ctrl+Z를 누르면 되돌릴 수 있습니다)",
            "삭제 확인", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes) return;

        using var ctx = CreateContext();
        var part = await ctx.Parts.FirstOrDefaultAsync(p => p.Id == partId);
        if (part == null) return;

        var partKind = part.PartKind;
        var partNo = part.PartNo;
        var partName = part.PartName;
        var category = part.Category;
        var origSheet = part.OrigSheet;
        var origPnRow = part.OrigPnRow;
        var partNoIsCur = part.PartNoIsCurrencyDependent;
        var partNameIsCur = part.PartNameIsCurrencyDependent;
        var partNoNote = part.PartNoFormulaNote;
        var partNameNote = part.PartNameFormulaNote;
        var groupId = part.GroupId;
        var titleKind = part.TitleColorKind;

        var descLinks = await ctx.PartDescriptionLinks.Where(l => l.PartId == partId)
            .Select(l => new { l.BlockId, l.SortOrder }).ToListAsync();
        var equipLinks = await ctx.PartEquipmentLinks.Where(l => l.PartId == partId)
            .Select(l => new { l.EquipmentId, l.CategoryLabel, l.SelectionCode, l.SortOrder }).ToListAsync();
        var ext = await ctx.CantileverPartExts.FirstOrDefaultAsync(x => x.PartId == partId);
        var extType = ext?.Type;
        var extGlue = ext?.Glue;
        var extProbeQty = ext?.ProbeQty;
        var extCategoryNo = ext?.CategoryNo;
        var hadExt = ext != null;

        ctx.Parts.Remove(part);
        ChangeLogService.Log(ctx, "Part", partId.ToString(), "Deleted", partName, null);
        await ctx.SaveChangesAsync();

        StatusMessage = $"'{partName}'을(를) DB에서 삭제했습니다.";

        PushUndo($"'{partName}' 삭제", async () =>
        {
            using var uctx = CreateContext();
            var newPart = new Part
            {
                PartKind = partKind,
                PartNo = partNo,
                PartName = partName,
                Category = category,
                OrigSheet = origSheet,
                OrigPnRow = origPnRow,
                PartNoIsCurrencyDependent = partNoIsCur,
                PartNameIsCurrencyDependent = partNameIsCur,
                PartNoFormulaNote = partNoNote,
                PartNameFormulaNote = partNameNote,
                GroupId = groupId,
                TitleColorKind = titleKind
            };
            uctx.Parts.Add(newPart);
            await uctx.SaveChangesAsync();
            var newPartId = newPart.Id;

            foreach (var dl in descLinks)
                uctx.PartDescriptionLinks.Add(new PartDescriptionLink { PartId = newPartId, BlockId = dl.BlockId, SortOrder = dl.SortOrder });
            foreach (var el in equipLinks)
                uctx.PartEquipmentLinks.Add(new PartEquipmentLink { PartId = newPartId, EquipmentId = el.EquipmentId, CategoryLabel = el.CategoryLabel, SelectionCode = el.SelectionCode, SortOrder = el.SortOrder });
            if (hadExt)
                uctx.CantileverPartExts.Add(new CantileverPartExt { PartId = newPartId, CategoryNo = extCategoryNo, Type = extType, Glue = extGlue, ProbeQty = extProbeQty });

            await uctx.SaveChangesAsync();
            await RefreshAfterPartChangeAsync();
        });

        await RefreshAfterPartChangeAsync();
    }

    // =========================================================================
    // 장비별 카테고리명 편집
    // =========================================================================

    /// <summary>현재 화면에 떠 있는 '포함된 부품' 행(카테고리 / 구성 구분 / 수량 열)에 즉시 반영</summary>
    private void ApplyLinkToIncludedRow(int equipmentId, int partId, string? label, string? code)
    {
        if (SelectedEquipment?.Id != equipmentId) return;
        var r = _allIncludedParts.FirstOrDefault(x => x.PartId == partId);
        if (r == null) return;
        r.CategoryLabel = label;
        r.SelectionCode = code;
    }

    /// <summary>'이 문구가 적용된 장비 및 품번' 팝업에서 행 더블클릭: 카테고리 / 구성 구분 / 수량 수정</summary>
    private async Task EditUsageRowAsync(BlockUsageRow row)
    {
        if (row.EquipmentId == 0)
        {
            StatusMessage = "장비와 연결되지 않은 부품은 구성 구분을 지정할 수 없습니다.";
            return;
        }
        var partId = row.PartId;
        var equipmentId = row.EquipmentId;

        var dialog = new LinkEditDialog(row.Equipment, row.PartNo, row.PartName, row.Category, row.SelectionCode)
        { Owner = ActiveWindow() };
        if (await PopupHelper.ShowAsync(dialog) != true) return;
        var newLabel = dialog.CategoryLabel;
        var newCode = dialog.SelectionCode;

        try
        {
            using var ctx = CreateContext();
            var link = await ctx.PartEquipmentLinks
                .FirstOrDefaultAsync(l => l.PartId == partId && l.EquipmentId == equipmentId);
            if (link == null)
            {
                StatusMessage = "이미 삭제된 연결입니다.";
                return;
            }

            var oldLabel = link.CategoryLabel;
            var oldCode = link.SelectionCode;
            var labelChanged = Norm(oldLabel) != newLabel;
            var codeChanged = !string.Equals(oldCode?.Trim(), newCode, StringComparison.OrdinalIgnoreCase);
            if (!labelChanged && !codeChanged)
            {
                StatusMessage = "바뀐 내용이 없습니다.";
                return;
            }

            var key = $"{partId}:{equipmentId}";
            if (labelChanged) ChangeLogService.Log(ctx, "PartEquipmentLink", key, "CategoryLabel", oldLabel, newLabel);
            if (codeChanged) ChangeLogService.Log(ctx, "PartEquipmentLink", key, "SelectionCode", oldCode, newCode);
            if (labelChanged) link.CategoryLabel = newLabel;
            if (codeChanged) link.SelectionCode = newCode;
            await ctx.SaveChangesAsync();

            var finalCode = link.SelectionCode;
            row.Category = newLabel ?? "";
            row.SelectionCode = finalCode;
            ApplyLinkToIncludedRow(equipmentId, partId, link.CategoryLabel, finalCode);

            var qty = SelectionCodes.TryGetQty(finalCode, out var q) ? $", 수량 {q}" : "";
            StatusMessage = $"'{row.PartName}'의 {row.Equipment} 설정을 저장했습니다. (카테고리: '{newLabel}', 구성 구분: {SelectionCodes.Label(finalCode)}{qty})";

            PushUndo($"'{row.PartName}' {row.Equipment} 카테고리/구성 구분 변경", async () =>
            {
                using var uctx = CreateContext();
                var l = await uctx.PartEquipmentLinks
                    .FirstOrDefaultAsync(x => x.PartId == partId && x.EquipmentId == equipmentId);
                if (l != null)
                {
                    l.CategoryLabel = oldLabel;
                    l.SelectionCode = oldCode;
                    await uctx.SaveChangesAsync();
                }
                row.Category = oldLabel ?? "";
                row.SelectionCode = oldCode;
                ApplyLinkToIncludedRow(equipmentId, partId, oldLabel, oldCode);
            });
        }
        catch (Exception ex)
        {
            StatusMessage = $"저장 중 오류: {ex.Message}";
            MessageBox.Show(StatusMessage, "오류", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>상세 패널용: 선택한 부품의 '자기 자신' 연결 하나만 읽는다.
    /// 장비별 보기 = 현재 선택한 장비와의 연결 / 모든 품목 보기 = 장비가 하나뿐인 부품만 (여러 장비면 안내문)</summary>
    private async Task LoadPartEquipmentCategoriesAsync(PartRowViewModel? row)
    {
        SelectedPartEquipmentCategories.Clear();
        HasEquipmentCategories = false;
        EquipmentLinkNote = "";
        if (row == null || row.IsCantilever) return;

        var partId = row.PartId;
        int? currentEquipmentId = IsAllItemsView ? null : SelectedEquipment?.Id;

        using var ctx = CreateContext();
        var links = await ctx.PartEquipmentLinks
            .Include(l => l.Equipment)
            .Where(l => l.PartId == partId)
            .OrderBy(l => l.Equipment!.SortOrder)
            .ToListAsync();

        if (SelectedPartRow?.PartId != partId) return; // 조회 중에 다른 항목이 선택됨
        SelectedPartEquipmentCategories.Clear();

        PartEquipmentLink? own = null;
        if (currentEquipmentId != null) own = links.FirstOrDefault(l => l.EquipmentId == currentEquipmentId);
        else if (links.Count == 1) own = links[0];

        if (own != null)
        {
            SelectedPartEquipmentCategories.Add(new PartEquipmentCategoryRowViewModel(
                partId, own.EquipmentId, own.Equipment!.Name, currentEquipmentId != null,
                own.CategoryLabel, own.SelectionCode));
            HasEquipmentCategories = true;
        }
        else if (currentEquipmentId == null && links.Count > 1)
        {
            EquipmentLinkNote = $"이 부품은 {links.Count}개 장비에 포함되어 있습니다. 장비별 설정은 '장비별 보기'에서 장비를 선택하거나, 문구 블록의 '적용된 장비 및 품번' 팝업에서 수정하세요.";
        }
    }

    [RelayCommand]
    private async Task SaveEquipmentCategoryAsync(PartEquipmentCategoryRowViewModel? row)
    {
        if (row == null) return;
        var partId = row.PartId;
        var equipmentId = row.EquipmentId;
        var equipmentName = row.EquipmentName;
        var newLabel = Norm(row.CategoryLabel);
        var partName = SelectedPartRow?.PartName ?? "";

        if (!row.TryGetCode(out var newCode))
        {
            StatusMessage = "수량은 1 이상의 정수로 입력하세요.";
            return;
        }

        try
        {
            using var ctx = CreateContext();
            var link = await ctx.PartEquipmentLinks
                .FirstOrDefaultAsync(l => l.PartId == partId && l.EquipmentId == equipmentId);
            if (link == null) return;

            var oldLabel = link.CategoryLabel;
            var oldCode = link.SelectionCode;
            var labelChanged = Norm(oldLabel) != newLabel;
            var codeChanged = !string.Equals(oldCode?.Trim(), newCode, StringComparison.OrdinalIgnoreCase);
            if (!labelChanged && !codeChanged)
            {
                StatusMessage = "바뀐 내용이 없습니다.";
                return;
            }

            var key = $"{partId}:{equipmentId}";
            if (labelChanged) ChangeLogService.Log(ctx, "PartEquipmentLink", key, "CategoryLabel", oldLabel, newLabel);
            if (codeChanged) ChangeLogService.Log(ctx, "PartEquipmentLink", key, "SelectionCode", oldCode, newCode);
            if (labelChanged) link.CategoryLabel = newLabel;
            if (codeChanged) link.SelectionCode = newCode;
            await ctx.SaveChangesAsync();

            var finalCode = link.SelectionCode;
            ApplyLinkToIncludedRow(equipmentId, partId, link.CategoryLabel, finalCode);
            var qty = SelectionCodes.TryGetQty(finalCode, out var q) ? $", 수량 {q}" : "";
            StatusMessage = $"'{partName}'의 {equipmentName} 설정을 저장했습니다. (카테고리: '{newLabel}', 구성 구분: {SelectionCodes.Label(finalCode)}{qty})";

            PushUndo($"'{partName}' {equipmentName} 카테고리/구성 구분 변경", async () =>
            {
                using var uctx = CreateContext();
                var l = await uctx.PartEquipmentLinks
                    .FirstOrDefaultAsync(x => x.PartId == partId && x.EquipmentId == equipmentId);
                if (l != null)
                {
                    l.CategoryLabel = oldLabel;
                    l.SelectionCode = oldCode;
                    await uctx.SaveChangesAsync();
                }
                ApplyLinkToIncludedRow(equipmentId, partId, oldLabel, oldCode);
                if (SelectedPartRow?.PartId == partId) await LoadPartEquipmentCategoriesAsync(SelectedPartRow);
            });
        }
        catch (Exception ex)
        {
            StatusMessage = $"저장 중 오류: {ex.Message}";
            MessageBox.Show(StatusMessage, "오류", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    [RelayCommand]
    private async Task ShowEquipmentCategoryHistoryAsync(PartEquipmentCategoryRowViewModel? row)
    {
        if (row == null) return;
        var partId = row.PartId;
        var tmp = new BlockUsageRow
        {
            PartId = partId,
            EquipmentId = row.EquipmentId,
            Equipment = row.EquipmentName,
            PartName = SelectedPartRow?.PartName ?? "",
            Category = row.CategoryLabel ?? ""
        };
        await ShowLinkCategoryHistoryAsync(tmp);
        if (SelectedPartRow?.PartId == partId) await LoadPartEquipmentCategoriesAsync(SelectedPartRow);
    }

    private bool DeleteChangeLogEntry(int entryId)
    {
        try
        {
            using var ctx = CreateContext();
            var entry = ctx.ChangeLogEntries.FirstOrDefault(x => x.Id == entryId);
            if (entry != null)
            {
                ctx.ChangeLogEntries.Remove(entry);
                ctx.SaveChanges();
            }
            StatusMessage = "변경 이력 1건을 삭제했습니다.";
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show($"이력 삭제 중 오류: {ex.Message}", "오류", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
    }

    /// <summary>공유 팝업에서 선택한 행(장비 x 부품)의 카테고리 변경이력</summary>
    private async Task ShowLinkCategoryHistoryAsync(BlockUsageRow row)
    {
        if (row.EquipmentId == 0)
        {
            StatusMessage = "장비와 연결되지 않은 부품은 카테고리 이력이 없습니다.";
            return;
        }
        var partId = row.PartId;
        var equipmentId = row.EquipmentId;
        var equipmentName = row.Equipment;
        var partName = row.PartName;
        var key = $"{partId}:{equipmentId}";

        List<ChangeLogEntry> entries;
        using (var ctx = CreateContext())
        {
            entries = await ctx.ChangeLogEntries
                .Where(c => c.EntityType == "PartEquipmentLink" && c.EntityKey == key && c.FieldName == "CategoryLabel")
                .OrderByDescending(c => c.ChangedAt)
                .ToListAsync();
        }

        var rows = entries.Select(en => new HistoryRowViewModel(en)).ToList();
        var dialog = new HistoryDialog($"'{partName}' - {equipmentName} 카테고리 변경이력", rows, DeleteChangeLogEntry) { Owner = ActiveWindow() };
        if (await PopupHelper.ShowAsync(dialog) == true && dialog.RestoreRequested != null)
        {
            var entry = dialog.RestoreRequested.Entry;
            using var ctx2 = CreateContext();
            var link = await ctx2.PartEquipmentLinks
                .FirstOrDefaultAsync(l => l.PartId == partId && l.EquipmentId == equipmentId);
            if (link == null) return;

            var beforeRestore = link.CategoryLabel;
            ChangeLogService.Log(ctx2, "PartEquipmentLink", key, "CategoryLabel", beforeRestore, entry.OldValue);
            link.CategoryLabel = entry.OldValue;
            await ctx2.SaveChangesAsync();
            row.Category = entry.OldValue ?? "";
            ApplyLinkToIncludedRow(equipmentId, partId, entry.OldValue, link.SelectionCode);
            StatusMessage = "이전 카테고리명으로 복원했습니다.";

            PushUndo($"'{partName}' {equipmentName} 카테고리 복원", async () =>
            {
                using var uctx = CreateContext();
                var l = await uctx.PartEquipmentLinks
                    .FirstOrDefaultAsync(x => x.PartId == partId && x.EquipmentId == equipmentId);
                if (l != null)
                {
                    l.CategoryLabel = beforeRestore;
                    await uctx.SaveChangesAsync();
                }
                row.Category = beforeRestore ?? "";
                ApplyLinkToIncludedRow(equipmentId, partId, beforeRestore, l?.SelectionCode);
            });
        }
    }

    // =========================================================================
    // 설명 블록
    // =========================================================================

    [RelayCommand]
    private async Task ShowSharedPartsAsync(DescriptionBlockRowViewModel? blockRow)
    {
        if (blockRow == null) return;
        var currentPartId = SelectedPartRow?.PartId ?? -1;

        using var ctx = CreateContext();
        var partIds = await ctx.PartDescriptionLinks
            .Where(l => l.BlockId == blockRow.Block.Id && l.PartId != currentPartId)
            .Select(l => l.PartId)
            .Distinct()
            .ToListAsync();

        var parts = await ctx.Parts
            .Where(p => partIds.Contains(p.Id))
            .OrderBy(p => p.GroupId).ThenBy(p => p.PartName)
            .ToListAsync();

        var rows = parts.Select(p => new SharedPartRow
        {
            PartKind = GroupDisplayOf(p),
            PartNo = string.IsNullOrWhiteSpace(p.PartNo) ? "(품번없음)" : p.PartNo,
            PartName = p.PartName
        }).ToList();

        PopupHelper.ShowModeless(new SharedPartsDialog($"'{blockRow.ItemLabel}' 블록을 함께 쓰는 부품 {rows.Count}개", rows));
    }

    [RelayCommand]
    private async Task ShowBlockEquipmentUsageAsync(DescriptionBlockRowViewModel? blockRow)
    {
        if (blockRow == null) return;

        using var ctx = CreateContext();
        var partIds = await ctx.PartDescriptionLinks
            .Where(l => l.BlockId == blockRow.Block.Id)
            .Select(l => l.PartId)
            .Distinct()
            .ToListAsync();

        var equipLinkData = await ctx.PartEquipmentLinks
            .Include(l => l.Part)
            .Include(l => l.Equipment)
            .Where(l => partIds.Contains(l.PartId))
            .OrderBy(l => l.Equipment!.SortOrder).ThenBy(l => l.Part!.PartName)
            .Select(l => new { l.PartId, l.EquipmentId, EquipmentName = l.Equipment!.Name, l.Part!.PartNo, l.Part.PartName, l.CategoryLabel, l.SelectionCode })
            .ToListAsync();

        var equipRows = equipLinkData.Select(x => new BlockUsageRow
        {
            PartId = x.PartId,
            EquipmentId = x.EquipmentId,
            Category = x.CategoryLabel ?? "",
            SelectionCode = x.SelectionCode,
            Equipment = x.EquipmentName,
            PartNo = string.IsNullOrWhiteSpace(x.PartNo) ? "(품번없음)" : x.PartNo,
            PartName = x.PartName
        }).ToList();

        var partsWithoutEquipment = await ctx.Parts
            .Where(p => partIds.Contains(p.Id) && !ctx.PartEquipmentLinks.Any(l => l.PartId == p.Id))
            .OrderBy(p => p.PartName)
            .ToListAsync();

        var rows = equipRows
            .Concat(partsWithoutEquipment.Select(p => new BlockUsageRow
            {
                PartId = p.Id,
                Equipment = "(장비 무관)",
                PartNo = string.IsNullOrWhiteSpace(p.PartNo) ? "(품번없음)" : p.PartNo!,
                PartName = p.PartName
            }))
            .ToList();

        PopupHelper.ShowModeless(new BlockUsageDialog(
            $"'{blockRow.ItemLabel}' 블록이 적용된 장비 및 품번 - 총 {rows.Count}건", rows,
            EditUsageRowAsync, ShowLinkCategoryHistoryAsync));
    }

    [RelayCommand]
    private async Task SaveBlockTextAsync(DescriptionBlockRowViewModel? blockRow)
    {
        if (blockRow == null) return;
        var blockId = blockRow.Block.Id;
        var newText = blockRow.Text; // 사용자 지정 굵게는 <b>..</b> 마크업으로 저장됨
        var targetPartId = SelectedPartRow?.PartId;

        using var ctx = CreateContext();
        var block = await ctx.DescriptionBlocks.FirstOrDefaultAsync(b => b.Id == blockId);
        if (block == null) return;

        var oldText = block.RawText;
        ChangeLogService.Log(ctx, "DescriptionBlock", block.Id.ToString(),
            "RawText", oldText, newText);
        block.RawText = newText;
        await ctx.SaveChangesAsync();
        blockRow.MarkSaved();

        StatusMessage = blockRow.SharedWithOtherPartsCount > 0
            ? $"저장했습니다. 이 문구를 공유하는 다른 부품 {blockRow.SharedWithOtherPartsCount}개에도 즉시 반영됩니다."
            : "저장했습니다.";

        PushUndo($"'{blockRow.ItemLabel}' 블록 텍스트 변경", async () =>
        {
            using var uctx = CreateContext();
            var b = await uctx.DescriptionBlocks.FirstOrDefaultAsync(x => x.Id == blockId);
            if (b != null)
            {
                b.RawText = oldText;
                await uctx.SaveChangesAsync();
            }
            if (SelectedPartRow?.PartId == targetPartId) await LoadDescriptionBlocksAsync(SelectedPartRow);
        });
    }

    /// <summary>Description Block 추가 창(신규 작성 / 기존 블록 연결 / 비슷한 부품 추천)을 띄워 결과를 돌려준다.
    /// 메인 상세의 '+ Description Block 추가'와 부품 추가/편집 창의 '+ 블록 추가'가 같이 사용 (취소하면 null)</summary>
    private async Task<BlockAddRequest?> PromptBlockAddAsync(int? excludePartId)
    {
        List<BlockSearchRow> allBlocks;
        using (var bctx = CreateContext())
        {
            var blocks = await bctx.DescriptionBlocks.OrderBy(b => b.ItemLabel).ThenBy(b => b.Id).ToListAsync();
            allBlocks = blocks.Select(BlockSearchRow.From).ToList();
        }

        var dialog = new AddDescriptionBlockDialog(allBlocks) { Owner = ActiveWindow() };
        if (await PopupHelper.ShowAsync(dialog) != true) return null;

        if (dialog.IsExistingMode)
            return new BlockAddRequest { IsExisting = true, ExistingBlocks = dialog.SelectedBlocks };

        var exId = excludePartId ?? -1;
        var splitChars = new[] { ' ', '/', '-', '(', ')', ',', '.', ';', ':', '\n', '\r', '\t' };
        var keywords = $"{dialog.ItemLabel} {dialog.RawText}"
            .Split(splitChars, StringSplitOptions.RemoveEmptyEntries)
            .Where(k => k.Length >= 3 && !k.Contains('<') && !k.Contains('>'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(30)
            .ToList();

        var candidateIds = new HashSet<int>();
        var candidates = new List<Part>();
        if (keywords.Count > 0)
        {
            using var searchCtx = CreateContext();
            foreach (var kw in keywords)
            {
                var pattern = $"%{kw}%";
                var matches = await searchCtx.Parts
                    .Where(p => p.Id != exId &&
                        (EF.Functions.Like(p.PartName, pattern) ||
                         (p.Category != null && EF.Functions.Like(p.Category, pattern)) ||
                         (p.PartNo != null && EF.Functions.Like(p.PartNo, pattern))))
                    .ToListAsync();
                foreach (var m in matches)
                    if (candidateIds.Add(m.Id)) candidates.Add(m);
            }
        }
        candidates = candidates.OrderBy(p => p.GroupId).ThenBy(p => p.PartName).Take(50).ToList();

        var additionalPartIds = new List<int>();
        if (candidates.Count > 0)
        {
            var rows = candidates.Select(p => new SelectablePartRow
            {
                PartId = p.Id,
                PartKind = GroupDisplayOf(p),
                PartNo = string.IsNullOrWhiteSpace(p.PartNo) ? "(품번없음)" : p.PartNo,
                PartName = p.PartName,
                Category = p.Category ?? ""
            }).ToList();

            var recDialog = new RecommendPartsDialog(
                $"'{dialog.ItemLabel}'과(와) 이름/카테고리가 비슷한 부품 {rows.Count}개를 찾았습니다. 이 블록을 함께 쓸 부품을 고르세요.",
                rows);
            // '해당사항없음'을 누르면 DialogResult=true + 빈 목록 → 내가 작성한 블록만 추가
            recDialog.Owner = ActiveWindow();
            if (await PopupHelper.ShowAsync(recDialog) != true) return null;

            additionalPartIds = recDialog.SelectedPartIds;
        }

        return new BlockAddRequest
        {
            IsExisting = false,
            SourceSheet = dialog.SourceSheet,
            ItemLabel = dialog.ItemLabel,
            RawText = dialog.RawText,
            AdditionalPartIds = additionalPartIds
        };
    }

    [RelayCommand]
    private async Task AddDescriptionBlockAsync()
    {
        if (SelectedPartRow == null)
        {
            StatusMessage = "블록을 추가할 부품을 먼저 선택하세요.";
            return;
        }
        var partId = SelectedPartRow.PartId;

        var req = await PromptBlockAddAsync(partId);
        if (req == null) return;

        if (req.IsExisting)
        {
            await LinkExistingBlocksAsync(partId, req.ExistingBlocks.Select(b => b.BlockId).ToList());
            return;
        }
        var additionalPartIds = req.AdditionalPartIds;

        using var ctx = CreateContext();
        var block = new DescriptionBlock
        {
            SourceSheet = req.SourceSheet,
            ItemLabel = req.ItemLabel,
            RawText = req.RawText,
            OrigRow = 0
        };
        ctx.DescriptionBlocks.Add(block);
        await ctx.SaveChangesAsync();
        var blockId = block.Id;
        ChangeLogService.Log(ctx, "DescriptionBlock", blockId.ToString(), "Created", null, block.ItemLabel);

        var targetPartIds = new List<int> { partId };
        targetPartIds.AddRange(additionalPartIds);

        var createdLinks = new List<(int PartId, int SortOrder)>();
        foreach (var targetPartId in targetPartIds)
        {
            var maxOrder = await ctx.PartDescriptionLinks
                .Where(l => l.PartId == targetPartId)
                .Select(l => (int?)l.SortOrder)
                .MaxAsync() ?? -1;
            var newOrder = maxOrder + 1;

            ctx.PartDescriptionLinks.Add(new PartDescriptionLink
            {
                PartId = targetPartId,
                BlockId = blockId,
                SortOrder = newOrder
            });
            createdLinks.Add((targetPartId, newOrder));
            ChangeLogService.Log(ctx, "PartDescriptionLink", $"{targetPartId}:{blockId}", "Linked", "false", "true");
        }
        await ctx.SaveChangesAsync();

        StatusMessage = additionalPartIds.Count > 0
            ? $"새 블록 '{block.ItemLabel}'을(를) 추가하고, 부품 {targetPartIds.Count}개에 연결했습니다."
            : $"새 블록 '{block.ItemLabel}'을(를) 추가했습니다.";

        PushUndo($"새 블록 '{block.ItemLabel}' 추가", async () =>
        {
            using var uctx = CreateContext();
            foreach (var (linkedPartId, sortOrder) in createdLinks)
            {
                var link = await uctx.PartDescriptionLinks.FirstOrDefaultAsync(
                    l => l.PartId == linkedPartId && l.BlockId == blockId && l.SortOrder == sortOrder);
                if (link != null) uctx.PartDescriptionLinks.Remove(link);
            }
            await uctx.SaveChangesAsync();
            if (SelectedPartRow?.PartId == partId) await LoadDescriptionBlocksAsync(SelectedPartRow);
        });
        if (SelectedPartRow?.PartId == partId) await LoadDescriptionBlocksAsync(SelectedPartRow);
    }

    /// <summary>검색해서 고른 기존 블록을 현재 부품 뒤에 연결 (블록 자체는 새로 만들지 않고 공유)</summary>
    private async Task LinkExistingBlocksAsync(int partId, List<int> blockIds)
    {
        using var ctx = CreateContext();
        var already = await ctx.PartDescriptionLinks
            .Where(l => l.PartId == partId).Select(l => l.BlockId).ToListAsync();
        var distinct = blockIds.Distinct().ToList();
        var toLink = distinct.Where(id => !already.Contains(id)).ToList();
        if (toLink.Count == 0)
        {
            StatusMessage = "선택한 블록은 모두 이미 이 부품에 연결되어 있습니다.";
            return;
        }

        var maxOrder = await ctx.PartDescriptionLinks
            .Where(l => l.PartId == partId)
            .Select(l => (int?)l.SortOrder)
            .MaxAsync() ?? -1;

        var created = new List<(int BlockId, int SortOrder)>();
        foreach (var blockId in toLink)
        {
            maxOrder++;
            ctx.PartDescriptionLinks.Add(new PartDescriptionLink { PartId = partId, BlockId = blockId, SortOrder = maxOrder });
            created.Add((blockId, maxOrder));
            ChangeLogService.Log(ctx, "PartDescriptionLink", $"{partId}:{blockId}", "Linked", "false", "true");
        }
        await ctx.SaveChangesAsync();

        var skipped = distinct.Count - toLink.Count;
        StatusMessage = skipped > 0
            ? $"기존 블록 {toLink.Count}개를 연결했습니다. (이미 연결된 {skipped}개는 제외)"
            : $"기존 블록 {toLink.Count}개를 연결했습니다.";

        PushUndo("기존 블록 연결", async () =>
        {
            using var uctx = CreateContext();
            foreach (var (blockId, sortOrder) in created)
            {
                var link = await uctx.PartDescriptionLinks.FirstOrDefaultAsync(
                    l => l.PartId == partId && l.BlockId == blockId && l.SortOrder == sortOrder);
                if (link != null) uctx.PartDescriptionLinks.Remove(link);
            }
            await uctx.SaveChangesAsync();
            if (SelectedPartRow?.PartId == partId) await LoadDescriptionBlocksAsync(SelectedPartRow);
        });
        if (SelectedPartRow?.PartId == partId) await LoadDescriptionBlocksAsync(SelectedPartRow);
    }

    [RelayCommand]
    private async Task RemoveBlockLinkAsync(DescriptionBlockRowViewModel? blockRow)
    {
        if (blockRow == null || SelectedPartRow == null) return;
        var partId = SelectedPartRow.PartId;
        var blockId = blockRow.Block.Id;
        var sortOrder = blockRow.SortOrder;
        var itemLabel = blockRow.ItemLabel;

        using var ctx = CreateContext();
        var link = await ctx.PartDescriptionLinks.FirstOrDefaultAsync(
            l => l.PartId == partId && l.BlockId == blockId && l.SortOrder == sortOrder);
        if (link == null) return;

        ctx.PartDescriptionLinks.Remove(link);
        ChangeLogService.Log(ctx, "PartDescriptionLink", $"{partId}:{blockId}", "Linked", "true", "false");
        await ctx.SaveChangesAsync();

        StatusMessage = $"'{itemLabel}' 블록 연결을 해제했습니다. (블록 자체는 삭제되지 않음)";
        PushUndo($"'{itemLabel}' 블록 연결 해제", async () =>
        {
            using var uctx = CreateContext();
            var stillExists = await uctx.PartDescriptionLinks.AnyAsync(
                l => l.PartId == partId && l.BlockId == blockId && l.SortOrder == sortOrder);
            if (!stillExists)
            {
                uctx.PartDescriptionLinks.Add(new PartDescriptionLink
                {
                    PartId = partId,
                    BlockId = blockId,
                    SortOrder = sortOrder
                });
                await uctx.SaveChangesAsync();
            }
            if (SelectedPartRow?.PartId == partId) await LoadDescriptionBlocksAsync(SelectedPartRow);
        });
        await LoadDescriptionBlocksAsync(SelectedPartRow);
    }

    [RelayCommand]
    private async Task MoveBlockUpAsync(DescriptionBlockRowViewModel? blockRow) => await MoveBlockAsync(blockRow, -1);

    [RelayCommand]
    private async Task MoveBlockDownAsync(DescriptionBlockRowViewModel? blockRow) => await MoveBlockAsync(blockRow, +1);

    private async Task MoveBlockAsync(DescriptionBlockRowViewModel? blockRow, int direction)
    {
        if (blockRow == null || SelectedPartRow == null) return;
        var partId = SelectedPartRow.PartId;
        var blockId = blockRow.Block.Id;

        try
        {
            var moved = await SwapBlockOrderByIdAsync(partId, blockId, direction);
            if (!moved)
            {
                StatusMessage = direction < 0 ? "이미 맨 위 블록입니다." : "이미 맨 아래 블록입니다.";
                return;
            }

            PushUndo("블록 순서 변경", async () =>
            {
                await SwapBlockOrderByIdAsync(partId, blockId, -direction);
                if (SelectedPartRow?.PartId == partId) await LoadDescriptionBlocksAsync(SelectedPartRow);
            });
            await LoadDescriptionBlocksAsync(SelectedPartRow);
        }
        catch (Exception ex)
        {
            StatusMessage = $"순서 변경 중 오류: {ex.Message}";
            MessageBox.Show(StatusMessage, "오류", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // PartDescriptionLink의 키(PartId, SortOrder)는 수정 불가이므로 삭제 후 맞바꿔 재추가
    private async Task<bool> SwapBlockOrderByIdAsync(int partId, int blockId, int direction)
    {
        using var ctx = CreateContext();
        var links = await ctx.PartDescriptionLinks
            .Where(l => l.PartId == partId)
            .OrderBy(l => l.SortOrder)
            .ToListAsync();

        var idx = links.FindIndex(l => l.BlockId == blockId);
        var targetIdx = idx + direction;
        if (idx < 0 || targetIdx < 0 || targetIdx >= links.Count) return false;

        var linkA = links[idx];
        var linkB = links[targetIdx];
        var blockIdA = linkA.BlockId;
        var orderA = linkA.SortOrder;
        var blockIdB = linkB.BlockId;
        var orderB = linkB.SortOrder;

        ctx.PartDescriptionLinks.Remove(linkA);
        ctx.PartDescriptionLinks.Remove(linkB);
        await ctx.SaveChangesAsync();

        ctx.PartDescriptionLinks.Add(new PartDescriptionLink { PartId = partId, BlockId = blockIdA, SortOrder = orderB });
        ctx.PartDescriptionLinks.Add(new PartDescriptionLink { PartId = partId, BlockId = blockIdB, SortOrder = orderA });
        await ctx.SaveChangesAsync();

        return true;
    }

    // =========================================================================
    // '장비(Equipment)' 편집 창 (신규/삭제/수정: 장비, 부품)
    // =========================================================================

    public ObservableCollection<Part> EditorParts { get; } = new();

    [ObservableProperty]
    private string _editorPartsFilterText = "";

    private bool _isEditorOpen;
    private EquipmentEditWindow? _equipmentEditorWindow;
    private EquipmentGroupEditWindow? _groupEditorWindow;

    partial void OnEditorPartsFilterTextChanged(string value) => _ = LoadEditorPartsAsync();

    [RelayCommand]
    private async Task OpenEquipmentEditorAsync()
    {
        if (SelectedGroup == null || !IsEquipmentGroup)
        {
            StatusMessage = "장비형 파트 그룹을 먼저 선택하세요.";
            return;
        }
        if (_equipmentEditorWindow != null) { _equipmentEditorWindow.Activate(); return; }
        EditorPartsFilterText = "";
        _isEditorOpen = true;
        await LoadEditorPartsAsync();

        var win = new EquipmentEditWindow(this) { Owner = Application.Current.MainWindow };
        _equipmentEditorWindow = win;
        await PopupHelper.ShowAsync(win);

        _equipmentEditorWindow = null;
        _isEditorOpen = false;
        EditorParts.Clear();
    }

    private async Task LoadEditorPartsAsync()
    {
        if (!_isEditorOpen || SelectedGroup == null) return;
        var gid = SelectedGroup.Id;
        var q = string.IsNullOrWhiteSpace(EditorPartsFilterText) ? null : EditorPartsFilterText.Trim();

        using var ctx = CreateContext();
        IQueryable<Part> query = ctx.Parts.Where(p => p.GroupId == gid);
        if (q != null)
        {
            var pattern = $"%{q}%";
            query = query.Where(p => EF.Functions.Like(p.PartName, pattern) ||
                (p.PartNo != null && EF.Functions.Like(p.PartNo, pattern)) ||
                (p.Category != null && EF.Functions.Like(p.Category, pattern)));
        }
        var results = await query.OrderBy(p => p.Category).ThenBy(p => p.PartName).ToListAsync();
        EditorParts.Clear();
        foreach (var p in results)
        {
            p.GroupDisplay = GroupDisplayOf(p);
            EditorParts.Add(p);
        }
    }

    [RelayCommand]
    private async Task AddEquipmentAsync()
    {
        if (SelectedGroup == null || !IsEquipmentGroup)
        {
            StatusMessage = "장비형 파트 그룹을 먼저 선택하세요.";
            return;
        }
        var groupId = SelectedGroup.Id;

        var dialog = new AddEquipmentDialog { Owner = ActiveWindow() };
        if (await PopupHelper.ShowAsync(dialog) != true) return;

        using var ctx = CreateContext();
        var dup = await ctx.Equipments.AnyAsync(e => e.Name == dialog.EquipmentName);
        if (dup)
        {
            StatusMessage = $"이미 '{dialog.EquipmentName}' 장비가 존재합니다.";
            return;
        }

        var maxOrder = await ctx.Equipments.Select(e => (int?)e.SortOrder).MaxAsync() ?? -1;
        var equipment = new Equipment { Name = dialog.EquipmentName, SortOrder = maxOrder + 1, GroupId = groupId };
        ctx.Equipments.Add(equipment);
        await ctx.SaveChangesAsync();
        var equipmentId = equipment.Id;

        StatusMessage = $"장비 '{dialog.EquipmentName}'을(를) 추가했습니다.";
        PushUndo($"장비 '{dialog.EquipmentName}' 추가", async () =>
        {
            using var uctx = CreateContext();
            var e = await uctx.Equipments.FirstOrDefaultAsync(x => x.Id == equipmentId);
            if (e != null)
            {
                uctx.Equipments.Remove(e);
                await uctx.SaveChangesAsync();
            }
            if (SelectedGroup?.Id == groupId) await ReloadEquipmentsAsync();
        });
        if (SelectedGroup?.Id == groupId) await ReloadEquipmentsAsync(SelectedEquipment?.Id);
    }

    [RelayCommand]
    private async Task DeleteEquipmentAsync(Equipment? eq)
    {
        if (eq == null) { StatusMessage = "삭제할 장비를 먼저 선택하세요."; return; }
        var eqId = eq.Id;

        using var ctx = CreateContext();
        if (await ctx.Quotes.AnyAsync(q => q.EquipmentId == eqId))
        {
            MessageBox.Show($"'{eq.Name}' 장비를 기준으로 한 견적이 있어 삭제할 수 없습니다.", "삭제 불가",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var links = await ctx.PartEquipmentLinks.Where(l => l.EquipmentId == eqId).ToListAsync();
        var confirm = MessageBox.Show(
            $"장비 '{eq.Name}'을(를) 삭제할까요?\n이 장비에 포함된 부품 연결 {links.Count}건도 함께 삭제됩니다. (부품 자체는 삭제되지 않음)\n(바로 Ctrl+Z로 되돌릴 수 있습니다)",
            "삭제 확인", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes) return;

        var entity = await ctx.Equipments.FirstOrDefaultAsync(e => e.Id == eqId);
        if (entity == null) return;

        var eqName = entity.Name;
        var eqSort = entity.SortOrder;
        var eqGroup = entity.GroupId;
        var snap = links.Select(l => (l.PartId, l.CategoryLabel, l.SelectionCode, l.SortOrder)).ToList();

        ctx.PartEquipmentLinks.RemoveRange(links);
        ctx.Equipments.Remove(entity);
        ChangeLogService.Log(ctx, "Equipment", eqId.ToString(), "Deleted", eqName, null);
        await ctx.SaveChangesAsync();

        StatusMessage = $"장비 '{eqName}'을(를) 삭제했습니다.";
        PushUndo($"장비 '{eqName}' 삭제", async () =>
        {
            using var uctx = CreateContext();
            uctx.Equipments.Add(new Equipment { Id = eqId, Name = eqName, SortOrder = eqSort, GroupId = eqGroup });
            await uctx.SaveChangesAsync();
            foreach (var s in snap)
                uctx.PartEquipmentLinks.Add(new PartEquipmentLink
                {
                    PartId = s.PartId, EquipmentId = eqId,
                    CategoryLabel = s.CategoryLabel, SelectionCode = s.SelectionCode, SortOrder = s.SortOrder
                });
            await uctx.SaveChangesAsync();
            if (SelectedGroup?.Id == eqGroup) await ReloadEquipmentsAsync();
        });
        await ReloadEquipmentsAsync(SelectedEquipment?.Id == eqId ? null : SelectedEquipment?.Id);
    }

    private async Task<(List<string> Sys, List<string> Cant)> LoadCategoryPoolsAsync()
    {
        using var ctx = CreateContext();
        var linkCats = await ctx.PartEquipmentLinks
            .Select(l => l.CategoryLabel)
            .Where(c => c != null)
            .Distinct()
            .Select(c => c!)
            .ToListAsync();
        var sysPartCats = await ctx.Parts
            .Where(p => p.PartKind == "System" && p.Category != null)
            .Select(p => p.Category!)
            .Distinct()
            .ToListAsync();
        var cantCats = await ctx.Parts
            .Where(p => p.PartKind == "Cantilever" && p.Category != null)
            .Select(p => p.Category!)
            .Distinct()
            .ToListAsync();
        return (linkCats.Union(sysPartCats).ToList(), cantCats);
    }

    /// <summary>부품 추가/편집 창에서 쌓아 둔 블록을 저장: 신규 블록은 만들어서 연결(추천에서 고른 다른 부품에도 연결),
    /// 검색해서 고른 기존 블록은 이 부품에 연결</summary>
    private static async Task AddBlocksAsync(PriceListContext ctx, int partId, IEnumerable<BlockEditRow> blocks,
        string partName, bool isCantilever)
    {
        var maxOrder = await ctx.PartDescriptionLinks
            .Where(l => l.PartId == partId)
            .Select(l => (int?)l.SortOrder)
            .MaxAsync() ?? -1;

        foreach (var b in blocks)
        {
            if (b.IsPendingLink)
            {
                var already = await ctx.PartDescriptionLinks.AnyAsync(l => l.PartId == partId && l.BlockId == b.BlockId);
                if (already) continue;
                maxOrder++;
                ctx.PartDescriptionLinks.Add(new PartDescriptionLink { PartId = partId, BlockId = b.BlockId, SortOrder = maxOrder });
                ChangeLogService.Log(ctx, "PartDescriptionLink", $"{partId}:{b.BlockId}", "Linked", "false", "true");
                await ctx.SaveChangesAsync();
                continue;
            }

            if (!b.IsNew) continue;
            if (string.IsNullOrWhiteSpace(b.ItemLabel) && string.IsNullOrWhiteSpace(b.RawText)) continue;

            var block = new DescriptionBlock
            {
                SourceSheet = string.IsNullOrEmpty(b.SourceSheet) ? (isCantilever ? "Cantilever" : "Sys") : b.SourceSheet,
                ItemLabel = string.IsNullOrWhiteSpace(b.ItemLabel) ? partName : b.ItemLabel.Trim(),
                RawText = b.RawText,
                OrigRow = 0
            };
            ctx.DescriptionBlocks.Add(block);
            await ctx.SaveChangesAsync();
            ChangeLogService.Log(ctx, "DescriptionBlock", block.Id.ToString(), "Created", null, block.ItemLabel);

            maxOrder++;
            ctx.PartDescriptionLinks.Add(new PartDescriptionLink { PartId = partId, BlockId = block.Id, SortOrder = maxOrder });
            ChangeLogService.Log(ctx, "PartDescriptionLink", $"{partId}:{block.Id}", "Linked", "false", "true");
            await ctx.SaveChangesAsync();

            // 추천창에서 함께 쓰기로 고른 다른 부품
            foreach (var extraId in b.AdditionalPartIds.Distinct().Where(id => id != partId))
            {
                var exMax = await ctx.PartDescriptionLinks
                    .Where(l => l.PartId == extraId)
                    .Select(l => (int?)l.SortOrder)
                    .MaxAsync() ?? -1;
                ctx.PartDescriptionLinks.Add(new PartDescriptionLink { PartId = extraId, BlockId = block.Id, SortOrder = exMax + 1 });
                ChangeLogService.Log(ctx, "PartDescriptionLink", $"{extraId}:{block.Id}", "Linked", "false", "true");
                await ctx.SaveChangesAsync();
            }
        }
        await ctx.SaveChangesAsync();
    }

    [RelayCommand]
    private async Task AddPartAsync()
    {
        if (SelectedGroup == null || !IsEquipmentGroup)
        {
            StatusMessage = "장비형 파트 그룹을 먼저 선택하세요.";
            return;
        }
        var groupId = SelectedGroup.Id;
        var scopeIds = Equipments.Select(e => e.Id).ToHashSet(); // 창을 열기 전에 확정

        var (systemCategories, cantileverCategories) = await LoadCategoryPoolsAsync();

        var dialog = new AddPartDialog(systemCategories, cantileverCategories, Equipments, null,
            PromptBlockAddAsync, FindPartInitByNoAsync) { Owner = ActiveWindow() };
        if (await PopupHelper.ShowAsync(dialog) != true) return;

        // 이미 있는 품번을 입력해 기존 부품을 불러온 경우: 새로 만들지 않고 기존 부품에 수정 + 체크한 장비 포함 처리
        if (dialog.ExistingPartId is int existingId)
        {
            await SavePartFromDialogAsync(existingId, dialog, dialog.PartKind, scopeIds);
            return;
        }

        using var ctx = CreateContext();

        if (!string.IsNullOrEmpty(dialog.PartNo))
        {
            var dup = await ctx.Parts.AnyAsync(p => p.PartKind == dialog.PartKind && p.PartNo == dialog.PartNo);
            if (dup)
            {
                StatusMessage = $"이미 같은 구분({dialog.PartKind})에 품번 '{dialog.PartNo}'이(가) 존재합니다.";
                return;
            }
        }

        var snapshot = TakeSnapshot(); // 실행취소용: 작업 전 상태

        var targetGroupId = dialog.PartKind == "System" ? groupId : FirstGroupIdOfType(GroupTypes.Cantilever);

        var part = new Part
        {
            PartKind = dialog.PartKind,
            PartNo = dialog.PartNo,
            PartName = dialog.PartName,
            Category = dialog.Category,
            OrigSheet = null,
            OrigPnRow = null,
            GroupId = targetGroupId,
            TitleColorKind = dialog.TitleColorKind
        };
        ctx.Parts.Add(part);
        await ctx.SaveChangesAsync();
        var partId = part.Id;
        var partKind = dialog.PartKind;
        ChangeLogService.Log(ctx, "Part", partId.ToString(), "Created", null, part.PartName);

        if (partKind == "Cantilever")
        {
            ctx.CantileverPartExts.Add(new CantileverPartExt
            {
                PartId = partId,
                Type = dialog.Type,
                Glue = dialog.Glue,
                ProbeQty = dialog.ProbeQty
            });
            await ctx.SaveChangesAsync();
        }
        else if (dialog.SelectedEquipmentIds.Count > 0)
        {
            foreach (var equipmentId in dialog.SelectedEquipmentIds)
            {
                var maxSort = await ctx.PartEquipmentLinks
                    .Where(l => l.EquipmentId == equipmentId)
                    .Select(l => l.SortOrder)
                    .MaxAsync() ?? -1;

                ctx.PartEquipmentLinks.Add(new PartEquipmentLink
                {
                    PartId = partId,
                    EquipmentId = equipmentId,
                    CategoryLabel = dialog.Category,
                    SelectionCode = dialog.SelectedEquipmentCodes.GetValueOrDefault(equipmentId, SelectionCodes.Optional),
                    SortOrder = maxSort + 1
                });
                ChangeLogService.Log(ctx, "PartEquipmentLink", $"{partId}:{equipmentId}", "Included", "false", "true");
            }
            await ctx.SaveChangesAsync();
        }

        // 상세 설명(문구 블록)
        await AddBlocksAsync(ctx, partId, dialog.Blocks, part.PartName, partKind == "Cantilever");

        StatusMessage = dialog.SelectedEquipmentIds.Count > 0
            ? $"부품 '{part.PartName}'을(를) 추가하고 장비 {dialog.SelectedEquipmentIds.Count}곳에 포함시켰습니다."
            : $"부품 '{part.PartName}'을(를) 추가했습니다.";

        PushUndo($"부품 '{part.PartName}' 추가", async () => await RestoreSnapshotAsync(snapshot));

        await RefreshAfterPartChangeAsync();
    }

    /// <summary>부품 하나를 편집 창 초기값(PartEditInit)으로 읽는다</summary>
    private async Task<PartEditInit?> LoadPartInitAsync(int partId)
    {
        using var ctx0 = CreateContext();
        var p = await ctx0.Parts.Include(x => x.CantileverExt).FirstOrDefaultAsync(x => x.Id == partId);
        if (p == null) return null;

        var includedIds = await ctx0.PartEquipmentLinks
            .Where(l => l.PartId == partId).Select(l => l.EquipmentId).ToListAsync();
        var codeMap = await ctx0.PartEquipmentLinks
            .Where(l => l.PartId == partId).ToDictionaryAsync(l => l.EquipmentId, l => l.SelectionCode);
        var links = await ctx0.PartDescriptionLinks.Include(l => l.Block)
            .Where(l => l.PartId == partId).OrderBy(l => l.SortOrder).ToListAsync();

        var blockRows = new List<BlockEditRow>();
        foreach (var l in links)
        {
            var shared = await ctx0.PartDescriptionLinks
                .Where(x => x.BlockId == l.BlockId && x.PartId != partId)
                .Select(x => x.PartId).Distinct().CountAsync();
            blockRows.Add(new BlockEditRow
            {
                BlockId = l.BlockId,
                SortOrder = l.SortOrder,
                ItemLabel = l.Block!.ItemLabel,
                RawText = l.Block.RawText ?? "",
                OriginalLabel = l.Block.ItemLabel,
                OriginalText = l.Block.RawText ?? "",
                SharedCount = shared
            });
        }

        return new PartEditInit
        {
            PartId = partId,
            PartKind = p.PartKind,
            PartNo = p.PartNo,
            PartName = p.PartName,
            Category = p.Category,
            Type = p.CantileverExt?.Type,
            Glue = p.CantileverExt?.Glue,
            ProbeQty = p.CantileverExt?.ProbeQty,
            TitleColorKind = p.TitleColorKind,
            SelectionCodes = codeMap,
            IncludedEquipmentIds = includedIds,
            Blocks = blockRows
        };
    }

    /// <summary>품번(+구분)으로 기존 부품을 찾아 편집 창 초기값으로 돌려준다 (없으면 null)</summary>
    private async Task<PartEditInit?> FindPartInitByNoAsync(string partKind, string partNo)
    {
        int? id;
        using (var ctx = CreateContext())
        {
            id = await ctx.Parts
                .Where(p => p.PartKind == partKind && p.PartNo == partNo)
                .Select(p => (int?)p.Id)
                .FirstOrDefaultAsync();
        }
        return id == null ? null : await LoadPartInitAsync(id.Value);
    }

    /// <summary>부품 편집 창: 장비/부품 편집 창 목록, 상세 화면의 부품명 더블클릭 등 어디서든 같은 창으로 수정</summary>
    [RelayCommand]
    private async Task EditPartAsync(Part? part)
    {
        if (part == null) return;
        var partId = part.Id;

        var init = await LoadPartInitAsync(partId);
        if (init == null) return;

        // 이 부품이 속한 파트 그룹의 장비들 (모든 품목 보기에서 열어도 그 부품의 그룹 기준)
        List<Equipment> scopeEquipments;
        using (var c = CreateContext())
        {
            var gid = await c.Parts.Where(p => p.Id == partId).Select(p => p.GroupId).FirstOrDefaultAsync();
            scopeEquipments = gid == null
                ? new List<Equipment>()
                : await c.Equipments.Where(e => e.GroupId == gid).OrderBy(e => e.SortOrder).ToListAsync();
        }
        var scopeIds = scopeEquipments.Select(e => e.Id).ToHashSet();

        var (systemCategories, cantileverCategories) = await LoadCategoryPoolsAsync();
        var dialog = new AddPartDialog(systemCategories, cantileverCategories, scopeEquipments, init,
            PromptBlockAddAsync, FindPartInitByNoAsync) { Owner = ActiveWindow() };
        if (await PopupHelper.ShowAsync(dialog) != true) return;

        await SavePartFromDialogAsync(partId, dialog, init.PartKind, scopeIds);
    }

    /// <summary>부품 추가/편집 창 결과를 기존 부품(partId)에 저장: 정보, 포함 장비(scopeIds 범위), 설명 블록</summary>
    private async Task SavePartFromDialogAsync(int partId, AddPartDialog dialog, string partKind, HashSet<int> scopeIds)
    {
        using var ctx = CreateContext();

        var newName = dialog.PartName;
        var newNo = dialog.PartNo;
        var newCat = dialog.Category;

        if (!string.IsNullOrEmpty(newNo))
        {
            var dup = await ctx.Parts.AnyAsync(x => x.Id != partId && x.PartKind == partKind && x.PartNo == newNo);
            if (dup)
            {
                StatusMessage = $"이미 같은 구분({partKind})에 품번 '{newNo}'이(가) 존재합니다.";
                return;
            }
        }

        var snapshot = TakeSnapshot();

        var entity = await ctx.Parts.Include(x => x.CantileverExt).FirstOrDefaultAsync(x => x.Id == partId);
        if (entity == null) return;

        var key = partId.ToString();
        ChangeLogService.Log(ctx, "Part", key, "PartNo", entity.PartNo, newNo);
        ChangeLogService.Log(ctx, "Part", key, "PartName", entity.PartName, newName);
        ChangeLogService.Log(ctx, "Part", key, "Category", entity.Category, newCat);
        ChangeLogService.Log(ctx, "Part", key, "TitleColorKind", entity.TitleColorKind.ToString(), dialog.TitleColorKind.ToString());
        entity.TitleColorKind = dialog.TitleColorKind;
        entity.PartNo = newNo;
        entity.PartName = newName;
        entity.Category = newCat;

        if (entity.PartKind == "Cantilever")
        {
            var ext = entity.CantileverExt;
            if (ext == null)
            {
                ext = new CantileverPartExt { PartId = partId };
                ctx.CantileverPartExts.Add(ext);
            }
            ChangeLogService.Log(ctx, "Part", key, "Mount", ext.Type, dialog.Type);
            ChangeLogService.Log(ctx, "Part", key, "Glue", ext.Glue, dialog.Glue);
            ChangeLogService.Log(ctx, "Part", key, "ProbeQty", ext.ProbeQty?.ToString(), dialog.ProbeQty?.ToString());
            ext.Type = dialog.Type;
            ext.Glue = dialog.Glue;
            ext.ProbeQty = dialog.ProbeQty;
        }
        else
        {
            // 창에 보인 장비(scopeIds)에 대해서만 포함 여부를 맞춤: 체크한 장비는 반드시 포함
            var selected = dialog.SelectedEquipmentIds.ToHashSet();
            var currentLinks = await ctx.PartEquipmentLinks.Where(l => l.PartId == partId).ToListAsync();

            foreach (var l in currentLinks.Where(l => scopeIds.Contains(l.EquipmentId) && !selected.Contains(l.EquipmentId)).ToList())
            {
                ctx.PartEquipmentLinks.Remove(l);
                ChangeLogService.Log(ctx, "PartEquipmentLink", $"{partId}:{l.EquipmentId}", "Included", "true", "false");
            }
            // 이미 포함된 장비: 구성 구분이 바뀌었으면 반영
            foreach (var keep in currentLinks.Where(x => scopeIds.Contains(x.EquipmentId) && selected.Contains(x.EquipmentId)).ToList())
            {
                var newCode = dialog.SelectedEquipmentCodes.GetValueOrDefault(keep.EquipmentId, keep.SelectionCode ?? SelectionCodes.Optional);
                ChangeLogService.Log(ctx, "PartEquipmentLink", $"{partId}:{keep.EquipmentId}", "SelectionCode", keep.SelectionCode, newCode);
                keep.SelectionCode = newCode;
            }
            foreach (var eid in selected.Where(id => !currentLinks.Any(l => l.EquipmentId == id)).ToList())
            {
                var maxSort = await ctx.PartEquipmentLinks
                    .Where(l => l.EquipmentId == eid)
                    .Select(l => l.SortOrder)
                    .MaxAsync() ?? -1;
                ctx.PartEquipmentLinks.Add(new PartEquipmentLink
                {
                    PartId = partId,
                    EquipmentId = eid,
                    CategoryLabel = newCat,
                    SelectionCode = dialog.SelectedEquipmentCodes.GetValueOrDefault(eid, SelectionCodes.Optional),
                    SortOrder = maxSort + 1
                });
                ChangeLogService.Log(ctx, "PartEquipmentLink", $"{partId}:{eid}", "Included", "false", "true");
            }
        }

        // 설명 블록: 삭제(연결 해제) / 기존 블록 수정 / 신규·기존 블록 추가 연결
        foreach (var blockId in dialog.RemovedBlockIds)
        {
            var lks = await ctx.PartDescriptionLinks.Where(l => l.PartId == partId && l.BlockId == blockId).ToListAsync();
            foreach (var lk in lks)
            {
                ctx.PartDescriptionLinks.Remove(lk);
                ChangeLogService.Log(ctx, "PartDescriptionLink", $"{partId}:{blockId}", "Linked", "true", "false");
            }
        }
        foreach (var row in dialog.Blocks.Where(b => b.Changed))
        {
            var blk = await ctx.DescriptionBlocks.FirstOrDefaultAsync(b => b.Id == row.BlockId);
            if (blk == null) continue;
            ChangeLogService.Log(ctx, "DescriptionBlock", blk.Id.ToString(), "RawText", blk.RawText, row.RawText);
            blk.RawText = row.RawText;
            if (!string.IsNullOrWhiteSpace(row.ItemLabel))
            {
                ChangeLogService.Log(ctx, "DescriptionBlock", blk.Id.ToString(), "ItemLabel", blk.ItemLabel, row.ItemLabel.Trim());
                blk.ItemLabel = row.ItemLabel.Trim();
            }
        }
        await ctx.SaveChangesAsync();

        await AddBlocksAsync(ctx, partId, dialog.Blocks.Where(b => b.IsNew || b.IsPendingLink), newName, entity.PartKind == "Cantilever");

        ApplyPartInfoToMemory(partId, newCat, newNo, newName, entity.PartKind == "Cantilever",
            dialog.Type, dialog.Glue, dialog.ProbeQty);
        PropagateTitleKind(partId, dialog.TitleColorKind);
        RaiseKindProps();
        StatusMessage = $"부품 '{newName}' 정보를 저장했습니다.";
        PushUndo($"부품 '{newName}' 편집", async () => await RestoreSnapshotAsync(snapshot));

        await RefreshAfterPartChangeAsync(partId);

        // 모든 품목 보기에서 수정했다면 목록이 새로 만들어졌으므로 같은 부품을 다시 선택 → 상세 화면 갱신
        if (IsAllItemsView)
        {
            var again = AllParts.FirstOrDefault(p => p.Id == partId);
            if (again != null) SelectedAllPartsRow = again;
        }
    }

    // =========================================================================
    // 변경이력 / 복원
    // =========================================================================

    [RelayCommand]
    private async Task ShowBlockHistoryAsync(DescriptionBlockRowViewModel? blockRow)
    {
        if (blockRow == null) return;
        var blockId = blockRow.Block.Id;
        var targetPartId = SelectedPartRow?.PartId;

        using var ctx = CreateContext();
        var entries = await ctx.ChangeLogEntries
            .Where(c => c.EntityType == "DescriptionBlock" && c.EntityKey == blockId.ToString())
            .OrderByDescending(c => c.ChangedAt)
            .ToListAsync();

        var rows = entries.Select(e => new HistoryRowViewModel(e)).ToList();
        var dialog = new HistoryDialog($"'{blockRow.ItemLabel}' 블록 변경이력", rows, DeleteChangeLogEntry) { Owner = ActiveWindow() };
        if (await PopupHelper.ShowAsync(dialog) == true && dialog.RestoreRequested != null)
        {
            using var ctx2 = CreateContext();
            var block = await ctx2.DescriptionBlocks.FirstOrDefaultAsync(b => b.Id == blockId);
            if (block != null)
            {
                var restoreEntry = dialog.RestoreRequested.Entry;
                var beforeRestore = block.RawText;
                ChangeLogService.Log(ctx2, "DescriptionBlock", block.Id.ToString(),
                    "RawText", beforeRestore, restoreEntry.OldValue);
                block.RawText = restoreEntry.OldValue;
                await ctx2.SaveChangesAsync();
                StatusMessage = "이전 값으로 복원했습니다.";

                PushUndo($"'{blockRow.ItemLabel}' 블록 복원", async () =>
                {
                    using var uctx = CreateContext();
                    var b = await uctx.DescriptionBlocks.FirstOrDefaultAsync(x => x.Id == blockId);
                    if (b != null)
                    {
                        b.RawText = beforeRestore;
                        await uctx.SaveChangesAsync();
                    }
                    if (SelectedPartRow?.PartId == targetPartId) await LoadDescriptionBlocksAsync(SelectedPartRow);
                });
                await LoadDescriptionBlocksAsync(SelectedPartRow);
            }
        }
    }

    /// <summary>원본 DB를 작업용 임시 사본으로 복사해서 열고, 저장 시 원본에 기록</summary>
    public static MainViewModel CreateDefault()
    {
        var original = Path.Combine(AppContext.BaseDirectory, "pricelist.db");
        var tempDir = Path.Combine(Path.GetTempPath(), "PriceListTool_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        var work = Path.Combine(tempDir, "work.db");
        if (File.Exists(original)) File.Copy(original, work, true);

        DbMigrator.EnsureSchema(work); // 신규 테이블/컬럼/기본 그룹 자동 추가 (작업 사본에만 적용)
        return new MainViewModel(work, original, tempDir);
    }
}
