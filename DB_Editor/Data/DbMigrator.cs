using System.IO;
using Microsoft.Data.Sqlite;

namespace PriceListTool.Data;

/// <summary>앱 시작 시 기존 pricelist.db에 신규 테이블/컬럼/기본 그룹을 안전하게 추가 (여러 번 실행해도 무해)</summary>
public static class DbMigrator
{
    public static void EnsureSchema(string dbPath)
    {
        if (!File.Exists(dbPath)) return;

        using (var conn = new SqliteConnection($"Data Source={dbPath}"))
        {
            conn.Open();

            void Exec(string sql)
            {
                using var c = conn.CreateCommand();
                c.CommandText = sql;
                c.ExecuteNonQuery();
            }
            long Scalar(string sql)
            {
                using var c = conn.CreateCommand();
                c.CommandText = sql;
                var v = c.ExecuteScalar();
                return v == null || v is DBNull ? 0 : Convert.ToInt64(v);
            }
            bool HasColumn(string table, string col)
            {
                using var c = conn.CreateCommand();
                c.CommandText = $"PRAGMA table_info({table})";
                using var r = c.ExecuteReader();
                while (r.Read())
                    if (string.Equals(r.GetString(1), col, StringComparison.OrdinalIgnoreCase)) return true;
                return false;
            }

            Exec(@"CREATE TABLE IF NOT EXISTS EquipmentGroup (
                       Id INTEGER PRIMARY KEY AUTOINCREMENT,
                       Name TEXT NOT NULL UNIQUE,
                       SortOrder INTEGER NOT NULL DEFAULT 0,
                       ShowCantilever INTEGER NOT NULL DEFAULT 0,
                       GroupType TEXT NOT NULL DEFAULT 'Equipment')");

            var freshSeed = Scalar("SELECT COUNT(*) FROM EquipmentGroup") == 0;

            var addedTypeCol = false;
            if (!HasColumn("EquipmentGroup", "GroupType"))
            {
                Exec("ALTER TABLE EquipmentGroup ADD COLUMN GroupType TEXT NOT NULL DEFAULT 'Equipment'");
                addedTypeCol = true;
            }

            if (freshSeed)
            {
                Exec("INSERT INTO EquipmentGroup (Name, SortOrder, GroupType) VALUES ('AFM', 0, 'Equipment')");
                Exec("INSERT INTO EquipmentGroup (Name, SortOrder, GroupType) VALUES ('ISE', 1, 'Equipment')");
                Exec("INSERT INTO EquipmentGroup (Name, SortOrder, GroupType) VALUES ('AVI', 2, 'Equipment')");
                Exec("INSERT INTO EquipmentGroup (Name, SortOrder, GroupType) VALUES ('Cantilevers', 3, 'Cantilever')");
                Exec("INSERT INTO EquipmentGroup (Name, SortOrder, GroupType) VALUES ('Samples', 4, 'Sample')");
            }
            else if (addedTypeCol)
            {
                // 이전 버전에서 만든 DB: 캔틸레버/샘플 그룹을 최초 1회만 추가 (이후 지워도 되살리지 않음)
                Exec("INSERT OR IGNORE INTO EquipmentGroup (Name, SortOrder, GroupType) VALUES ('Cantilevers', (SELECT COALESCE(MAX(SortOrder),-1)+1 FROM EquipmentGroup), 'Cantilever')");
                Exec("INSERT OR IGNORE INTO EquipmentGroup (Name, SortOrder, GroupType) VALUES ('Samples', (SELECT COALESCE(MAX(SortOrder),-1)+1 FROM EquipmentGroup), 'Sample')");
            }

            var newEquipGroupCol = false;
            if (!HasColumn("Equipment", "GroupId"))
            {
                Exec("ALTER TABLE Equipment ADD COLUMN GroupId INTEGER REFERENCES EquipmentGroup(Id)");
                newEquipGroupCol = true;
            }
            var newPartGroupCol = false;
            if (!HasColumn("Part", "GroupId"))
            {
                Exec("ALTER TABLE Part ADD COLUMN GroupId INTEGER REFERENCES EquipmentGroup(Id)");
                newPartGroupCol = true;
            }
            if (!HasColumn("Part", "TitleColorKind"))
                Exec("ALTER TABLE Part ADD COLUMN TitleColorKind INTEGER NOT NULL DEFAULT 0");

            if (newEquipGroupCol)
                Exec("UPDATE Equipment SET GroupId = (SELECT Id FROM EquipmentGroup WHERE Name='AFM') WHERE GroupId IS NULL");
            if (newPartGroupCol)
                Exec("UPDATE Part SET GroupId = (SELECT Id FROM EquipmentGroup WHERE Name='AFM') WHERE PartKind='System' AND GroupId IS NULL");

            // 캔틸레버 부품은 'Cantilevers' 그룹 소속으로 (그룹 유형이 Cantilever인 첫 번째 그룹)
            Exec(@"UPDATE Part SET GroupId = (SELECT Id FROM EquipmentGroup WHERE GroupType='Cantilever' ORDER BY SortOrder LIMIT 1)
                   WHERE PartKind='Cantilever' AND GroupId IS NULL
                     AND EXISTS (SELECT 1 FROM EquipmentGroup WHERE GroupType='Cantilever')");
			Exec(PriceSchema.Sql);
        }
        SqliteConnection.ClearAllPools();
    }
}
