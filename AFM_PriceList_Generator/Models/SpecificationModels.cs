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
    private double? _quantity;

    public int PartId { get; init; }
    public string PartNo { get; init; } = "";
    public string PartName { get; init; } = "";
    public string Category { get; init; } = "";
    public string CategoryLabel { get; init; } = "";
    public bool IsCategoryFirst { get; set; }
    public string SelectionCode { get; init; } = "";
    public string Description { get; init; } = "";
    public int SortOrder { get; init; }

    public bool IsFixed { get; init; }
    public double? Quantity
    {
        get => _quantity;
        set
        {
            if (IsFixed || _quantity == value) return;
            _quantity = value.HasValue && value.Value <= 0 ? null : value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Included));
            OnPropertyChanged(nameof(HasQuantity));
        }
    }

    public bool Included => IsFixed || (Quantity.HasValue && Quantity.Value > 0);
    public bool HasQuantity => Quantity.HasValue && Quantity.Value > 0;

    public void SetInitialQuantity(double? value) => _quantity = value;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class SpecificationProject
{
    public string Customer { get; set; } = "";
    public bool IncludeCustomer { get; set; } = false;
    public string ProjectName { get; set; } = "";
    public bool IncludeProjectName { get; set; } = false;
    public string ReferenceNo { get; set; } = "";
    public bool IncludeReferenceNo { get; set; } = false;
    public string PreparedBy { get; set; } = "";
    public bool IncludePreparedBy { get; set; } = false;
    public string Delivery { get; set; } = "";
    public bool IncludeDelivery { get; set; } = false;
    public string Payment { get; set; } = "";
    public bool IncludePayment { get; set; } = false;
    public string WarrantPeriod { get; set; } = "";
    public bool IncludeWarrantPeriod { get; set; } = false;
    public string Validity { get; set; } = "";
    public bool IncludeValidity { get; set; } = false;
    public string Notes { get; set; } = "";
    public string NoteMarkdown { get; set; } = "";
    public string NoteContent { get; set; } = "";
    public List<NoteAttachment> NoteAttachments { get; set; } = new();
    public string SourceDatabase { get; set; } = "";
    public string GroupName { get; set; } = "";
    public bool IncludeGroupName { get; set; } = false;
    public string EquipmentName { get; set; } = "";
    public bool IncludeEquipmentName { get; set; } = false;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
    public List<SpecificationLine> Lines { get; set; } = new();
}