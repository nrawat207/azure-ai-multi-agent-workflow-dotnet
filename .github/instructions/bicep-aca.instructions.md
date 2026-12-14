---
applyTo: "infra/**/*.bicep,infra/**/*.bicepparam,Dockerfile"
---

# Azure Bicep & Container Apps Rules

1. **Modular Bicep Structure (`infra/`):**
   - `infra/main.bicep` — Resource-group scoped orchestrator accepting `environmentName`, `location`, `imageTag`, and `aiModelDeploymentName`.
   - `infra/modules/observability.bicep` — Log Analytics Workspace + Application Insights (workspace-based).
   - `infra/modules/acr.bicep` — Azure Container Registry (Basic/Standard SKU, admin user disabled).
   - `infra/modules/ai-foundry.bicep` — Azure AI Services / AI Foundry Hub & Project (or `Microsoft.CognitiveServices/accounts` kind `AIServices`) with serverless/standard model deployment (`gpt-4o-mini` or `gpt-4.1-mini`) and Application Insights diagnostic link.
   - `infra/modules/container-app.bicep` — Container Apps Environment + Container App with System-Assigned Managed Identity, `AcrPull` role assignment, `Azure AI Developer` / `Cognitive Services OpenAI User` role assignment on AI Foundry, health probes (`/health/live`, `/health/ready`), and `APPLICATIONINSIGHTS_CONNECTION_STRING` + `AZURE_AI_PROJECT_ENDPOINT` env vars.
   - `infra/main.dev.bicepparam` — Ready-to-use parameter file for `dev`.

2. **Container Best Practices:**
   - Multi-stage `Dockerfile` using `mcr.microsoft.com/dotnet/sdk:10.0` for build/publish and `mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled` (non-root user `app`) for runtime on port `8080`.