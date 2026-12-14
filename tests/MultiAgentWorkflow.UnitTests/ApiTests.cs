using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using MultiAgentWorkflow.Api.Endpoints;
using MultiAgentWorkflow.Contracts;

namespace MultiAgentWorkflow.UnitTests;

public class ApiTests
{
    private static WebApplicationFactory<Program> CreateFactory(bool offline) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("AZURE_AI_OFFLINE_DEMO", offline ? "true" : "false");
            builder.UseSetting("AZURE_AI_PROJECT_ENDPOINT", string.Empty);
            builder.UseSetting("AzureAI:ProjectEndpoint", string.Empty);
            builder.UseSetting("Telemetry:EnableConsoleExporter", "false");
        });

    public static TheoryData<string> SampleNames => new(SamplePayloads.All.Select(s => s.Name));

    [Theory]
    [MemberData(nameof(SampleNames))]
    public async Task Evaluate_ReturnsExpectedOutcome_ForEverySamplePayload(string name)
    {
        var sample = SamplePayloads.All.Single(s => s.Name == name);
        await using var factory = CreateFactory(offline: true);
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/workflows/evaluate", sample.Request, WorkflowJson.Options);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<WorkflowExecutionResponse>(WorkflowJson.Options);
        Assert.NotNull(body);
        Assert.Equal(sample.ExpectedOutcome, body.Outcome);
        Assert.Equal(sample.Request.CorrelationId, body.CorrelationId);
        Assert.Equal(2, body.Steps.Count);
        Assert.Equal(32, body.TraceId.Length);
    }

    [Fact]
    public async Task SamplePayloads_AreExposed()
    {
        await using var factory = CreateFactory(offline: true);
        using var client = factory.CreateClient();

        var payloads = await client.GetFromJsonAsync<List<SamplePayload>>("/api/workflows/sample-payloads", WorkflowJson.Options);

        Assert.Equal(3, payloads!.Count);
    }

    [Fact]
    public async Task Evaluate_WithEmptyMessage_ReturnsValidationProblem()
    {
        await using var factory = CreateFactory(offline: true);
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/workflows/evaluate", new { message = "" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Message", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Evaluate_WithoutFoundryConfiguration_ReturnsProblemDetails503()
    {
        await using var factory = CreateFactory(offline: false);
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/workflows/evaluate", new WorkflowRequest("Invoice question"), WorkflowJson.Options);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task HealthEndpoints_ReflectConfiguration()
    {
        await using var offline = CreateFactory(offline: true);
        using var offlineClient = offline.CreateClient();
        await using var unconfigured = CreateFactory(offline: false);
        using var unconfiguredClient = unconfigured.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await offlineClient.GetAsync("/health/live")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await offlineClient.GetAsync("/health/ready")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await unconfiguredClient.GetAsync("/health/live")).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await unconfiguredClient.GetAsync("/health/ready")).StatusCode);
    }

    [Fact]
    public async Task Evaluate_ContinuesCallerTraceContext()
    {
        await using var factory = CreateFactory(offline: true);
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/workflows/evaluate")
        {
            Content = JsonContent.Create(new WorkflowRequest("Question about my invoice."), options: WorkflowJson.Options)
        };
        request.Headers.Add("traceparent", "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01");

        var response = await client.SendAsync(request);
        var body = await response.Content.ReadFromJsonAsync<WorkflowExecutionResponse>(WorkflowJson.Options);

        Assert.Equal("4bf92f3577b34da6a3ce929d0e0e4736", body!.TraceId);
    }

    [Fact]
    public async Task OpenApiDocument_IsServed()
    {
        await using var factory = CreateFactory(offline: true);
        using var client = factory.CreateClient();

        var json = await client.GetStringAsync("/openapi/v1.json");

        Assert.Contains("/api/workflows/evaluate", json);
    }
}
