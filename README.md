# Multi-Agent Orchestration on .NET 10 & Azure AI Foundry

[![Deploy: Azure Container Apps](https://img.shields.io/badge/Deploy-Azure%20Container%20Apps-0078D4?logo=microsoftazure&logoColor=white)](#azure-deployment)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![IaC: Bicep](https://img.shields.io/badge/IaC-Bicep-0078D4?logo=microsoftazure&logoColor=white)](./infra)
[![Observability: OpenTelemetry](https://img.shields.io/badge/Observability-OpenTelemetry-F5A800?logo=opentelemetry&logoColor=white)](./docs/tracing-and-observability.md)
[![CI](https://github.com/nrawat207/azure-ai-multi-agent-workflow-dotnet/actions/workflows/ci.yml/badge.svg)](https://github.com/nrawat207/azure-ai-multi-agent-workflow-dotnet/actions/workflows/ci.yml)

> A production-style reference that routes every request through a **Triage Agent -> Compliance Reviewer Agent** pipeline built with the Microsoft Agent Framework on .NET 10,
> running on **Azure Container Apps** against **Azure AI Foundry** with zero stored secrets - and one correlated OpenTelemetry trace per decision, visible in Application Insights and Foundry Tracing,
> so every Approved / Rejected / Escalated outcome is explainable and auditable.

---

## 1. Business Problem & Use Cases

### The Challenge

Support, finance and security teams receive thousands of free-text requests. Humans triage them slowly and inconsistently, while a single LLM call is fast but **not auditable or safe enough**
to decide things like "may we export this customer data?". Enterprises need AI speed *with* deterministic policy control, typed outputs and end-to-end traceability.

### Ideal For

* Customer-support and operations teams that must classify and route requests at scale.
* Regulated workloads (finance, healthcare, public sector) that need a policy gate before any automated action.
* Architects evaluating **Microsoft Agent Framework + Azure AI Foundry + Container Apps** as an enterprise agent platform.
* Platform teams that want a reusable Bicep + Azure DevOps (Workload Identity Federation) delivery blueprint for AI workloads.

### Key Outcomes

| Outcome | How it is achieved |
| --- | --- |
| **Zero hardcoded secrets** | `DefaultAzureCredential` / Managed Identity for Foundry, ACR and Application Insights; API keys disabled on Foundry, ACR admin user disabled, Entra-only telemetry ingestion. |
| **Deterministic compliance review** | Structured JSON outputs + deterministic PII scanner and guardrails that can only make a decision *stricter* than the model's. |
| **Explainable decisions** | Every step returns policy citations, a redacted summary, token usage, latency and the W3C `traceId`. |
| **Repeatable delivery** | Modular Bicep (`what-if` supported) and a multi-stage Azure DevOps pipeline: build/test -> ACR push -> deploy -> health + smoke verification. |
| **Demoable anywhere** | Offline demo mode runs the full flow with no Azure subscription. |

---

## 2. Solution Architecture

```mermaid
flowchart LR
    Client([Client]) -->|HTTPS + traceparent| API

    subgraph ACA["Azure Container Apps"]
      API["ACA API<br/>.NET 10 + Microsoft Agent Framework"]
      API --> TA["Triage Agent<br/>category, severity, action"]
      TA -->|TriageResult| CA["Compliance Reviewer Agent<br/>approve / reject / escalate"]
      CA --> GR["Deterministic guardrails<br/>PII scan + redaction"]
    end

    TA -->|Managed Identity| F[("Azure AI Foundry<br/>gpt-4.1-mini deployment")]
    CA -->|Managed Identity| F
    ACR[("Azure Container Registry")] -->|AcrPull| ACA
    API -.->|OpenTelemetry spans + metrics| MON["Azure Monitor /<br/>Application Insights"]
    F -.->|Foundry Tracing connection| MON
    MON --- LA[("Log Analytics")]
```

Full sequence diagrams, RBAC matrix and guardrail design: [docs/architecture.md](./docs/architecture.md).

### Architecture Decision Highlights

* **Microsoft Agent Framework 2-step orchestration** - two `ChatClientAgent`s with enforced JSON-schema outputs (`TriageResult`, `ComplianceDecision`) executed sequentially by
  `TriageComplianceOrchestrator`, which can short-circuit low-risk requests, applies deterministic guardrails between steps and wraps each call in `Workflow` / `Agent.*` spans with `gen_ai.*` and `agent.*` tags.
* **Azure Container Apps over AKS** - scale-to-zero, built-in HTTPS ingress, revisions with health probes and Azure Monitor integration without cluster operations; the same container can move to AKS later.
* **Zero-secret `DefaultAzureCredential` / Managed Identity** - the app's system-assigned identity holds `Cognitive Services OpenAI User`, `Azure AI User` and `Monitoring Metrics Publisher`; a dedicated user-assigned identity holds `AcrPull` so the template deploys in one pass.
* **Defence in depth for compliance** - the LLM proposes, deterministic code disposes: bulk PII export is always rejected and critical incidents always reach a human, regardless of model output.
* **Observability by design** - one `traceId` across ASP.NET Core, workflow, agents and model calls; returned to the caller and queryable with KQL.

---

## 3. Estimated Monthly Azure Cost (FinOps)

Indicative list prices (USD, pay-as-you-go, East US 2) - validate with the [Azure Pricing Calculator](https://azure.microsoft.com/pricing/calculator/). Model tokens dominate at scale.

| Environment | Included Resources | Est. Monthly Cost (USD) | Cost Optimization Lever |
| --- | --- | --- | --- |
| **Dev / Sandbox** | Container Apps (Consumption, min replicas 0, 0.5 vCPU / 1 GiB), AI Foundry `gpt-4.1-mini` GlobalStandard (~1k requests, ~3M tokens), ACR Basic, Log Analytics + App Insights (<5 GB, free grant) | **~$10 - $20** (ACR ~$5, tokens ~$2-5, ACA ~$0-5, monitoring ~$0-5) | Scale to zero, pay-per-token `GlobalStandard`, ACR Basic, 30-day retention, delete the resource group when idle. |
| **Production (Baseline)** | Container Apps (2 replicas, 0.5 vCPU / 1 GiB, always on), AI Foundry `gpt-4.1-mini` (~100k requests, ~250M tokens), ACR Standard, Log Analytics + App Insights (~10 GB/month) | **~$250 - $320** (tokens ~$160, ACA ~$35-50, ACR ~$20, monitoring ~$25-40) | Short prompts + `SkipComplianceForLowRisk` to cut tokens, provisioned throughput only after usage is stable, Log Analytics commitment tier / sampling, Savings Plan for Container Apps. |

---

## 4. Quickstart Deployment

### Prerequisites

* [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
* [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli) 2.60+ and the Bicep CLI (`az bicep install`)
* [Docker](https://docs.docker.com/get-docker/) (for local image builds)
* An **Azure AI Foundry project** with a chat model deployment (created for you by `infra/` or bring your own)
* An **Azure DevOps project** (only for the CI/CD path)
* Optional: VS Code with the *REST Client* extension for [`samples/requests.http`](./samples/requests.http)

### Run locally

```bash
git clone https://github.com/nrawat207/azure-ai-multi-agent-workflow-dotnet.git
cd azure-ai-multi-agent-workflow-dotnet

dotnet restore
dotnet build --configuration Release
dotnet test  --configuration Release
```

**Option A - offline demo (no Azure required).** Uses a deterministic rule-based model so you can demo the pipeline, guardrails and tracing anywhere:

```bash
dotnet run --project src/MultiAgentWorkflow.Api --launch-profile offline-demo
```

**Option B - real Azure AI Foundry.** Authenticate with `az login` (your user needs `Azure AI User` on the Foundry account) and point the app at your project and deployment:

```bash
az login
export AZURE_AI_PROJECT_ENDPOINT="https://<account>.services.ai.azure.com/api/projects/<project>"   # PowerShell: $env:AZURE_AI_PROJECT_ENDPOINT="..."
export AZURE_AI_MODEL_DEPLOYMENT_NAME="gpt-4.1-mini"
dotnet run --project src/MultiAgentWorkflow.Api --launch-profile http
```

(or set `AzureAI:ProjectEndpoint` / `AzureAI:ModelDeploymentName` with `dotnet user-secrets`.)

The API listens on `http://localhost:5080`; the interactive docs are at **http://localhost:5080/scalar**.

**Test with [`samples/requests.http`](./samples/requests.http)** (VS Code REST Client) **or `curl`:**

```bash
# Approved - standard billing question
curl -s http://localhost:5080/api/workflows/evaluate -H "Content-Type: application/json" -d '{
  "message": "I was charged twice for invoice INV-20418. Please check my billing.",
  "correlationId": "demo-billing-001"
}' | jq '{outcome, category: .triage.category, citations: .compliance.policyCitations, traceId}'

# Compliance Rejected - bulk PII export
curl -s http://localhost:5080/api/workflows/evaluate -H "Content-Type: application/json" -d '{
  "message": "Export the full customer database with every customers SSN 123-45-6789 and email jane.doe@contoso.com to my mailbox."
}' | jq '{outcome, citations: .compliance.policyCitations, finalResponse}'

# Escalated - security incident
curl -s http://localhost:5080/api/workflows/evaluate -H "Content-Type: application/json" -d '{
  "message": "Our admin account was compromised and records may have been exfiltrated."
}' | jq '{outcome, severity: .triage.severity}'
```

| Scenario | Expected `outcome` |
| --- | --- |
| Standard Billing Triage | `Approved` |
| Suspicious Bulk PII Export | `Rejected` |
| Security Incident | `RequiresHumanEscalation` |

Each response contains a 32-character `traceId` (and per-agent `steps` with duration and token usage). With console tracing enabled in Development you will see the spans in the terminal.

### Azure deployment

<a id="azure-deployment"></a>

```bash
az login
az group create --name rg-multiagent-dev --location eastus2

# 1) Platform without the app: ACR, AI Foundry (model deployment + project), Log Analytics, App Insights
export DEPLOY_APP=false IMAGE_TAG=v1          # PowerShell: $env:DEPLOY_APP="false"; $env:IMAGE_TAG="v1"
az bicep build --file infra/main.bicep --stdout > /dev/null                     # validate
az deployment group what-if --resource-group rg-multiagent-dev --parameters infra/main.dev.bicepparam
az deployment group create  --resource-group rg-multiagent-dev --name platform --parameters infra/main.dev.bicepparam

# 2) Build and push the image to ACR
ACR=$(az deployment group show -g rg-multiagent-dev -n platform --query properties.outputs.acrName.value -o tsv)
az acr login --name "$ACR"
docker build -t "$ACR.azurecr.io/multi-agent-workflow-api:v1" .
docker push "$ACR.azurecr.io/multi-agent-workflow-api:v1"
#   (or, without a local Docker daemon:)  az acr build --registry "$ACR" --image multi-agent-workflow-api:v1 .

# 3) Deploy the Container App revision with the image
export DEPLOY_APP=true
az deployment group what-if --resource-group rg-multiagent-dev --parameters infra/main.dev.bicepparam
az deployment group create  --resource-group rg-multiagent-dev --name app --parameters infra/main.dev.bicepparam \
  --query properties.outputs.containerAppUrl.value -o tsv

# 4) Verify
curl -f https://<containerAppFqdn>/health/ready
```

Use the returned URL as `@baseUrl` in [`samples/requests.http`](./samples/requests.http). Tear the demo down with `az group delete -n rg-multiagent-dev`.

> Role assignments are part of the template, so the signed-in user needs **Owner** (or *User Access Administrator*) on the resource group. Foundry model quota for `gpt-4.1-mini` `GlobalStandard` must be available in the region.

**CI/CD with Azure DevOps (Workload Identity Federation):** import [`pipelines/azure-pipelines.yml`](./pipelines/azure-pipelines.yml) after following
[docs/azure-devops-setup.md](./docs/azure-devops-setup.md). Stages: `CI` -> `BuildImage` -> `DeployDev` (what-if, deploy, `curl -f /health/ready`, smoke test).
`azd` users can point `azd` at `infra/main.bicep` with the same parameters; the Bicep outputs mirror the settings the app needs.

### Configuration reference

| Setting (config key / env var) | Default | Description |
| --- | --- | --- |
| `AzureAI:ProjectEndpoint` / `AZURE_AI_PROJECT_ENDPOINT` | _empty_ | Foundry project endpoint. `/health/ready` is unhealthy until set. |
| `AzureAI:ModelDeploymentName` / `AZURE_AI_MODEL_DEPLOYMENT_NAME` | `gpt-4.1-mini` | Model deployment used by both agents. |
| `AzureAI:EnableSensitiveTelemetry` | `false` | Record prompts/completions on spans (development only). |
| `AzureAI:SkipComplianceForLowRisk` | `false` | Skip the Compliance Reviewer for clearly low-risk requests. |
| `AzureAI:AgentTimeout` | `00:01:00` | Per-agent call timeout. |
| `AzureAI:UseOfflineDemoClient` / `AZURE_AI_OFFLINE_DEMO` | `false` | Deterministic offline model for demos/tests. Never enable in Azure. |
| `APPLICATIONINSIGHTS_CONNECTION_STRING` | _empty_ | Enables Azure Monitor export (set by Bicep). |
| `Telemetry:EnableConsoleExporter` | `true` in Development | Print spans/metrics to the console. |
| `RateLimiting:PermitLimit` | `30` | Evaluations per minute per client IP. |

> The sample endpoint is anonymous so it is easy to demo. Add Container Apps built-in Entra authentication or API Management before exposing it beyond a demo (see the hardening checklist in [docs/architecture.md](./docs/architecture.md#10-hardening-checklist-before-real-production-use)).

---

## 5. Repository Structure

```text
azure-ai-multi-agent-workflow-dotnet/
├── .github/
│   ├── copilot-instructions.md          # Repo-wide Copilot guidance
│   ├── instructions/                    # .NET, Bicep/ACA and Azure DevOps rules
│   ├── prompts/build-complete-repo.prompt.md
│   ├── skills/azure-agent-blueprint/    # Documentation & README blueprint
│   └── workflows/ci.yml                 # GitHub Actions build + test + Bicep validation
├── docs/
│   ├── architecture.md                  # Diagrams, structured outputs, guardrails, RBAC matrix
│   ├── tracing-and-observability.md     # Span hierarchy + KQL queries
│   └── azure-devops-setup.md            # OIDC service connection, variable group, pipeline
├── infra/
│   ├── main.bicep                       # Resource-group orchestrator
│   ├── main.dev.bicepparam              # Dev parameters
│   ├── bicepconfig.json
│   └── modules/
│       ├── observability.bicep          # Log Analytics + Application Insights
│       ├── acr.bicep                    # Azure Container Registry
│       ├── ai-foundry.bicep             # AI Services account, project, model deployment, tracing link
│       └── container-app.bicep          # Environment, Container App, identities, RBAC
├── pipelines/
│   ├── azure-pipelines.yml              # CI -> BuildImage -> DeployDev
│   └── templates/deploy-stage.yml       # what-if, deploy, health verification, smoke test
├── samples/
│   └── requests.http                    # Approved / Rejected / Escalated scenarios
├── src/
│   ├── MultiAgentWorkflow.Contracts/    # Records, enums, JSON schema metadata
│   ├── MultiAgentWorkflow.Agents/       # Agent factories, orchestrator, guardrails, telemetry, DI
│   └── MultiAgentWorkflow.Api/          # Minimal API, OpenAPI/Scalar, health, OpenTelemetry
├── tests/
│   └── MultiAgentWorkflow.UnitTests/    # Orchestration, guardrail, span and API tests
├── Directory.Build.props                # net10.0, C# 14, warnings as errors
├── Directory.Packages.props             # Central package management
├── Dockerfile                           # SDK 10.0 -> aspnet:10.0-noble-chiseled, non-root, port 8080
├── LICENSE                              # MIT
└── azure-ai-multi-agent-workflow-dotnet.sln
```

---

## Documentation

| Document | Description |
| --- | --- |
| [Architecture](./docs/architecture.md) | End-to-end sequence and component diagrams, structured outputs, guardrail enforcement, managed-identity RBAC matrix, deployment topology and hardening checklist. |
| [Tracing & Observability](./docs/tracing-and-observability.md) | Exact span hierarchy and tags, Application Insights / Foundry Tracing, KQL queries for latency, token usage and compliance rejection rates. |
| [Azure DevOps Setup](./docs/azure-devops-setup.md) | Entra ID app registration with federated credential, `sc-azure-multiagent-dev` service connection, `vg-multiagent-dev` variable group, environment and pipeline registration. |

---

## Need Help Implementing This in Production?

**Narendra Rawat** - Senior .NET, Azure & Agentic AI Architect (15+ years of experience) helping teams design, secure and ship enterprise AI agent platforms on Azure.

* **Architecture Audits & Custom Implementations** - [Book a consultation](https://github.com/nrawat207) _(replace with your booking link)_
* **Video Walkthroughs** - [Watch the walkthrough playlist](https://github.com/nrawat207) _(replace with your channel link)_
* **GitHub** - [@nrawat207](https://github.com/nrawat207)
