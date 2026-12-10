using System.Text.RegularExpressions;

namespace PriceListTool.Views;

/// <summary>Description Block 추가 창(AddDescriptionBlockDialog)에서 돌려주는 결과.
/// 메인 상세의 '+ Description Block 추가'와 부품 추가/편집 창의 '+ 블록 추가'가 공용으로 사용</summary>
public class BlockAddRequest
{
    /// <summary>true: 검색해서 고른 기존 블록 연결, false: 신규 블록 작성</summary>
    public bool IsExisting { get; set; }
    public List<BlockSearchRow> ExistingBlocks { get; set; } = new();

    public string SourceSheet { get; set; } = "Sys";
    public string ItemLabel { get; set; } = "";
    /// <summary>서식 마크업 포함 본문 (&lt;b&gt;, &lt;sup&gt;, &lt;sub&gt;)</summary>
    public string RawText { get; set; } = "";
    /// <summary>추천창에서 고른, 이 신규 블록을 함께 쓸 다른 부품</summary>
    public List<int> AdditionalPartIds { get; set; } = new();
}

/// <summary>부품 추가/편집 창의 설명 블록 한 행 (읽기 전용 미리보기)</summary>
public class BlockEditRow
{
    private static readonly Regex TagRx = new(@"</?(b|sup|sub)>", RegexOptions.IgnoreCase);

    /// <summary>0이면 신규 블록(저장 시 새로 만듦)</summary>
    public int BlockId { get; set; }
    public int SortOrder { get; set; }
    public string ItemLabel { get; set; } = "";
    public string RawText { get; set; } = "";

    public string OriginalLabel { get; set; } = "";
    public string OriginalText { get; set; } = "";
    public int SharedCount { get; set; }

    /// <summary>신규 블록일 때 소스 구분 (Sys / Cantilever)</summary>
    public string SourceSheet { get; set; } = "";
    public List<int> AdditionalPartIds { get; set; } = new();

    /// <summary>창에서 검색해 새로 연결하려는 기존 블록 (아직 이 부품과 연결되지 않음)</summary>
    public bool IsPendingLink { get; set; }

    public bool IsNew => BlockId == 0;
    public string HeaderText => IsNew ? $"[신규] {ItemLabel}" : IsPendingLink ? $"[기존 블록 연결] {ItemLabel}" : ItemLabel;
    public string PreviewText => TagRx.Replace(RawText ?? "", "");
    public bool Changed => !IsNew && !IsPendingLink && (ItemLabel != OriginalLabel || RawText != OriginalText);
    public string SharedNote => SharedCount > 0
        ? $"이 블록은 다른 부품 {SharedCount}개와 공유 중입니다."
        : "";
}

/// <summary>부품 편집 창의 초기값</summary>
public class PartEditInit
{
    public int PartId { get; set; }
    public string PartKind { get; set; } = "System";
    public string? PartNo { get; set; }
    public string PartName { get; set; } = "";
    public string? Category { get; set; }
    public string? Type { get; set; }
    public string? Glue { get; set; }
    public int? ProbeQty { get; set; }
    /// <summary>0=개발품, 1=부분 구매품, 2=구매품</summary>
    public int TitleColorKind { get; set; }
    public List<int> IncludedEquipmentIds { get; set; } = new();
    /// <summary>장비Id -> 현재 SelectionCode</summary>
    public Dictionary<int, string?> SelectionCodes { get; set; } = new();
    public List<BlockEditRow> Blocks { get; set; } = new();
}
