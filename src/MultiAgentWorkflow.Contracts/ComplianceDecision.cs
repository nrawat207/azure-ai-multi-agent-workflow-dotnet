using System.ComponentModel;

namespace MultiAgentWorkflow.Contracts;

/// <summary>Strictly typed output of the Compliance Reviewer Agent (step 2).</summary>
public sealed record ComplianceDecision(
    [property: Description("Approved, Rejected, or RequiresHumanEscalation.")]
    ComplianceStatus Status,
    [property: Description("Policy rule identifiers that were violated or checked, for example PII-001 or FIN-002.")]
    IReadOnlyList<string> PolicyCitations,
    [property: Description("Summary of the request with every piece of personal data redacted (replace with [REDACTED]).")]
    string RedactedSummary,
    [property: Description("Customer-safe final response explaining the outcome. Must not contain personal data.")]
    string FinalResponse);
