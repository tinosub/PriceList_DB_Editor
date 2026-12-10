using CommunityToolkit.Mvvm.ComponentModel;
using PriceListTool.Models;

namespace PriceListTool.ViewModels;

/// <summary>상세 패널에서, 선택한 부품이 포함된 "장비 하나"와 그 장비 맥락에서의 카테고리명 / 구성 구분을 편집하기 위한 행
/// (장비별 보기 / 모든 품목 보기 어디서나 같은 정보가 보인다)</summary>
public partial class PartEquipmentCategoryRowViewModel : ObservableObject
{
    public int PartId { get; }
    public int EquipmentId { get; }
    public string EquipmentName { get; }
    public bool IsCurrentEquipment { get; }

    public string DisplayName => IsCurrentEquipment ? $"{EquipmentName} (현재 장비)" : EquipmentName;

    [ObservableProperty]
    private string? _categoryLabel;

    /// <summary>0=기본 포함(수량), 1=고객 선택, 2=기본 구성(선택 불가)</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBasic))]
    private int _selectionKind = 1;

    [ObservableProperty]
    private string _qtyText = "1";

    public bool IsBasic => SelectionKind == 0;

    public PartEquipmentCategoryRowViewModel(int partId, int equipmentId, string equipmentName,
        bool isCurrentEquipment, string? categoryLabel, string? selectionCode)
    {
        PartId = partId;
        EquipmentId = equipmentId;
        EquipmentName = equipmentName;
        IsCurrentEquipment = isCurrentEquipment;
        _categoryLabel = categoryLabel;
        _selectionKind = SelectionCodes.KindOf(selectionCode, out var q);
        _qtyText = q.ToString();
    }

    public bool TryGetCode(out string code) => SelectionCodes.TryFromKind(SelectionKind, QtyText, out code);
}
