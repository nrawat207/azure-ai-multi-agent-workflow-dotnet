namespace MultiAgentWorkflow.Contracts;

/// <summary>Result of a full Triage -> Compliance workflow execution.</summary>
public sealed record WorkflowExecutionResponse(
    string WorkflowId,
    string TraceId,
    string? CorrelationId,
    ComplianceStatus Outcome,
    bool ComplianceReviewSkipped,
    TriageResult Triage,
    ComplianceDecision Compliance,
    string FinalResponse,
    IReadOnlyList<AgentStepTelemetry> Steps,
    DateTimeOffset StartedAtUtc,
    long TotalDurationMs);
