namespace MultiAgentWorkflow.Contracts;

/// <summary>Execution telemetry captured for a single agent step.</summary>
public sealed record AgentStepTelemetry(
    string AgentName,
    string Step,
    long DurationMs,
    long? InputTokens,
    long? OutputTokens,
    long? TotalTokens,
    string? Model,
    string SpanId,
    string Status);
