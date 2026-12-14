using System.ComponentModel;

namespace MultiAgentWorkflow.Contracts;

/// <summary>Inbound customer or operational request submitted to the workflow.</summary>
public sealed record WorkflowRequest(
    [property: Description("Free-text customer or operational request to evaluate.")]
    string Message,
    [property: Description("Optional customer or tenant identifier used for correlation. Never include secrets.")]
    string? CustomerId = null,
    [property: Description("Optional originating channel, for example Email, Portal or Chat.")]
    string? Channel = null,
    [property: Description("Optional caller-supplied correlation identifier echoed in the response.")]
    string? CorrelationId = null)
{
    public const int MaxMessageLength = 8000;
    public const int MaxMetadataLength = 128;

    /// <summary>Validates the request and returns field-level errors (empty when valid).</summary>
    public IReadOnlyDictionary<string, string[]> Validate()
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(Message))
        {
            errors[nameof(Message)] = ["Message is required."];
        }
        else if (Message.Length > MaxMessageLength)
        {
            errors[nameof(Message)] = [$"Message must not exceed {MaxMessageLength} characters."];
        }

        ValidateMetadata(nameof(CustomerId), CustomerId, errors);
        ValidateMetadata(nameof(Channel), Channel, errors);
        ValidateMetadata(nameof(CorrelationId), CorrelationId, errors);

        return errors;
    }

    private static void ValidateMetadata(string name, string? value, Dictionary<string, string[]> errors)
    {
        if (value is { Length: > MaxMetadataLength })
        {
            errors[name] = [$"{name} must not exceed {MaxMetadataLength} characters."];
        }
    }
}
