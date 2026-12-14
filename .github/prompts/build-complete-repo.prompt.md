---
agent: agent
description: Autonomously generate the complete azure-ai-multi-agent-workflow-dotnet repository including .NET 10 solution, Microsoft Agent Framework pipeline, OpenTelemetry tracing, Bicep IaC, Azure DevOps pipelines, tests, HTTP samples, docs, and README.
---

Use the `azure-agent-blueprint` skill and follow all workspace instructions in `.github/copilot-instructions.md` and `.github/instructions/*.md`.

Build the **complete** `azure-ai-multi-agent-workflow-dotnet` repository iteratively without stopping until every deliverable below exists on disk and builds cleanly:

### Phase 1: .NET 10 Solution & Agent Pipeline (`src/` & `tests/`)
1. Create `azure-ai-multi-agent-workflow-dotnet.sln`, `Directory.Build.props` (centralized `.NET 10` settings, warnings as errors), `Directory.Packages.props` (Central Package Management with `Microsoft.Agents.AI`, `Azure.AI.Projects`, `Azure.Identity`, `Azure.Monitor.OpenTelemetry.AspNetCore`, `Microsoft.AspNetCore.OpenApi`, `Scalar.AspNetCore`, `xunit`, `NSubstitute`), `.gitignore`, and `.dockerignore`.
2. Implement `src/MultiAgentWorkflow.Contracts/` with strongly-typed records, enums, and JSON schema descriptions for `WorkflowRequest`, `TriageResult`, `ComplianceDecision`, `AgentStepTelemetry`, and `WorkflowExecutionResponse`.
3. Implement `src/MultiAgentWorkflow.Agents/` with:
   - `AgentOptions` configuration binding (`ProjectEndpoint`, `ModelDeploymentName`, `EnableSensitiveTelemetry`).
   - `TriageAgentFactory` and `ComplianceAgentFactory` using Microsoft Agent Framework abstractions and structured JSON output enforcement.
   - `TriageComplianceOrchestrator` executing Triage -> Compliance sequentially, short-circuiting or flagging escalations, and wrapping each agent call in custom `System.Diagnostics.Activity` spans with `gen_ai.*` and `agent.*` tags.
   - Dependency injection extension `AddMultiAgentWorkflow()`.
4. Implement `src/MultiAgentWorkflow.Api/` with:
   - `Program.cs` configuring `DefaultAzureCredential`, OpenTelemetry tracing + metrics to Azure Monitor & Console, OpenAPI + Scalar UI, `ProblemDetails`, and health checks (`/health/live`, `/health/ready`).
   - Minimal API endpoints (`POST /api/workflows/evaluate`, `GET /api/workflows/sample-payloads`).
   - `appsettings.json` and `appsettings.Development.json`.
5. Implement `tests/MultiAgentWorkflow.UnitTests/` with comprehensive unit tests covering valid triage/compliance approval, compliance rejection on PII/high-risk requests, and `ActivityListener` verification of OpenTelemetry spans.

### Phase 2: Containerization, Bicep IaC & Azure DevOps (`infra/`, `pipelines/`, `Dockerfile`)
6. Create multi-stage `Dockerfile` (`.NET 10` SDK -> Chiseled runtime).
7. Create `infra/main.bicep`, `infra/main.dev.bicepparam`, and modular Bicep files in `infra/modules/` (`observability.bicep`, `acr.bicep`, `ai-foundry.bicep`, `container-app.bicep`) with Managed Identity RBAC role assignments (`AcrPull`, `Cognitive Services OpenAI User` / `Azure AI Developer`).
8. Create `pipelines/azure-pipelines.yml` and `pipelines/templates/deploy-stage.yml` for Azure DevOps CI/CD (Build/Test -> ACR Push -> Bicep Deploy -> Health Verification).

### Phase 3: Samples, Documentation & Comprehensive README (`samples/`, `docs/`, `README.md`)
9. Create `samples/requests.http` with ready-to-run VS Code REST Client requests (Standard Billing Triage -> Approved, Suspicious Bulk PII Export -> Compliance Rejected, Security Incident -> Escalated).
10. Create `docs/architecture.md`, `docs/tracing-and-observability.md`, and `docs/azure-devops-setup.md` with Mermaid diagrams and KQL queries.
11. Create a client-ready root `README.md` matching the exact 5-section + Documentation + Author footer structure defined in `azure-agent-blueprint` (`# Multi-Agent Orchestration on .NET 10 & Azure AI Foundry`, badges, Executive Summary blockquote, `1. Business Problem & Use Cases`, `2. Solution Architecture` with Mermaid diagram and decision highlights, `3. Estimated Monthly Azure Cost (FinOps)` table, `4. Quickstart Deployment` with step-by-step local run + Azure deployment instructions, `5. Repository Structure`, links to `docs/architecture.md`, `docs/tracing-and-observability.md`, and `docs/azure-devops-setup.md`, and the `Need Help Implementing This in Production?` section for Narendra Rawat).

### Phase 4: Verification
12. Run `dotnet restore` and `dotnet build` (and `dotnet test`) via terminal to verify zero compilation or test errors, fixing any package or API signature issues immediately before finishing.