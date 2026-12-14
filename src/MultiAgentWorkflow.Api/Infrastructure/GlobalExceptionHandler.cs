using System.Diagnostics;
using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using MultiAgentWorkflow.Agents;

namespace MultiAgentWorkflow.Api.Infrastructure;

/// <summary>Maps domain and infrastructure failures to RFC 9457 ProblemDetails without leaking internals.</summary>
public sealed class GlobalExceptionHandler(IProblemDetailsService problemDetailsService, ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            httpContext.Response.StatusCode = 499;
            return true;
        }

        var (status, title, detail) = exception switch
        {
            WorkflowConfigurationException ex => (StatusCodes.Status503ServiceUnavailable, "AI backend not configured", ex.Message),
            WorkflowExecutionException ex => (StatusCodes.Status502BadGateway, "Agent execution failed", ex.Message),
            BadHttpRequestException ex => (ex.StatusCode, "Invalid request", ex.Message),
            JsonException => (StatusCodes.Status400BadRequest, "Invalid request body", "The request body is not valid JSON."),
            _ => (StatusCodes.Status500InternalServerError, "Unexpected error", "An unexpected error occurred.")
        };

        if (status >= 500)
        {
            logger.LogError(exception, "Request failed with {Status}: {Title}", status, title);
        }
        else
        {
            logger.LogWarning("Request rejected with {Status}: {Title}", status, title);
        }

        httpContext.Response.StatusCode = status;
        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = new ProblemDetails
            {
                Status = status,
                Title = title,
                Detail = detail,
                Extensions = { ["traceId"] = Activity.Current?.TraceId.ToString() ?? httpContext.TraceIdentifier }
            }
        });
    }
}
