using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using MultiAgentWorkflow.Agents;

namespace MultiAgentWorkflow.Api.Health;

/// <summary>Readiness check: verifies the app has a usable AI backend configuration without calling the model.</summary>
public sealed class FoundryConfigurationHealthCheck(IOptions<AgentOptions> options) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var value = options.Value;

        if (value.UseOfflineDemoClient)
        {
            return Task.FromResult(HealthCheckResult.Degraded("Offline demo client is active; Azure AI Foundry is not used."));
        }

        return Task.FromResult(
            value.IsFoundryConfigured
                ? HealthCheckResult.Healthy($"Azure AI Foundry configured (deployment '{value.ModelDeploymentName}').")
                : HealthCheckResult.Unhealthy("AzureAI:ProjectEndpoint is not configured."));
    }
}
