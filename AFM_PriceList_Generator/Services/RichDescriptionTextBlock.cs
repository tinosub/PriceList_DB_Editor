using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace AFMSpecificationTool.Services;

/// <summary>
/// Renders the description markup stored by DB_Editor:
/// user formatting tags (&lt;b&gt;, &lt;sup&gt;, &lt;sub&gt;) and automatic emphasis rules.
/// </summary>
public sealed class RichDescriptionTextBlock : TextBlock
{
    public static readonly DependencyProperty MarkupTextProperty =
        DependencyProperty.Register(
            nameof(MarkupText),
            typeof(string),
            typeof(RichDescriptionTextBlock),
            new PropertyMetadata(string.Empty, OnMarkupTextChanged));

    private const int BoldBit = 1;
    private const int SupBit = 2;
    private const int SubBit = 4;

    private static readonly Regex TagRegex =
        new(@"</?(b|sup|sub)>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex AutoBoldRegex =
        new(@"▪ REQUIRES|▪ NOTE:|\* NOTE:", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex TrademarkRegex =
        new(@"(?<=SmartScan|SmartAnalysis)TM", RegexOptions.Compiled);

    public string MarkupText
    {
        get => (string)GetValue(MarkupTextProperty);
        set => SetValue(MarkupTextProperty, value);
    }

    private static void OnMarkupTextChanged(DependencyObject dependencyObject, DependencyPropertyChangedEventArgs e)
    {
        ((RichDescriptionTextBlock)dependencyObject).Render(e.NewValue as string ?? string.Empty);
    }

    private void Render(string markup)
    {
        Inlines.Clear();
        var lines = (markup ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

        for (var lineIndex = 0; lineIndex < lines.Length; lineIndex++)
        {
            RenderLine(lines[lineIndex]);
            if (lineIndex < lines.Length - 1)
                Inlines.Add(new LineBreak());
        }
    }

    private void RenderLine(string line)
    {
        var plain = new StringBuilder();
        var flags = new List<int>();
        var state = 0;
        var position = 0;

        void AppendPlain(string value)
        {
            plain.Append(value);
            for (var i = 0; i < value.Length; i++)
                flags.Add(state);
        }

        foreach (Match match in TagRegex.Matches(line))
        {
            AppendPlain(line.Substring(position, match.Index - position));

            var bit = match.Groups[1].Value.ToLowerInvariant() switch
            {
                "b" => BoldBit,
                "sup" => SupBit,
                _ => SubBit
            };

            if (match.Value.StartsWith("</", StringComparison.Ordinal))
                state &= ~bit;
            else
                state |= bit;

            position = match.Index + match.Length;
        }

        AppendPlain(line.Substring(position));

        var text = plain.ToString();
        if (text.Length == 0)
            return;

        var autoBold = Mark(text, AutoBoldRegex);
        var trademark = Mark(text, TrademarkRegex);

        int EffectiveFlags(int index)
        {
            var value = flags[index];
            if (autoBold[index])
                value |= BoldBit;
            if (trademark[index])
            {
                value |= SupBit;
                value &= ~SubBit;
            }
            return value;
        }

        var start = 0;
        while (start < text.Length)
        {
            var style = EffectiveFlags(start);
            var end = start + 1;
            while (end < text.Length && EffectiveFlags(end) == style)
                end++;

            var run = new Run(text.Substring(start, end - start));
            if ((style & BoldBit) != 0)
                run.FontWeight = FontWeights.Bold;

            if ((style & SupBit) != 0)
            {
                run.BaselineAlignment = BaselineAlignment.Superscript;
                run.FontSize = FontSize * 0.7;
            }
            else if ((style & SubBit) != 0)
            {
                run.BaselineAlignment = BaselineAlignment.Subscript;
                run.FontSize = FontSize * 0.7;
            }

            Inlines.Add(run);
            start = end;
        }
    }

    private static bool[] Mark(string text, Regex regex)
    {
        var result = new bool[text.Length];
        foreach (Match match in regex.Matches(text))
        {
            for (var index = match.Index; index < match.Index + match.Length; index++)
                result[index] = true;
        }
        return result;
    }
}
