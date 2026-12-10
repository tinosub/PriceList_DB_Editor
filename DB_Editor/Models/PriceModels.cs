namespace PriceListTool.Models;

/// <summary>가격 연도 (엑셀의 '해당년도 컬럼 묶음'). 새 해는 컬럼 삽입 대신 이 행을 추가한다.</summary>
public class PriceYear
{
    public int Id { get; set; }
    public int Year { get; set; }
    public string Status { get; set; } = "Draft";   // Draft | Final
    public string? Note { get; set; }
}

/// <summary>환율. Purpose: MNGT(기본, 판가 산정) | Calculation(임의 조정/단편 산출용)</summary>
public class FxRate
{
    public int YearId { get; set; }
    public string Currency { get; set; } = "USD";    // USD | JPY | EUR
    public string Purpose { get; set; } = "MNGT";
    public decimal RateKrw { get; set; }
}

/// <summary>마진 규칙 (Ratio for Calculation 시트). TitleColorKind: 0 개발품 / 1 부분구매 / 2 구매품</summary>
public class MarginRule
{
    public int YearId { get; set; }
    public string Domain { get; set; } = "System";   // System | Cantilever | Sample
    public int TitleColorKind { get; set; }
    public decimal MngtRate { get; set; }            // 원가 ÷ (환율 × MngtRate)
    public decimal TpDiscountPct { get; set; }       // ÷ ((100 − pct)/100)
}

/// <summary>부품 연도별 입력값 (원가 + 사람이 확정한 Final). 장비 공통 기본값.</summary>
public class PartPrice
{
    public int PartId { get; set; }
    public int YearId { get; set; }
    public decimal? MaterialCostKrw { get; set; }
    public decimal? FxOverrideUsd { get; set; }      // 일부 품목만 다른 MNGT 환율을 쓸 때
    public decimal? FinalUsd { get; set; }           // 사람이 직접 입력
    public decimal? FinalKrw { get; set; }           // null이면 FinalUsd × USD환율 올림값 사용
    public decimal? CalcUsdSnapshot { get; set; }    // Final 확정 시점의 Calc 기록 (이후 규칙이 바뀌어도 비교 가능)
    public int? RoundStepKrw { get; set; }           // null이면 연도 기본 올림 단위
    public string? Note { get; set; }
}

/// <summary>장비별 예외 가격. 0이면 '최종 장비 가격에 포함'. 행이 없으면 PartPrice 공통값 사용.</summary>
public class PartEquipmentPrice
{
    public int PartId { get; set; }
    public int EquipmentId { get; set; }
    public int YearId { get; set; }
    public decimal? FinalUsd { get; set; }
    public decimal? FinalKrw { get; set; }
    public string? Reason { get; set; }
}
