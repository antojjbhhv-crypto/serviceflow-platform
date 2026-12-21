using System.Globalization;
using System.Text;
using System.Text.Json;

namespace ServiceFlow.Infrastructure.Idempotency;

public static class CanonicalJson
{
    public static byte[] Canonicalize(ReadOnlyMemory<byte> utf8Json)
    {
        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(
                utf8Json,
                new JsonDocumentOptions
                {
                    AllowTrailingCommas = false,
                    CommentHandling = JsonCommentHandling.Disallow,
                    MaxDepth = 128
                });
        }
        catch (JsonException exception)
        {
            throw G5Exception.Validation($"The request body is not valid JSON: {exception.Message}");
        }

        using (document)
        {
            var builder = new StringBuilder(utf8Json.Length);
            WriteValue(document.RootElement, builder);
            return Encoding.UTF8.GetBytes(builder.ToString());
        }
    }

    private static void WriteValue(JsonElement element, StringBuilder builder)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                WriteObject(element, builder);
                break;
            case JsonValueKind.Array:
                WriteArray(element, builder);
                break;
            case JsonValueKind.String:
                WriteString(element.GetString() ?? string.Empty, builder);
                break;
            case JsonValueKind.Number:
                WriteNumber(element, builder);
                break;
            case JsonValueKind.True:
                builder.Append("true");
                break;
            case JsonValueKind.False:
                builder.Append("false");
                break;
            case JsonValueKind.Null:
                builder.Append("null");
                break;
            default:
                throw G5Exception.Validation("The request body contains an unsupported JSON value.");
        }
    }

    private static void WriteObject(JsonElement element, StringBuilder builder)
    {
        var properties = new List<(string Name, JsonElement Value)>();
        var names = new HashSet<string>(StringComparer.Ordinal);

        foreach (var property in element.EnumerateObject())
        {
            if (!names.Add(property.Name))
            {
                throw G5Exception.Validation(
                    $"The request body contains the duplicate JSON property '{property.Name}'.");
            }

            properties.Add((property.Name, property.Value));
        }

        properties.Sort((left, right) => string.CompareOrdinal(left.Name, right.Name));

        builder.Append('{');

        for (var index = 0; index < properties.Count; index++)
        {
            if (index > 0)
            {
                builder.Append(',');
            }

            WriteString(properties[index].Name, builder);
            builder.Append(':');
            WriteValue(properties[index].Value, builder);
        }

        builder.Append('}');
    }

    private static void WriteArray(JsonElement element, StringBuilder builder)
    {
        builder.Append('[');

        var index = 0;

        foreach (var item in element.EnumerateArray())
        {
            if (index++ > 0)
            {
                builder.Append(',');
            }

            WriteValue(item, builder);
        }

        builder.Append(']');
    }

    private static void WriteString(string value, StringBuilder builder)
    {
        builder.Append('"');

        for (var index = 0; index < value.Length; index++)
        {
            var character = value[index];

            switch (character)
            {
                case '"':
                    builder.Append("\\\"");
                    break;
                case '\\':
                    builder.Append("\\\\");
                    break;
                case '\b':
                    builder.Append("\\b");
                    break;
                case '\f':
                    builder.Append("\\f");
                    break;
                case '\n':
                    builder.Append("\\n");
                    break;
                case '\r':
                    builder.Append("\\r");
                    break;
                case '\t':
                    builder.Append("\\t");
                    break;
                default:
                    if (character < 0x20)
                    {
                        builder.Append("\\u");
                        builder.Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        builder.Append(character);
                    }

                    break;
            }
        }

        builder.Append('"');
    }

    private static void WriteNumber(JsonElement element, StringBuilder builder)
    {
        if (!element.TryGetDouble(out var number) || !double.IsFinite(number))
        {
            throw G5Exception.Validation(
                "The request body contains a number that is not representable as a finite IEEE 754 value.");
        }

        builder.Append(FormatNumber(number));
    }

    private static string FormatNumber(double value)
    {
        if (value == 0)
        {
            return "0";
        }

        var negative = value < 0;
        var absolute = Math.Abs(value);
        var text = absolute.ToString("R", CultureInfo.InvariantCulture);

        var exponentIndex = text.IndexOfAny(['E', 'e']);
        var mantissa = exponentIndex >= 0 ? text[..exponentIndex] : text;
        var exponent = exponentIndex >= 0
            ? int.Parse(text[(exponentIndex + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture)
            : 0;

        var decimalPoint = mantissa.IndexOf('.');

        string digits;
        int pointPosition;

        if (decimalPoint >= 0)
        {
            digits = mantissa.Remove(decimalPoint, 1);
            pointPosition = decimalPoint + exponent;
        }
        else
        {
            digits = mantissa;
            pointPosition = mantissa.Length + exponent;
        }

        var leadingZeros = 0;
        while (leadingZeros < digits.Length && digits[leadingZeros] == '0')
        {
            leadingZeros++;
        }

        if (leadingZeros == digits.Length)
        {
            return "0";
        }

        digits = digits[leadingZeros..];
        pointPosition -= leadingZeros;
        var length = digits.Length;
        string result;

        if (length <= pointPosition && pointPosition <= 21)
        {
            result = digits + new string('0', pointPosition - length);
        }
        else if (pointPosition > 0 && pointPosition <= 21)
        {
            result = string.Concat(digits.AsSpan(0, pointPosition), ".", digits.AsSpan(pointPosition));
        }
        else if (pointPosition > -6 && pointPosition <= 0)
        {
            result = "0." + new string('0', -pointPosition) + digits;
        }
        else
        {
            var scientificExponent = pointPosition - 1;
            var scientificMantissa = length == 1
                ? digits
                : string.Concat(digits.AsSpan(0, 1), ".", digits.AsSpan(1));

            result = scientificMantissa
                     + "e"
                     + (scientificExponent >= 0 ? "+" : "-")
                     + Math.Abs(scientificExponent).ToString(CultureInfo.InvariantCulture);
        }

        return negative ? "-" + result : result;
    }
}
