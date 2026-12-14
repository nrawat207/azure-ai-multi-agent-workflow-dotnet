using MultiAgentWorkflow.Contracts;

namespace MultiAgentWorkflow.Agents;

/// <summary>
/// Deterministic policy rules applied after the Compliance Reviewer Agent. The model can only make a decision
/// stricter, never weaker, than these hard guardrails.
/// </summary>
public static class ComplianceGuardrails
{
    public const string PiiExportRule = "GUARD-PII-EXPORT-001";
    public const string CriticalEscalationRule = "GUARD-CRITICAL-ESC-001";

    public static (ComplianceDecision Decision, bool Overridden) Enforce(
        TriageResult triage,
        ComplianceDecision decision,
        SensitiveSignals signals)
    {
        var citations = decision.PolicyCitations.ToList();
        var status = decision.Status;
        var finalResponse = SensitiveDataScanner.Redact(decision.FinalResponse);
        var overridden = false;

        var hasPersonalData = signals.HasFlag(SensitiveSignals.Ssn)
            || signals.HasFlag(SensitiveSignals.PaymentCard)
            || signals.HasFlag(SensitiveSignals.Email);

        if (status != ComplianceStatus.Rejected && signals.HasFlag(SensitiveSignals.BulkExportIntent) && hasPersonalData)
        {
            status = ComplianceStatus.Rejected;
            citations.Add(PiiExportRule);
            finalResponse = "This request was rejected: bulk export of personal data violates data protection policy. " +
                "No data has been released.";
            overridden = true;
        }
        else if (status == ComplianceStatus.Approved && triage.Severity == Severity.Critical)
        {
            status = ComplianceStatus.RequiresHumanEscalation;
            citations.Add(CriticalEscalationRule);
            finalResponse = "This critical request has been escalated to a human compliance officer for review.";
            overridden = true;
        }

        var enforced = new ComplianceDecision(
            status,
            citations.Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            SensitiveDataScanner.Redact(decision.RedactedSummary),
            finalResponse);

        return (enforced, overridden);
    }
}
