using System.Text.Json;
using ToonFormat.Shared;

namespace ToonFormat.Decode;

/// <summary>
/// Main decoder class for converting TOON format strings to JsonElement values.
/// </summary>
internal static class ToonDecoder
{
    /// <summary>
    /// Decodes a TOON format string to a JsonElement.
    /// </summary>
    /// <param name="input">The TOON format string to decode.</param>
    /// <param name="options">Decoding options.</param>
    /// <returns>The decoded JsonElement.</returns>
    public static JsonElement DecodeValue(string input, DecodeOptions options)
    {
        var scanResult = ToonScanner.ToParsedLines(input, options.Indent, options.Strict);

        if (scanResult.Lines.Length == 0)
        {
            // Spec §5: an empty document decodes to an empty object.
            return JsonDocument.Parse("{}").RootElement;
        }

        // Spec §5, §8: no scope encloses the first line, so it cannot be indented. No
        // non-strict recovery applies to the root.
        if (scanResult.Lines[0].Depth > 0)
        {
            throw new InvalidOperationException(
                $"Line {scanResult.Lines[0].LineNumber}: the first line of a document cannot be indented");
        }

        var cursor = new LineCursor(scanResult.Lines, scanResult.BlankLines);
        var result = DecodeValueFromLines(cursor, options);

        // Spec §5, §8, §14.2: every decode step stops at the first line that is not part of
        // its scope. A line that no enclosing scope takes either belongs to nothing (an
        // over-indented line, a depth jump, or content after a completed root), which is an
        // error in both modes rather than something to drop.
        if (!cursor.AtEnd)
        {
            var unexpected = cursor.Peek()!;
            throw new InvalidOperationException(
                $"Line {unexpected.LineNumber}: unexpected content at this indentation level " +
                "(invalid indentation depth jump, over-indented line, or trailing content after a completed value)");
        }

        return result;
    }

    /// <summary>
    /// Decodes a value from parsed lines.
    /// </summary>
    private static JsonElement DecodeValueFromLines(LineCursor cursor, DecodeOptions options)
    {
        var first = cursor.Peek();
        if (first == null)
        {
            throw new InvalidOperationException("No content to decode");
        }

        // Check for root array (or root keyed-tabular object, spec §9.5,
        // which reuses the same "[...]{...}:" header shape but decodes
        // to an object rather than an array).
        if (ToonParser.IsArrayHeaderAfterHyphen(first.Content, options.LegacyCompatibility))
        {
            var headerInfo = ToonParser.ParseArrayHeaderLine(first.Content, Constants.DefaultDelimiter, options.Strict, options.LegacyCompatibility, options.AcceptLegacyToonDotNetFormats);
            if (headerInfo != null)
            {
                cursor.Advance(); // Move past the header line
                return headerInfo.Header.IsKeyedTabular
                    ? DecodeKeyedTabularObject(headerInfo.Header, cursor, 0, options)
                    : DecodeArrayFromHeader(headerInfo.Header, headerInfo.InlineValues, cursor, 0, options);
            }
        }

        // Check for single primitive value
        if (cursor.Length == 1 && !ToonParser.HasUnquotedColon(first.Content))
        {
            cursor.Advance();
            return LiteralUtils.ParsePrimitiveToken(first.Content, options.LegacyCompatibility);
        }

        // Default to object
        return DecodeObject(cursor, 0, options);
    }

    /// <summary>
    /// Decodes an object from the cursor.
    /// </summary>
    private static JsonElement DecodeObject(LineCursor cursor, int baseDepth, DecodeOptions options)
    {
        var properties = new Dictionary<string, JsonElement>();

        // Detect the actual depth of the first field (may differ from baseDepth in nested structures)
        int? computedDepth = null;

        while (!cursor.AtEnd)
        {
            var line = cursor.Peek();
            if (line == null || line.Depth < baseDepth)
                break;

            if (computedDepth == null && line.Depth >= baseDepth)
            {
                computedDepth = line.Depth;
            }

            if (line.Depth == computedDepth)
            {
                var (key, value) = DecodeKeyValuePair(line, cursor, computedDepth.Value, options);

                if (options.Strict)
                {
                    ValidationUtils.AssertNoDuplicateKey(properties.ContainsKey(key), key);
                }

                properties[key] = value;
            }
            else
            {
                // Different depth (shallower or deeper) - stop object parsing
                break;
            }
        }

        return JsonDocument.Parse(JsonSerializer.Serialize(properties)).RootElement;
    }

    /// <summary>
    /// Decodes a key-value pair from a line.
    /// </summary>
    private static (string key, JsonElement value) DecodeKeyValuePair(ParsedLine line, LineCursor cursor, int baseDepth, DecodeOptions options)
    {
        cursor.Advance(); // Consume the line

        var result = DecodeKeyValue(line.Content, cursor, baseDepth, options);
        return (result.Key, result.Value);
    }

    /// <summary>
    /// Decodes key-value content.
    /// </summary>
    private static (string Key, JsonElement Value, int FollowDepth) DecodeKeyValue(string content, LineCursor cursor, int baseDepth, DecodeOptions options, bool isListItemFirstField = false)
    {
        // Check for array header first (before parsing key). Also covers
        // a keyed-tabular field header (spec §9.5), which reuses the same
        // header shape but decodes to an object, not an array.
        var arrayHeader = ToonParser.ParseArrayHeaderLine(content, Constants.DefaultDelimiter, options.Strict, options.LegacyCompatibility, options.AcceptLegacyToonDotNetFormats);
        if (arrayHeader != null)
        {
            // Spec §6: a keyless header may stand only at the root or as a list item, and
            // both are handled before this point.
            if (arrayHeader.Header.Key == null)
            {
                throw new InvalidOperationException($"A header without a key cannot be an object field: {content}");
            }

            var value = arrayHeader.Header.IsKeyedTabular
                ? DecodeKeyedTabularObject(arrayHeader.Header, cursor, baseDepth, options)
                : DecodeArrayFromHeader(arrayHeader.Header, arrayHeader.InlineValues, cursor, baseDepth, options);
            // After the field, subsequent sibling fields are at baseDepth + 1 (where this field's content is)
            return (arrayHeader.Header.Key, value, baseDepth + 1);
        }

        // Parse regular key-value
        var keyResult = ToonParser.ParseKeyToken(content, 0, options.LegacyCompatibility);
    string valueContent;
#if NETSTANDARD2_0
    valueContent = StringUtils.TrimToken(content.Substring(keyResult.End), options.LegacyCompatibility);
#else
    valueContent = StringUtils.TrimToken(content[keyResult.End..], options.LegacyCompatibility);
#endif

        JsonElement parsedValue;
        int followDepth = baseDepth;

        // Empty only: a value made of other white space (NBSP, a tab) is content.
        if (valueContent.Length == 0)
        {
            // Value on next line(s) or empty.
            // Spec §10: a first field on a "- " line stands one level below the hyphen,
            // so the content of an object it opens is TWO levels below; lines one level
            // below are its siblings. (Arrays in this position have their own depth
            // handling and do not come through here.)
            int nestedDepth = baseDepth + (isListItemFirstField ? 2 : 1);
            AdoptJumpedDepth(cursor, nestedDepth, options);
            if (cursor.HasMoreAtDepth(nestedDepth))
            {
                // Nested content
                parsedValue = DecodeObject(cursor, nestedDepth, options);
                followDepth = nestedDepth;
            }
            else
            {
                // Empty object
                parsedValue = JsonDocument.Parse("{}").RootElement;
            }
        }
        else
        {
            // Inline primitive value
            parsedValue = LiteralUtils.ParsePrimitiveToken(valueContent, options.LegacyCompatibility);
        }

        return (keyResult.Key, parsedValue, followDepth);
    }

    /// <summary>
    /// Where a scope opens with content depth <paramref name="contentDepth"/>, applies the
    /// non-strict depth-jump recovery of spec §14.4 (5). Strict mode never recovers, so a deeper
    /// first line is left for the scope rules to reject. It is not called where a field opens no
    /// scope (<c>- a: 1</c>), so a deeper line after that stays over-indented.
    /// </summary>
    private static void AdoptJumpedDepth(LineCursor cursor, int contentDepth, DecodeOptions options)
    {
        if (!options.Strict)
        {
            cursor.AdoptJumpedDepth(contentDepth);
        }
    }

    /// <summary>
    /// Decodes an array from header information.
    /// </summary>
    private static JsonElement DecodeArrayFromHeader(ArrayHeaderInfo header, JsonElement[]? inlineValues, LineCursor cursor, int baseDepth, DecodeOptions options, bool shallowFirstField = false)
    {
        // Handle inline values
        if (inlineValues != null)
        {
            if (options.Strict)
            {
                ValidationUtils.AssertExpectedCount(header.Length, inlineValues.Length, "inline values");
            }

            return JsonDocument.Parse(JsonSerializer.Serialize(inlineValues)).RootElement;
        }

        AdoptJumpedDepth(cursor, baseDepth + 1, options);

        // Spec §12: the span that may hold no blank line starts at the first item or
        // row, not at the header.
        int? firstLine = cursor.Peek()?.LineNumber;

        // Handle tabular arrays (with fields)
        // A first-field array at the shallow depth (legacy shapes 4 and 5) shares its depth with the
        // object's other fields, so only the declared count says where it ends.
        int? limit = shallowFirstField ? header.Length : null;
        JsonElement result = header.Fields != null
            ? DecodeTabularArray(header, cursor, baseDepth, options, limit)
            : DecodeListArray(header, cursor, baseDepth, options, limit);

        if (options.Strict && firstLine != null)
        {
            // Spec §12: a blank line anywhere from the first item or row to the last
            // line consumed for this scope is a strict-mode error.
            int endLine = cursor.Current()?.LineNumber ?? int.MaxValue;
            ValidationUtils.ValidateNoBlankLinesInRange(cursor.BlankLines.ToList(), firstLine.Value, endLine);
        }

        return result;
    }

    /// <summary>
    /// Decodes a keyed-tabular object (spec §9.5, v4.0.0 RFC #57): a
    /// header using the keyed-seg bracket grammar ("[N:delim?]{fields}:")
    /// whose entry rows each carry their own key, unlike a positional
    /// tabular array (§9.3). Reuses <see cref="BuildTabularRowElement"/>
    /// for the per-entry cell-to-field walk, since an entry row's value
    /// portion decodes exactly like a §9.3 tabular row. Like a table, the
    /// scope is read to its end whatever N says; N is only checked, and only
    /// in strict mode (§14.4). The width of each entry row is checked in both
    /// modes (§14.1), and a line at entry depth without a colon is an error
    /// in both modes (§9.5).
    /// </summary>
    private static JsonElement DecodeKeyedTabularObject(ArrayHeaderInfo header, LineCursor cursor, int baseDepth, DecodeOptions options)
    {
        AdoptJumpedDepth(cursor, baseDepth + 1, options);
        int? firstLine = cursor.Peek()?.LineNumber;

        var entries = new Dictionary<string, JsonElement>();
        int expectedDepth = baseDepth + 1;
        int leafFieldCount = CountLeafFields(header.Fields!);

        while (cursor.HasMoreAtDepth(expectedDepth))
        {
            var line = cursor.PeekAtDepth(expectedDepth);
            if (line == null)
                break;

            // Spec §9.5 (authoritative line classification at entry
            // depth): every line at entry depth containing an unquoted
            // colon is an entry row. Unlike §9.3 tabular rows, the
            // colon-before-delimiter disambiguation does NOT apply — a
            // keyed scope ends only on depth decrease or end of input.
            if (!ToonParser.HasUnquotedColon(line.Content))
            {
                throw new InvalidOperationException($"Line {line.LineNumber}: expected a keyed tabular entry row (\"key: values\")");
            }

            cursor.Advance();

            var keyResult = ToonParser.ParseKeyToken(line.Content, 0, options.LegacyCompatibility);
#if NETSTANDARD2_0
            string cellsContent = StringUtils.TrimToken(line.Content.Substring(keyResult.End), options.LegacyCompatibility);
#else
            string cellsContent = StringUtils.TrimToken(line.Content[keyResult.End..], options.LegacyCompatibility);
#endif

            var values = ToonParser.ParseDelimitedValues(cellsContent, header.Delimiter, options.LegacyCompatibility);
            var primitives = ToonParser.MapRowValuesToPrimitives(values);

            // Spec §9.5, §14.1: each entry row's cell count equals the leaf-field count, in both modes.
            ValidationUtils.AssertExpectedCount(leafFieldCount, primitives.Length, "keyed tabular entry cells");
            if (options.Strict)
            {
                ValidationUtils.AssertNoDuplicateKey(entries.ContainsKey(keyResult.Key), keyResult.Key);
            }

            int cellIndex = 0;
            entries[keyResult.Key] = BuildTabularRowElement(header.Fields!, primitives, ref cellIndex);
        }

        if (options.Strict)
        {
            // Spec §9.5: strict mode MUST enforce the entry-row count
            // equals the declared entry count N.
            ValidationUtils.AssertExpectedCount(header.Length, entries.Count, "keyed tabular entries");

            if (firstLine != null)
            {
                int endLine = cursor.Current()?.LineNumber ?? int.MaxValue;
                ValidationUtils.ValidateNoBlankLinesInRange(cursor.BlankLines.ToList(), firstLine.Value, endLine);
            }
        }

        return JsonDocument.Parse(JsonSerializer.Serialize(entries)).RootElement;
    }

    /// <summary>
    /// Decodes a tabular array (spec §9.3). A table is a scope, not a count: it ends at a
    /// shallower or deeper line, at the first line at row depth that is not a row, or at
    /// the end of input. The declared length is only checked, and only in strict mode
    /// (§14.4); the width of each row is checked in both modes (§14.1).
    /// </summary>
    private static JsonElement DecodeTabularArray(ArrayHeaderInfo header, LineCursor cursor, int baseDepth, DecodeOptions options, int? limit = null)
    {
        var rows = new List<JsonElement>();
        int rowDepth = baseDepth + 1;
        int leafFieldCount = CountLeafFields(header.Fields!);

        for (var line = cursor.PeekAtDepth(rowDepth);
             line != null && (limit == null || rows.Count < limit) && ToonParser.IsTabularRow(line.Content, header.Delimiter);
             line = cursor.PeekAtDepth(rowDepth))
        {
            cursor.Advance();

            var values = ToonParser.ParseDelimitedValues(line.Content, header.Delimiter, options.LegacyCompatibility);
            var primitives = ToonParser.MapRowValuesToPrimitives(values);

            // The leaf-field count runs depth-first, pre-order across any nested field
            // groups, not just over the top-level fields.
            ValidationUtils.AssertExpectedCount(leafFieldCount, primitives.Length, "tabular row cells");

            int cellIndex = 0;
            rows.Add(BuildTabularRowElement(header.Fields!, primitives, ref cellIndex));
        }

        if (options.Strict)
        {
            ValidationUtils.AssertExpectedCount(header.Length, rows.Count, "tabular rows");
        }

        return JsonDocument.Parse(JsonSerializer.Serialize(rows)).RootElement;
    }

    /// <summary>
    /// Counts the leaf fields in a tabular field list, walking any nested
    /// field groups (spec §9.3, v4.0.0 RFC #46) depth-first.
    /// </summary>
    private static int CountLeafFields(TabularField[] fields)
    {
        int count = 0;
        foreach (var field in fields)
        {
            count += field.Children == null || field.Children.Length == 0
                ? 1
                : CountLeafFields(field.Children);
        }
        return count;
    }

    /// <summary>
    /// Builds one decoded tabular row by walking the field list
    /// depth-first, pre-order: a leaf field consumes the next cell, and a
    /// nested field group materializes a nested object from its own
    /// subfields, applied recursively (spec §9.3).
    /// </summary>
    private static JsonElement BuildTabularRowElement(TabularField[] fields, JsonElement[] cells, ref int cellIndex)
    {
        var row = new Dictionary<string, JsonElement>();

        foreach (var field in fields)
        {
            if (field.Children == null || field.Children.Length == 0)
            {
                row[field.Name] = cellIndex < cells.Length
                    ? cells[cellIndex]
                    : JsonDocument.Parse("null").RootElement;
                cellIndex++;
            }
            else
            {
                row[field.Name] = BuildTabularRowElement(field.Children, cells, ref cellIndex);
            }
        }

        return JsonDocument.Parse(JsonSerializer.Serialize(row)).RootElement;
    }

    /// <summary>
    /// Decodes a list-form array (spec §9.4). A list is a scope, not a count: it ends at a
    /// shallower line, at the first line at item depth that is not a list item, or at the
    /// end of input. The declared length is only checked, and only in strict mode (§14.4).
    /// </summary>
    private static JsonElement DecodeListArray(ArrayHeaderInfo header, LineCursor cursor, int baseDepth, DecodeOptions options, int? limit = null)
    {
        var items = new List<JsonElement>();
        int itemDepth = baseDepth + 1;

        for (var line = cursor.PeekAtDepth(itemDepth); line != null && (limit == null || items.Count < limit); line = cursor.PeekAtDepth(itemDepth))
        {
            // A bare "-" is an empty-object item (spec §10); it is how this library's
            // encoder writes one, so it has no "- " prefix to match.
            if (line.Content.Length == 1 && line.Content[0] == Constants.ListItemMarker)
            {
                cursor.Advance();
                items.Add(JsonDocument.Parse("{}").RootElement);
            }
            // Ordinal: the culture-sensitive overload misses "- " when a combining mark
            // follows it.
            else if (line.Content.StartsWith(Constants.ListItemPrefix, StringComparison.Ordinal))
            {
                cursor.Advance();
                items.Add(DecodeListItem(line, cursor, itemDepth, options));
            }
            // LegacyCompatibility preserves this codebase's old tolerance of a line without
            // "- " as a bare primitive item, as far as the declared count.
            else if (options.LegacyCompatibility && items.Count < header.Length)
            {
                cursor.Advance();
                items.Add(LiteralUtils.ParsePrimitiveToken(line.Content, options.LegacyCompatibility));
            }
            // Spec §14.2: a scalar line inside an array scope is an error in both modes.
            else if (!options.LegacyCompatibility && !ToonParser.HasUnquotedColon(line.Content))
            {
                throw new InvalidOperationException(
                    $"Line {line.LineNumber}: misplaced scalar — list items must start with \"- \"");
            }
            // Anything else ends the list. Whoever encloses it takes the line or rejects it.
            else
            {
                break;
            }

            // Whatever the item opened has been read, so a deeper line belongs to nothing (§8).
            var next = cursor.Peek();
            if (next != null && next.Depth > itemDepth)
            {
                throw new InvalidOperationException(
                    $"Line {next.LineNumber}: over-indented line; nothing above it opens a scope at this depth");
            }
        }

        if (options.Strict)
        {
            ValidationUtils.AssertExpectedCount(header.Length, items.Count, "list items");
        }

        return JsonDocument.Parse(JsonSerializer.Serialize(items)).RootElement;
    }

    /// <summary>
    /// Says whether the items or rows of an array that is the first field of a list-item object
    /// stand at itemDepth+1, where this library used to write them, instead of itemDepth+2 where
    /// spec §10 puts them (TOON_V4_4.md decision 2, shapes 4 and 5): the array has nothing at
    /// itemDepth+2, and its next line, at itemDepth+1, looks like what it holds, an item
    /// (<c>- x</c>) for a list and a row for a table. A count of zero declares nothing to read.
    /// With <see cref="DecodeOptions.AcceptLegacyToonDotNetFormats"/> the array is read that way;
    /// without it the document is rejected.
    /// </summary>
    private static bool LooksShallowFirstFieldArray(ArrayHeaderParseResult first, LineCursor cursor, int itemDepth)
    {
        var header = first.Header;
        if (first.InlineValues != null || header.Length < 1 || cursor.PeekAtDepth(itemDepth + 2) != null)
        {
            return false;
        }

        var next = cursor.PeekAtDepth(itemDepth + 1);
        if (next == null)
        {
            return false;
        }

        if (header.Fields == null)
        {
            return next.Content.Length == 1 && next.Content[0] == Constants.ListItemMarker
                || next.Content.StartsWith(Constants.ListItemPrefix, StringComparison.Ordinal);
        }

        // An encoder quotes a value that has a colon or starts with "- ", so a row it wrote has
        // no unquoted colon and is not an item. A line with one is the object's next field.
        return !ToonParser.HasUnquotedColon(next.Content)
            && !next.Content.StartsWith(Constants.ListItemPrefix, StringComparison.Ordinal)
            && next.Content != "-";
    }

    /// <summary>
    /// Decodes the item on a "- " line, together with any scope it opens.
    /// </summary>
    private static JsonElement DecodeListItem(ParsedLine line, LineCursor cursor, int itemDepth, DecodeOptions options)
    {
#if NETSTANDARD2_0
        string itemContent = line.Content.Substring(Constants.ListItemPrefix.Length);
#else
        string itemContent = line.Content[Constants.ListItemPrefix.Length..];
#endif

        // Check for nested object or array
        if (ToonParser.IsArrayHeaderAfterHyphen(itemContent, options.LegacyCompatibility))
        {
            // Spec §6: absence of a delimiter suffix means comma,
            // never inherited from the parent array's delimiter.
            var nestedHeader = ToonParser.ParseArrayHeaderLine(itemContent, Constants.DefaultDelimiter, options.Strict, options.LegacyCompatibility, options.AcceptLegacyToonDotNetFormats);
            if (nestedHeader != null)
            {
                // Spec §6: a keyless header may carry a field list only at the
                // document root. This library used to write the tabular (not the
                // keyed) form here, so that one is readable on request.
                if (nestedHeader.Header.Fields != null &&
                    (nestedHeader.Header.IsKeyedTabular || !options.AcceptLegacyToonDotNetFormats))
                {
                    throw new InvalidOperationException(
                        $"Line {line.LineNumber}: a header without a key may have a field list only at the root of a document: {itemContent}");
                }

                return DecodeArrayFromHeader(nestedHeader.Header, nestedHeader.InlineValues, cursor, itemDepth, options);
            }
        }

        if (ToonParser.IsObjectFirstFieldAfterHyphen(itemContent))
        {
            // Object starting on this line. Spec §10: a first field on the hyphen line
            // stands at itemDepth+1, so what an array or keyed table opens there (items,
            // rows or entries) sits at itemDepth+2, clear of this object's remaining
            // fields (read below at itemDepth+1).
            var firstFieldHeader = ToonParser.ParseArrayHeaderLine(itemContent, Constants.DefaultDelimiter, options.Strict, options.LegacyCompatibility, options.AcceptLegacyToonDotNetFormats);
            string key;
            JsonElement value;

            if (firstFieldHeader != null && firstFieldHeader.Header.Key != null)
            {
                key = firstFieldHeader.Header.Key;
                if (firstFieldHeader.Header.IsKeyedTabular)
                {
                    value = DecodeKeyedTabularObject(firstFieldHeader.Header, cursor, itemDepth + 1, options);
                }
                else
                {
                    bool shallow = LooksShallowFirstFieldArray(firstFieldHeader, cursor, itemDepth);
                    if (shallow && !options.AcceptLegacyToonDotNetFormats)
                    {
                        // Reading the lines as the object's next fields would hand back different
                        // data in non-strict mode (an item "- id: 1" is a field named "- id").
                        throw new InvalidOperationException(
                            $"Line {line.LineNumber}: the items or rows of array '{key}' stand at depth {itemDepth + 1}, " +
                            $"but spec §10 puts them at depth {itemDepth + 2}. Set DecodeOptions.AcceptLegacyToonDotNetFormats " +
                            "to read a document written that way.");
                    }

                    value = DecodeArrayFromHeader(firstFieldHeader.Header, firstFieldHeader.InlineValues, cursor,
                        shallow ? itemDepth : itemDepth + 1, options, shallow);
                }
            }
            else
            {
                var result = DecodeKeyValue(itemContent, cursor, itemDepth, options, isListItemFirstField: true);
                key = result.Key;
                value = result.Value;
            }

            var objDict = new Dictionary<string, JsonElement> { [key] = value };

            // Check for more properties at the same depth
            while (cursor.HasMoreAtDepth(itemDepth + 1))
            {
                var nextLine = cursor.PeekAtDepth(itemDepth + 1);
                if (nextLine == null) break;

                var (nextKey, nextValue) = DecodeKeyValuePair(nextLine, cursor, itemDepth + 1, options);

                // Spec §14.3: the first field, on the hyphen line, is a sibling of the rest.
                if (options.Strict)
                {
                    ValidationUtils.AssertNoDuplicateKey(objDict.ContainsKey(nextKey), nextKey);
                }

                objDict[nextKey] = nextValue;
            }

            return JsonDocument.Parse(JsonSerializer.Serialize(objDict)).RootElement;
        }

        // Primitive value
        return LiteralUtils.ParsePrimitiveToken(itemContent, options.LegacyCompatibility);
    }
}
