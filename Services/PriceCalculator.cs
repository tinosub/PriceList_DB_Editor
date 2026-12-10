using PriceListTool.Models;

namespace PriceListTool.Services;

public record CalcResult(decimal MngtUsd, decimal MarkupUsd, decimal MarkupRoundedUsd);

public static class PriceCalculator
{
    /// <summary>엑셀 G~I열: Mngt = 원가/(환율×MngtRate), TR = Mngt/((100−TP)/100), ROUNDUP(-2)</summary>
    public static CalcResult CalcUsd(decimal costKrw, decimal usdRate, MarginRule rule)
    {
        var mngt = costKrw / (usdRate * rule.MngtRate);
        var markup = mngt / ((100m - rule.TpDiscountPct) / 100m);
        return new CalcResult(mngt, markup, RoundUp(markup, 100));
    }

    /// <summary>ROUNDUP(x, -n) 와 동일 (step = 10^n)</summary>
    public static decimal RoundUp(decimal v, int step) =>
        step <= 0 ? v : Math.Ceiling(v / step) * step;

    public static decimal CalcKrw(decimal finalUsd, decimal usdRate, int step) =>
        RoundUp(finalUsd * usdRate, step);

    /// <summary>전년 Final 대비 증감률(%). 급등 경고 화면용</summary>
    public static decimal? YoYPct(decimal? prevFinal, decimal? newValue) =>
        prevFinal is > 0 && newValue != null ? (newValue.Value - prevFinal.Value) / prevFinal.Value * 100m : null;

    /// <summary>장비 컨텍스트 가격 우선순위: 장비 예외(0 포함) → 공통 Final</summary>
    public static decimal? ResolveKrw(PartPrice? common, PartEquipmentPrice? equip, decimal usdRate, int defaultStep)
    {
        if (equip != null)
            return equip.FinalKrw ?? (equip.FinalUsd == null ? null : CalcKrw(equip.FinalUsd.Value, usdRate, defaultStep));
        if (common == null) return null;
        return common.FinalKrw ?? (common.FinalUsd == null ? null
            : CalcKrw(common.FinalUsd.Value, usdRate, common.RoundStepKrw ?? defaultStep));
    }
}
