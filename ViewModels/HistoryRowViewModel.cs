using CommunityToolkit.Mvvm.ComponentModel;
using PriceListTool.Models;

namespace PriceListTool.ViewModels;

public partial class HistoryRowViewModel : ObservableObject
{
    public ChangeLogEntry Entry { get; }

    public string FieldName => Entry.FieldName;
    public string? OldValue => Entry.OldValue;
    public string? NewValue => Entry.NewValue;
    public string ChangedAt => DateTime.TryParse(Entry.ChangedAt, out var dt)
        ? dt.ToString("yyyy-MM-dd HH:mm")
        : Entry.ChangedAt;

    public HistoryRowViewModel(ChangeLogEntry entry)
    {
        Entry = entry;
    }
}
