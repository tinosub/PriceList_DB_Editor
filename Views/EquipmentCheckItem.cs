using System.ComponentModel;
using PriceListTool.Models;

namespace PriceListTool.Views;

/// <summary>부품 추가/편집 창의 장비 한 줄: 포함 여부 + 구성 구분(기본 포함 수량 / 고객 선택 / 기본 구성)</summary>
public class EquipmentCheckItem : INotifyPropertyChanged
{
    public int EquipmentId { get; set; }
    public string Name { get; set; } = "";

    private bool _isChecked;
    public bool IsChecked
    {
        get => _isChecked;
        set { if (_isChecked == value) return; _isChecked = value; Notify(nameof(IsChecked)); }
    }

    private int _selectionKind = 1; // 0=기본 포함(수량), 1=고객 선택, 2=기본 구성(선택 불가)
    public int SelectionKind
    {
        get => _selectionKind;
        set
        {
            if (_selectionKind == value) return;
            _selectionKind = value;
            Notify(nameof(SelectionKind));
            Notify(nameof(IsBasic));
        }
    }

    private string _qtyText = "1";
    public string QtyText
    {
        get => _qtyText;
        set { if (_qtyText == value) return; _qtyText = value; Notify(nameof(QtyText)); }
    }

    public bool IsBasic => _selectionKind == 0;

    /// <summary>DB의 SelectionCode를 화면 상태로 변환</summary>
    public void ApplyCode(string? code)
    {
        var c = code?.Trim();
        if (string.Equals(c, SelectionCodes.Fixed, StringComparison.OrdinalIgnoreCase)) SelectionKind = 2;
        else if (SelectionCodes.TryGetQty(c, out var q)) { SelectionKind = 0; QtyText = q.ToString(); }
        else SelectionKind = 1;
    }

    /// <summary>화면 상태를 DB의 SelectionCode로 변환. 기본 포함인데 수량이 1 이상의 정수가 아니면 false</summary>
    public bool TryGetCode(out string code)
    {
        switch (_selectionKind)
        {
            case 0:
                if (int.TryParse(_qtyText?.Trim(), out var q) && q >= 1) { code = q.ToString(); return true; }
                code = "";
                return false;
            case 2:
                code = SelectionCodes.Fixed;
                return true;
            default:
                code = SelectionCodes.Optional;
                return true;
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Notify(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
