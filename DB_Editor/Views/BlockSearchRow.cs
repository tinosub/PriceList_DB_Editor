using System.Text.RegularExpressions;
using PriceListTool.Models;

namespace PriceListTool.Views;

/// <summary>'기존 블록 연결' 탭 검색 대상/결과 한 행 (품목(블록)명 + 문구내용)</summary>
public class BlockSearchRow
{
    private static readonly Regex TagRx = new(@"</?(b|sup|sub)>", RegexOptions.IgnoreCase);

    public int BlockId { get; set; }
    public string ItemLabel { get; set; } = "";
    /// <summary>굵게 표시용 태그(&lt;b&gt;)를 뺀 문구 본문</summary>
    public string Text { get; set; } = "";

    public static BlockSearchRow From(DescriptionBlock b) => new()
    {
        BlockId = b.Id,
        ItemLabel = b.ItemLabel ?? "",
        Text = TagRx.Replace(b.RawText ?? "", "").Replace("\r\n", "\n")
    };
}
