using System.Globalization;
using System.Text.Json;

namespace ToonFormat.Shared;

/// <summary>
/// Utility methods for handling literal values in TOON format.
/// </summary>
internal static class LiteralUtils
{
    /// <summary>
    /// Parses a primitive token into a JsonElement.
    /// </summary>
    /// <param name="token">The token to parse.</param>
    /// <param name="legacyCompatibility">When true, trims the token with the pre-v4 broader-whitespace rule instead of spec §12's U+0020-only rule.</param>
    /// <returns>A JsonElement representing the parsed value.</returns>
    public static JsonElement ParsePrimitiveToken(string token, bool legacyCompatibility = false)
    {
        if (token == null)
            return JsonDocument.Parse("null").RootElement;

        // Spec §9.1: an empty token (e.g. between two delimiters) decodes to
        // an empty string, not null.
        if (token.Length == 0)
            return JsonDocument.Parse("\"\"").RootElement;

        string trimmed = StringUtils.TrimToken(token, legacyCompatibility);

        // Handle quoted strings - but validate they are properly quoted
        if (StringUtils.StartsWith(trimmed, Constants.DoubleQuote))
        {
            // Validate the string is properly terminated
            int closingQuote = StringUtils.FindClosingQuote(trimmed, 0);
            if (closingQuote == -1 || closingQuote != trimmed.Length - 1)
            {
                throw new InvalidOperationException($"Unterminated or invalid quoted string: {trimmed}");
            }
            
            string unescaped = StringUtils.UnescapeString(trimmed);
            return JsonDocument.Parse(JsonSerializer.Serialize(unescaped)).RootElement;
        }

        // Handle literals
        switch (trimmed)
        {
            case Constants.NullLiteral:
                return JsonDocument.Parse("null").RootElement;
            case Constants.TrueLiteral:
                return JsonDocument.Parse("true").RootElement;
            case Constants.FalseLiteral:
                return JsonDocument.Parse("false").RootElement;
            // Spec §4/§9.1: "[]" (root or object-field value position) decodes
            // as an empty array. Unquoted strings can never legally contain
            // "[" or "]" (§7.2 requires quoting), so this is unambiguous.
            case "[]":
                return JsonDocument.Parse("[]").RootElement;
        }

        // Try to parse as number
        if (TryParseNumber(trimmed, out JsonElement numberElement))
        {
            return numberElement;
        }

        // Default to string
        return JsonDocument.Parse(JsonSerializer.Serialize(trimmed)).RootElement;
    }

    /// <summary>
    /// Attempts to read a token as a number (spec §4, decision 4 of TOON_V4_4.md).
    /// </summary>
    /// <remarks>
    /// A token is a number only when it matches `-?(0|[1-9][0-9]*)(\.[0-9]+)?([eE][+-]?[0-9]+)?` in ASCII;
    /// `.5`, `1.`, `+1`, `Infinity`, `NaN`, `0x10`, `1_000` and non-ASCII digits are not, and the caller
    /// reads them as strings. A number keeps its value in the shortest form that round-trips (`1.5000` becomes
    /// `1.5`, `1e6` becomes `1000000`), unless that would change it: a token that does not fit a 64-bit
    /// integer or a finite double without losing digits (`99999999999999999999`, `1e999`) keeps its exact text.
    /// </remarks>
    private static bool TryParseNumber(string value, out JsonElement element)
    {
        if (!IsNumberToken(value, out bool isInteger))
        {
            element = default;
            return false;
        }

        string text = value;

        if (isInteger)
        {
            if (int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int intValue))
                text = intValue.ToString(CultureInfo.InvariantCulture);
            else if (long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long longValue))
                text = longValue.ToString(CultureInfo.InvariantCulture);
            // else: beyond a 64-bit integer, so the exact text stays.
        }
        else if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double doubleValue)
                 && !double.IsInfinity(doubleValue))
        {
            // Shortest round-trip text, taken only when it denotes the same number as the token.
            string shortest = doubleValue.ToString("R", CultureInfo.InvariantCulture);
            if (DenoteSameNumber(value, shortest))
                text = shortest;
        }

        element = JsonDocument.Parse(text).RootElement;
        return true;
    }

    /// <summary>
    /// Checks a token against the spec §4 grammar, ASCII only, and says whether it has neither fraction nor exponent.
    /// </summary>
    private static bool IsNumberToken(string value, out bool isInteger)
    {
        isInteger = false;
        int i = 0, n = value.Length;

        if (i < n && value[i] == '-')
            i++;

        if (i >= n)
            return false;

        if (value[i] == '0')
        {
            i++;
        }
        else if (value[i] >= '1' && value[i] <= '9')
        {
            while (i < n && IsAsciiDigit(value[i]))
                i++;
        }
        else
        {
            return false;
        }

        bool plain = true;

        if (i < n && value[i] == '.')
        {
            plain = false;
            i++;
            int fractionStart = i;
            while (i < n && IsAsciiDigit(value[i]))
                i++;
            if (i == fractionStart)
                return false;
        }

        if (i < n && (value[i] == 'e' || value[i] == 'E'))
        {
            plain = false;
            i++;
            if (i < n && (value[i] == '+' || value[i] == '-'))
                i++;
            int exponentStart = i;
            while (i < n && IsAsciiDigit(value[i]))
                i++;
            if (i == exponentStart)
                return false;
        }

        if (i != n)
            return false;

        isInteger = plain;
        return true;
    }

    private static bool IsAsciiDigit(char c) => c >= '0' && c <= '9';

    /// <summary>
    /// True when two number texts (both within the §4 grammar) denote exactly the same number.
    /// </summary>
    private static bool DenoteSameNumber(string a, string b)
    {
        return TryNormalize(a, out string digitsA, out long exponentA)
            && TryNormalize(b, out string digitsB, out long exponentB)
            && digitsA == digitsB
            && (digitsA.Length == 0 || exponentA == exponentB);
    }

    /// <summary>
    /// Reduces a number text to its significant digits and a power of ten (zero has no digits).
    /// Fails for an exponent too large to compare, which no double can hold anyway.
    /// </summary>
    private static bool TryNormalize(string text, out string digits, out long exponent)
    {
        var mantissa = new System.Text.StringBuilder(text.Length);
        long fractionLength = 0;
        long explicitExponent = 0;
        int i = text[0] == '-' ? 1 : 0;

        for (; i < text.Length && IsAsciiDigit(text[i]); i++)
            mantissa.Append(text[i]);

        if (i < text.Length && text[i] == '.')
        {
            for (i++; i < text.Length && IsAsciiDigit(text[i]); i++)
            {
                mantissa.Append(text[i]);
                fractionLength++;
            }
        }

        if (i < text.Length)
        {
            // 'e' or 'E', an optional sign, then digits.
            i++;
            bool negative = false;
            if (text[i] == '+' || text[i] == '-')
            {
                negative = text[i] == '-';
                i++;
            }

            string exponentDigits = text.Substring(i).TrimStart('0');
            if (exponentDigits.Length > 15)
            {
                // Only a zero mantissa is still comparable.
                digits = mantissa.ToString().Trim('0');
                exponent = 0;
                return digits.Length == 0;
            }

            if (exponentDigits.Length > 0)
                explicitExponent = long.Parse(exponentDigits, NumberStyles.None, CultureInfo.InvariantCulture);
            if (negative)
                explicitExponent = -explicitExponent;
        }

        string significant = mantissa.ToString().TrimStart('0');
        string trimmed = significant.TrimEnd('0');
        digits = trimmed;
        exponent = explicitExponent - fractionLength + (significant.Length - trimmed.Length);
        return true;
    }

    /// <summary>
    /// Formats a primitive JsonElement as a TOON string.
    /// </summary>
    /// <param name="element">The JsonElement to format.</param>
    /// <param name="delimiter">The delimiter character (used for escaping if needed).</param>
    /// <param name="specVersion">Which TOON grammar's quoting rules to apply — see <see cref="StringUtils.EscapeString"/>.</param>
    /// <returns>The formatted string representation.</returns>
    public static string FormatPrimitive(JsonElement element, char delimiter, ToonSpecVersion specVersion = ToonSpecVersion.V4)
    {
        return element.ValueKind switch
        {
            JsonValueKind.Null => Constants.NullLiteral,
            JsonValueKind.True => Constants.TrueLiteral,
            JsonValueKind.False => Constants.FalseLiteral,
            JsonValueKind.Number => FormatNumber(element),
            JsonValueKind.String => StringUtils.EscapeString(element.GetString() ?? "", delimiter, specVersion),
            _ => throw new ArgumentException($"Cannot format {element.ValueKind} as primitive")
        };
    }

    /// <summary>
    /// Formats a number JsonElement as a string.
    /// </summary>
    private static string FormatNumber(JsonElement element)
    {
        if (element.TryGetInt32(out int intValue))
        {
            return intValue.ToString(CultureInfo.InvariantCulture);
        }

        if (element.TryGetInt64(out long longValue))
        {
            return longValue.ToString(CultureInfo.InvariantCulture);
        }

        if (element.TryGetDouble(out double doubleValue))
        {
            return FormatCanonicalDouble(doubleValue);
        }

        return element.GetRawText();
    }

    private static readonly char[] ExponentMarkers = { 'e', 'E' };

    /// <summary>
    /// Formats a double per spec §2's canonical number form: no more
    /// precision than round-trip requires, -0 normalized to 0, and no
    /// exponent for 0 or 1e-6 &lt;= |n| &lt; 1e21.
    /// </summary>
    private static string FormatCanonicalDouble(double value)
    {
        if (value == 0)
            return "0"; // covers -0 -> 0 too (-0.0 == 0.0 in IEEE 754)

#if NETSTANDARD2_0
        // .NET Standard 2.0 targets include .NET Framework 4.6.1+, whose
        // default double.ToString() predates the shortest-round-trip
        // ("Ryu") algorithm and isn't guaranteed to round-trip — G17 is
        // the safe, if verbose, choice there.
        string formatted = value.ToString("G17", CultureInfo.InvariantCulture);
#else
        // Modern .NET's default ToString() already produces the shortest
        // string that round-trips to the exact same double.
        string formatted = value.ToString(CultureInfo.InvariantCulture);
#endif

        int eIndex = formatted.IndexOfAny(ExponentMarkers);
        if (eIndex < 0)
            return formatted;

        double magnitude = Math.Abs(value);
        bool exponentForbidden = magnitude >= 1e-6 && magnitude < 1e21;

        if (exponentForbidden)
            return ExpandExponentialNotation(formatted, eIndex);

        // Spec's own examples ("1e-7", "1e+21") use a lowercase marker.
        return formatted.Substring(0, eIndex) + "e" + formatted.Substring(eIndex + 1);
    }

    /// <summary>
    /// Converts a .NET exponential number string (e.g. "1.23E+19") to
    /// fixed-point notation, preserving the exact same significant digits
    /// and trimming trailing fractional zeros per spec §2.
    /// </summary>
    private static string ExpandExponentialNotation(string formatted, int eIndex)
    {
        string mantissaPart = formatted.Substring(0, eIndex);
        string exponentPart = formatted.Substring(eIndex + 1);
        int exponent = int.Parse(exponentPart, NumberStyles.Integer, CultureInfo.InvariantCulture);

        bool negative = mantissaPart.Length > 0 && mantissaPart[0] == '-';
        if (negative)
            mantissaPart = mantissaPart.Substring(1);

        int dotIndex = mantissaPart.IndexOf('.');
        string digits;
        int pointPosition; // count of significant digits before the decimal point
        if (dotIndex >= 0)
        {
            digits = mantissaPart.Substring(0, dotIndex) + mantissaPart.Substring(dotIndex + 1);
            pointPosition = dotIndex;
        }
        else
        {
            digits = mantissaPart;
            pointPosition = mantissaPart.Length;
        }

        int newPointPosition = pointPosition + exponent;

        string result;
        if (newPointPosition <= 0)
        {
            result = "0." + new string('0', -newPointPosition) + digits;
        }
        else if (newPointPosition >= digits.Length)
        {
            result = digits + new string('0', newPointPosition - digits.Length);
        }
        else
        {
            result = digits.Substring(0, newPointPosition) + "." + digits.Substring(newPointPosition);
        }

        if (result.IndexOf('.') >= 0)
        {
            result = result.TrimEnd('0');
            if (result.Length > 0 && result[result.Length - 1] == '.')
                result = result.Substring(0, result.Length - 1);
        }

        return negative ? "-" + result : result;
    }

    /// <summary>
    /// Formats and joins multiple primitive values with a delimiter.
    /// </summary>
    /// <param name="elements">The primitive elements to format and join.</param>
    /// <param name="delimiter">The delimiter to use.</param>
    /// <param name="specVersion">Which TOON grammar's quoting rules to apply — see <see cref="StringUtils.EscapeString"/>.</param>
    /// <returns>The joined string.</returns>
    public static string FormatAndJoinPrimitives(JsonElement[] elements, char delimiter, ToonSpecVersion specVersion = ToonSpecVersion.V4)
    {
        var formattedValues = elements.Select(e => FormatPrimitive(e, delimiter, specVersion));
        return string.Join(delimiter.ToString(), formattedValues);
    }
}