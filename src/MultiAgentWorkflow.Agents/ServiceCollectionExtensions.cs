using Azure.Core;
using Azure.Identity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MultiAgentWorkflow.Agents;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the Triage -> Compliance workflow, agent factories and an OpenTelemetry-instrumented
    /// <see cref="IChatClient"/> authenticated with <see cref="DefaultAzureCredential"/> (Managed Identity in Azure).
    /// </summary>
    public static IServiceCollection AddMultiAgentWorkflow(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services
            .AddOptions<AgentOptions>()
            .Bind(configuration.GetSection(AgentOptions.SectionName))
            .PostConfigure(options => ApplyEnvironmentFallbacks(options, configuration))
            .ValidateDataAnnotations();

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<TokenCredential>(_ => new DefaultAzureCredential());

        services.TryAddSingleton<IChatClient>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<AgentOptions>>().Value;
            var loggerFactory = sp.GetService<ILoggerFactory>();

            IChatClient inner;
            if (options.UseOfflineDemoClient)
            {
                loggerFactory?.CreateLogger(nameof(OfflineDemoChatClient))
                    .LogWarning("Offline demo chat client is active. Responses are rule-based and NOT produced by Azure AI Foundry.");
                inner = new OfflineDemoChatClient();
            }
            else
            {
                inner = FoundryChatClientFactory.Create(options, sp.GetRequiredService<TokenCredential>());
            }

            return inner
                .AsBuilder()
                .UseOpenTelemetry(loggerFactory, WorkflowTelemetry.ChatClientSourceName, client => client.EnableSensitiveData = options.EnableSensitiveTelemetry)
                .Build();
        });

        services.TryAddSingleton<TriageAgentFactory>();
        services.TryAddSingleton<ComplianceAgentFactory>();
        services.TryAddSingleton<ITriageComplianceOrchestrator, TriageComplianceOrchestrator>();

        return services;
    }

    private static void ApplyEnvironmentFallbacks(AgentOptions options, IConfiguration configuration)
    {
        if (string.IsNullOrWhiteSpace(options.ProjectEndpoint))
        {
            options.ProjectEndpoint = configuration["AZURE_AI_PROJECT_ENDPOINT"];
        }

        var deployment = configuration["AZURE_AI_MODEL_DEPLOYMENT_NAME"];
        if (!string.IsNullOrWhiteSpace(deployment))
        {
            options.ModelDeploymentName = deployment;
        }

        if (bool.TryParse(configuration["AZURE_AI_OFFLINE_DEMO"], out var offline))
        {
            options.UseOfflineDemoClient = offline;
        }
    }
}
