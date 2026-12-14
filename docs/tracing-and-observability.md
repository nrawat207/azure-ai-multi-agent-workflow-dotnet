# Tracing & Observability

Every workflow execution produces **one correlated trace** that is visible in Application Insights (and, through the linked connection, in the Azure AI Foundry **Tracing** experience).

## 1. Telemetry pipeline

| Signal | Producer | Name / source | Destination |
| --- | --- | --- | --- |
| Traces | ASP.NET Core instrumentation | `POST /api/workflows/evaluate` | Azure Monitor (Entra ID auth), console in Development |
| Traces | `WorkflowTelemetry.ActivitySource` | `MultiAgentWorkflow.Agents` (`Workflow.TriageCompliance`, `Agent.Triage`, `Agent.ComplianceReviewer`) | same |
| Traces | Microsoft Agent Framework `UseOpenTelemetry` | `MultiAgentWorkflow.AgentFramework` (`invoke_agent`, `chat`) | same |
| Traces | `Microsoft.Extensions.AI` `UseOpenTelemetry` on the Foundry client | `MultiAgentWorkflow.ChatClient` (`chat`) | same |
| Metrics | `WorkflowTelemetry.Meter` | `workflow.executions`, `gen_ai.client.token.usage`, `agent.duration` | Azure Monitor `customMetrics` |
| Logs | `ILogger` | guardrail overrides, failures | `traces` table |

Setup lives in [`ServiceDefaultsExtensions.cs`](../src/MultiAgentWorkflow.Api/Extensions/ServiceDefaultsExtensions.cs).
Azure Monitor is enabled when `APPLICATIONINSIGHTS_CONNECTION_STRING` is present (set by Bicep); the connection string contains no secret and ingestion is authenticated with `DefaultAzureCredential`
(the Container App identity holds `Monitoring Metrics Publisher`). Set `Telemetry:EnableConsoleExporter=true` for console output (default in Development).

## 2. Span hierarchy

```text
POST /api/workflows/evaluate                      (ASP.NET Core, SERVER)         <- incoming traceparent honoured
└─ Workflow.TriageCompliance                      (MultiAgentWorkflow.Agents)    workflow.id, compliance.status, compliance.skipped, compliance.guardrail_override
   ├─ Agent.Triage                                (MultiAgentWorkflow.Agents)    agent.name, agent.step, gen_ai.* , triage.category, triage.severity
   │  └─ invoke_agent TriageAgent                 (Agent Framework)
   │     └─ chat <model>                          (gen_ai.chat; Agent Framework)
   │        └─ chat <model>                       (gen_ai.chat; Foundry IChatClient: tokens, model, finish reason)
   └─ Agent.ComplianceReviewer                    (MultiAgentWorkflow.Agents)    agent.name, agent.step, gen_ai.*, compliance.status
      └─ invoke_agent ComplianceReviewerAgent     (Agent Framework)
         └─ chat <model>                          (gen_ai.chat; Agent Framework)
            └─ chat <model>                       (gen_ai.chat; Foundry IChatClient)
```

The `Agent.Triage` span always ends before `Agent.ComplianceReviewer` starts (sequential orchestration); both are children of `Workflow.TriageCompliance`. This hierarchy is asserted by `TelemetryTests`.
The same `traceId` is returned in `WorkflowExecutionResponse.traceId` and in ProblemDetails `traceId`, and honours an incoming W3C `traceparent` header.

### Tag reference

| Tag | Span | Meaning |
| --- | --- | --- |
| `agent.name`, `gen_ai.agent.name` | Agent spans | `TriageAgent` / `ComplianceReviewerAgent` |
| `agent.step` | Agent spans | `triage` / `compliance` |
| `gen_ai.operation.name` | Agent spans | `invoke_agent` |
| `gen_ai.request.model` | Agent spans | Model deployment name |
| `gen_ai.usage.input_tokens` / `gen_ai.usage.output_tokens` | Agent spans | Token usage reported by the model |
| `triage.category`, `triage.severity` | Triage + workflow span | Classification result |
| `compliance.status` | Compliance + workflow span | `Approved`, `Rejected`, `RequiresHumanEscalation` |
| `compliance.skipped` | Workflow span | Compliance review short-circuited |
| `compliance.guardrail_override` | Workflow span | A deterministic guardrail tightened the decision |
| `workflow.id`, `workflow.correlation_id` | Workflow span | Execution id and caller-supplied correlation id |

Prompts and completions are **not** recorded unless `AzureAI:EnableSensitiveTelemetry=true` (development only).

## 3. Viewing traces

* **Application Insights -> Investigate -> Transaction search / End-to-end transaction details**: search by `operation_Id` (= `traceId`).
* **Azure AI Foundry portal -> Tracing**: the Bicep template creates an `AppInsights` connection on the Foundry account so `gen_ai.*` spans are visible next to the model deployment.
* **Locally**: run in Development; spans and metrics print to the console.

## 4. KQL queries (Application Insights / Log Analytics)

Custom `ActivitySource` spans are `InProc` rows in `dependencies`; span attributes are in `customDimensions`. Replace the time range as needed.

### 4.1 Follow a single execution end to end

```kusto
let traceId = "<traceId from the API response>";
union requests, dependencies, traces
| where operation_Id == traceId
| project timestamp, itemType, name, duration, success, operation_ParentId, id, message, customDimensions
| order by timestamp asc
```

### 4.2 Latency per agent (p50 / p95)

```kusto
dependencies
| where timestamp > ago(24h) and name in ("Agent.Triage", "Agent.ComplianceReviewer")
| summarize calls = count(), p50 = percentile(duration, 50), p95 = percentile(duration, 95), failures = countif(success == false) by name
```

### 4.3 Token usage per agent and hour

```kusto
dependencies
| where timestamp > ago(24h) and name in ("Agent.Triage", "Agent.ComplianceReviewer")
| extend inputTokens = tolong(customDimensions["gen_ai.usage.input_tokens"]),
         outputTokens = tolong(customDimensions["gen_ai.usage.output_tokens"])
| summarize inputTokens = sum(inputTokens), outputTokens = sum(outputTokens), calls = count() by name, bin(timestamp, 1h)
| order by timestamp desc
```

### 4.4 Compliance outcomes and rejection rate

```kusto
dependencies
| where timestamp > ago(7d) and name == "Workflow.TriageCompliance"
| extend status = tostring(customDimensions["compliance.status"]),
         category = tostring(customDimensions["triage.category"])
| summarize executions = count() by status, category
| order by executions desc
```

```kusto
dependencies
| where timestamp > ago(7d) and name == "Workflow.TriageCompliance"
| extend status = tostring(customDimensions["compliance.status"])
| summarize total = count(), rejected = countif(status == "Rejected"), escalated = countif(status == "RequiresHumanEscalation")
| extend rejectionRatePct = round(100.0 * rejected / total, 1), escalationRatePct = round(100.0 * escalated / total, 1)
```

### 4.5 Guardrail overrides (model approved but policy tightened)

```kusto
dependencies
| where timestamp > ago(7d) and name == "Workflow.TriageCompliance"
| where tostring(customDimensions["compliance.guardrail_override"]) == "True"
| project timestamp, operation_Id, status = tostring(customDimensions["compliance.status"]), correlation = tostring(customDimensions["workflow.correlation_id"])
| order by timestamp desc
```

### 4.6 API request health

```kusto
requests
| where timestamp > ago(1h) and name == "POST /api/workflows/evaluate"
| summarize requests = count(), failed = countif(success == false), p95 = percentile(duration, 95) by resultCode, bin(timestamp, 5m)
| order by timestamp desc
```

### 4.7 Agent failures with log context

```kusto
traces
| where timestamp > ago(24h) and severityLevel >= 3
| where message has "TriageAgent" or message has "ComplianceReviewerAgent" or message has "Guardrail"
| project timestamp, operation_Id, severityLevel, message
| order by timestamp desc
```

### 4.8 Metrics (`customMetrics`)

```kusto
customMetrics
| where timestamp > ago(24h) and name in ("workflow.executions", "gen_ai.client.token.usage", "agent.duration")
| extend agent = tostring(customDimensions["agent.name"]), status = tostring(customDimensions["compliance.status"])
| summarize value = sum(valueSum), samples = sum(valueCount) by name, agent, status, bin(timestamp, 1h)
```

### 4.9 Container App platform logs

```kusto
ContainerAppConsoleLogs_CL
| where TimeGenerated > ago(1h)
| project TimeGenerated, ContainerAppName_s, Log_s
| order by TimeGenerated desc
```

> Table names for Container Apps logs differ when the environment uses resource-specific tables (`ContainerAppConsoleLogs`); both are fed by the diagnostic setting created in Bicep.

## 5. Suggested alerts

| Alert | Signal |
| --- | --- |
| Agent failures > 3 in 5 min | `dependencies` with `name startswith "Agent."` and `success == false` |
| Rejection rate spike | Query 4.4 compared to the 7-day baseline |
| p95 latency > 20 s | Query 4.2 |
| Token budget | Query 4.3 summed per day versus the deployment quota |
