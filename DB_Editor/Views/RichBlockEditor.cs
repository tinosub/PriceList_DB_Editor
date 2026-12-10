using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;

namespace PriceListTool.Views;

/// <summary>설명 블록용 서식 편집기.
/// - 저장 형식(MarkupText): 일반 텍스트 + 사용자가 지정한 서식 &lt;b&gt;굵게&lt;/b&gt; &lt;sup&gt;윗첨자&lt;/sup&gt; &lt;sub&gt;아랫첨자&lt;/sub&gt;
/// - 항상 굵게: '▪ REQUIRES', '▪ NOTE:'(대소문자 무관), '* NOTE:'  (저장 텍스트에는 태그를 넣지 않음)
/// - 항상 윗첨자: SmartScanTM / SmartAnalysisTM 의 TM  (저장 텍스트는 그대로 'TM')
/// - 높이는 내용에 맞게 자동 확장(스크롤 없음)
/// - 굵게: EditingCommands.ToggleBold / 윗첨자: SuperscriptCommand / 아랫첨자: SubscriptCommand</summary>
public class RichBlockEditor : RichTextBox
{
    public static readonly RoutedUICommand SuperscriptCommand =
        new("윗첨자", "Superscript", typeof(RichBlockEditor));
    public static readonly RoutedUICommand SubscriptCommand =
        new("아랫첨자", "Subscript", typeof(RichBlockEditor));

    public static readonly DependencyProperty MarkupTextProperty =
        DependencyProperty.Register(nameof(MarkupText), typeof(string), typeof(RichBlockEditor),
            new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnMarkupChanged));

    public string MarkupText
    {
        get => (string)GetValue(MarkupTextProperty);
        set => SetValue(MarkupTextProperty, value);
    }

    private static readonly Regex TagRx = new(@"</?(b|sup|sub)>", RegexOptions.IgnoreCase);
    private static readonly Regex AutoBoldRx = new(@"▪ REQUIRES|▪ NOTE:|\* NOTE:", RegexOptions.IgnoreCase);
    private static readonly Regex TmRx = new(@"(?<=SmartScan|SmartAnalysis)TM");

    // 서식 비트: 1=굵게, 2=윗첨자, 4=아랫첨자
    private const int BoldBit = 1, SupBit = 2, SubBit = 4;

    private bool _updating;

    public RichBlockEditor()
    {
        AcceptsReturn = true;
        VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        MinHeight = 44;
        Margin = new Thickness(0, 4, 0, 4);
        TextChanged += (_, _) => OnTextChangedInternal();
        LostKeyboardFocus += (_, _) => { if (!IsKeyboardFocusWithin) Render(MarkupText); }; // 포커스를 잃으면 자동 서식 재적용
        DataObject.AddPastingHandler(this, OnPasting);

        CommandBindings.Add(new CommandBinding(SuperscriptCommand, (_, _) => ToggleScript(BaselineAlignment.Superscript)));
        CommandBindings.Add(new CommandBinding(SubscriptCommand, (_, _) => ToggleScript(BaselineAlignment.Subscript)));
    }

    private static void OnMarkupChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var ed = (RichBlockEditor)d;
        if (ed._updating) return;
        ed.Render((string?)e.NewValue ?? "");
    }

    private void OnTextChangedInternal()
    {
        if (_updating) return;
        _updating = true;
        try { MarkupText = Serialize(); }
        finally { _updating = false; }
    }

    /// <summary>선택한 글자를 윗첨자/아랫첨자로 만들거나(이미 그 상태면) 해제</summary>
    private void ToggleScript(BaselineAlignment target)
    {
        if (Selection.IsEmpty) return;
        var cur = Selection.GetPropertyValue(Inline.BaselineAlignmentProperty);
        var isOn = cur is BaselineAlignment ba && ba == target;
        if (isOn)
        {
            Selection.ApplyPropertyValue(Inline.BaselineAlignmentProperty, BaselineAlignment.Baseline);
            Selection.ApplyPropertyValue(TextElement.FontSizeProperty, FontSize);
        }
        else
        {
            Selection.ApplyPropertyValue(Inline.BaselineAlignmentProperty, target);
            Selection.ApplyPropertyValue(TextElement.FontSizeProperty, FontSize * 0.7);
        }
        OnTextChangedInternal();
        Focus();
    }

    // 붙여넣기는 서식 없이 텍스트만
    private void OnPasting(object sender, DataObjectPastingEventArgs e)
    {
        if (e.DataObject.GetDataPresent(DataFormats.UnicodeText))
        {
            var t = e.DataObject.GetData(DataFormats.UnicodeText) as string ?? "";
            e.CancelCommand();
            Selection.Text = t;
            CaretPosition = Selection.End;
        }
    }

    // 블록 안에서 휠을 굴려도 바깥 ScrollViewer가 스크롤되도록 전달
    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        if (!e.Handled)
        {
            e.Handled = true;
            var parent = (Parent as UIElement) ?? System.Windows.Media.VisualTreeHelper.GetParent(this) as UIElement;
            parent?.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
            {
                RoutedEvent = MouseWheelEvent,
                Source = this
            });
        }
    }

    // ---------------- 렌더링 ----------------
    private void Render(string markup)
    {
        _updating = true;
        try
        {
            Document.Blocks.Clear();
            foreach (var line in (markup ?? "").Replace("\r\n", "\n").Split('\n'))
                Document.Blocks.Add(BuildParagraph(line));
        }
        finally { _updating = false; }
    }

    /// <summary>한 줄의 태그를 해석: 태그를 뺀 글자 + 글자별 서식 비트</summary>
    private static (string Plain, int[] Flags) ParseLine(string line)
    {
        var sb = new StringBuilder();
        var flags = new List<int>();
        var state = 0;
        var pos = 0;
        void Add(string s)
        {
            sb.Append(s);
            for (int k = 0; k < s.Length; k++) flags.Add(state);
        }
        foreach (Match m in TagRx.Matches(line))
        {
            Add(line.Substring(pos, m.Index - pos));
            var bit = m.Groups[1].Value.ToLowerInvariant() switch { "b" => BoldBit, "sup" => SupBit, _ => SubBit };
            if (m.Value.StartsWith("</")) state &= ~bit; else state |= bit;
            pos = m.Index + m.Length;
        }
        Add(line.Substring(pos));
        return (sb.ToString(), flags.ToArray());
    }

    private static bool[] Mark(string s, Regex rx)
    {
        var a = new bool[s.Length];
        foreach (Match m in rx.Matches(s))
            for (int k = m.Index; k < m.Index + m.Length; k++) a[k] = true;
        return a;
    }

    private Paragraph BuildParagraph(string line)
    {
        var p = new Paragraph { Margin = new Thickness(0) };
        var (plain, fl) = ParseLine(line);
        var auto = Mark(plain, AutoBoldRx);
        var tm = Mark(plain, TmRx);

        int Eff(int i)
        {
            var f = fl[i];
            if (auto[i]) f |= BoldBit;
            if (tm[i]) { f |= SupBit; f &= ~SubBit; }
            return f;
        }

        var n = plain.Length;
        var idx = 0;
        while (idx < n)
        {
            var f = Eff(idx);
            var j = idx;
            while (j < n && Eff(j) == f) j++;
            var run = new Run(plain.Substring(idx, j - idx));
            if ((f & BoldBit) != 0) run.FontWeight = FontWeights.Bold;
            if ((f & SupBit) != 0)
            {
                run.BaselineAlignment = BaselineAlignment.Superscript;
                run.FontSize = FontSize * 0.7;
            }
            else if ((f & SubBit) != 0)
            {
                run.BaselineAlignment = BaselineAlignment.Subscript;
                run.FontSize = FontSize * 0.7;
            }
            p.Inlines.Add(run);
            idx = j;
        }
        return p;
    }

    // ---------------- 직렬화 ----------------
    private string Serialize()
    {
        var lines = new List<string>();
        foreach (var block in Document.Blocks)
        {
            if (block is Paragraph p)
            {
                var sb = new StringBuilder();
                var fl = new List<int>();
                foreach (var inl in p.Inlines) Walk(inl, sb, fl, false, false);
                lines.Add(Emit(sb.ToString(), fl));
            }
            else
            {
                lines.Add(new TextRange(block.ContentStart, block.ContentEnd).Text.TrimEnd('\r', '\n'));
            }
        }
        return string.Join("\n", lines);
    }

    private static void Walk(Inline inl, StringBuilder sb, List<int> fl, bool inSup, bool inSub)
    {
        switch (inl)
        {
            case Run r:
            {
                var f = 0;
                if (r.FontWeight.ToOpenTypeWeight() >= 600) f |= BoldBit;
                if (inSup || r.BaselineAlignment == BaselineAlignment.Superscript) f |= SupBit;
                if (inSub || r.BaselineAlignment == BaselineAlignment.Subscript) f |= SubBit;
                foreach (var c in r.Text) { sb.Append(c); fl.Add(f); }
                break;
            }
            case LineBreak:
                sb.Append('\n'); fl.Add(0);
                break;
            case Span s:
            {
                var sup = inSup || s.BaselineAlignment == BaselineAlignment.Superscript;
                var sub = inSub || s.BaselineAlignment == BaselineAlignment.Subscript;
                foreach (var child in s.Inlines) Walk(child, sb, fl, sup, sub);
                break;
            }
        }
    }

    // 자동 굵게/자동 윗첨자(TM) 구간은 태그 없이, 사용자가 지정한 서식만 태그로 기록
    private static string Emit(string plain, List<int> flags)
    {
        var autoBold = Mark(plain, AutoBoldRx);
        var autoSup = Mark(plain, TmRx);
        var sb = new StringBuilder();
        var cur = 0;

        void Switch(int m)
        {
            if (m == cur) return;
            if ((cur & SubBit) != 0) sb.Append("</sub>");
            if ((cur & SupBit) != 0) sb.Append("</sup>");
            if ((cur & BoldBit) != 0) sb.Append("</b>");
            if ((m & BoldBit) != 0) sb.Append("<b>");
            if ((m & SupBit) != 0) sb.Append("<sup>");
            if ((m & SubBit) != 0) sb.Append("<sub>");
            cur = m;
        }

        for (int i = 0; i < plain.Length; i++)
        {
            var c = plain[i];
            if (c == '\n')
            {
                Switch(0);
                sb.Append('\n');
                continue;
            }
            var f = flags[i];
            if (autoBold[i]) f &= ~BoldBit;
            if (autoSup[i]) f &= ~SupBit;
            Switch(f);
            sb.Append(c);
        }
        Switch(0);
        return sb.ToString();
    }
}
