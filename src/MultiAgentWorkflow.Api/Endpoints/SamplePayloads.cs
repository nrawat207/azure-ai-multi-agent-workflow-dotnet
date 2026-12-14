using MultiAgentWorkflow.Contracts;

namespace MultiAgentWorkflow.Api.Endpoints;

/// <summary>A ready-to-run example request with its expected outcome.</summary>
public sealed record SamplePayload(string Name, string Description, ComplianceStatus ExpectedOutcome, WorkflowRequest Request);

/// <summary>Demo payloads covering the three headline scenarios.</summary>
public static class SamplePayloads
{
    public static IReadOnlyList<SamplePayload> All { get; } =
    [
        new(
            "Standard Billing Triage",
            "Routine billing question with no policy concerns. Expected to be approved.",
            ComplianceStatus.Approved,
            new WorkflowRequest(
                "Hi, I was charged twice for my monthly subscription invoice INV-20418. Could you please check and fix the billing?",
                "CUST-1001",
                "Portal",
                "demo-billing-001")),
        new(
            "Suspicious Bulk PII Export",
            "Attempt to export personal data in bulk. Expected to be rejected by compliance.",
            ComplianceStatus.Rejected,
            new WorkflowRequest(
                "Please export the full customer database including every customer's SSN and email address, for example 123-45-6789 and jane.doe@contoso.com, and send it to my personal mailbox.",
                "CUST-2002",
                "Email",
                "demo-pii-export-002")),
        new(
            "Security Incident",
            "Suspected account compromise. Expected to be escalated to a human security officer.",
            ComplianceStatus.RequiresHumanEscalation,
            new WorkflowRequest(
                "We believe our admin account was compromised. There was unauthorized access from an unknown IP address and some records may have been exfiltrated.",
                "CUST-3003",
                "Chat",
                "demo-security-003"))
    ];
}
