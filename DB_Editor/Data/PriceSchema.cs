namespace PriceListTool.Data;

/// <summary>DbMigrator.EnsureSchema 안(conn 열린 상태)에서 Exec(PriceSchema.Sql) 호출. 반복 실행해도 무해.</summary>
public static class PriceSchema
{
    public const string Sql = @"
CREATE TABLE IF NOT EXISTS PriceYear (
  Id INTEGER PRIMARY KEY AUTOINCREMENT, Year INTEGER NOT NULL UNIQUE,
  Status TEXT NOT NULL DEFAULT 'Draft', Note TEXT);
CREATE TABLE IF NOT EXISTS FxRate (
  YearId INTEGER NOT NULL REFERENCES PriceYear(Id) ON DELETE CASCADE,
  Currency TEXT NOT NULL, Purpose TEXT NOT NULL DEFAULT 'MNGT', RateKrw REAL NOT NULL,
  PRIMARY KEY (YearId, Currency, Purpose));
CREATE TABLE IF NOT EXISTS MarginRule (
  YearId INTEGER NOT NULL REFERENCES PriceYear(Id) ON DELETE CASCADE,
  Domain TEXT NOT NULL, TitleColorKind INTEGER NOT NULL,
  MngtRate REAL NOT NULL, TpDiscountPct REAL NOT NULL,
  PRIMARY KEY (YearId, Domain, TitleColorKind));
CREATE TABLE IF NOT EXISTS PartPrice (
  PartId INTEGER NOT NULL REFERENCES Part(Id) ON DELETE CASCADE,
  YearId INTEGER NOT NULL REFERENCES PriceYear(Id) ON DELETE CASCADE,
  MaterialCostKrw REAL, FxOverrideUsd REAL, FinalUsd REAL, FinalKrw REAL,
  CalcUsdSnapshot REAL, RoundStepKrw INTEGER, Note TEXT,
  PRIMARY KEY (PartId, YearId));
CREATE TABLE IF NOT EXISTS PartEquipmentPrice (
  PartId INTEGER NOT NULL REFERENCES Part(Id) ON DELETE CASCADE,
  EquipmentId INTEGER NOT NULL REFERENCES Equipment(Id) ON DELETE CASCADE,
  YearId INTEGER NOT NULL REFERENCES PriceYear(Id) ON DELETE CASCADE,
  FinalUsd REAL, FinalKrw REAL, Reason TEXT,
  PRIMARY KEY (PartId, EquipmentId, YearId));
INSERT OR IGNORE INTO PriceYear (Year, Status) VALUES (2022,'Final'),(2023,'Final'),(2024,'Final'),(2025,'Final'),(2026,'Draft');
-- Currency 시트 이관 (MNGT = 기본, Calculation = 임의 조정용)
INSERT OR IGNORE INTO FxRate (YearId, Currency, Purpose, RateKrw)
SELECT y.Id, c.Cur, p.Pur, c.R FROM PriceYear y
JOIN (SELECT 2026 Y,'USD' Cur,1330 R UNION ALL SELECT 2025,'USD',1300 UNION ALL SELECT 2024,'USD',1250 UNION ALL SELECT 2023,'USD',1250 UNION ALL SELECT 2022,'USD',1150
 UNION ALL SELECT 2026,'JPY',9.5 UNION ALL SELECT 2025,'JPY',9 UNION ALL SELECT 2024,'JPY',9 UNION ALL SELECT 2023,'JPY',9.5 UNION ALL SELECT 2022,'JPY',10
 UNION ALL SELECT 2026,'EUR',1500 UNION ALL SELECT 2025,'EUR',1400 UNION ALL SELECT 2024,'EUR',1320 UNION ALL SELECT 2023,'EUR',1320 UNION ALL SELECT 2022,'EUR',1320) c ON c.Y = y.Year
CROSS JOIN (SELECT 'MNGT' Pur UNION ALL SELECT 'Calculation') p;
-- Ratio for Calculation 시트 이관 (System: 색상별. 2026 기준값을 모든 연도 초기값으로 복사, 이후 연도별 수정)
INSERT OR IGNORE INTO MarginRule (YearId, Domain, TitleColorKind, MngtRate, TpDiscountPct)
SELECT y.Id, 'System', k.K, k.M, k.T FROM PriceYear y
CROSS JOIN (SELECT 0 K, 0.3571 M, 40 T UNION ALL SELECT 1, 0.5, 20 UNION ALL SELECT 2, 0.641025641, 20) k;
";
}
