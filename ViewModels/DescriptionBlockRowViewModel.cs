using CommunityToolkit.Mvvm.ComponentModel;
using PriceListTool.Models;

namespace PriceListTool.ViewModels;

/// <summary>Part 상세화면에서 설명을 구성하는 블록 하나를 표시/편집하기 위한 래퍼.</summary>
public partial class DescriptionBlockRowViewModel : ObservableObject
{
    public DescriptionBlock Block { get; }
    public int SortOrder { get; }

    [ObservableProperty]
    private string _text;

    /// <summary>DB에 마지막으로 저장된(또는 불러온) 본문. Text와 다르면 '저장 안 된 문구 수정' 상태</summary>
    private string _savedText;

    public bool IsTextDirty => Text != _savedText;

    public void MarkSaved() => _savedText = Text;

    public string ItemLabel => Block.ItemLabel;

    /// <summary>이 블록을 공유하는 다른 Part 개수 (수정 시 영향 범위를 알려주기 위함)</summary>
    public int SharedWithOtherPartsCount { get; }

    public bool HasSharedParts => SharedWithOtherPartsCount > 0;

    public DescriptionBlockRowViewModel(DescriptionBlock block, int sortOrder, int sharedCount)
    {
        Block = block;
        SortOrder = sortOrder;
        _text = block.RawText ?? "";
        _savedText = _text;
        SharedWithOtherPartsCount = sharedCount;
    }
}
