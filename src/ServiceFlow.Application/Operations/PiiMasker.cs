using System.Text.RegularExpressions;

namespace ServiceFlow.Application.Operations;

public static class PiiMasker
{
    private static readonly Regex EmailPattern = new(
        @"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex PhonePattern = new(
        @"(?<!\d)\+?\d[\d\s().-]{5,}\d(?!\d)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static string MaskEmail(string? value)
    {
        var normalized = value?.Trim() ?? string.Empty;
        if (normalized.Length == 0)
        {
            return string.Empty;
        }

        var at = normalized.IndexOf('@');
        if (at <= 0 || at == normalized.Length - 1)
        {
            return "***";
        }

        var local = normalized[..at];
        var domain = normalized[(at + 1)..];
        return $"{local[0]}***@{domain}";
    }

    public static string MaskPhone(string? value)
    {
        var normalized = value?.Trim() ?? string.Empty;
        if (normalized.Length == 0)
        {
            return string.Empty;
        }

        var digits = new string(normalized.Where(char.IsDigit).ToArray());
        if (digits.Length <= 4)
        {
            return "***";
        }

        return $"***{digits[^4..]}";
    }

    public static string MaskName(string? value)
    {
        var normalized = value?.Trim() ?? string.Empty;
        if (normalized.Length == 0)
        {
            return string.Empty;
        }

        return $"{normalized[0]}***";
    }

    public static string MaskAddress(string? value) =>
        string.IsNullOrWhiteSpace(value) ? string.Empty : "***";

    public static string MaskText(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var masked = EmailPattern.Replace(value, match => MaskEmail(match.Value));
        masked = PhonePattern.Replace(masked, match => MaskPhone(match.Value));
        return masked;
    }
}

public static class PiiPolicy
{
    public static bool CanViewUnmaskedPii(IReadOnlyCollection<string> roles) =>
        roles.Contains("Administrator") || roles.Contains("Dispatcher");
}
