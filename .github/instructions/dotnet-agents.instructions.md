---
applyTo: "src/**/*.cs,src/**/*.csproj,tests/**/*.cs,tests/**/*.csproj"
---

# .NET 10 & Microsoft Agent Framework Rules

1. **Solution Structure (`src/` & `tests/`):**
   - `src/MultiAgentWorkflow.Contracts/` — Shared DTOs, JSON schemas, `WorkflowRequest`, `TriageResult`, `ComplianceDecision`, and `WorkflowExecutionResponse`.
   - `src/MultiAgentWorkflow.Agents/` — Agent definitions (`TriageAgentFactory`, `ComplianceAgentFactory`), workflow orchestrator (`TriageComplianceOrchestrator`), system prompts, and OpenTelemetry `ActivitySource` instrumentation.
   - `src/MultiAgentWorkflow.Api/` — ASP.NET Core Minimal API (`POST /api/workflows/evaluate`, `GET /health/live`, `GET /health/ready`), Scalar/OpenAPI docs, global exception handling (`ProblemDetails`), and `ServiceDefaults` OpenTelemetry setup.
   - `tests/MultiAgentWorkflow.UnitTests/` — xUnit tests verifying workflow state transitions, structured output parsing, compliance rejection/approval routing, and trace span emission using mocked `IChatClient` / agent stubs.

2. **Agent Pipeline Behavior:**
   - **Step 1 (Triage Agent):** Classifies incoming customer/operational requests into `Category` (`Billing`, `Security`, `AccountAccess`, `DataPrivacy`, `General`), `Severity` (`Low`, `Medium`, `High`, `Critical`), `SuggestedAction`, and `RequiresComplianceReview` (boolean). Must return strictly typed JSON (`TriageResult`).
   - **Step 2 (Compliance Reviewer Agent):** Evaluates the original request + `TriageResult` against regulatory/policy guardrails (PII exposure, financial threshold limits, unauthorized data export). Outputs `ComplianceDecision` (`Approved`, `Rejected`, `RequiresHumanEscalation`), `PolicyCitations` (list of violated/checked rules), `RedactedSummary`, and `FinalResponse`.
   - **Orchestration:** Pass correlation IDs (`TraceId`) across both agents and record token usage, latency, and decision metadata as OpenTelemetry span attributes (`agent.name`, `agent.step`, `compliance.status`).