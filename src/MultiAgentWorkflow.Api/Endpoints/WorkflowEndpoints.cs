using Microsoft.AspNetCore.Http.HttpResults;
using MultiAgentWorkflow.Agents;
using MultiAgentWorkflow.Contracts;

namespace MultiAgentWorkflow.Api.Endpoints;

public static class WorkflowEndpoints
{
    public const string RateLimitPolicy = "evaluate";

    public static IEndpointRouteBuilder MapWorkflowEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/workflows").WithTags("Workflows");

        group.MapPost("/evaluate", EvaluateAsync)
            .WithName("EvaluateWorkflow")
            .WithSummary("Run the Triage -> Compliance Reviewer workflow")
            .WithDescription("Classifies the request with the Triage Agent, then reviews it with the Compliance Reviewer Agent and returns a typed decision plus per-agent telemetry and the W3C trace id.")
            .RequireRateLimiting(RateLimitPolicy);

        group.MapGet("/sample-payloads", () => TypedResults.Ok(SamplePayloads.All))
            .WithName("GetSamplePayloads")
            .WithSummary("Demo requests for approved, rejected and escalated outcomes");

        return app;
    }

    private static async Task<Results<Ok<WorkflowExecutionResponse>, ValidationProblem>> EvaluateAsync(
        WorkflowRequest request,
        ITriageComplianceOrchestrator orchestrator,
        CancellationToken cancellationToken)
    {
        var errors = request.Validate();
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors.ToDictionary(e => e.Key, e => e.Value));
        }

        var response = await orchestrator.EvaluateAsync(request, cancellationToken);
        return TypedResults.Ok(response);
    }
}
