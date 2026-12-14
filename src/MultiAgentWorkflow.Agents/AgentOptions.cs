using System.ComponentModel.DataAnnotations;

namespace MultiAgentWorkflow.Agents;

/// <summary>Configuration for the agent pipeline. Bound from the <c>AzureAI</c> configuration section.</summary>
public sealed class AgentOptions
{
    public const string SectionName = "AzureAI";

    /// <summary>Azure AI Foundry project endpoint, e.g. https://&lt;account&gt;.services.ai.azure.com/api/projects/&lt;project&gt;.</summary>
    public string? ProjectEndpoint { get; set; }

    /// <summary>Name of the model deployment inside the Foundry project (e.g. gpt-4.1-mini).</summary>
    [Required]
    public string ModelDeploymentName { get; set; } = "gpt-4.1-mini";

    /// <summary>When true, prompts and completions are recorded on spans. Keep false in production.</summary>
    public bool EnableSensitiveTelemetry { get; set; }

    /// <summary>
    /// Runs the deterministic offline demo model instead of Azure AI Foundry. Intended for local demos and
    /// automated tests only; never enable in a deployed environment.
    /// </summary>
    public bool UseOfflineDemoClient { get; set; }

    /// <summary>
    /// When true, requests classified as low risk by triage skip the Compliance Reviewer. Disabled by default so
    /// every request is reviewed (fail-safe).
    /// </summary>
    public bool SkipComplianceForLowRisk { get; set; }

    /// <summary>Maximum time allowed for a single agent call.</summary>
    [Range(typeof(TimeSpan), "00:00:05", "00:05:00")]
    public TimeSpan AgentTimeout { get; set; } = TimeSpan.FromSeconds(60);

    public bool IsFoundryConfigured =>
        Uri.TryCreate(ProjectEndpoint, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;
}
