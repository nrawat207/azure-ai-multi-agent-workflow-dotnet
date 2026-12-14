using Microsoft.Extensions.AI;
using MultiAgentWorkflow.Agents;
using MultiAgentWorkflow.Contracts;

namespace MultiAgentWorkflow.UnitTests;

public class ScannerAndContractTests
{
    [Theory]
    [InlineData("My SSN is 123-45-6789", SensitiveSignals.Ssn)]
    [InlineData("Card 4111 1111 1111 1111 was charged", SensitiveSignals.PaymentCard)]
    [InlineData("Contact me at jane.doe@contoso.com", SensitiveSignals.Email)]
    [InlineData("Please export all customer records", SensitiveSignals.BulkExportIntent)]
    [InlineData("What are your opening hours?", SensitiveSignals.None)]
    [InlineData("Order number 1234567890123 shipped", SensitiveSignals.None)]
    public void Scan_DetectsExpectedSignals(string text, SensitiveSignals expected) =>
        Assert.Equal(expected, SensitiveDataScanner.Scan(text));

    [Fact]
    public void Redact_RemovesSsnCardAndEmail()
    {
        var redacted = SensitiveDataScanner.Redact("SSN 123-45-6789, card 4111-1111-1111-1111, mail a@b.io");

        Assert.DoesNotContain("123-45-6789", redacted);
        Assert.DoesNotContain("4111", redacted);
        Assert.DoesNotContain("a@b.io", redacted);
        Assert.Equal(3, redacted.Split(SensitiveDataScanner.RedactionToken).Length - 1);
    }

    [Fact]
    public void Validate_RejectsEmptyAndOversizedMessages()
    {
        Assert.True(new WorkflowRequest("  ").Validate().ContainsKey("Message"));
        Assert.True(new WorkflowRequest(new string('x', WorkflowRequest.MaxMessageLength + 1)).Validate().ContainsKey("Message"));
        Assert.True(new WorkflowRequest("ok", CustomerId: new string('c', 129)).Validate().ContainsKey("CustomerId"));
        Assert.Empty(new WorkflowRequest("A valid request").Validate());
    }

    [Fact]
    public void JsonSchema_ForStructuredOutputs_IncludesDescriptionsAndEnumValues()
    {
        var triageSchema = AIJsonUtilities.CreateJsonSchema(typeof(TriageResult), serializerOptions: WorkflowJson.Options).ToString();
        var decisionSchema = AIJsonUtilities.CreateJsonSchema(typeof(ComplianceDecision), serializerOptions: WorkflowJson.Options).ToString();

        Assert.Contains("Business category of the request.", triageSchema);
        Assert.Contains("AccountAccess", triageSchema);
        Assert.Contains("Critical", triageSchema);
        Assert.Contains("RequiresHumanEscalation", decisionSchema);
        Assert.Contains("policyCitations", decisionSchema, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Contracts_RoundTripThroughSharedJsonOptions()
    {
        var decision = new ComplianceDecision(ComplianceStatus.Rejected, ["PII-001"], "summary", "final");

        var json = System.Text.Json.JsonSerializer.Serialize(decision, WorkflowJson.Options);
        var back = System.Text.Json.JsonSerializer.Deserialize<ComplianceDecision>(json, WorkflowJson.Options);

        Assert.Contains("\"status\":\"Rejected\"", json);
        Assert.Equal(decision.Status, back!.Status);
        Assert.Equal(decision.PolicyCitations, back.PolicyCitations);
    }

    [Fact]
    public void Guardrails_NeverWeakenAnAlreadyRejectedDecision()
    {
        var triage = new TriageResult(TriageCategory.General, Severity.Low, "n/a", false, "n/a");
        var rejected = new ComplianceDecision(ComplianceStatus.Rejected, ["PII-001"], "s", "f");

        var (decision, overridden) = ComplianceGuardrails.Enforce(triage, rejected, SensitiveSignals.None);

        Assert.False(overridden);
        Assert.Equal(ComplianceStatus.Rejected, decision.Status);
    }
}
