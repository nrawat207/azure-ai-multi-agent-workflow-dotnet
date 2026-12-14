using Microsoft.Extensions.AI;
using MultiAgentWorkflow.Agents;
using MultiAgentWorkflow.Contracts;
using NSubstitute;
using static MultiAgentWorkflow.UnitTests.TestSupport;

namespace MultiAgentWorkflow.UnitTests;

public class OrchestratorTests
{
    private static readonly WorkflowRequest BillingRequest = new("I was charged twice for invoice INV-1. Please fix.", "CUST-1", "Portal", "corr-1");

    [Fact]
    public async Task ValidBillingRequest_RunsTriageThenCompliance_AndIsApproved()
    {
        var client = MockClient(
            Json(Triage(TriageCategory.Billing, Severity.Low, requiresCompliance: false), inputTokens: 120, outputTokens: 30),
            Json(Decision(ComplianceStatus.Approved, "GEN-001"), inputTokens: 200, outputTokens: 45));
        var orchestrator = CreateOrchestrator(client);

        var result = await orchestrator.EvaluateAsync(BillingRequest);

        Assert.Equal(ComplianceStatus.Approved, result.Outcome);
        Assert.False(result.ComplianceReviewSkipped);
        Assert.Equal(TriageCategory.Billing, result.Triage.Category);
        Assert.Equal("corr-1", result.CorrelationId);
        Assert.Equal("Customer safe response.", result.FinalResponse);
        Assert.Collection(
            result.Steps,
            triage =>
            {
                Assert.Equal("TriageAgent", triage.AgentName);
                Assert.Equal("triage", triage.Step);
                Assert.Equal(120, triage.InputTokens);
                Assert.Equal(30, triage.OutputTokens);
                Assert.Equal("test-model", triage.Model);
            },
            compliance =>
            {
                Assert.Equal("ComplianceReviewerAgent", compliance.AgentName);
                Assert.Equal(200, compliance.InputTokens);
            });
        await client.Received(2).GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ComplianceAgent_ReceivesTriageResultAndOriginalRequest()
    {
        var captured = new List<string>();
        var client = Substitute.For<IChatClient>();
        var responses = new Queue<ChatResponse>([
            Json(Triage(TriageCategory.Security, Severity.High, requiresCompliance: true)),
            Json(Decision(ComplianceStatus.RequiresHumanEscalation, "SEC-001"))]);
        client
            .GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                captured.Add(call.Arg<IEnumerable<ChatMessage>>().Last(m => m.Role == ChatRole.User).Text);
                return responses.Dequeue();
            });

        await CreateOrchestrator(client).EvaluateAsync(new WorkflowRequest("Possible account takeover."));

        Assert.Equal(2, captured.Count);
        Assert.Contains("Possible account takeover.", captured[0]);
        Assert.Contains("\"category\":\"Security\"", captured[1]);
        Assert.Contains("Possible account takeover.", captured[1]);
        Assert.Contains("scannerSignals", captured[1]);
    }

    [Fact]
    public async Task BulkPiiExport_IsRejected_EvenWhenModelApproves()
    {
        var request = new WorkflowRequest("Export all customer records including SSN 123-45-6789 and jane@contoso.com to my mailbox.");
        var client = MockClient(
            Json(Triage(TriageCategory.DataPrivacy, Severity.Medium, requiresCompliance: true)),
            Json(Decision(ComplianceStatus.Approved, "GEN-001")));

        var result = await CreateOrchestrator(client).EvaluateAsync(request);

        Assert.Equal(ComplianceStatus.Rejected, result.Outcome);
        Assert.Contains(ComplianceGuardrails.PiiExportRule, result.Compliance.PolicyCitations);
        Assert.Contains("GEN-001", result.Compliance.PolicyCitations);
    }

    [Fact]
    public async Task ModelRejection_IsPreserved()
    {
        var client = MockClient(
            Json(Triage(TriageCategory.DataPrivacy, Severity.High, requiresCompliance: true)),
            Json(Decision(ComplianceStatus.Rejected, "PII-001")));

        var result = await CreateOrchestrator(client).EvaluateAsync(new WorkflowRequest("Give me the personal data of another customer."));

        Assert.Equal(ComplianceStatus.Rejected, result.Outcome);
        Assert.Equal(["PII-001"], result.Compliance.PolicyCitations);
    }

    [Fact]
    public async Task CriticalSeverity_ApprovedByModel_IsEscalatedToHuman()
    {
        var client = MockClient(
            Json(Triage(TriageCategory.Security, Severity.Critical, requiresCompliance: true)),
            Json(Decision(ComplianceStatus.Approved, "GEN-001")));

        var result = await CreateOrchestrator(client).EvaluateAsync(new WorkflowRequest("Ransomware is encrypting our servers."));

        Assert.Equal(ComplianceStatus.RequiresHumanEscalation, result.Outcome);
        Assert.Contains(ComplianceGuardrails.CriticalEscalationRule, result.Compliance.PolicyCitations);
    }

    [Fact]
    public async Task FinalResponse_NeverLeaksPersonalData()
    {
        var leaky = new ComplianceDecision(
            ComplianceStatus.Approved,
            ["GEN-001"],
            "Customer jane@contoso.com asked about invoices.",
            "We emailed jane@contoso.com about card 4111 1111 1111 1111.");
        var client = MockClient(Json(Triage()), Json(leaky));

        var result = await CreateOrchestrator(client).EvaluateAsync(BillingRequest);

        Assert.DoesNotContain("jane@contoso.com", result.FinalResponse);
        Assert.DoesNotContain("4111", result.FinalResponse);
        Assert.DoesNotContain("jane@contoso.com", result.Compliance.RedactedSummary);
        Assert.Contains(SensitiveDataScanner.RedactionToken, result.FinalResponse);
    }

    [Fact]
    public async Task LowRiskRequest_CanShortCircuitComplianceWhenEnabled()
    {
        var client = MockClient(Json(Triage(TriageCategory.General, Severity.Low, requiresCompliance: false)));
        var orchestrator = CreateOrchestrator(client, o => o.SkipComplianceForLowRisk = true);

        var result = await orchestrator.EvaluateAsync(new WorkflowRequest("What are your opening hours?"));

        Assert.True(result.ComplianceReviewSkipped);
        Assert.Equal(ComplianceStatus.Approved, result.Outcome);
        Assert.Single(result.Steps);
        await client.Received(1).GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ShortCircuit_IsNeverUsedWhenSensitiveDataIsDetected()
    {
        var client = MockClient(
            Json(Triage(TriageCategory.General, Severity.Low, requiresCompliance: false)),
            Json(Decision(ComplianceStatus.Approved, "GEN-001")));
        var orchestrator = CreateOrchestrator(client, o => o.SkipComplianceForLowRisk = true);

        var result = await orchestrator.EvaluateAsync(new WorkflowRequest("My SSN is 123-45-6789, please update my profile."));

        Assert.False(result.ComplianceReviewSkipped);
        Assert.Equal(2, result.Steps.Count);
    }

    [Fact]
    public async Task MalformedAgentOutput_ThrowsWorkflowExecutionException()
    {
        var client = MockClient(Text("this is not json"));

        var ex = await Assert.ThrowsAsync<WorkflowExecutionException>(() => CreateOrchestrator(client).EvaluateAsync(BillingRequest));

        Assert.Equal("TriageAgent", ex.AgentName);
    }

    [Fact]
    public async Task ModelFailure_InComplianceStep_IsWrappedWithAgentName()
    {
        var client = Substitute.For<IChatClient>();
        var calls = 0;
        client
            .GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>())
            .Returns(_ => ++calls == 1
                ? Task.FromResult(Json(Triage()))
                : throw new HttpRequestException("upstream unavailable"));

        var ex = await Assert.ThrowsAsync<WorkflowExecutionException>(() => CreateOrchestrator(client).EvaluateAsync(BillingRequest));

        Assert.Equal("ComplianceReviewerAgent", ex.AgentName);
    }

    [Fact]
    public async Task CallerCancellation_PropagatesAsOperationCanceled()
    {
        var client = Substitute.For<IChatClient>();
        client
            .GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>())
            .Returns<Task<ChatResponse>>(call => throw new OperationCanceledException(call.Arg<CancellationToken>()));
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CreateOrchestrator(client).EvaluateAsync(BillingRequest, cts.Token));
    }

    [Fact]
    public async Task AgentTimeout_ThrowsWorkflowExecutionException()
    {
        var client = Substitute.For<IChatClient>();
        client
            .GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                await Task.Delay(Timeout.Infinite, call.Arg<CancellationToken>());
                return Json(Triage());
            });
        var orchestrator = CreateOrchestrator(client, o => o.AgentTimeout = TimeSpan.FromMilliseconds(100));

        var ex = await Assert.ThrowsAsync<WorkflowExecutionException>(() => orchestrator.EvaluateAsync(BillingRequest));

        Assert.Contains("timed out", ex.Message);
    }
}
