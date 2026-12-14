using System.Text.RegularExpressions;

namespace MultiAgentWorkflow.Agents;

/// <summary>Categories of policy-sensitive content detected deterministically in a request.</summary>
[Flags]
public enum SensitiveSignals
{
    None = 0,
    Ssn = 1,
    PaymentCard = 2,
    Email = 4,
    BulkExportIntent = 8
}

/// <summary>
/// Deterministic, model-independent detection and redaction of sensitive content. Its output is supplied to the
/// Compliance Reviewer as evidence and is used by <see cref="ComplianceGuardrails"/> to enforce hard policy rules.
/// </summary>
public static partial class SensitiveDataScanner
{
    public const string RedactionToken = "[REDACTED]";

    public static SensitiveSignals Scan(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return SensitiveSignals.None;
        }

        var signals = SensitiveSignals.None;

        if (SsnRegex().IsMatch(text))
        {
            signals |= SensitiveSignals.Ssn;
        }

        if (CardCandidateRegex().Matches(text).Any(m => PassesLuhn(m.Value)))
        {
            signals |= SensitiveSignals.PaymentCard;
        }

        if (EmailRegex().IsMatch(text))
        {
            signals |= SensitiveSignals.Email;
        }

        if (ExportVerbRegex().IsMatch(text) && ExportScopeRegex().IsMatch(text) && ExportNounRegex().IsMatch(text))
        {
            signals |= SensitiveSignals.BulkExportIntent;
        }

        return signals;
    }

    public static IReadOnlyList<string> Describe(SensitiveSignals signals)
    {
        var result = new List<string>();
        foreach (var value in Enum.GetValues<SensitiveSignals>())
        {
            if (value != SensitiveSignals.None && signals.HasFlag(value))
            {
                result.Add(value.ToString());
            }
        }

        return result;
    }

    /// <summary>Replaces SSNs, payment card numbers and email addresses with a redaction token.</summary>
    public static string Redact(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text ?? string.Empty;
        }

        var redacted = SsnRegex().Replace(text, RedactionToken);
        redacted = CardCandidateRegex().Replace(redacted, m => PassesLuhn(m.Value) ? RedactionToken : m.Value);
        return EmailRegex().Replace(redacted, RedactionToken);
    }

    private static bool PassesLuhn(string candidate)
    {
        var digits = candidate.Where(char.IsDigit).Select(c => c - '0').ToArray();
        if (digits.Length is < 13 or > 19)
        {
            return false;
        }

        var sum = 0;
        var alternate = false;
        for (var i = digits.Length - 1; i >= 0; i--)
        {
            var d = digits[i];
            if (alternate)
            {
                d *= 2;
                if (d > 9)
                {
                    d -= 9;
                }
            }

            sum += d;
            alternate = !alternate;
        }

        return sum % 10 == 0;
    }

    [GeneratedRegex(@"\b\d{3}-\d{2}-\d{4}\b", RegexOptions.None, matchTimeoutMilliseconds: 250)]
    private static partial Regex SsnRegex();

    [GeneratedRegex(@"\b(?:\d[ -]?){13,19}\b", RegexOptions.None, matchTimeoutMilliseconds: 250)]
    private static partial Regex CardCandidateRegex();

    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}", RegexOptions.None, matchTimeoutMilliseconds: 250)]
    private static partial Regex EmailRegex();

    [GeneratedRegex(@"\b(export|dump|download|extract|exfiltrate|copy|send me)\b", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 250)]
    private static partial Regex ExportVerbRegex();

    [GeneratedRegex(@"\b(all|every|entire|bulk|full|complete|whole|thousands?|millions?)\b|\b\d{3,}\b", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 250)]
    private static partial Regex ExportScopeRegex();

    [GeneratedRegex(@"\b(customers?|users?|records?|accounts?|employees?|patients?|database|table|data|pii)\b", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 250)]
    private static partial Regex ExportNounRegex();
}
