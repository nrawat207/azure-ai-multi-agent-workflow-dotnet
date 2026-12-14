using System.Text.Json.Serialization;

namespace MultiAgentWorkflow.Contracts;

/// <summary>Business domain assigned to an incoming request by the Triage Agent.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<TriageCategory>))]
public enum TriageCategory
{
    Billing,
    Security,
    AccountAccess,
    DataPrivacy,
    General
}

/// <summary>Operational severity assigned by the Triage Agent.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Severity>))]
public enum Severity
{
    Low,
    Medium,
    High,
    Critical
}

/// <summary>Final decision issued by the Compliance Reviewer Agent (and deterministic guardrails).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ComplianceStatus>))]
public enum ComplianceStatus
{
    Approved,
    Rejected,
    RequiresHumanEscalation
}
