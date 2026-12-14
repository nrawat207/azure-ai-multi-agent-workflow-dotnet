using MultiAgentWorkflow.Contracts;

namespace MultiAgentWorkflow.Agents;

/// <summary>Executes the sequential Triage -> Compliance Reviewer workflow.</summary>
public interface ITriageComplianceOrchestrator
{
    Task<WorkflowExecutionResponse> EvaluateAsync(WorkflowRequest request, CancellationToken cancellationToken = default);
}
