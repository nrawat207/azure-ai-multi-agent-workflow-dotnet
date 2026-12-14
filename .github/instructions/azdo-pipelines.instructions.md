---
applyTo: "pipelines/**/*.yml"
---

# Azure DevOps YAML Pipeline Rules

Create a production-grade pipeline at `pipelines/azure-pipelines.yml` plus reusable templates in `pipelines/templates/`:
1. **Stage 1: Build & Test (`CI`)**
   - Triggers on `main` and PRs.
   - Uses `UseDotNet@2` (`10.0.x`), runs `dotnet restore`, `dotnet build --configuration Release`, `dotnet test --collect:"XPlat Code Coverage"`, publishes test results, and runs `az bicep build --file infra/main.bicep` to validate IaC.
2. **Stage 2: Container Build & Push (`BuildImage`)**
   - Authenticates via Azure Resource Manager Workload Identity Federation (`AzureCLI@2`), logs into ACR (`az acr build` or Docker build/push tagged with `$(Build.BuildId)` and `latest`).
3. **Stage 3: Deploy Infrastructure & App (`DeployDev`)**
   - Runs `az deployment group what-if` followed by `az deployment group create` passing `imageTag=$(Build.BuildId)`, then verifies the ACA endpoint health check (`curl -f https://<fqdn>/health/ready`).