# Architecture

This document describes how the **Triage Agent -> Compliance Reviewer Agent** pipeline is built, secured and deployed.

## 1. End-to-end flow

```mermaid
sequenceDiagram
    autonumber
    actor Client
    participant API as ACA API<br/>(.NET 10 Minimal API)
    participant Orc as TriageComplianceOrchestrator
    participant Scan as SensitiveDataScanner<br/>+ ComplianceGuardrails
    participant TA as Triage Agent<br/>(Microsoft.Agents.AI)
    participant CA as Compliance Reviewer Agent<br/>(Microsoft.Agents.AI)
    participant F as Azure AI Foundry<br/>(model deployment)
    participant AI as Application Insights<br/>+ Foundry Tracing

    Client->>API: POST /api/workflows/evaluate (traceparent?)
    API->>API: Validate request, rate limit
    API->>Orc: EvaluateAsync(WorkflowRequest)
    Orc->>Scan: Scan(message) -> signals (SSN, card, email, bulk export)
    Orc->>TA: RunAsync<TriageResult>(request)
    TA->>F: chat (JSON schema = TriageResult)
    F-->>TA: Category, Severity, SuggestedAction, RequiresComplianceReview
    TA-->>Orc: TriageResult (typed)
    alt low risk AND SkipComplianceForLowRisk AND no sensitive signals
        Orc-->>Orc: synthetic Approved (GEN-001), review skipped
    else compliance review
        Orc->>CA: RunAsync<ComplianceDecision>(request + triage + signals)
        CA->>F: chat (JSON schema = ComplianceDecision)
        F-->>CA: Status, PolicyCitations, RedactedSummary, FinalResponse
        CA-->>Orc: ComplianceDecision (typed)
        Orc->>Scan: Enforce(triage, decision, signals)
        Scan-->>Orc: final decision (can only get stricter) + redaction
    end
    Orc-->>API: WorkflowExecutionResponse (outcome, steps, traceId)
    API-->>Client: 200 OK (or ProblemDetails 400/429/502/503)
    API--)AI: spans, metrics, logs (Entra ID authenticated)
    F--)AI: Foundry diagnostics via linked connection
```

## 2. Component view

```mermaid
flowchart LR
    Client([Client / Demo UI]) -->|HTTPS| ACA

    subgraph RG[Azure resource group]
      subgraph ACA[Container Apps Environment]
        APP[Container App<br/>.NET 10 + Microsoft Agent Framework<br/>System-assigned identity]
      end
      ACR[(Azure Container Registry<br/>admin user disabled)]
      subgraph AIS[Azure AI Foundry account + project]
        MODEL[Model deployment<br/>gpt-4.1-mini]
      end
      LA[(Log Analytics)]
      APPI[Application Insights]
      UAMI[User-assigned identity<br/>AcrPull only]
    end

    UAMI -. AcrPull .-> ACR
    APP -->|image pull via UAMI| ACR
    APP -->|DefaultAzureCredential<br/>OpenAI User + Azure AI User| MODEL
    APP -->|Entra ID ingestion<br/>Monitoring Metrics Publisher| APPI
    APPI --> LA
    AIS -->|diagnostics + AppInsights connection| LA
    ACA -->|platform logs| LA
```

### Projects

| Project | Responsibility |
| --- | --- |
| `MultiAgentWorkflow.Contracts` | Records/enums with `[Description]` JSON-schema metadata: `WorkflowRequest`, `TriageResult`, `ComplianceDecision`, `AgentStepTelemetry`, `WorkflowExecutionResponse`. |
| `MultiAgentWorkflow.Agents` | `AgentOptions`, `TriageAgentFactory`, `ComplianceAgentFactory`, `TriageComplianceOrchestrator`, deterministic guardrails, telemetry definitions, Foundry chat-client factory, `AddMultiAgentWorkflow()`. |
| `MultiAgentWorkflow.Api` | Minimal API, OpenAPI + Scalar, ProblemDetails, rate limiting, health checks, OpenTelemetry setup. |
| `MultiAgentWorkflow.UnitTests` | xUnit + NSubstitute tests for orchestration, guardrails, span emission and the HTTP surface. |

## 3. Structured outputs

Both agents are `ChatClientAgent` instances created with `ChatOptions.ResponseFormat = ChatResponseFormat.ForJsonSchema<T>()`
(`T` = `TriageResult` or `ComplianceDecision`). The model is therefore constrained to the JSON schema generated from the contracts
(property descriptions and string enum values included), and the orchestrator reads the answer with `AIAgent.RunAsync<T>()`.

* Enums serialize as strings (`JsonStringEnumConverter`) so the schema shows `Approved | Rejected | RequiresHumanEscalation`.
* Temperature is `0` for repeatable classification.
* Any malformed or empty output raises `WorkflowExecutionException(agentName, ...)` which the API maps to **502 ProblemDetails**.
* Each agent call has a configurable timeout (`AzureAI:AgentTimeout`, default 60 s).

## 4. Guardrail enforcement (defence in depth)

A language model must never be the only control for compliance, so the workflow layers deterministic checks around it:

1. **Input scanning** - `SensitiveDataScanner` detects SSNs, Luhn-valid payment card numbers, e-mail addresses and bulk-export intent without any model call. The signals are passed to the Compliance Reviewer as evidence.
2. **Prompt hardening** - system prompts mark the request as untrusted data and the request is passed as JSON.
3. **Post-decision enforcement** - `ComplianceGuardrails.Enforce` can only make decisions **stricter**:
   * bulk export intent + personal data -> `Rejected` (`GUARD-PII-EXPORT-001`) even if the model said `Approved`;
   * `Critical` severity + `Approved` -> `RequiresHumanEscalation` (`GUARD-CRITICAL-ESC-001`).
4. **Output redaction** - SSNs, card numbers and e-mail addresses are removed from `RedactedSummary` and `FinalResponse`.
5. **Fail-safe default** - compliance review runs for every request. `AzureAI:SkipComplianceForLowRisk=true` enables a short-circuit that still never applies when sensitive signals, Security/DataPrivacy categories, severity >= High or `RequiresComplianceReview` are present.

Overrides are logged and tagged on the workflow span (`compliance.guardrail_override=true`).

## 5. Why a custom sequential orchestrator?

The Microsoft Agent Framework workflow builders are excellent for graph-style flows. This reference intentionally keeps a small, explicit orchestrator because the flow needs
conditional short-circuiting, deterministic guardrails between steps and a precise span hierarchy (`Workflow.TriageCompliance` -> `Agent.Triage` / `Agent.ComplianceReviewer`).
The agents themselves are standard `AIAgent` instances, so moving to `AgentWorkflowBuilder.BuildSequential(...)` later only replaces `TriageComplianceOrchestrator`.

## 6. Identity & RBAC matrix (zero secrets)

No API keys, connection secrets or registry passwords exist anywhere. The Foundry account has `disableLocalAuth: true`, ACR has `adminUserEnabled: false`, and Application Insights has `DisableLocalAuth: true` (Entra-authenticated ingestion).

| Principal | Scope | Role | Purpose |
| --- | --- | --- | --- |
| Container App **system-assigned** identity | AI Services (Foundry) account | `Cognitive Services OpenAI User` | Call the model deployment |
| Container App system-assigned identity | AI Services (Foundry) account | `Azure AI User` | Foundry project data-plane (Responses API via project endpoint) |
| Container App system-assigned identity | Application Insights | `Monitoring Metrics Publisher` | Entra ID authenticated telemetry ingestion |
| **User-assigned** identity `id-maw-<env>-acrpull` (attached to the app) | Container Registry | `AcrPull` | Pull the image |
| Azure DevOps service principal (Workload Identity Federation) | Resource group | `Contributor` + `Role Based Access Control Administrator` | Deploy Bicep incl. role assignments, push images |
| Developer running locally | AI Services (Foundry) account | `Azure AI User` | `DefaultAzureCredential` via `az login` |

> **Why a user-assigned identity for ACR?** A Container App with a *system-assigned* registry identity cannot be created in a single
> deployment because the identity (and its `AcrPull` assignment) does not exist until the app does. A dedicated user-assigned identity is created and authorised first, which makes the
> template deployable in one pass. Runtime access to AI Foundry and Application Insights still uses the **system-assigned** identity, which `DefaultAzureCredential` selects automatically.

## 7. Deployment topology

| Resource | Bicep module | Notes |
| --- | --- | --- |
| Log Analytics + workspace-based Application Insights | `infra/modules/observability.bicep` | 30 day retention, Entra-only ingestion |
| Azure Container Registry | `infra/modules/acr.bicep` | Basic by default, admin user disabled |
| Azure AI Foundry account, project, model deployment, App Insights connection, diagnostics | `infra/modules/ai-foundry.bicep` | `kind: AIServices`, `GlobalStandard` pay-per-token deployment |
| Container Apps environment + app, identities, role assignments | `infra/modules/container-app.bicep` | Probes on `/health/live` + `/health/ready`, HTTP autoscaling, logs via Azure Monitor |
| Orchestrator | `infra/main.bicep` | Parameters: `environmentName`, `location`, `imageTag`, `aiModelDeploymentName`, `deployApp` |

`deployApp=false` provisions everything except the Container App so the first image can be pushed before the app is created (the pipeline does this automatically in the `BuildImage` stage).

## 8. API surface

| Method | Path | Description |
| --- | --- | --- |
| `POST` | `/api/workflows/evaluate` | Run Triage -> Compliance. Rate limited (default 30/min/IP). |
| `GET` | `/api/workflows/sample-payloads` | Demo requests for Approved / Rejected / Escalated outcomes. |
| `GET` | `/health/live` | Process liveness (no dependencies). |
| `GET` | `/health/ready` | Readiness: Foundry endpoint configured (no model call). |
| `GET` | `/scalar`, `/openapi/v1.json` | Interactive API docs and OpenAPI document. |

Errors use RFC 9457 `application/problem+json` with a `traceId` extension: `400` validation, `429` throttled, `502` agent failure/invalid output, `503` AI backend not configured.

## 9. Offline demo mode

`AZURE_AI_OFFLINE_DEMO=true` swaps Azure AI Foundry for `OfflineDemoChatClient`, a deterministic rule-based `IChatClient`. It lets you demo the API, orchestration,
guardrails and tracing with no Azure subscription, and drives the HTTP integration tests. It logs a warning at start-up, makes `/health/ready` report `Degraded`, and must never be enabled in Azure.

## 10. Hardening checklist before real production use

* Put the API behind authentication (Container Apps built-in Entra authentication or Azure API Management) - the reference endpoint is anonymous so it can be demoed quickly.
* Move to a private networking model (VNet-integrated environment, private endpoints for Foundry/ACR) and set `publicNetworkAccess: Disabled`.
* Use `Standard`/`Premium` ACR, zone redundancy and a minimum of two replicas.
* Keep `EnableSensitiveTelemetry=false`; it records prompts and completions on spans.
* Add content-safety filters (Foundry guardrails / Azure AI Content Safety) and evaluation runs for prompt regression testing.
