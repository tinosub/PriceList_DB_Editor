using System.ComponentModel;
using PriceListTool.Models;

namespace PriceListTool.Views;

/// <summary>'이 문구가 적용된 장비 및 품번' 팝업의 한 행 (장비 x 부품 연결 하나)</summary>
public class BlockUsageRow : INotifyPropertyChanged
{
    public int PartId { get; set; }
    /// <summary>0이면 장비와 연결되지 않은 부품(편집 대상 아님)</summary>
    public int EquipmentId { get; set; }
    public string Equipment { get; set; } = "";
    public string PartNo { get; set; } = "";
    public string PartName { get; set; } = "";

    private string _category = "";
    public string Category
    {
        get => _category;
        set { if (_category == value) return; _category = value; Notify(nameof(Category)); }
    }

    private string? _selectionCode;
    public string? SelectionCode
    {
        get => _selectionCode;
        set
        {
            if (_selectionCode == value) return;
            _selectionCode = value;
            Notify(nameof(SelectionCode));
            Notify(nameof(SelectionLabel));
            Notify(nameof(SelectionQty));
        }
    }

    public string SelectionLabel => EquipmentId == 0 ? "" : SelectionCodes.Label(SelectionCode);
    public string SelectionQty => EquipmentId == 0 ? "" : SelectionCodes.QtyText(SelectionCode);

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Notify(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
