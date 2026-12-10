using System.ComponentModel;
using System.ComponentModel.DataAnnotations.Schema;
using System.Windows.Media;

namespace PriceListTool.Models;

/// <summary>설명 텍스트 조각 (Sys_raw / Cantilever_raw 원본 한 줄)</summary>
public class DescriptionBlock
{
    public int Id { get; set; }
    public string SourceSheet { get; set; } = "Sys"; // 'Sys' | 'Cantilever'
    public int? OrigGroup { get; set; }
    public int OrigRow { get; set; }
    public string ItemLabel { get; set; } = "";
    public string? RawText { get; set; }

    public List<PartDescriptionLink> Links { get; set; } = new();

    public int UsedByPartCount => Links.Select(l => l.PartId).Distinct().Count();
}

/// <summary>부품 타이틀 색상 (0=개발품, 1=부분 구매품, 2=구매품)</summary>
public static class PartTitleBrushes
{
    private static Brush Make(byte r, byte g, byte b)
    {
        var br = new SolidColorBrush(Color.FromRgb(r, g, b));
        br.Freeze();
        return br;
    }
    public static readonly Brush Developed = Make(0x00, 0x00, 0x00);       // #000000
    public static readonly Brush PartialPurchase = Make(0x00, 0xB0, 0x50); // #00B050
    public static readonly Brush Purchased = Make(0x00, 0x70, 0xC0);       // #0070C0
}

/// <summary>파트 그룹 유형</summary>
public static class GroupTypes
{
    public const string Equipment = "Equipment";   // 장비 + 포함/미포함 부품 화면 (AFM, ISE, AVI ...)
    public const string Cantilever = "Cantilever"; // 캔틸레버 독립 화면
    public const string Sample = "Sample";         // 샘플 독립 화면
}

/// <summary>품번 단위 (Sys_pn / Cantilever_pn 한 줄)</summary>
public class Part : INotifyPropertyChanged
{
    public int Id { get; set; }
    public string PartKind { get; set; } = "System"; // 'System' | 'Cantilever' (DB CHECK 제약)

    private string? _partNo;
    public string? PartNo
    {
        get => _partNo;
        set { if (_partNo == value) return; _partNo = value; Notify(nameof(PartNo)); }
    }

    private string _partName = "";
    public string PartName
    {
        get => _partName;
        set { if (_partName == value) return; _partName = value; Notify(nameof(PartName)); }
    }

    private string? _category;
    public string? Category
    {
        get => _category;
        set { if (_category == value) return; _category = value; Notify(nameof(Category)); }
    }

    public int? OrigPnRow { get; set; }
    public string? OrigSheet { get; set; }

    public bool PartNoIsCurrencyDependent { get; set; }
    public bool PartNameIsCurrencyDependent { get; set; }
    public string? PartNoFormulaNote { get; set; }
    public string? PartNameFormulaNote { get; set; }

    /// <summary>소속 파트 그룹 (AFM / Cantilevers / Samples ...)</summary>
    public int? GroupId { get; set; }

    private int _titleColorKind;
    /// <summary>0=개발품(#000000), 1=부분 구매품(#00B050), 2=구매품(#0070C0)</summary>
    public int TitleColorKind
    {
        get => _titleColorKind;
        set
        {
            if (_titleColorKind == value) return;
            _titleColorKind = value;
            Notify(nameof(TitleColorKind));
            Notify(nameof(TitleBrush));
        }
    }

    [NotMapped]
    public Brush TitleBrush => TitleColorKind switch
    {
        1 => PartTitleBrushes.PartialPurchase,
        2 => PartTitleBrushes.Purchased,
        _ => PartTitleBrushes.Developed
    };

    /// <summary>'구분' 열에 표시할 그룹명</summary>
    [NotMapped]
    public string GroupDisplay { get; set; } = "";

    public List<PartDescriptionLink> DescriptionLinks { get; set; } = new();
    public List<PartEquipmentLink> EquipmentLinks { get; set; } = new();
    public CantileverPartExt? CantileverExt { get; set; }

    public string ComposedDescription =>
        string.Join("\n\n", DescriptionLinks.OrderBy(l => l.SortOrder).Select(l => l.Block?.RawText ?? ""));

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Notify(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public class PartDescriptionLink
{
    public int PartId { get; set; }
    public Part? Part { get; set; }
    public int BlockId { get; set; }
    public DescriptionBlock? Block { get; set; }
    public int SortOrder { get; set; }
}

/// <summary>파트 그룹 (AFM / ISE / AVI / Cantilevers / Samples ...) - 편집 가능</summary>
public class EquipmentGroup
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int SortOrder { get; set; }
    /// <summary>GroupTypes: Equipment | Cantilever | Sample</summary>
    public string GroupType { get; set; } = GroupTypes.Equipment;
}

public class Equipment
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int SortOrder { get; set; }
    public int? GroupId { get; set; }

    public List<PartEquipmentLink> PartLinks { get; set; } = new();
}

public class PartEquipmentLink
{
    public int PartId { get; set; }
    public Part? Part { get; set; }
    public int EquipmentId { get; set; }
    public Equipment? Equipment { get; set; }
    public string? CategoryLabel { get; set; }
    public string? SelectionCode { get; set; }
    public int? SortOrder { get; set; }
}

public class CantileverPartExt
{
    public int PartId { get; set; }
    public int? CategoryNo { get; set; }
    public string? Type { get; set; }
    public string? Glue { get; set; }
    public int? ProbeQty { get; set; }
}

public class Quote
{
    public int Id { get; set; }
    public int? EquipmentId { get; set; }
    public Equipment? Equipment { get; set; }
    public string? Customer { get; set; }
    public string? QuoteNo { get; set; }
    public string? QuoteDate { get; set; }
    public string? RegNo { get; set; }

    public List<QuoteLine> Lines { get; set; } = new();
}

public class QuoteLine
{
    public int Id { get; set; }
    public int QuoteId { get; set; }
    public int PartId { get; set; }
    public Part? Part { get; set; }
    public double Qty { get; set; } = 1;
    public int SortOrder { get; set; }
}

public class ChangeLogEntry
{
    public int Id { get; set; }
    public string EntityType { get; set; } = "";
    public string EntityKey { get; set; } = "";
    public string FieldName { get; set; } = "";
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
    public string ChangedAt { get; set; } = "";
}
