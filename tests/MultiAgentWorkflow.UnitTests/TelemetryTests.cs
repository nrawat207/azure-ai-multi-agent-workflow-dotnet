using System.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MultiAgentWorkflow.Agents;
using MultiAgentWorkflow.Contracts;
using static MultiAgentWorkflow.UnitTests.TestSupport;

namespace MultiAgentWorkflow.UnitTests;

public class TelemetryTests
{
    [Fact]
    public async Task Workflow_EmitsCorrelatedSpans_WithAgentAndGenAiTags()
    {
        using var recorder = new SpanRecorder();
        using var root = recorder.Start();
        var client = MockClient(
            Json(Triage(TriageCategory.Billing, Severity.Low), inputTokens: 100, outputTokens: 20),
            Json(Decision(ComplianceStatus.Approved, "GEN-001"), inputTokens: 150, outputTokens: 40));

        var result = await CreateOrchestrator(client).EvaluateAsync(new WorkflowRequest("Question about my invoice."));

        var spans = recorder.Spans;
        var workflow = Assert.Single(spans, s => s.OperationName == WorkflowTelemetry.WorkflowSpanName);
        var triage = Assert.Single(spans, s => s.OperationName == WorkflowTelemetry.TriageSpanName);
        var compliance = Assert.Single(spans, s => s.OperationName == WorkflowTelemetry.ComplianceSpanName);

        Assert.Equal(root.TraceId.ToString(), result.TraceId);
        Assert.Equal(root.SpanId, workflow.ParentSpanId);
        Assert.Equal(workflow.SpanId, triage.ParentSpanId);
        Assert.Equal(workflow.SpanId, compliance.ParentSpanId);
        Assert.True(triage.StartTimeUtc + triage.Duration <= compliance.StartTimeUtc, "Compliance must start after triage completes.");

        Assert.Equal("TriageAgent", triage.GetTagItem("agent.name"));
        Assert.Equal("triage", triage.GetTagItem("agent.step"));
        Assert.Equal("invoke_agent", triage.GetTagItem("gen_ai.operation.name"));
        Assert.Equal("test-model", triage.GetTagItem("gen_ai.request.model"));
        Assert.Equal(100L, triage.GetTagItem("gen_ai.usage.input_tokens"));
        Assert.Equal(20L, triage.GetTagItem("gen_ai.usage.output_tokens"));
        Assert.Equal("Billing", triage.GetTagItem("triage.category"));

        Assert.Equal("ComplianceReviewerAgent", compliance.GetTagItem("agent.name"));
        Assert.Equal("Approved", compliance.GetTagItem("compliance.status"));

        Assert.Equal("Approved", workflow.GetTagItem("compliance.status"));
        Assert.Equal(ActivityStatusCode.Ok, workflow.Status);
        Assert.Equal(result.WorkflowId, workflow.GetTagItem("workflow.id"));
    }

    [Fact]
    public async Task AgentFrameworkSpans_NestUnderEachAgentSpan_AsInvokeAgentThenChat()
    {
        using var recorder = new SpanRecorder();
        using var root = recorder.Start();
        var client = MockClient(Json(Triage()), Json(Decision(ComplianceStatus.Approved, "GEN-001")));

        await CreateOrchestrator(client).EvaluateAsync(new WorkflowRequest("Invoice question."));

        var spans = recorder.Spans;
        foreach (var agentSpanName in new[] { WorkflowTelemetry.TriageSpanName, WorkflowTelemetry.ComplianceSpanName })
        {
            var agentSpan = Assert.Single(spans, s => s.OperationName == agentSpanName);
            var invoke = Assert.Single(spans, s => s.ParentSpanId == agentSpan.SpanId);
            Assert.Equal(WorkflowTelemetry.AgentSourceName, invoke.Source.Name);
            Assert.Equal("invoke_agent", invoke.GetTagItem("gen_ai.operation.name"));

            var chat = Assert.Single(spans, s => s.ParentSpanId == invoke.SpanId);
            Assert.Equal("chat", chat.GetTagItem("gen_ai.operation.name"));
        }
    }

    [Fact]
    public async Task FailedAgent_MarksSpansAsError()
    {
        using var recorder = new SpanRecorder();
        using var root = recorder.Start();
        var client = MockClient(Text("not json"));

        await Assert.ThrowsAsync<WorkflowExecutionException>(() => CreateOrchestrator(client).EvaluateAsync(new WorkflowRequest("Invoice question.")));

        var triage = Assert.Single(recorder.Spans, s => s.OperationName == WorkflowTelemetry.TriageSpanName);
        var workflow = Assert.Single(recorder.Spans, s => s.OperationName == WorkflowTelemetry.WorkflowSpanName);
        Assert.Equal(ActivityStatusCode.Error, triage.Status);
        Assert.Equal(ActivityStatusCode.Error, workflow.Status);
    }

    [Fact]
    public async Task DependencyInjectionSetup_AddsChatClientSpansUnderAgentFrameworkSpans()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["AZURE_AI_OFFLINE_DEMO"] = "true" })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMultiAgentWorkflow(configuration);
        await using var provider = services.BuildServiceProvider();
        using var recorder = new SpanRecorder();
        using var root = recorder.Start();

        var result = await provider
            .GetRequiredService<ITriageComplianceOrchestrator>()
            .EvaluateAsync(new WorkflowRequest("Question about my invoice."));

        var chatClientSpans = recorder.Spans.Where(s => s.Source.Name == WorkflowTelemetry.ChatClientSourceName).ToList();
        Assert.Equal(2, chatClientSpans.Count);
        Assert.All(chatClientSpans, span =>
        {
            var parent = recorder.Spans.Single(s => s.SpanId == span.ParentSpanId);
            Assert.Equal(WorkflowTelemetry.AgentSourceName, parent.Source.Name);
        });
        Assert.Equal(2, result.Steps.Count);
    }

    [Fact]
    public async Task GuardrailOverride_IsRecordedOnWorkflowSpan()
    {
        using var recorder = new SpanRecorder();
        using var root = recorder.Start();
        var client = MockClient(
            Json(Triage(TriageCategory.Security, Severity.Critical, requiresCompliance: true)),
            Json(Decision(ComplianceStatus.Approved, "GEN-001")));

        await CreateOrchestrator(client).EvaluateAsync(new WorkflowRequest("Breach in progress."));

        var workflow = Assert.Single(recorder.Spans, s => s.OperationName == WorkflowTelemetry.WorkflowSpanName);
        Assert.Equal(true, workflow.GetTagItem("compliance.guardrail_override"));
        Assert.Equal("RequiresHumanEscalation", workflow.GetTagItem("compliance.status"));
    }
}
