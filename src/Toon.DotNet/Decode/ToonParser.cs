using System.Globalization;
using System.Text.Json;
using ToonFormat.Shared;

namespace ToonFormat.Decode;

/// <summary>
/// Parser for handling TOON syntax and converting text to structured data.
/// </summary>
internal static class ToonParser
{
    /// <summary>
    /// Parses an array header line. A line is a header line when its first unquoted '['
    /// comes before its first unquoted ':' (spec §5.2). Such a line MUST match the §6
    /// grammar: anything else is a syntax error, in strict and non-strict mode alike.
    /// </summary>
    /// <param name="content">The line content to parse.</param>
    /// <param name="defaultDelimiter">The delimiter in force when the bracket segment names none.</param>
    /// <param name="strict">When true (default), a repeated field name is an error; otherwise the last one wins.</param>
    /// <param name="legacyCompatibility">When true, extracted tokens (key, value, field names) are trimmed with the pre-v4 broader-whitespace rule instead of spec §12's U+0020-only rule.</param>
    /// <param name="acceptLegacyFormats">When true, a field list written wholly with commas is also read under a tab or pipe delimiter, and the removed <c>[#N]</c> length marker on an array header.</param>
    /// <returns>Parsed header information and inline values, or null if this is not a header line.</returns>
    /// <exception cref="InvalidOperationException">Thrown for a header line that does not match the grammar.</exception>
    public static ArrayHeaderParseResult? ParseArrayHeaderLine(string content, char defaultDelimiter, bool strict = true, bool legacyCompatibility = false, bool acceptLegacyFormats = false)
    {
        int bracketStart = FindUnquotedChar(content, Constants.OpenBracket);
        int firstColon = FindUnquotedChar(content, Constants.Colon);
        if (bracketStart == -1 || firstColon == -1 || firstColon < bracketStart)
            return null;

        string? key = ParseHeaderKey(content, bracketStart, legacyCompatibility);

        int bracketEnd = content.IndexOf(Constants.CloseBracket, bracketStart);
        if (bracketEnd == -1)
            throw MalformedHeader(content, "the bracket segment is not closed");

        var parsedBracket = ParseBracketSegment(
            content.Substring(bracketStart + 1, bracketEnd - bracketStart - 1), defaultDelimiter, acceptLegacyFormats);

        // Spec §6: ']' is followed directly by the field list or the colon.
        int position = bracketEnd + 1;
        TabularField[]? fields = null;
        if (position < content.Length && content[position] == Constants.OpenBrace)
        {
            int braceEnd = FindMatchingCloseBrace(content, position);
            if (braceEnd == -1)
                throw MalformedHeader(content, "the field list has an unmatched brace");

            // Spec §6: the bracket's delimiter also splits the field list, at every
            // level of nested field groups (v4.0.0 RFC #46).
            string fieldList = content.Substring(position + 1, braceEnd - position - 1);
            char fieldDelimiter = acceptLegacyFormats && IsLegacyCommaFieldList(fieldList, parsedBracket.Delimiter)
                ? Constants.Comma
                : parsedBracket.Delimiter;

            fields = ParseFieldList(fieldList, fieldDelimiter, strict, legacyCompatibility);
            position = braceEnd + 1;
        }

        if (position >= content.Length || content[position] != Constants.Colon)
            throw MalformedHeader(content, "expected ':' straight after the bracket segment or field list");

        // Spec §9.5: a keyed-tabular header's field list is REQUIRED.
        if (parsedBracket.IsKeyedTabular && fields == null)
            throw new InvalidOperationException($"Keyed tabular header requires a field list: {content}");

        string afterColon = StringUtils.TrimToken(content.Substring(position + 1), legacyCompatibility);

        // Spec §6: a header with a field list carries no inline content.
        if (fields != null && afterColon.Length > 0)
            throw MalformedHeader(content, "a tabular or keyed header takes no inline values");

        var header = new ArrayHeaderInfo
        {
            Key = key,
            Length = parsedBracket.Length,
            Delimiter = parsedBracket.Delimiter,
            Fields = fields,
            HasLengthMarker = parsedBracket.HasLengthMarker,
            IsKeyedTabular = parsedBracket.IsKeyedTabular
        };

        JsonElement[]? inlineValues = null;
        if (afterColon.Length > 0)
        {
            var valueStrings = ParseDelimitedValues(afterColon, parsedBracket.Delimiter, legacyCompatibility);
            inlineValues = MapRowValuesToPrimitives(valueStrings);
        }

        return new ArrayHeaderParseResult
        {
            Header = header,
            InlineValues = inlineValues
        };
    }

    /// <summary>
    /// Reads the key in front of a header's bracket segment, or null for a keyless header.
    /// </summary>
    private static string? ParseHeaderKey(string content, int bracketStart, bool legacyCompatibility)
    {
        string text = content.Substring(0, bracketStart);

        // Spaces ahead of the key are not part of it: a list item may have several after its hyphen.
        text = legacyCompatibility ? text.TrimStart() : text.TrimStart(Constants.Space);
        if (text.Length == 0)
            return null;

        // Spec §6: no white space (§1.2: SP or HTAB) between a key and its bracket segment.
        if (StringUtils.EndsWith(text, Constants.Space) || StringUtils.EndsWith(text, Constants.Tab))
            throw MalformedHeader(content, "white space between the key and '['");

        return ParseStringLiteral(text, legacyCompatibility);
    }

    private static InvalidOperationException MalformedHeader(string content, string reason) =>
        new InvalidOperationException($"Malformed header ({reason}): {content}");

    /// <summary>
    /// Result of parsing bracket segment.
    /// </summary>
    private class BracketParseResult
    {
#if NETSTANDARD2_0
    public int Length { get; set; }
    public char Delimiter { get; set; }
    public bool HasLengthMarker { get; set; }
    public bool IsKeyedTabular { get; set; }
#else
    public required int Length { get; set; }
    public required char Delimiter { get; set; }
    public required bool HasLengthMarker { get; set; }
    public required bool IsKeyedTabular { get; set; }
#endif
    }

    /// <summary>
    /// Parses a bracket segment to extract length, delimiter, and length marker information.
    /// </summary>
    private static BracketParseResult ParseBracketSegment(string seg, char defaultDelimiter, bool acceptLegacyFormats)
    {
        bool hasLengthMarker = false;
        string content = seg;

        // Check for length marker
        if (StringUtils.StartsWith(content, Constants.Hash))
        {
            hasLengthMarker = true;
            // Remove leading length marker char
            content = content.Substring(1);
        }

        // Check for delimiter suffix
        char delimiter = defaultDelimiter;
        if (StringUtils.EndsWith(content, Constants.Tab))
        {
            delimiter = Constants.Delimiters.Tab;
            content = content.Substring(0, content.Length - 1);
        }
        else if (StringUtils.EndsWith(content, Constants.Pipe))
        {
            delimiter = Constants.Delimiters.Pipe;
            content = content.Substring(0, content.Length - 1);
        }

        // Spec §6 keyed-seg grammar (v4.0.0 RFC #57, §9.5 keyed tabular
        // form for objects): "[" length ":" [ delimsym ] "]" — a literal
        // trailing colon inside the bracket segment (checked after the
        // delimiter suffix above, so "2:|" strips the pipe first, then
        // the colon) marks the keyed form rather than a plain array
        // header. A colon can never appear here otherwise, since a plain
        // array header's bracket content is digits (+ optional marker/
        // delimiter) only.
        bool isKeyedTabular = false;
        if (StringUtils.EndsWith(content, Constants.Colon))
        {
            isKeyedTabular = true;
            content = content.Substring(0, content.Length - 1);
        }

        // Spec §6: the length marker was removed in 2.0. This library wrote it on array
        // headers and never on keyed ones, so only that form is read, and only on request.
        if (hasLengthMarker && (!acceptLegacyFormats || isKeyedTabular))
        {
            throw new InvalidOperationException($"Invalid array length: {seg} (the '#' length marker was removed from TOON)");
        }

        // Spec §6: length is a non-negative integer with no leading zeros; a single "0"
        // is the only canonical zero form. Nothing else, white space included, may stand
        // in the segment.
        if (content.Length == 0 || (content.Length > 1 && content[0] == '0') || content.Any(c => c < '0' || c > '9'))
        {
            throw new InvalidOperationException($"Invalid array length: {seg}");
        }

        // Spec §6: N has no upper bound. A length too large for int still forms a
        // header; its count simply cannot be met.
        if (!int.TryParse(content, NumberStyles.None, CultureInfo.InvariantCulture, out int length))
        {
            length = int.MaxValue;
        }

        return new BracketParseResult
        {
            Length = length,
            Delimiter = delimiter,
            HasLengthMarker = hasLengthMarker,
            IsKeyedTabular = isKeyedTabular
        };
    }

    /// <summary>
    /// Finds the close brace matching the open brace at <paramref name="openBraceIndex"/>,
    /// tracking nesting depth (and ignoring braces inside quoted key
    /// segments) so a nested field group's own close brace isn't mistaken
    /// for the outer group's.
    /// </summary>
    /// <returns>The index of the matching close brace, or -1 if unbalanced.</returns>
    private static int FindMatchingCloseBrace(string content, int openBraceIndex)
    {
        int depth = 0;
        bool inQuotes = false;

        for (int i = openBraceIndex; i < content.Length; i++)
        {
            char c = content[i];

            // An escaped character inside quotes (e.g. \" in a column name) neither
            // closes the quoted span nor counts as a brace.
            if (inQuotes && c == Constants.Backslash)
            {
                i++;
                continue;
            }

            if (c == Constants.DoubleQuote)
            {
                inQuotes = !inQuotes;
                continue;
            }

            if (inQuotes)
                continue;

            if (c == Constants.OpenBrace)
            {
                depth++;
            }
            else if (c == Constants.CloseBrace)
            {
                depth--;
                if (depth == 0)
                    return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// Recognizes the field list this library wrote under a tab or pipe delimiter before
    /// it followed spec §6: commas throughout, with no tab or pipe outside quotes.
    /// </summary>
    private static bool IsLegacyCommaFieldList(string fieldList, char delimiter) =>
        delimiter != Constants.Comma &&
        FindUnquotedChar(fieldList, Constants.Comma) != -1 &&
        FindUnquotedChar(fieldList, Constants.Tab) == -1 &&
        FindUnquotedChar(fieldList, Constants.Pipe) == -1;

    /// <summary>
    /// Parses a tabular header's field list (spec §9.3/§9.5), including
    /// any nested field groups (v4.0.0 RFC #46, e.g. "customer{name,country}").
    /// Every list needs at least one entry, and no entry may be empty.
    /// </summary>
    private static TabularField[] ParseFieldList(string content, char delimiter, bool strict, bool legacyCompatibility)
    {
        var segments = SplitTopLevelFieldSegments(content, delimiter, legacyCompatibility);
        if (segments.Length == 0)
        {
            throw new InvalidOperationException("Empty field list");
        }

        var fields = new TabularField[segments.Length];
        var names = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < segments.Length; i++)
        {
            fields[i] = ParseFieldSegment(segments[i], delimiter, strict, legacyCompatibility);

            // Spec §14.2: a name may appear once per list. Non-strict: the last one wins.
            if (!names.Add(fields[i].Name) && strict)
            {
                throw new InvalidOperationException($"Duplicate field name: {fields[i].Name}");
            }
        }
        return fields;
    }

    /// <summary>
    /// Parses one field-list segment into a leaf field or a nested field
    /// group.
    /// </summary>
    private static TabularField ParseFieldSegment(string segment, char delimiter, bool strict, bool legacyCompatibility)
    {
        string trimmed = StringUtils.TrimToken(segment, legacyCompatibility);
        if (trimmed.Length == 0)
        {
            throw new InvalidOperationException("Empty field entry in a field list");
        }

        int braceStart = FindUnquotedChar(trimmed, Constants.OpenBrace);

        if (braceStart == -1)
        {
            return new TabularField { Name = ParseFieldName(trimmed, delimiter, legacyCompatibility), Children = null };
        }

        // Spec §6: a group follows its name directly, with no white space, and ends the entry.
        if (braceStart == 0 ||
            trimmed[braceStart - 1] == Constants.Space ||
            trimmed[braceStart - 1] == Constants.Tab ||
            FindMatchingCloseBrace(trimmed, braceStart) != trimmed.Length - 1)
        {
            throw new InvalidOperationException($"Malformed nested field group: {segment}");
        }

        string namePart = trimmed.Substring(0, braceStart);
        string innerContent = trimmed.Substring(braceStart + 1, trimmed.Length - braceStart - 2);

        return new TabularField
        {
            Name = ParseFieldName(namePart, delimiter, legacyCompatibility),
            Children = ParseFieldList(innerContent, delimiter, strict, legacyCompatibility)
        };
    }

    /// <summary>
    /// Parses one field name. Spec §6: a field list holding an unquoted delimiter other
    /// than the bracket's is a syntax error. The bracket's own has already split the list.
    /// </summary>
    private static string ParseFieldName(string name, char delimiter, bool legacyCompatibility)
    {
        if (FindUnquotedChar(name, Constants.Comma) != -1 ||
            FindUnquotedChar(name, Constants.Tab) != -1 ||
            FindUnquotedChar(name, Constants.Pipe) != -1)
        {
            throw new InvalidOperationException(
                $"A field list may use only the delimiter its bracket segment declares ('{(delimiter == Constants.Tab ? "\\t" : delimiter.ToString())}'): {name}");
        }

        return ParseStringLiteral(name, legacyCompatibility);
    }

    /// <summary>
    /// Splits a field list on its top-level delimiters, respecting quoted
    /// segments and nested brace groups (so a nested field group's own
    /// delimiters don't split it apart).
    /// </summary>
    private static string[] SplitTopLevelFieldSegments(string content, char delimiter, bool legacyCompatibility)
    {
        var values = new List<string>();
        var current = new System.Text.StringBuilder();
        bool inQuotes = false;
        int braceDepth = 0;
        int i = 0;

        while (i < content.Length)
        {
            char c = content[i];

            if (c == Constants.Backslash && i + 1 < content.Length && inQuotes)
            {
                current.Append(c);
                current.Append(content[i + 1]);
                i += 2;
                continue;
            }

            if (c == Constants.DoubleQuote)
            {
                inQuotes = !inQuotes;
                current.Append(c);
                i++;
                continue;
            }

            if (!inQuotes && c == Constants.OpenBrace)
            {
                braceDepth++;
                current.Append(c);
                i++;
                continue;
            }

            if (!inQuotes && c == Constants.CloseBrace)
            {
                braceDepth--;
                current.Append(c);
                i++;
                continue;
            }

            if (!inQuotes && braceDepth == 0 && c == delimiter)
            {
                values.Add(StringUtils.TrimToken(current.ToString(), legacyCompatibility));
                current.Clear();
                i++;
                continue;
            }

            current.Append(c);
            i++;
        }

        if (current.Length > 0 || values.Count > 0)
        {
            values.Add(StringUtils.TrimToken(current.ToString(), legacyCompatibility));
        }

        return values.ToArray();
    }

    /// <summary>
    /// Parses delimited values, respecting quoted strings.
    /// </summary>
    public static string[] ParseDelimitedValues(string input, char delimiter, bool legacyCompatibility = false)
    {
        var values = new List<string>();
        var current = new System.Text.StringBuilder();
        bool inQuotes = false;
        int i = 0;

        while (i < input.Length)
        {
            char c = input[i];

            if (c == Constants.Backslash && i + 1 < input.Length && inQuotes)
            {
                // Escape sequence in quoted string
                current.Append(c);
                current.Append(input[i + 1]);
                i += 2;
                continue;
            }

            if (c == Constants.DoubleQuote)
            {
                inQuotes = !inQuotes;
                current.Append(c);
                i++;
                continue;
            }

            if (c == delimiter && !inQuotes)
            {
                values.Add(StringUtils.TrimToken(current.ToString(), legacyCompatibility));
                current.Clear();
                i++;
                continue;
            }

            current.Append(c);
            i++;
        }

        // Add last value
        if (current.Length > 0 || values.Count > 0)
        {
            values.Add(StringUtils.TrimToken(current.ToString(), legacyCompatibility));
        }

        return values.ToArray();
    }

    /// <summary>
    /// Maps the values of an inline array or a row to JsonElement primitives. Spec §4 and
    /// §9.3: the empty-array token does not apply here, so "[]" is the string.
    /// </summary>
    public static JsonElement[] MapRowValuesToPrimitives(string[] values)
    {
        return values.Select(v => v == "[]"
            ? JsonDocument.Parse("\"[]\"").RootElement
            : LiteralUtils.ParsePrimitiveToken(v)).ToArray();
    }

    /// <summary>
    /// Parses a string literal, handling quotes and escaping.
    /// </summary>
    public static string ParseStringLiteral(string token, bool legacyCompatibility = false)
    {
        string trimmed = StringUtils.TrimToken(token, legacyCompatibility);

        if (StringUtils.StartsWith(trimmed, Constants.DoubleQuote))
        {
            // Find the closing quote, accounting for escaped quotes
            int closingQuoteIndex = StringUtils.FindClosingQuote(trimmed, 0);

            if (closingQuoteIndex == -1)
            {
                throw new InvalidOperationException("Unterminated string: missing closing quote");
            }

            if (closingQuoteIndex != trimmed.Length - 1)
            {
                throw new InvalidOperationException("Unexpected characters after closing quote");
            }

#if NETSTANDARD2_0
            string content = trimmed.Substring(1, closingQuoteIndex - 1);
#else
            string content = trimmed[1..closingQuoteIndex];
#endif
            return StringUtils.UnescapeString($"\"{content}\"");
        }

        return trimmed;
    }

    /// <summary>
    /// Result of parsing a key.
    /// </summary>
    public class KeyParseResult
    {
#if NETSTANDARD2_0
    public string Key { get; set; }
    public int End { get; set; }
#else
    public required string Key { get; set; }
    public required int End { get; set; }
#endif
    }

    /// <summary>
    /// Parses a key token: the text from <paramref name="start"/> to the first unquoted
    /// colon (spec §5.2, §7.4). A token that starts with a quote must be a complete quoted
    /// string; any other token is the key as written.
    /// </summary>
    public static KeyParseResult ParseKeyToken(string content, int start, bool legacyCompatibility = false)
    {
        string rest = content.Substring(start);
        int colon = FindUnquotedChar(rest, Constants.Colon);
        if (colon == -1)
        {
            throw new InvalidOperationException(
                StringUtils.StartsWith(rest, Constants.DoubleQuote) && StringUtils.FindClosingQuote(rest, 0) == -1
                    ? "Unterminated quoted key"
                    : "Missing colon after key");
        }

        return new KeyParseResult
        {
            Key = ParseStringLiteral(rest.Substring(0, colon), legacyCompatibility),
            End = start + colon + 1
        };
    }

    /// <summary>
    /// Checks if content represents an array header after a hyphen. Only spaces are skipped
    /// before the bracket (broader white space under <paramref name="legacyCompatibility"/>).
    /// </summary>
    public static bool IsArrayHeaderAfterHyphen(string content, bool legacyCompatibility = false)
    {
        string trimmed = StringUtils.TrimToken(content, legacyCompatibility);
        return StringUtils.StartsWith(trimmed, Constants.OpenBracket) && FindUnquotedChar(content, Constants.Colon) != -1;
    }

    /// <summary>
    /// Checks if content represents an object first field after a hyphen.
    /// </summary>
    public static bool IsObjectFirstFieldAfterHyphen(string content)
    {
        return FindUnquotedChar(content, Constants.Colon) != -1;
    }

    /// <summary>
    /// Checks whether content contains a colon outside of any quoted
    /// segment. Used for keyed-tabular entry-row line classification
    /// (spec §9.5: "every line at entry depth containing an unquoted
    /// colon is an entry row").
    /// </summary>
    public static bool HasUnquotedColon(string content)
    {
        return FindUnquotedChar(content, Constants.Colon) != -1;
    }

    /// <summary>
    /// Says whether a line at row depth is a row of a table (spec §9.3): it has no unquoted
    /// colon, or the table's delimiter comes before the first one. Any other line, such as
    /// "key: value", ends the table.
    /// </summary>
    public static bool IsTabularRow(string content, char delimiter)
    {
        int colon = FindUnquotedChar(content, Constants.Colon);
        if (colon == -1)
            return true;

        int firstDelimiter = FindUnquotedChar(content, delimiter);
        return firstDelimiter != -1 && firstDelimiter < colon;
    }

    /// <summary>
    /// Finds an unquoted character in the content.
    /// </summary>
    private static int FindUnquotedChar(string content, char target)
    {
        bool inQuotes = false;
        
        for (int i = 0; i < content.Length; i++)
        {
            char c = content[i];
            
            if (c == Constants.DoubleQuote)
            {
                inQuotes = !inQuotes;
            }
            else if (c == target && !inQuotes)
            {
                return i;
            }
            else if (c == Constants.Backslash && inQuotes && i + 1 < content.Length)
            {
                i++; // Skip escaped character
            }
        }
        
        return -1;
    }
}