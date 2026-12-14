---
name: azure-agent-blueprint
description: Reference architecture, observability schema, documentation templates, and end-to-end verification standards for the .NET 10 Microsoft Agent Framework + Azure AI Foundry + ACA repository.
---

# Azure AI Multi-Agent Reference Blueprint

When generating architecture docs, Mermaid diagrams, and runbooks for this repository, enforce the following deliverables:

## 1. Documentation Suite (`docs/`)
- `docs/architecture.md`:
  - End-to-end Mermaid sequence & component diagram (`Client -> ACA API -> Triage Agent -> Compliance Agent -> Azure AI Foundry -> App Insights Tracing`).
  - Explanation of Structured Outputs, Guardrail Enforcement, and Managed Identity RBAC matrix.
- `docs/tracing-and-observability.md`:
  - Exact OpenTelemetry span hierarchy (`POST /api/workflows/evaluate` -> `Agent.Triage` -> `Agent.ComplianceReviewer` -> `gen_ai.chat`).
  - KQL queries for Application Insights (`requests`, `dependencies`, `traces`) to inspect agent token usage, latency, and compliance rejection rates.
- `docs/azure-devops-setup.md`:
  - Step-by-step instructions to create the Entra ID App Registration / Federated Credential, Azure DevOps Service Connection (`sc-azure-multiagent-dev`), Variable Group (`vg-multiagent-dev`), and pipeline registration.

## 2. Root `README.md` Requirements
Generate a client-ready root `README.md` strictly following this structure and tailored to `azure-ai-multi-agent-workflow-dotnet`:

1. **Title & Badges:**
   - Heading: `# Multi-Agent Orchestration on .NET 10 & Azure AI Foundry`
   - Include Azure Deploy badge, `.NET 10` badge, `IaC: Bicep` badge, and `Observability: OpenTelemetry` badge.
2. **Executive Summary Blockquote:**
   - 1–2 sentences covering the Triage Agent -> Compliance Reviewer Agent pipeline, Azure AI Foundry + Container Apps deployment, and end-to-end tracing/compliance outcome.
3. **Section 1: Business Problem & Use Cases (`## 1. Business Problem & Use Cases`)**
   - `The Challenge`, `Ideal For`, and `Key Outcomes` (zero hardcoded secrets via Managed Identity, deterministic compliance review, repeatable Bicep/Azure DevOps delivery).
4. **Section 2: Solution Architecture (`## 2. Solution Architecture`)**
   - Mermaid diagram showing `Client -> ACA API (.NET 10 + Microsoft Agent Framework) -> Triage Agent & Compliance Reviewer Agent -> Azure AI Foundry -> Azure Monitor / Application Insights` (plus ACR).
   - `Architecture Decision Highlights` covering Microsoft Agent Framework 2-step orchestration, Azure Container Apps over AKS, and zero-secret `DefaultAzureCredential` / Managed Identity.
5. **Section 3: Estimated Monthly Azure Cost (FinOps) (`## 3. Estimated Monthly Azure Cost (FinOps)`)**
   - Markdown table with columns `Environment`, `Included Resources`, `Est. Monthly Cost (USD)`, and `Cost Optimization Lever` covering `Dev / Sandbox` and `Production (Baseline)` for Container Apps, Azure AI Foundry model tokens/deployment, ACR, and Log Analytics/App Insights.
6. **Section 4: Quickstart Deployment (`## 4. Quickstart Deployment`)**
   - `Prerequisites` (`.NET 10 SDK`, Azure CLI, Bicep CLI, Docker, Azure AI Foundry project, Azure DevOps project).
   - Step-by-step local run (`dotnet restore`, `dotnet build`, `dotnet test`, configuring Azure AI Foundry endpoint/model, `dotnet run`, testing with `samples/requests.http` / `curl` for both Approved and Compliance-Rejected cases).
   - Step-by-step Azure Bicep deployment (`az group create`, `az deployment group what-if`, `az deployment group create`, ACR push) and `azd` / Azure DevOps pointer.
7. **Section 5: Repository Structure (`## 5. Repository Structure`)**
   - Clean directory tree covering `.github/`, `infra/`, `pipelines/`, `src/`, `tests/`, `samples/`, `docs/`, and `README.md`.
8. **Documentation Links (`## Documentation`)**
   - Explicit links to `./docs/architecture.md`, `./docs/tracing-and-observability.md`, and `./docs/azure-devops-setup.md` with brief descriptions.
9. **Author / Consulting Footer (`## Need Help Implementing This in Production?`)**
   - Credit **Narendra Rawat** — Senior .NET, Azure & Agentic AI Architect (15+ years experience), with clean links/placeholders for Architecture Audits & Custom Implementations and Video Walkthroughs.