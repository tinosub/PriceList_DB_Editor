using CommunityToolkit.Mvvm.ComponentModel;
using PriceListTool.Models;

namespace PriceListTool.ViewModels;

/// <summary>선택된 장비 화면에서 부품 한 줄을 표시/편집하기 위한 래퍼.
/// PartEquipmentLink가 있으면 "포함됨" 상태, 없으면 "미포함" 상태로 취급한다.</summary>
public partial class PartRowViewModel : ObservableObject
{
    public Part Part { get; }
    public PartEquipmentLink? Link { get; set; } // null이면 아직 이 장비에 포함 안 된 부품

    public int PartId => Part.Id;
    public string PartNo => string.IsNullOrWhiteSpace(Part.PartNo) ? "(품번없음)" : Part.PartNo;
    public string PartName => Part.PartName;
    public bool IsCantilever => Part.PartKind == "Cantilever";

    [ObservableProperty]
    private bool _isIncluded;

    [ObservableProperty]
    private string? _categoryLabel;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectionLabel))]
    [NotifyPropertyChangedFor(nameof(SelectionTooltip))]
    [NotifyPropertyChangedFor(nameof(SelectionQty))]
    private string? _selectionCode;

    /// <summary>그리드 '구성 구분' 열에 보이는 정제된 표현 (DB 값: 숫자 / 0 / v)</summary>
    public string SelectionLabel => SelectionCodes.Label(SelectionCode);
    public string SelectionTooltip => SelectionCodes.Tooltip(SelectionCode);
    public string SelectionQty => SelectionCodes.QtyText(SelectionCode);

    public PartRowViewModel(Part part, PartEquipmentLink? link)
    {
        Part = part;
        Link = link;
        _isIncluded = link != null;
        _categoryLabel = link?.CategoryLabel ?? part.Category;
        _selectionCode = link?.SelectionCode;
    }
}
