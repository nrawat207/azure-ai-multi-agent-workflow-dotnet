using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MultiAgentWorkflow.Contracts;

namespace MultiAgentWorkflow.Agents;

/// <summary>Builds the Triage Agent (step 1) with enforced <see cref="TriageResult"/> structured output.</summary>
public sealed class TriageAgentFactory(
    IChatClient chatClient,
    IOptions<AgentOptions> options,
    ILoggerFactory? loggerFactory = null)
{
    public AIAgent Create()
    {
        var agent = new ChatClientAgent(
            chatClient,
            new ChatClientAgentOptions
            {
                Name = WorkflowTelemetry.TriageAgentName,
                Description = "Classifies requests by category and severity and decides whether compliance review is required.",
                ChatOptions = new ChatOptions
                {
                    Instructions = AgentPrompts.TriageInstructions,
                    Temperature = 0,
                    ResponseFormat = ChatResponseFormat.ForJsonSchema<TriageResult>(
                        WorkflowJson.Options,
                        schemaName: nameof(TriageResult),
                        schemaDescription: "Triage classification of the request.")
                }
            },
            loggerFactory);

        return agent
            .AsBuilder()
            .UseOpenTelemetry(WorkflowTelemetry.AgentSourceName, otel => otel.EnableSensitiveData = options.Value.EnableSensitiveTelemetry)
            .Build();
    }
}
