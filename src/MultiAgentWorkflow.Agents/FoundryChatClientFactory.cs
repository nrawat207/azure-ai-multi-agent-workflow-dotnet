using Azure.AI.Extensions.OpenAI;
using Azure.AI.Projects;
using Azure.Core;
using Microsoft.Extensions.AI;

#pragma warning disable AAIP002, OPENAI001 // Foundry project Responses API surface is marked experimental by the SDK.

namespace MultiAgentWorkflow.Agents;

/// <summary>Creates the <see cref="IChatClient"/> backed by an Azure AI Foundry project using Entra ID authentication only.</summary>
public static class FoundryChatClientFactory
{
    public static IChatClient Create(AgentOptions options, TokenCredential credential)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(credential);

        if (!options.IsFoundryConfigured || !Uri.TryCreate(options.ProjectEndpoint, UriKind.Absolute, out var endpoint))
        {
            throw new WorkflowConfigurationException(
                "Azure AI Foundry is not configured. Set AzureAI:ProjectEndpoint (or AZURE_AI_PROJECT_ENDPOINT) to your Foundry project endpoint.");
        }

        var project = new AIProjectClient(endpoint, credential);
        return project
            .GetProjectOpenAIClient()
            .GetProjectResponsesClientForModel(options.ModelDeploymentName)
            .AsIChatClient();
    }
}
