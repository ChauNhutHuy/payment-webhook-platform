using System.Text.RegularExpressions;

namespace PayFlow.Domain.Services;

/// <summary>
/// Extracts a PayFlow order code (e.g., "PF1001" or "PF-1001") from free-form bank transfer content.
/// </summary>
public static partial class OrderCodeParser
{
    [GeneratedRegex(@"\bPF-?(\d{4,10})\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OrderCodeRegex();

    public static string? Extract(string? transferContent)
    {
        if (string.IsNullOrWhiteSpace(transferContent))
            return null;

        var match = OrderCodeRegex().Match(transferContent);
        return match.Success ? $"PF{match.Groups[1].Value}" : null;
    }
}
