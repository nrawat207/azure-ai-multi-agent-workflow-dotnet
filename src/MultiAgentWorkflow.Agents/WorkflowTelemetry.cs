using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace MultiAgentWorkflow.Agents;

/// <summary>Central definition of the ActivitySource, Meter and tag names emitted by the workflow.</summary>
public static class WorkflowTelemetry
{
    public const string ActivitySourceName = "MultiAgentWorkflow.Agents";
    public const string MeterName = "MultiAgentWorkflow";
    public const string ChatClientSourceName = "MultiAgentWorkflow.ChatClient";
    public const string AgentSourceName = "MultiAgentWorkflow.AgentFramework";

    public const string WorkflowSpanName = "Workflow.TriageCompliance";
    public const string TriageSpanName = "Agent.Triage";
    public const string ComplianceSpanName = "Agent.ComplianceReviewer";

    public const string TriageAgentName = "TriageAgent";
    public const string ComplianceAgentName = "ComplianceReviewerAgent";

    public static readonly ActivitySource ActivitySource = new(ActivitySourceName, "1.0.0");

    private static readonly Meter Meter = new(MeterName, "1.0.0");

    public static readonly Counter<long> WorkflowCounter =
        Meter.CreateCounter<long>("workflow.executions", description: "Completed workflow executions by compliance outcome.");

    public static readonly Counter<long> TokenCounter =
        Meter.CreateCounter<long>("gen_ai.client.token.usage", unit: "{token}", description: "Tokens consumed per agent.");

    public static readonly Histogram<double> AgentDuration =
        Meter.CreateHistogram<double>("agent.duration", unit: "ms", description: "Agent call latency.");

    public static class Tags
    {
        public const string AgentName = "agent.name";
        public const string AgentStep = "agent.step";
        public const string GenAiOperation = "gen_ai.operation.name";
        public const string GenAiAgentName = "gen_ai.agent.name";
        public const string GenAiModel = "gen_ai.request.model";
        public const string GenAiInputTokens = "gen_ai.usage.input_tokens";
        public const string GenAiOutputTokens = "gen_ai.usage.output_tokens";
        public const string ComplianceStatus = "compliance.status";
        public const string ComplianceSkipped = "compliance.skipped";
        public const string TriageCategory = "triage.category";
        public const string TriageSeverity = "triage.severity";
        public const string WorkflowId = "workflow.id";
        public const string CorrelationId = "workflow.correlation_id";
        public const string GuardrailOverride = "compliance.guardrail_override";
    }
}
