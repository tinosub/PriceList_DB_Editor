using PriceListTool.Models;

namespace PriceListTool.Data;

public static class ChangeLogService
{
    public static void Log(PriceListContext ctx, string entityType, string entityKey,
        string fieldName, string? oldValue, string? newValue)
    {
        if (oldValue == newValue) return; // 실제 변경이 없으면 기록하지 않음

        ctx.ChangeLogEntries.Add(new ChangeLogEntry
        {
            EntityType = entityType,
            EntityKey = entityKey,
            FieldName = fieldName,
            OldValue = oldValue,
            NewValue = newValue,
            ChangedAt = DateTime.Now.ToString("o")
        });
    }
}
