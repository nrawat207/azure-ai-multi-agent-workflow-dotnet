using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MultiAgentWorkflow.Agents;
using MultiAgentWorkflow.Contracts;
using NSubstitute;

namespace MultiAgentWorkflow.UnitTests;

internal static class TestSupport
{
    public static ChatResponse Json<T>(T value, long? inputTokens = null, long? outputTokens = null) =>
        new(new ChatMessage(ChatRole.Assistant, JsonSerializer.Serialize(value, WorkflowJson.Options)))
        {
            Usage = inputTokens is null
                ? null
                : new UsageDetails
                {
                    InputTokenCount = inputTokens,
                    OutputTokenCount = outputTokens,
                    TotalTokenCount = inputTokens + outputTokens
                }
        };

    public static ChatResponse Text(string text) => new(new ChatMessage(ChatRole.Assistant, text));

    /// <summary>Creates a mocked <see cref="IChatClient"/> that returns the supplied responses in order.</summary>
    public static IChatClient MockClient(params ChatResponse[] responses)
    {
        var client = Substitute.For<IChatClient>();
        client
            .GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>())
            .Returns(responses[0], responses[1..]);
        return client;
    }

    public static TriageComplianceOrchestrator CreateOrchestrator(IChatClient client, Action<AgentOptions>? configure = null)
    {
        var options = new AgentOptions { ModelDeploymentName = "test-model" };
        configure?.Invoke(options);
        var wrapped = Options.Create(options);

        return new TriageComplianceOrchestrator(
            new TriageAgentFactory(client, wrapped),
            new ComplianceAgentFactory(client, wrapped),
            wrapped,
            NullLogger<TriageComplianceOrchestrator>.Instance);
    }

    public static TriageResult Triage(
        TriageCategory category = TriageCategory.Billing,
        Severity severity = Severity.Low,
        bool requiresCompliance = false) =>
        new(category, severity, "Follow the standard playbook.", requiresCompliance, "Test rationale.");

    public static ComplianceDecision Decision(ComplianceStatus status, params string[] citations) =>
        new(status, citations, "Summary of the request.", "Customer safe response.");

    /// <summary>Records every activity of the workflow sources that belongs to the trace started by <see cref="Start"/>.</summary>
    public sealed class SpanRecorder : IDisposable
    {
        private readonly ActivitySource _testSource = new("MultiAgentWorkflow.Tests");
        private readonly ActivityListener _listener;
        private readonly List<Activity> _stopped = [];
        private Activity? _root;

        public SpanRecorder()
        {
            _listener = new ActivityListener
            {
                ShouldListenTo = source => source.Name.StartsWith("MultiAgentWorkflow", StringComparison.Ordinal),
                Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
                ActivityStopped = activity =>
                {
                    lock (_stopped)
                    {
                        _stopped.Add(activity);
                    }
                }
            };
            ActivitySource.AddActivityListener(_listener);
        }

        public Activity Start()
        {
            _root = _testSource.StartActivity("test-root") ?? throw new InvalidOperationException("Listener did not sample the test activity.");
            return _root;
        }

        public IReadOnlyList<Activity> Spans
        {
            get
            {
                lock (_stopped)
                {
                    return _stopped.Where(a => a.TraceId == _root!.TraceId && a != _root).ToList();
                }
            }
        }

        public void Dispose()
        {
            _root?.Dispose();
            _listener.Dispose();
            _testSource.Dispose();
        }
    }
}
