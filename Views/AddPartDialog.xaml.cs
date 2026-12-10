using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using PriceListTool.Models;

namespace PriceListTool.Views;

/// <summary>부품 추가 / 편집 공용 창 (편집 모드: PartEditInit을 넘겨서 연다)</summary>
public partial class AddPartDialog : Window
{
    private readonly List<string> _systemCategories;
    private readonly List<string> _cantileverCategories;
    private readonly List<EquipmentCheckItem> _equipmentItems;
    private readonly ObservableCollection<BlockEditRow> _blocks = new();
    private readonly List<int> _removedBlockIds = new();
    private readonly Func<int?, Task<BlockAddRequest?>>? _addBlock;
    private readonly Func<string, string, Task<PartEditInit?>>? _findPart;
    private readonly int? _editingPartId;
    private int? _existingPartId;
    private string? _existingPartNo;
    private bool _loading;

    public string PartKind { get; private set; } = "System";
    public string? PartNo { get; private set; }
    public string PartName { get; private set; } = "";
    public string? Category { get; private set; }
    public string? Type { get; private set; }
    public string? Glue { get; private set; }
    public int? ProbeQty { get; private set; }

    /// <summary>0=개발품, 1=부분 구매품, 2=구매품</summary>
    public int TitleColorKind { get; private set; }

    /// <summary>System 부품일 때 포함시킬 장비 Id 목록 (체크한 것만)</summary>
    public List<int> SelectedEquipmentIds { get; private set; } = new();

    /// <summary>장비Id -> 구성 구분 코드 (숫자=기본 포함 수량 / "0"=고객 선택 / "v"=기본 구성)</summary>
    public Dictionary<int, string> SelectedEquipmentCodes { get; private set; } = new();

    /// <summary>입력한 설명 블록 전체 (신규 + 기존)</summary>
    public List<BlockEditRow> Blocks { get; private set; } = new();

    /// <summary>편집 모드에서 삭제(연결 해제)한 기존 블록 Id</summary>
    public List<int> RemovedBlockIds { get; private set; } = new();

    /// <summary>신규 추가 모드에서 입력한 품번이 이미 있어 기존 부품을 불러온 경우 그 부품 Id (이 경우 저장은 '기존 부품 수정'으로 처리)</summary>
    public int? ExistingPartId { get; private set; }

    public AddPartDialog(IEnumerable<string> systemCategories, IEnumerable<string> cantileverCategories,
        IEnumerable<Equipment> equipments, PartEditInit? init = null,
        Func<int?, Task<BlockAddRequest?>>? addBlockHandler = null,
        Func<string, string, Task<PartEditInit?>>? findPartByNo = null)
    {
        InitializeComponent();
        _addBlock = addBlockHandler;
        _findPart = findPartByNo;
        _editingPartId = init?.PartId;
        _systemCategories = systemCategories.Where(c => !string.IsNullOrWhiteSpace(c)).Distinct().OrderBy(c => c).ToList();
        _cantileverCategories = cantileverCategories.Where(c => !string.IsNullOrWhiteSpace(c)).Distinct().OrderBy(c => c).ToList();
        _equipmentItems = equipments.Select(eq =>
        {
            var item = new EquipmentCheckItem
            {
                EquipmentId = eq.Id,
                Name = eq.Name,
                IsChecked = init?.IncludedEquipmentIds.Contains(eq.Id) ?? false
            };
            if (init != null && init.SelectionCodes.TryGetValue(eq.Id, out var code)) item.ApplyCode(code);
            return item;
        }).ToList();

        EquipmentList.ItemsSource = _equipmentItems;
        BlockList.ItemsSource = _blocks;

        if (init != null)
        {
            Title = "부품 편집";
            OkButton.Content = "저장";

            if (init.PartKind == "Cantilever") CantileverRadio.IsChecked = true;
            else SystemRadio.IsChecked = true;
            SystemRadio.IsEnabled = false;       // 부품 구분은 수정 불가
            CantileverRadio.IsEnabled = false;

            PartNoBox.Text = init.PartNo ?? "";
            PartNameBox.Text = init.PartName;
            TypeBox.Text = init.Type ?? "";
            GlueBox.Text = init.Glue ?? "";
            ProbeQtyBox.Text = init.ProbeQty?.ToString() ?? "";
            foreach (var b in init.Blocks) _blocks.Add(b);

            if (init.TitleColorKind == 1) PartialRadio.IsChecked = true;
            else if (init.TitleColorKind == 2) PurchasedRadio.IsChecked = true;
            else DevRadio.IsChecked = true;
        }

        RefreshCategoryPool();
        if (init != null) CategoryBox.Text = init.Category ?? "";
        OnKindChanged(this, new RoutedEventArgs()); // 장비 목록이 비어 있으면(샘플 등) 장비 영역 숨김
    }

    private void RefreshCategoryPool()
    {
        var isCantilever = CantileverRadio.IsChecked == true;
        CategoryBox.ItemsSource = isCantilever ? _cantileverCategories : _systemCategories;
    }

    private void OnKindChanged(object sender, RoutedEventArgs e)
    {
        if (CantileverExtPanel == null || EquipmentPanel == null) return; // InitializeComponent 진행 중 이벤트 방지
        var isCantilever = CantileverRadio.IsChecked == true;
        CantileverExtPanel.Visibility = isCantilever ? Visibility.Visible : Visibility.Collapsed;
        // 캔틸레버는 장비 무관, 장비가 하나도 없는 그룹(샘플 등)도 숨김
        EquipmentPanel.Visibility = isCantilever || _equipmentItems == null || _equipmentItems.Count == 0
            ? Visibility.Collapsed : Visibility.Visible;
        RefreshCategoryPool();
    }

    // ---------------- 설명 블록 ----------------
    /// <summary>메인 상세의 '+ Description Block 추가'와 같은 창/같은 기능(신규 작성 · 기존 블록 연결 · 비슷한 부품 추천)을 사용</summary>
    private async void OnAddBlock(object sender, RoutedEventArgs e)
    {
        if (_addBlock == null) return;
        var req = await _addBlock(_editingPartId ?? _existingPartId);
        if (req == null) return;

        if (req.IsExisting)
        {
            foreach (var b in req.ExistingBlocks)
            {
                if (_blocks.Any(x => x.BlockId == b.BlockId)) continue; // 이미 연결/추가된 블록
                _blocks.Add(new BlockEditRow
                {
                    BlockId = b.BlockId,
                    ItemLabel = b.ItemLabel,
                    RawText = b.Text,
                    OriginalLabel = b.ItemLabel,
                    OriginalText = b.Text,
                    IsPendingLink = true
                });
            }
        }
        else
        {
            _blocks.Add(new BlockEditRow
            {
                ItemLabel = req.ItemLabel,
                RawText = req.RawText,
                SourceSheet = req.SourceSheet,
                AdditionalPartIds = req.AdditionalPartIds
            });
        }
    }

    private void OnRemoveBlock(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: BlockEditRow row }) return;
        if (!row.IsNew && !row.IsPendingLink) _removedBlockIds.Add(row.BlockId); // 이미 연결된 기존 블록만 연결 해제 대상
        _blocks.Remove(row);
    }

    // ---------------- 품번 중복 확인 ----------------
    private string CurrentKind => CantileverRadio.IsChecked == true ? "Cantilever" : "System";

    private void SetPartNoWarning(bool on)
    {
        PartNoWarn.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (on)
        {
            PartNoBox.Foreground = Brushes.Red;
            PartNoBox.BorderBrush = Brushes.Red;
        }
        else
        {
            PartNoBox.ClearValue(Control.ForegroundProperty);
            PartNoBox.ClearValue(Control.BorderBrushProperty);
        }
    }

    private async void OnPartNoKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        await CheckPartNoAsync();
    }

    private void OnPartNoTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_loading || PartNoWarn == null) return;
        if (_existingPartId != null && PartNoBox.Text.Trim() != _existingPartNo)
        {
            ClearExistingMode(); // 다른 품번으로 바꿨으므로 불러왔던 기존 부품 정보 해제
            return;
        }
        if (_existingPartId == null) SetPartNoWarning(false);
    }

    private async Task CheckPartNoAsync()
    {
        var no = PartNoBox.Text.Trim();
        if (no.Length == 0 || _findPart == null) { SetPartNoWarning(false); return; }

        var found = await _findPart(CurrentKind, no);
        var selfId = _editingPartId ?? _existingPartId;
        if (found == null || found.PartId == _editingPartId)
        {
            if (found == null) SetPartNoWarning(false);
            return;
        }
        SetPartNoWarning(true);
        if (_editingPartId != null) return;          // 편집 모드: 경고만 (다른 부품과 품번 중복)
        if (found.PartId == selfId) return;          // 이미 불러온 상태
        LoadExisting(found);
    }

    /// <summary>이미 있는 품번: 품명/카테고리/구분/상세 블록/포함 장비를 불러와 '기존 부품 수정' 모드로 전환</summary>
    private void LoadExisting(PartEditInit f)
    {
        _loading = true;
        try
        {
            var pending = _blocks.Where(b => b.IsNew || b.IsPendingLink).ToList(); // 먼저 추가해 둔 블록은 유지

            _existingPartId = f.PartId;
            _existingPartNo = f.PartNo;
            if (f.PartKind == "Cantilever") CantileverRadio.IsChecked = true; else SystemRadio.IsChecked = true;
            SystemRadio.IsEnabled = false;
            CantileverRadio.IsEnabled = false;

            PartNoBox.Text = f.PartNo ?? "";
            PartNameBox.Text = f.PartName;
            RefreshCategoryPool();
            CategoryBox.Text = f.Category ?? "";
            TypeBox.Text = f.Type ?? "";
            GlueBox.Text = f.Glue ?? "";
            ProbeQtyBox.Text = f.ProbeQty?.ToString() ?? "";
            if (f.TitleColorKind == 1) PartialRadio.IsChecked = true;
            else if (f.TitleColorKind == 2) PurchasedRadio.IsChecked = true;
            else DevRadio.IsChecked = true;

            foreach (var it in _equipmentItems)
            {
                it.IsChecked = f.IncludedEquipmentIds.Contains(it.EquipmentId);
                if (f.SelectionCodes.TryGetValue(it.EquipmentId, out var code)) it.ApplyCode(code);
                else { it.SelectionKind = 1; it.QtyText = "1"; }
            }

            _blocks.Clear();
            _removedBlockIds.Clear();
            foreach (var b in f.Blocks) _blocks.Add(b);
            foreach (var b in pending)
                if (b.IsNew || !_blocks.Any(x => x.BlockId == b.BlockId)) _blocks.Add(b);

            Title = "기존 부품 (품번 일치) - 수정 / 장비 포함";
            OkButton.Content = "저장";
        }
        finally { _loading = false; }
    }

    private void ClearExistingMode()
    {
        _loading = true;
        try
        {
            _existingPartId = null;
            _existingPartNo = null;
            SystemRadio.IsEnabled = true;
            CantileverRadio.IsEnabled = true;
            Title = "신규 부품 추가";
            OkButton.Content = "추가";
            PartNameBox.Text = "";
            CategoryBox.Text = "";
            TypeBox.Text = "";
            GlueBox.Text = "";
            ProbeQtyBox.Text = "";
            DevRadio.IsChecked = true;
            foreach (var it in _equipmentItems) { it.IsChecked = false; it.SelectionKind = 1; it.QtyText = "1"; }
            foreach (var b in _blocks.Where(b => !(b.IsNew || b.IsPendingLink)).ToList()) _blocks.Remove(b);
            _removedBlockIds.Clear();
            SetPartNoWarning(false);
        }
        finally { _loading = false; }
    }

    private async void OnOk(object sender, RoutedEventArgs e)
    {
        var name = PartNameBox.Text.Trim();
        var kind = CurrentKind;
        var no = string.IsNullOrWhiteSpace(PartNoBox.Text) ? null : PartNoBox.Text.Trim();

        // Enter를 안 치고 바로 추가/저장을 눌러도 중복 품번을 걸러냄
        if (no != null && _findPart != null)
        {
            var found = await _findPart(kind, no);
            var selfId = _editingPartId ?? _existingPartId;
            if (found != null && found.PartId != selfId)
            {
                SetPartNoWarning(true);
                if (_editingPartId == null)
                {
                    LoadExisting(found);
                    MessageBox.Show("이미 있는 품번입니다. 기존 부품 정보를 불러왔습니다.\n내용과 포함할 장비를 확인한 뒤 다시 [저장]을 누르세요.",
                        "이미 있는 품번", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else
                {
                    MessageBox.Show($"이미 다른 부품이 사용 중인 품번 '{no}' 입니다.", "이미 있는 품번",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                return;
            }
        }

        name = PartNameBox.Text.Trim();
        if (string.IsNullOrEmpty(name))
        {
            MessageBox.Show("품명을 입력하세요.", "확인 필요", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        PartKind = kind;
        PartNo = no;
        PartName = name;
        Category = string.IsNullOrWhiteSpace(CategoryBox.Text) ? null : CategoryBox.Text.Trim();

        if (PartKind == "Cantilever")
        {
            Type = string.IsNullOrWhiteSpace(TypeBox.Text) ? null : TypeBox.Text.Trim();
            Glue = string.IsNullOrWhiteSpace(GlueBox.Text) ? null : GlueBox.Text.Trim();
            ProbeQty = int.TryParse(ProbeQtyBox.Text, out var qty) ? qty : null;
        }
        else
        {
            var checkedItems = _equipmentItems.Where(x => x.IsChecked).ToList();
            var bad = checkedItems.FirstOrDefault(x => !x.TryGetCode(out _));
            if (bad != null)
            {
                MessageBox.Show($"'{bad.Name}'의 수량은 1 이상의 정수로 입력하세요.", "확인 필요",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            SelectedEquipmentIds = checkedItems.Select(x => x.EquipmentId).ToList();
            SelectedEquipmentCodes = checkedItems.ToDictionary(x => x.EquipmentId, x =>
            {
                x.TryGetCode(out var c);
                return c;
            });
        }

        TitleColorKind = PartialRadio.IsChecked == true ? 1 : PurchasedRadio.IsChecked == true ? 2 : 0;
        Blocks = _blocks.ToList();
        RemovedBlockIds = _removedBlockIds.ToList();
        ExistingPartId = _existingPartId;
        PopupHelper.Finish(this, true);
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        PopupHelper.Finish(this, false);
    }
}
