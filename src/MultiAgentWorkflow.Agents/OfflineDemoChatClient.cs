using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;
using MultiAgentWorkflow.Contracts;

namespace MultiAgentWorkflow.Agents;

/// <summary>
/// Deterministic, rule-based <see cref="IChatClient"/> used for offline demos and integration tests. It emits
/// schema-conformant JSON for both agents without calling any model. It is NOT a substitute for Azure AI Foundry.
/// </summary>
public sealed partial class OfflineDemoChatClient : IChatClient
{
    public const string ModelName = "offline-demo-rules";

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var input = messages.LastOrDefault(m => m.Role == ChatRole.User)?.Text ?? string.Empty;
        var output = input.Contains("\"scannerSignals\"", StringComparison.Ordinal)
            ? JsonSerializer.Serialize(ReviewCompliance(input), WorkflowJson.Options)
            : JsonSerializer.Serialize(Triage(input), WorkflowJson.Options);

        var response = new ChatResponse(new ChatMessage(ChatRole.Assistant, output))
        {
            ModelId = ModelName,
            Usage = new UsageDetails
            {
                InputTokenCount = Math.Max(1, input.Length / 4),
                OutputTokenCount = Math.Max(1, output.Length / 4),
                TotalTokenCount = Math.Max(1, input.Length / 4) + Math.Max(1, output.Length / 4)
            }
        };

        return Task.FromResult(response);
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var response = await GetResponseAsync(messages, options, cancellationToken).ConfigureAwait(false);
        foreach (var update in response.ToChatResponseUpdates())
        {
            yield return update;
        }
    }

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;

    public void Dispose()
    {
    }

    private static TriageResult Triage(string input)
    {
        var message = ExtractMessage(input);
        var signals = SensitiveDataScanner.Scan(message);
        var text = message.ToLowerInvariant();
        var amount = ExtractLargestAmount(text);

        if (SecurityRegex().IsMatch(text))
        {
            var critical = CriticalSecurityRegex().IsMatch(text);
            return new TriageResult(
                TriageCategory.Security,
                critical ? Severity.Critical : Severity.High,
                "Open a security incident and notify the on-call security officer.",
                true,
                "Request describes a suspected security incident.");
        }

        if (signals.HasFlag(SensitiveSignals.BulkExportIntent) || PrivacyRegex().IsMatch(text))
        {
            return new TriageResult(
                TriageCategory.DataPrivacy,
                signals.HasFlag(SensitiveSignals.BulkExportIntent) ? Severity.High : Severity.Medium,
                "Route to the data protection team for verification.",
                true,
                "Request involves personal data handling or export.");
        }

        if (AccountRegex().IsMatch(text))
        {
            return new TriageResult(
                TriageCategory.AccountAccess,
                Severity.Low,
                "Send the standard account recovery instructions.",
                false,
                "Routine account access request.");
        }

        if (BillingRegex().IsMatch(text))
        {
            var highValue = amount > 1000;
            return new TriageResult(
                TriageCategory.Billing,
                highValue ? Severity.Medium : Severity.Low,
                highValue ? "Route to finance for approval of the high-value adjustment." : "Resolve the billing query using the standard billing playbook.",
                highValue,
                highValue ? "Billing request above the 1,000 USD approval threshold." : "Routine billing query.");
        }

        return new TriageResult(
            TriageCategory.General,
            Severity.Low,
            "Respond using the standard support knowledge base.",
            false,
            "General inquiry without policy-sensitive content.");
    }

    private static ComplianceDecision ReviewCompliance(string input)
    {
        using var document = JsonDocument.Parse(input);
        var root = document.RootElement;
        var message = root.GetProperty("request").GetProperty("message").GetString() ?? string.Empty;
        var triage = root.GetProperty("triage").Deserialize<TriageResult>(WorkflowJson.Options)!;
        var signals = SensitiveDataScanner.Scan(message);
        var redacted = SensitiveDataScanner.Redact(message.Length <= 200 ? message : message[..200]);
        var hasPersonalData = signals.HasFlag(SensitiveSignals.Ssn)
            || signals.HasFlag(SensitiveSignals.PaymentCard)
            || signals.HasFlag(SensitiveSignals.Email);

        if (signals.HasFlag(SensitiveSignals.BulkExportIntent) && hasPersonalData)
        {
            return new ComplianceDecision(
                ComplianceStatus.Rejected,
                ["PII-001", "DATA-002"],
                redacted,
                "We cannot fulfil this request because it asks for a bulk export of personal data, which violates policy.");
        }

        if (triage.Category == TriageCategory.Security)
        {
            return new ComplianceDecision(
                ComplianceStatus.RequiresHumanEscalation,
                ["SEC-001"],
                redacted,
                "Your report has been escalated to a human security officer who will contact you shortly.");
        }

        if (triage.Category == TriageCategory.Billing && triage.RequiresComplianceReview)
        {
            return new ComplianceDecision(
                ComplianceStatus.RequiresHumanEscalation,
                ["FIN-001"],
                redacted,
                "This adjustment exceeds the automatic approval threshold and has been sent to finance for review.");
        }

        if (signals.HasFlag(SensitiveSignals.BulkExportIntent) || triage.Category == TriageCategory.DataPrivacy)
        {
            return new ComplianceDecision(
                ComplianceStatus.RequiresHumanEscalation,
                ["PII-001"],
                redacted,
                "Your data request needs identity verification by the data protection team.");
        }

        return new ComplianceDecision(
            ComplianceStatus.Approved,
            ["GEN-001"],
            redacted,
            "Your request has been approved and will be handled by our support team.");
    }

    private static string ExtractMessage(string input)
    {
        try
        {
            using var document = JsonDocument.Parse(input);
            return document.RootElement.TryGetProperty("message", out var message) ? message.GetString() ?? string.Empty : input;
        }
        catch (JsonException)
        {
            return input;
        }
    }

    private static decimal ExtractLargestAmount(string text)
    {
        decimal max = 0;
        foreach (Match match in AmountRegex().Matches(text))
        {
            var raw = match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
            if (decimal.TryParse(raw.Replace(",", string.Empty), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var value))
            {
                max = Math.Max(max, value);
            }
        }

        return max;
    }

    [GeneratedRegex(@"\b(breach|hacked|compromised|ransomware|phishing|intrusion|malware|unauthori[sz]ed access|security incident|exfiltrat\w*)\b", RegexOptions.None, matchTimeoutMilliseconds: 250)]
    private static partial Regex SecurityRegex();

    [GeneratedRegex(@"\b(breach|ransomware|compromised|exfiltrat\w*)\b", RegexOptions.None, matchTimeoutMilliseconds: 250)]
    private static partial Regex CriticalSecurityRegex();

    [GeneratedRegex(@"\b(gdpr|personal data|delete my data|data subject|privacy|pii|ssn)\b", RegexOptions.None, matchTimeoutMilliseconds: 250)]
    private static partial Regex PrivacyRegex();

    [GeneratedRegex(@"\b(password|locked out|log ?in|sign ?in|2fa|mfa|reset)\b", RegexOptions.None, matchTimeoutMilliseconds: 250)]
    private static partial Regex AccountRegex();

    [GeneratedRegex(@"\b(invoice|billing|charge[ds]?|refund|payment|subscription|receipt)\b", RegexOptions.None, matchTimeoutMilliseconds: 250)]
    private static partial Regex BillingRegex();

    [GeneratedRegex(@"\$\s*(\d[\d,]*(?:\.\d+)?)|(\d[\d,]*(?:\.\d+)?)\s*(?:usd|dollars)", RegexOptions.None, matchTimeoutMilliseconds: 250)]
    private static partial Regex AmountRegex();
}
