using System.Globalization;
using System.Text;

namespace TurboSkimmer.Bolding;

/// <summary>The parts of a TeX hyphenation pattern file (hyph-utf8 format) that Liang's algorithm needs.</summary>
/// <param name="Patterns">The tokens of the <c>\patterns{...}</c> group, for example "a1b" or ".ex5".</param>
/// <param name="Exceptions">The tokens of the <c>\hyphenation{...}</c> group, for example "ta-ble". Empty when the
/// file has no exception list.</param>
/// <param name="LeftMin">The fewest letters before a break: "hyphenmins: typesetting: left" in the header.</param>
/// <param name="RightMin">The fewest letters after a break: "hyphenmins: typesetting: right" in the header.</param>
internal sealed record TexPatternFile(string[] Patterns, string[] Exceptions, int LeftMin, int RightMin)
{
    private const string PatternsCommand = @"\patterns";
    private const string ExceptionsCommand = @"\hyphenation";

    /// <summary>Reads a pattern file. Line ends can be LF or CRLF: a Windows checkout has CRLF.</summary>
    /// <exception cref="FormatException">The file has no <c>\patterns</c> group or no hyphenmins header.</exception>
    public static TexPatternFile Parse(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        string code = WithoutComments(source);
        string patterns = Group(code, PatternsCommand)
            ?? throw new FormatException(@"The pattern file has no \patterns{...} group.");
        string exceptions = Group(code, ExceptionsCommand) ?? string.Empty;
        (int left, int right) = HyphenMins(source);
        return new TexPatternFile(Tokens(patterns), Tokens(exceptions), left, right);
    }

    /// <summary>Removes the TeX comments: from "%" to the end of the line. The pattern files have no "\%".</summary>
    private static string WithoutComments(string source)
    {
        var code = new StringBuilder(source.Length);
        foreach (ReadOnlySpan<char> line in source.AsSpan().EnumerateLines())
        {
            int comment = line.IndexOf('%');
            code.Append(comment < 0 ? line : line[..comment]).Append('\n');
        }

        return code.ToString();
    }

    /// <summary>The text between the braces after <paramref name="command"/>, or null when the command is absent.
    /// Pattern groups have no nested braces.</summary>
    private static string? Group(string code, string command)
    {
        int start = code.IndexOf(command, StringComparison.Ordinal);
        if (start < 0)
        {
            return null;
        }

        int open = start + command.Length;
        while (open < code.Length && char.IsWhiteSpace(code[open]))
        {
            open++;
        }

        if (open >= code.Length || code[open] != '{')
        {
            throw new FormatException($"{command} in the pattern file is not followed by '{{'.");
        }

        int close = code.IndexOf('}', open + 1);
        if (close < 0)
        {
            throw new FormatException($"The {command} group in the pattern file has no closing '}}'.");
        }

        return code[(open + 1)..close];
    }

    private static string[] Tokens(string group) =>
        group.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Reads the minimums from the YAML header in the comments of a hyph-utf8 file:
    /// "% hyphenmins:", then "%     typesetting:", then "%         left: 2" and "%         right: 3".</summary>
    private static (int Left, int Right) HyphenMins(string source)
    {
        int blockIndent = -1;
        string? section = null;
        int left = 0;
        int right = 0;
        foreach (ReadOnlySpan<char> line in source.AsSpan().EnumerateLines())
        {
            if (line.IsEmpty || line[0] != '%')
            {
                continue;
            }

            ReadOnlySpan<char> text = line[1..];
            ReadOnlySpan<char> content = text.TrimStart();
            int indent = text.Length - content.Length;
            content = content.TrimEnd();
            if (blockIndent < 0)
            {
                blockIndent = content.Equals("hyphenmins:", StringComparison.Ordinal) ? indent : -1;
                continue;
            }

            if (indent <= blockIndent)
            {
                break;
            }

            if (content.EndsWith(':'))
            {
                section = content[..^1].ToString();
            }
            else if (section == "typesetting")
            {
                left = Value(content, "left:") ?? left;
                right = Value(content, "right:") ?? right;
            }
        }

        if (left < 1 || right < 1)
        {
            throw new FormatException("The pattern file has no 'hyphenmins: typesetting:' header with a left and a right of 1 or more.");
        }

        return (left, right);
    }

    /// <summary>The number after <paramref name="key"/>, or null when the line has another key.</summary>
    private static int? Value(ReadOnlySpan<char> content, string key) =>
        content.StartsWith(key, StringComparison.Ordinal)
        && int.TryParse(content[key.Length..].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int value)
            ? value
            : null;
}
