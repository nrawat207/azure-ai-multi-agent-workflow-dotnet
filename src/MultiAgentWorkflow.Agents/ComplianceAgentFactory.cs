using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MultiAgentWorkflow.Contracts;

namespace MultiAgentWorkflow.Agents;

/// <summary>Builds the Compliance Reviewer Agent (step 2) with enforced <see cref="ComplianceDecision"/> structured output.</summary>
public sealed class ComplianceAgentFactory(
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
                Name = WorkflowTelemetry.ComplianceAgentName,
                Description = "Reviews a triaged request against regulatory and policy guardrails and issues a compliance decision.",
                ChatOptions = new ChatOptions
                {
                    Instructions = AgentPrompts.ComplianceInstructions,
                    Temperature = 0,
                    ResponseFormat = ChatResponseFormat.ForJsonSchema<ComplianceDecision>(
                        WorkflowJson.Options,
                        schemaName: nameof(ComplianceDecision),
                        schemaDescription: "Compliance decision for the triaged request.")
                }
            },
            loggerFactory);

        return agent
            .AsBuilder()
            .UseOpenTelemetry(WorkflowTelemetry.AgentSourceName, otel => otel.EnableSensitiveData = options.Value.EnableSensitiveTelemetry)
            .Build();
    }
}
