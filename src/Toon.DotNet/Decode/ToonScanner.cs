namespace ToonFormat.Decode;

/// <summary>
/// Result of scanning TOON input lines.
/// </summary>
internal class ScanResult
{
    /// <summary>
    /// Parsed lines with content.
    /// </summary>
#if NETSTANDARD2_0
    public ParsedLine[] Lines { get; set; }
#else
    public required ParsedLine[] Lines { get; set; }
#endif

    /// <summary>
    /// Information about blank lines.
    /// </summary>
#if NETSTANDARD2_0
    public BlankLineInfo[] BlankLines { get; set; }
#else
    public required BlankLineInfo[] BlankLines { get; set; }
#endif
}

/// <summary>
/// Cursor for iterating through parsed lines during decoding.
/// </summary>
internal class LineCursor
{
    private readonly ParsedLine[] _lines;
    private int _index;
    private readonly BlankLineInfo[] _blankLines;

    /// <summary>
    /// Initializes a new LineCursor.
    /// </summary>
    /// <param name="lines">The parsed lines to iterate through.</param>
    /// <param name="blankLines">Information about blank lines.</param>
    public LineCursor(ParsedLine[] lines, BlankLineInfo[] blankLines)
    {
        _lines = lines;
        _index = 0;
        _blankLines = blankLines;
    }

    /// <summary>
    /// Gets information about blank lines.
    /// </summary>
    public BlankLineInfo[] BlankLines => _blankLines;

    /// <summary>
    /// Peeks at the current line without advancing the cursor.
    /// </summary>
    public ParsedLine? Peek()
    {
        return _index < _lines.Length ? _lines[_index] : null;
    }

    /// <summary>
    /// Peeks at the line after the current one without advancing the cursor.
    /// </summary>
    public ParsedLine? PeekNext()
    {
        return _index + 1 < _lines.Length ? _lines[_index + 1] : null;
    }

    /// <summary>
    /// Gets the current line and advances the cursor.
    /// </summary>
    public ParsedLine? Next()
    {
        return _index < _lines.Length ? _lines[_index++] : null;
    }

    /// <summary>
    /// Gets the previously read line.
    /// </summary>
    public ParsedLine? Current()
    {
        return _index > 0 ? _lines[_index - 1] : null;
    }

    /// <summary>
    /// Advances the cursor without returning a line.
    /// </summary>
    public void Advance()
    {
        _index++;
    }

    /// <summary>
    /// Checks if the cursor is at the end of the lines.
    /// </summary>
    public bool AtEnd => _index >= _lines.Length;

    /// <summary>
    /// Gets the total number of lines.
    /// </summary>
    public int Length => _lines.Length;

    /// <summary>
    /// Peeks at the current line if it's at the target depth.
    /// </summary>
    /// <param name="targetDepth">The depth to check for.</param>
    /// <returns>The line if it's at the target depth, null otherwise.</returns>
    public ParsedLine? PeekAtDepth(int targetDepth)
    {
        var line = Peek();
        if (line == null || line.Depth < targetDepth)
            return null;
        
        if (line.Depth == targetDepth)
            return line;
        
        return null;
    }

    /// <summary>
    /// Spec §14.4 (5), the non-strict depth-jump recovery. Called where a scope opens, with its
    /// content depth c. When the next line stands deeper, at m, then m becomes the content depth:
    /// every line from here to the first one shallower than c is moved m - c levels shallower, and a
    /// line among them shallower than m is an error.
    /// </summary>
    public void AdoptJumpedDepth(int contentDepth)
    {
        var first = Peek();
        if (first == null || first.Depth <= contentDepth)
            return;

        int adopted = first.Depth;
        int shift = adopted - contentDepth;
        for (int i = _index; i < _lines.Length && _lines[i].Depth >= contentDepth; i++)
        {
            if (_lines[i].Depth < adopted)
            {
                throw new InvalidOperationException(
                    $"Line {_lines[i].LineNumber}: a line below the depth adopted for this scope ({adopted}) but not below the scope");
            }

            _lines[i].Depth -= shift;
        }
    }

    /// <summary>
    /// Checks if there are more lines at the target depth.
    /// </summary>
    /// <param name="targetDepth">The depth to check for.</param>
    /// <returns>True if there are more lines at the target depth.</returns>
    public bool HasMoreAtDepth(int targetDepth)
    {
        return PeekAtDepth(targetDepth) != null;
    }
}

/// <summary>
/// Scanner for parsing TOON input into structured lines.
/// </summary>
internal static class ToonScanner
{
    /// <summary>
    /// Parses TOON input text into structured lines.
    /// </summary>
    /// <param name="source">The TOON input text.</param>
    /// <param name="indentSize">The number of spaces per indentation level.</param>
    /// <param name="strict">Whether to enforce strict validation.</param>
    /// <returns>Scan result with parsed lines and blank line information.</returns>
    public static ScanResult ToParsedLines(string source, int indentSize, bool strict)
    {
        // Spec §12 fixes the order of line preparation: byte-order mark, line split and
        // CR, trailing spaces, comment lines, blank lines. Whitespace here means SP and
        // HTAB only (§1.2), never the host's wider definition.

        // Exactly one U+FEFF at the very start is a byte-order mark; anywhere else it is content.
        if (source.Length > 0 && source[0] == Constants.ByteOrderMark)
        {
            source = source.Substring(1);
        }

        if (source.Length == 0)
        {
            return new ScanResult
            {
                Lines = Array.Empty<ParsedLine>(),
                BlankLines = Array.Empty<BlankLineInfo>()
            };
        }

        var lines = source.Split('\n');
        var parsed = new List<ParsedLine>();
        var blankLines = new List<BlankLineInfo>();

        for (int i = 0; i < lines.Length; i++)
        {
            string raw = lines[i];

            // A single CR before the LF belongs to the line ending; any other CR is content.
            if (raw.Length > 0 && raw[raw.Length - 1] == Constants.CarriageReturn)
            {
#if NETSTANDARD2_0
                raw = raw.Substring(0, raw.Length - 1);
#else
                raw = raw[..^1];
#endif
            }

            // Trailing spaces go first, so "-   " is the bare empty-object marker. Tabs
            // stay: a trailing tab can be a delimiter.
            string line = raw.TrimEnd(Constants.Space);
            int lineNumber = i + 1;

            // Indentation is the leading run of spaces and tabs (measured before the strip,
            // so a blank line still reports how far it was indented).
            int indent = 0;
            int tabs = 0;
            while (indent < raw.Length && (raw[indent] == Constants.Space || raw[indent] == Constants.Tab))
            {
                if (raw[indent] == Constants.Tab)
                {
                    tabs++;
                }
                indent++;
            }

#if NETSTANDARD2_0
            string content = indent < line.Length ? line.Substring(indent) : string.Empty;
#else
            string content = indent < line.Length ? line[indent..] : string.Empty;
#endif

            // Spec §5.1: only spaces may precede the '#' of a comment line. Comments are
            // dropped entirely rather than tracked as parsed or blank lines.
            if (tabs == 0 && content.Length > 0 && content[0] == Constants.Hash)
            {
                continue;
            }

            // Every tab is one level, plus one for each full indentSize of spaces. Only
            // non-strict mode can see a tab here (spec §14.4); strict rejects it below.
            int depth = tabs + ComputeDepthFromIndent(indent - tabs, indentSize);

            // A line left empty is blank. A line holding tabs is not, unless the mode
            // is non-strict (spec §14.4).
            if (line.Length == 0 || (!strict && content.Length == 0))
            {
                blankLines.Add(new BlankLineInfo
                {
                    LineNumber = lineNumber,
                    Indent = indent,
                    Depth = depth
                });
                continue;
            }

            if (strict)
            {
                if (tabs > 0)
                {
                    throw new InvalidOperationException($"Line {lineNumber}: Tabs are not allowed in indentation. Use spaces only.");
                }

                if (indent % indentSize != 0)
                {
                    throw new InvalidOperationException($"Line {lineNumber}: Invalid indentation. Expected multiple of {indentSize} spaces, got {indent}.");
                }
            }

            parsed.Add(new ParsedLine
            {
                Raw = raw,
                Depth = depth,
                Indent = indent,
                Content = content,
                LineNumber = lineNumber
            });
        }

        return new ScanResult
        {
            Lines = parsed.ToArray(),
            BlankLines = blankLines.ToArray()
        };
    }

    /// <summary>
    /// Computes the depth level from the indent amount.
    /// </summary>
    /// <param name="indent">The number of spaces of indentation.</param>
    /// <param name="indentSize">The number of spaces per indentation level.</param>
    /// <returns>The computed depth level.</returns>
    private static int ComputeDepthFromIndent(int indent, int indentSize)
    {
        return indent / indentSize;
    }
}