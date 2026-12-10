namespace PriceListTool.Models;

/// <summary>PartEquipmentLink.SelectionCode 규칙 (DB에는 기존 값 그대로 저장: 숫자 / "0" / "v")
/// - 숫자(1 이상) = 기본수량구성: 품번과 상관없이 최소 사양 장비를 구성하는 기본 수량. 견적서에 반드시 포함, 고객은 대체 품목 선택 가능
/// - "0"          = 자유선택: 고객이 최종 pricelist에 자유롭게 추가/제외 가능
/// - "v"          = 기본구성(변경불가): 품번 없는 기본 품목. 고객용 pricelist에 List price/선택 여부가 표시되지 않고 선택 불가
/// 모든 포함 품목은 이 셋 중 하나여야 한다.</summary>
public static class SelectionCodes
{
    public const string Optional = "0";
    public const string Fixed = "v";

    public static bool TryGetQty(string? code, out int qty)
    {
        qty = 0;
        return int.TryParse(code?.Trim(), out qty) && qty >= 1;
    }

    /// <summary>DB 코드를 화면 상태로: 0=기본수량구성, 1=자유선택, 2=기본구성(변경불가). qty는 기본수량구성일 때의 수량</summary>
    public static int KindOf(string? code, out int qty)
    {
        qty = 1;
        var c = code?.Trim();
        if (string.Equals(c, Fixed, StringComparison.OrdinalIgnoreCase)) return 2;
        if (TryGetQty(c, out var q)) { qty = q; return 0; }
        return 1;
    }

    /// <summary>화면 상태를 DB 코드로. 기본수량구성인데 수량이 1 이상의 정수가 아니면 false</summary>
    public static bool TryFromKind(int kind, string? qtyText, out string code)
    {
        switch (kind)
        {
            case 0:
                if (int.TryParse(qtyText?.Trim(), out var q) && q >= 1) { code = q.ToString(); return true; }
                code = "";
                return false;
            case 2:
                code = Fixed;
                return true;
            default:
                code = Optional;
                return true;
        }
    }

    /// <summary>'구성 구분' 열에 보이는 구성 상태 (수량은 별도 '수량' 열)</summary>
    public static string Label(string? code)
    {
        var c = code?.Trim();
        if (string.IsNullOrEmpty(c)) return "(미지정)";
        if (c == Optional) return "자유선택";
        if (string.Equals(c, Fixed, StringComparison.OrdinalIgnoreCase)) return "기본구성(변경불가)";
        if (TryGetQty(c, out _)) return "기본수량구성";
        return $"(알 수 없음: {c})";
    }

    /// <summary>'수량' 열: 기본수량구성일 때만 숫자, 그 외는 "-"</summary>
    public static string QtyText(string? code) => TryGetQty(code, out var q) ? q.ToString() : "-";

    public static string Tooltip(string? code)
    {
        var c = code?.Trim();
        if (c == Optional)
            return "자유선택\n해당 장비에서 고객이 최종 pricelist에 자유롭게 추가하거나 뺄 수 있는 선택 항목입니다.";
        if (string.Equals(c, Fixed, StringComparison.OrdinalIgnoreCase))
            return "기본구성(변경불가)\n품번 없는 기본 품목입니다. 고객용 pricelist에는 List price와 선택 여부가 표시되지 않으며, 고객이 선택/해제할 수 없습니다.";
        if (TryGetQty(c, out var q))
            return $"기본수량구성 (수량 {q})\n최소 사양 장비를 구성하기 위해 견적서에 반드시 들어가야 하는 기본 수량입니다.\n고객이 원하면 이 품목 대신 고급/저급 대체 품목을 선택할 수 있습니다.";
        return "구성 구분이 지정되지 않았습니다.\n기본수량구성 / 자유선택 / 기본구성(변경불가) 중 하나로 지정해야 합니다.";
    }
}
