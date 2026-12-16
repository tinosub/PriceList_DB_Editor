using System.Text;
using System.Text.RegularExpressions;

namespace AFMSpecificationTool.Services;

public enum DescriptionScript
{
    None,
    Superscript,
    Subscript
}

public sealed record DescriptionSegment(string Text, bool Bold, DescriptionScript Script);

public static class DescriptionMarkupParser
{
    private const int BoldBit = 1;
    private const int SupBit = 2;
    private const int SubBit = 4;

    private static readonly Regex TagRegex =
        new(@"</?(b|sup|sub)>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex AutoBoldRegex =
        new(@"▪ REQUIRES|▪ NOTE:|\\* NOTE:", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex TrademarkRegex =
        new(@"(?<=SmartScan|SmartAnalysis)TM", RegexOptions.Compiled);

    public static IReadOnlyList<DescriptionSegment> Parse(string? markup)
    {
        var result = new List<DescriptionSegment>();
        var lines = (markup ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

        for (var lineIndex = 0; lineIndex < lines.Length; lineIndex++)
        {
            ParseLine(lines[lineIndex], result);
            if (lineIndex < lines.Length - 1)
                result.Add(new DescriptionSegment("\n", false, DescriptionScript.None));
        }

        return result;
    }

    private static void ParseLine(string line, List<DescriptionSegment> result)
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
        if (text.Length == 0) return;

        var autoBold = Mark(text, AutoBoldRegex);
        var trademark = Mark(text, TrademarkRegex);

        int EffectiveFlags(int index)
        {
            var value = flags[index];
            if (autoBold[index]) value |= BoldBit;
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
            while (end < text.Length && EffectiveFlags(end) == style) end++;

            var script = (style & SupBit) != 0
                ? DescriptionScript.Superscript
                : (style & SubBit) != 0
                    ? DescriptionScript.Subscript
                    : DescriptionScript.None;

            result.Add(new DescriptionSegment(
                text.Substring(start, end - start),
                (style & BoldBit) != 0,
                script));
            start = end;
        }
    }

    private static bool[] Mark(string text, Regex regex)
    {
        var result = new bool[text.Length];
        foreach (Match match in regex.Matches(text))
            for (var index = match.Index; index < match.Index + match.Length; index++)
                result[index] = true;
        return result;
    }
}
