using System.ComponentModel;

namespace MultiAgentWorkflow.Contracts;

/// <summary>Strictly typed output of the Triage Agent (step 1).</summary>
public sealed record TriageResult(
    [property: Description("Business category of the request.")]
    TriageCategory Category,
    [property: Description("Operational severity: Low, Medium, High or Critical.")]
    Severity Severity,
    [property: Description("One concise sentence describing the recommended next action for the support team.")]
    string SuggestedAction,
    [property: Description("True when the request touches personal data, financial thresholds, data export, security incidents or any policy-sensitive topic.")]
    bool RequiresComplianceReview,
    [property: Description("Short explanation of the classification. Must not repeat personal data verbatim.")]
    string Rationale);
