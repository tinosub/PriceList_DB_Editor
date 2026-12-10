using System.IO;
using AFMSpecificationTool.Models;
using Microsoft.Data.Sqlite;

namespace AFMSpecificationTool.Services;

public sealed class SourceDbService
{
    private string _path = "";

    public void SetDatabase(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("DB 파일을 찾을 수 없음", path);
        _path = Path.GetFullPath(path);
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_master WHERE type='table' AND name='EquipmentGroup'";
        if (command.ExecuteScalar() is null)
            throw new InvalidDataException("선택한 파일에 EquipmentGroup 테이블이 없음");
    }

    private SqliteConnection Open()
    {
        if (string.IsNullOrWhiteSpace(_path)) throw new InvalidOperationException("기준 DB가 지정되지 않음");
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = _path,
            Mode = SqliteOpenMode.ReadOnly,
            Cache = SqliteCacheMode.Private
        }.ToString());
        connection.Open();
        return connection;
    }

    public List<EquipmentGroupItem> GetGroups()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Id, Name FROM EquipmentGroup WHERE GroupType='Equipment' ORDER BY SortOrder, Id";
        using var reader = command.ExecuteReader();
        var result = new List<EquipmentGroupItem>();
        while (reader.Read())
            result.Add(new EquipmentGroupItem { Id = reader.GetInt32(0), Name = reader.GetString(1) });
        return result;
    }

    public List<EquipmentItem> GetEquipments(int groupId)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Id, Name FROM Equipment WHERE GroupId=$groupId ORDER BY SortOrder, Id";
        command.Parameters.AddWithValue("$groupId", groupId);
        using var reader = command.ExecuteReader();
        var result = new List<EquipmentItem>();
        while (reader.Read())
            result.Add(new EquipmentItem { Id = reader.GetInt32(0), Name = reader.GetString(1) });
        return result;
    }

    public List<SpecificationLine> GetParts(int equipmentId)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT p.Id, COALESCE(p.PartNo,''), COALESCE(p.PartName,''), COALESCE(p.Category,''),
       COALESCE(l.CategoryLabel,''), COALESCE(l.SelectionCode,''), COALESCE(l.SortOrder,0),
       COALESCE((SELECT group_concat(b.RawText, char(10)||char(10))
                 FROM PartDescriptionLink pd JOIN DescriptionBlock b ON b.Id=pd.BlockId
                 WHERE pd.PartId=p.Id), '')
FROM PartEquipmentLink l
JOIN Part p ON p.Id=l.PartId
WHERE l.EquipmentId=$equipmentId
ORDER BY COALESCE(l.SortOrder, 0), p.Id";
        command.Parameters.AddWithValue("$equipmentId", equipmentId);
        using var reader = command.ExecuteReader();
        var result = new List<SpecificationLine>();
        while (reader.Read())
        {
            var code = reader.GetString(5).Trim();
            var isFixed = string.Equals(code, "v", StringComparison.OrdinalIgnoreCase);
            var isBaseQty = int.TryParse(code, out var baseQty) && baseQty >= 1;
            result.Add(new SpecificationLine
            {
                PartId = reader.GetInt32(0),
                PartNo = reader.GetString(1),
                PartName = reader.GetString(2),
                Category = reader.GetString(3),
                CategoryLabel = reader.GetString(4),
                SelectionCode = code,
                SortOrder = reader.GetInt32(6),
                Description = reader.GetString(7),
                IsFixed = isFixed,
                Included = isFixed || isBaseQty,
                Quantity = isBaseQty ? baseQty : 1
            });
        }
        return result;
    }
}