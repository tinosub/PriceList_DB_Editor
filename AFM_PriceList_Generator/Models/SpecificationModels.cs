using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace AFMSpecificationTool.Models;

public sealed class EquipmentGroupItem
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public override string ToString() => Name;
}

public sealed class EquipmentItem
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public override string ToString() => Name;
}

public sealed class SpecificationLine : INotifyPropertyChanged
{
    private bool _included;
    private double _quantity = 1;

    public int PartId { get; init; }
    public string PartNo { get; init; } = "";
    public string PartName { get; init; } = "";
    public string Category { get; init; } = "";
    public string CategoryLabel { get; init; } = "";
    public string SelectionCode { get; init; } = "";
    public string Description { get; init; } = "";
    public int SortOrder { get; init; }

    public bool IsFixed { get; init; }
    public bool CanToggle => !IsFixed;

    public bool Included
    {
        get => _included;
        set { if (IsFixed && !value) return; if (_included == value) return; _included = value; OnPropertyChanged(); }
    }

    public double Quantity
    {
        get => _quantity;
        set { if (IsFixed || _quantity == value) return; _quantity = value < 0 ? 0 : value; OnPropertyChanged(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class SpecificationProject
{
    public string Customer { get; set; } = "";
    public string ProjectName { get; set; } = "";
    public string ReferenceNo { get; set; } = "";
    public string PreparedBy { get; set; } = "";
    public string Notes { get; set; } = "";
    public string SourceDatabase { get; set; } = "";
    public string GroupName { get; set; } = "";
    public string EquipmentName { get; set; } = "";
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
    public List<SpecificationLine> Lines { get; set; } = new();
}