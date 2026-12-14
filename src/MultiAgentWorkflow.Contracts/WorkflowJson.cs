using System.Text.Json;
using System.Text.Json.Serialization;

namespace MultiAgentWorkflow.Contracts;

/// <summary>Shared JSON settings so agents, API and tests serialize contracts identically.</summary>
public static class WorkflowJson
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        Converters = { new JsonStringEnumConverter() }
    };
}
