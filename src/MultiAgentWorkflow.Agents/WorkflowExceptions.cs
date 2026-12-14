namespace MultiAgentWorkflow.Agents;

/// <summary>Raised when an agent call fails or returns output that violates the structured-output contract.</summary>
public sealed class WorkflowExecutionException(string agentName, string message, Exception? innerException = null)
    : Exception(message, innerException)
{
    public string AgentName { get; } = agentName;
}

/// <summary>Raised when the Azure AI Foundry connection has not been configured.</summary>
public sealed class WorkflowConfigurationException(string message) : Exception(message);
