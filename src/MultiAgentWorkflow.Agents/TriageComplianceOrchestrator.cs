using System.Diagnostics;
using System.Text.Json;
using Microsoft.Agents.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MultiAgentWorkflow.Contracts;

namespace MultiAgentWorkflow.Agents;

/// <summary>
/// Sequential two-agent orchestration: the Triage Agent classifies the request, then the Compliance Reviewer
/// Agent issues a decision which is finally checked by deterministic <see cref="ComplianceGuardrails"/>.
/// Every step is wrapped in a correlated <see cref="Activity"/> carrying <c>gen_ai.*</c> and <c>agent.*</c> tags.
/// </summary>
public sealed class TriageComplianceOrchestrator : ITriageComplianceOrchestrator
{
    private readonly AIAgent _triageAgent;
    private readonly AIAgent _complianceAgent;
    private readonly AgentOptions _options;
    private readonly ILogger<TriageComplianceOrchestrator> _logger;
    private readonly TimeProvider _timeProvider;

    public TriageComplianceOrchestrator(
        TriageAgentFactory triageFactory,
        ComplianceAgentFactory complianceFactory,
        IOptions<AgentOptions> options,
        ILogger<TriageComplianceOrchestrator> logger,
        TimeProvider? timeProvider = null)
    {
        _options = options.Value;
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _triageAgent = triageFactory.Create();
        _complianceAgent = complianceFactory.Create();
    }

    public async Task<WorkflowExecutionResponse> EvaluateAsync(WorkflowRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var started = _timeProvider.GetUtcNow();
        var stopwatch = Stopwatch.StartNew();
        var workflowId = Guid.NewGuid().ToString("N");

        using var workflowActivity = WorkflowTelemetry.ActivitySource.StartActivity(WorkflowTelemetry.WorkflowSpanName, ActivityKind.Internal);
        var traceId = workflowActivity?.TraceId.ToString() ?? Guid.NewGuid().ToString("N");
        workflowActivity?.SetTag(WorkflowTelemetry.Tags.WorkflowId, workflowId);
        workflowActivity?.SetTag(WorkflowTelemetry.Tags.CorrelationId, request.CorrelationId);

        var steps = new List<AgentStepTelemetry>(2);

        try
        {
            var signals = SensitiveDataScanner.Scan(request.Message);

            var (triage, triageStep) = await RunStepAsync<TriageResult>(
                _triageAgent,
                WorkflowTelemetry.TriageSpanName,
                WorkflowTelemetry.TriageAgentName,
                "triage",
                JsonSerializer.Serialize(new { request.Message, request.Channel }, WorkflowJson.Options),
                cancellationToken);
            steps.Add(triageStep);

            ComplianceDecision decision;
            var skipped = ShouldSkipCompliance(triage, signals);

            if (skipped)
            {
                _logger.LogInformation("Compliance review skipped for workflow {WorkflowId}: low risk request.", workflowId);
                decision = new ComplianceDecision(
                    ComplianceStatus.Approved,
                    ["GEN-001"],
                    SensitiveDataScanner.Redact(Truncate(request.Message, 200)),
                    triage.SuggestedAction);
            }
            else
            {
                var complianceInput = JsonSerializer.Serialize(
                    new
                    {
                        Request = new { request.Message, request.Channel },
                        Triage = triage,
                        ScannerSignals = SensitiveDataScanner.Describe(signals)
                    },
                    WorkflowJson.Options);

                var (modelDecision, complianceStep) = await RunStepAsync<ComplianceDecision>(
                    _complianceAgent,
                    WorkflowTelemetry.ComplianceSpanName,
                    WorkflowTelemetry.ComplianceAgentName,
                    "compliance",
                    complianceInput,
                    cancellationToken);
                steps.Add(complianceStep);

                var (enforced, overridden) = ComplianceGuardrails.Enforce(triage, modelDecision, signals);
                decision = enforced;
                if (overridden)
                {
                    _logger.LogWarning(
                        "Guardrail overrode compliance decision {ModelStatus} -> {EnforcedStatus} for workflow {WorkflowId}.",
                        modelDecision.Status,
                        enforced.Status,
                        workflowId);
                }

                workflowActivity?.SetTag(WorkflowTelemetry.Tags.GuardrailOverride, overridden);
            }

            stopwatch.Stop();
            workflowActivity?.SetTag(WorkflowTelemetry.Tags.ComplianceStatus, decision.Status.ToString());
            workflowActivity?.SetTag(WorkflowTelemetry.Tags.ComplianceSkipped, skipped);
            workflowActivity?.SetTag(WorkflowTelemetry.Tags.TriageCategory, triage.Category.ToString());
            workflowActivity?.SetTag(WorkflowTelemetry.Tags.TriageSeverity, triage.Severity.ToString());
            workflowActivity?.SetStatus(ActivityStatusCode.Ok);

            WorkflowTelemetry.WorkflowCounter.Add(
                1,
                new KeyValuePair<string, object?>(WorkflowTelemetry.Tags.ComplianceStatus, decision.Status.ToString()),
                new KeyValuePair<string, object?>(WorkflowTelemetry.Tags.TriageCategory, triage.Category.ToString()));

            return new WorkflowExecutionResponse(
                workflowId,
                traceId,
                request.CorrelationId,
                decision.Status,
                skipped,
                triage,
                decision,
                decision.FinalResponse,
                steps,
                started,
                stopwatch.ElapsedMilliseconds);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            workflowActivity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            throw;
        }
    }

    private bool ShouldSkipCompliance(TriageResult triage, SensitiveSignals signals) =>
        _options.SkipComplianceForLowRisk
        && !triage.RequiresComplianceReview
        && triage.Severity <= Severity.Medium
        && triage.Category is not (TriageCategory.Security or TriageCategory.DataPrivacy)
        && signals == SensitiveSignals.None;

    private async Task<(T Result, AgentStepTelemetry Telemetry)> RunStepAsync<T>(
        AIAgent agent,
        string spanName,
        string agentName,
        string step,
        string input,
        CancellationToken cancellationToken)
        where T : class
    {
        using var activity = WorkflowTelemetry.ActivitySource.StartActivity(spanName, ActivityKind.Internal);
        activity?.SetTag(WorkflowTelemetry.Tags.AgentName, agentName);
        activity?.SetTag(WorkflowTelemetry.Tags.AgentStep, step);
        activity?.SetTag(WorkflowTelemetry.Tags.GenAiOperation, "invoke_agent");
        activity?.SetTag(WorkflowTelemetry.Tags.GenAiAgentName, agentName);
        activity?.SetTag(WorkflowTelemetry.Tags.GenAiModel, _options.ModelDeploymentName);

        var stopwatch = Stopwatch.StartNew();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_options.AgentTimeout);

        try
        {
            var response = await agent.RunAsync<T>(input, serializerOptions: WorkflowJson.Options, cancellationToken: timeout.Token).ConfigureAwait(false);
            var result = response.Result ?? throw new InvalidOperationException("The agent returned an empty structured result.");
            stopwatch.Stop();

            var usage = response.Usage;
            activity?.SetTag(WorkflowTelemetry.Tags.GenAiInputTokens, usage?.InputTokenCount);
            activity?.SetTag(WorkflowTelemetry.Tags.GenAiOutputTokens, usage?.OutputTokenCount);
            activity?.SetStatus(ActivityStatusCode.Ok);
            TagResult(activity, result);
            RecordMetrics(agentName, stopwatch.Elapsed.TotalMilliseconds, usage?.InputTokenCount, usage?.OutputTokenCount);

            return (
                result,
                new AgentStepTelemetry(
                    agentName,
                    step,
                    stopwatch.ElapsedMilliseconds,
                    usage?.InputTokenCount,
                    usage?.OutputTokenCount,
                    usage?.TotalTokenCount,
                    _options.ModelDeploymentName,
                    activity?.SpanId.ToString() ?? string.Empty,
                    "Ok"));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            var error = new WorkflowExecutionException(agentName, $"{agentName} timed out after {_options.AgentTimeout.TotalSeconds:0}s.");
            activity?.SetStatus(ActivityStatusCode.Error, error.Message);
            throw error;
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not WorkflowExecutionException)
        {
            _logger.LogError(ex, "{AgentName} failed.", agentName);
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            activity?.AddException(ex);
            throw new WorkflowExecutionException(agentName, $"{agentName} failed to produce a valid structured result.", ex);
        }
    }

    private static void TagResult<T>(Activity? activity, T result)
    {
        switch (result)
        {
            case TriageResult triage:
                activity?.SetTag(WorkflowTelemetry.Tags.TriageCategory, triage.Category.ToString());
                activity?.SetTag(WorkflowTelemetry.Tags.TriageSeverity, triage.Severity.ToString());
                break;
            case ComplianceDecision decision:
                activity?.SetTag(WorkflowTelemetry.Tags.ComplianceStatus, decision.Status.ToString());
                break;
        }
    }

    private static void RecordMetrics(string agentName, double durationMs, long? inputTokens, long? outputTokens)
    {
        var agentTag = new KeyValuePair<string, object?>(WorkflowTelemetry.Tags.AgentName, agentName);
        WorkflowTelemetry.AgentDuration.Record(durationMs, agentTag);

        if (inputTokens is > 0)
        {
            WorkflowTelemetry.TokenCounter.Add(inputTokens.Value, agentTag, new KeyValuePair<string, object?>("gen_ai.token.type", "input"));
        }

        if (outputTokens is > 0)
        {
            WorkflowTelemetry.TokenCounter.Add(outputTokens.Value, agentTag, new KeyValuePair<string, object?>("gen_ai.token.type", "output"));
        }
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}
