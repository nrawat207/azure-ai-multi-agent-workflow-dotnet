using Azure.Identity;
using Azure.Monitor.OpenTelemetry.AspNetCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using MultiAgentWorkflow.Agents;
using MultiAgentWorkflow.Api.Health;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace MultiAgentWorkflow.Api.Extensions;

/// <summary>OpenTelemetry and health check defaults shared by every environment.</summary>
public static class ServiceDefaultsExtensions
{
    public const string ServiceName = "multi-agent-workflow-api";

    public static IHostApplicationBuilder AddServiceDefaults(this IHostApplicationBuilder builder)
    {
        builder.AddObservability();

        builder.Services
            .AddHealthChecks()
            .AddCheck<FoundryConfigurationHealthCheck>("foundry-configuration", HealthStatus.Unhealthy, tags: ["ready"]);

        return builder;
    }

    private static void AddObservability(this IHostApplicationBuilder builder)
    {
        var configuration = builder.Configuration;
        var connectionString = configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"];
        var consoleExporter = configuration.GetValue("Telemetry:EnableConsoleExporter", builder.Environment.IsDevelopment());

        var otel = builder.Services
            .AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(ServiceName, serviceVersion: typeof(ServiceDefaultsExtensions).Assembly.GetName().Version?.ToString()))
            .WithTracing(tracing =>
            {
                tracing
                    .AddSource(
                        WorkflowTelemetry.ActivitySourceName,
                        WorkflowTelemetry.ChatClientSourceName,
                        WorkflowTelemetry.AgentSourceName)
                    .AddHttpClientInstrumentation();

                if (consoleExporter)
                {
                    tracing.AddConsoleExporter();
                }
            })
            .WithMetrics(metrics =>
            {
                metrics
                    .AddMeter(WorkflowTelemetry.MeterName)
                    .AddHttpClientInstrumentation();

                if (consoleExporter)
                {
                    metrics.AddConsoleExporter();
                }
            });

        if (!string.IsNullOrWhiteSpace(connectionString))
        {
            // Entra ID (Managed Identity) authenticated ingestion; Azure Monitor also adds ASP.NET Core instrumentation.
            otel.UseAzureMonitor(options =>
            {
                options.ConnectionString = connectionString;
                options.Credential = new DefaultAzureCredential();
            });
        }
        else
        {
            otel.WithTracing(tracing => tracing.AddAspNetCoreInstrumentation())
                .WithMetrics(metrics => metrics.AddAspNetCoreInstrumentation());
        }
    }

    public static WebApplication MapDefaultEndpoints(this WebApplication app)
    {
        app.MapHealthChecks("/health/live", new() { Predicate = _ => false });
        app.MapHealthChecks("/health/ready", new() { Predicate = check => check.Tags.Contains("ready") });
        return app;
    }
}
