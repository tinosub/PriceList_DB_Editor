namespace PriceListTool.Views;

public class SelectablePartRow
{
    public bool IsSelected { get; set; }
    public int PartId { get; set; }
    public string PartKind { get; set; } = "";
    public string PartNo { get; set; } = "";
    public string PartName { get; set; } = "";
    public string Category { get; set; } = "";
}
