using CommunityToolkit.Mvvm.ComponentModel;
using PriceListTool.Models;

namespace PriceListTool.ViewModels;

/// <summary>Cantilevers 화면 좌측 그리드의 한 행. 카테고리/품번/품명은 Part(INotifyPropertyChanged),
/// Mount 여부/Probe Qty/Glue 여부는 이 VM의 속성 → 상세에서 수정하면 그리드에 즉시 반영된다.</summary>
public partial class CantileverRowViewModel : ObservableObject
{
    public Part Part { get; }

    [ObservableProperty]
    private string? _mountType;

    [ObservableProperty]
    private string? _glue;

    [ObservableProperty]
    private int? _probeQty;

    public CantileverRowViewModel(Part part)
    {
        Part = part;
        var ext = part.CantileverExt;
        _mountType = ext?.Type;
        _glue = ext?.Glue;
        _probeQty = ext?.ProbeQty;
    }
}
