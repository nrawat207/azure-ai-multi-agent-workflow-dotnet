# Azure DevOps Setup (Workload Identity Federation)

The pipeline in [`pipelines/azure-pipelines.yml`](../pipelines/azure-pipelines.yml) authenticates to Azure with **no stored secrets** by using an Azure Resource Manager
service connection backed by **Workload Identity Federation (OIDC)**.

```mermaid
flowchart LR
    P[Azure DevOps pipeline] -->|OIDC token| SC[Service connection<br/>sc-azure-multiagent-dev]
    SC -->|federated credential| APP[Entra ID app registration]
    APP -->|Contributor + RBAC Administrator| RG[(rg-multiagent-dev)]
```

| Item | Name used in the pipeline |
| --- | --- |
| Service connection | `sc-azure-multiagent-dev` |
| Variable group | `vg-multiagent-dev` |
| Environment | `multiagent-dev` |
| Pipeline file | `pipelines/azure-pipelines.yml` |

## Prerequisites

* Azure subscription where you can create resource groups and assign roles (Owner or User Access Administrator on the target scope).
* Azure DevOps organization + project with permission to create service connections, variable groups and pipelines.
* Azure CLI 2.60 or later (`az login`).
* Quota for the chosen model (`gpt-4.1-mini`, `GlobalStandard`) in the chosen region (default `eastus2`).

## Step 1 - Create the resource group

```bash
az login
az account set --subscription "<SUBSCRIPTION_ID>"
az group create --name rg-multiagent-dev --location eastus2
```

## Step 2 - Create the service connection (recommended: automatic)

1. Azure DevOps -> **Project settings** -> **Service connections** -> **New service connection** -> **Azure Resource Manager**.
2. Choose **App registration (automatic)** with credential **Workload identity federation**.
3. Scope level **Subscription**, select the subscription and resource group `rg-multiagent-dev`.
4. Name it **`sc-azure-multiagent-dev`** and keep *Grant access permission to all pipelines* off (you will authorize it on first run).
5. Azure DevOps creates the Entra ID app registration and the federated credential for you. Note the **Service Principal (app) id** shown in the connection's *Overview*.

### Alternative: manual app registration + federated credential

```bash
ORG_NAME="<azure-devops-organization>"
PROJECT_NAME="<azure-devops-project>"
ORG_ID="<azure-devops-organization-guid>"       # Organization settings -> Overview -> "Microsoft Entra tenant"/ organization id
SC_NAME="sc-azure-multiagent-dev"

APP_ID=$(az ad app create --display-name "sp-azdo-multiagent-dev" --query appId -o tsv)
az ad sp create --id "$APP_ID"

az ad app federated-credential create --id "$APP_ID" --parameters "{
  \"name\": \"azdo-multiagent-dev\",
  \"issuer\": \"https://vstoken.dev.azure.com/${ORG_ID}\",
  \"subject\": \"sc://${ORG_NAME}/${PROJECT_NAME}/${SC_NAME}\",
  \"audiences\": [\"api://AzureADTokenExchange\"]
}"
```

Then create the service connection with **App registration or managed identity (manual)** + **Workload identity federation**, paste the application (client) id, tenant id, subscription id and name it `sc-azure-multiagent-dev`.
If Azure DevOps shows a different *Issuer* / *Subject identifier* on the connection, use those exact values for the federated credential.

## Step 3 - Grant Azure RBAC to the service principal

The deployment creates role assignments (AcrPull, OpenAI User, Azure AI User, Monitoring Metrics Publisher), so `Contributor` alone is **not** enough.

```bash
SP_OBJECT_ID=$(az ad sp show --id "$APP_ID" --query id -o tsv)
RG_ID=$(az group show --name rg-multiagent-dev --query id -o tsv)

az role assignment create --assignee-object-id "$SP_OBJECT_ID" --assignee-principal-type ServicePrincipal \
  --role "Contributor" --scope "$RG_ID"

az role assignment create --assignee-object-id "$SP_OBJECT_ID" --assignee-principal-type ServicePrincipal \
  --role "Role Based Access Control Administrator" --scope "$RG_ID"
```

> Tip: constrain the RBAC Administrator role with a role-assignment condition that only allows the four role definitions listed above (principle of least privilege).

## Step 4 - Create the variable group `vg-multiagent-dev`

Pipelines -> **Library** -> **+ Variable group** -> name `vg-multiagent-dev`:

| Variable | Example value | Secret? |
| --- | --- | --- |
| `AZURE_RESOURCE_GROUP` | `rg-multiagent-dev` | No |
| `AZURE_LOCATION` | `eastus2` | No |

No secret variables are required. Authorize the pipeline to use the group (Pipeline permissions).

## Step 5 - Create the environment

Pipelines -> **Environments** -> **New environment** -> name **`multiagent-dev`** (resource: *None*).
Add **Approvals and checks** (for example a required reviewer) if you want a manual gate before every deployment.

## Step 6 - Register the pipeline

1. Pipelines -> **New pipeline** -> choose your repository (Azure Repos Git or GitHub).
2. **Existing Azure Pipelines YAML file** -> branch `main`, path `/pipelines/azure-pipelines.yml`.
3. **Save** (do not run yet) and open the pipeline's **Security**/first run to **Permit** the service connection, variable group and environment.
4. Run it.

## What the pipeline does

| Stage | Trigger | Actions |
| --- | --- | --- |
| `CI` | `main` and every PR | `UseDotNet@2` (10.0.x), `dotnet restore`, `dotnet build -c Release`, `dotnet test --collect:"XPlat Code Coverage"`, publish test + coverage results, `az bicep build` for `main.bicep` and `main.dev.bicepparam`. |
| `BuildImage` | `main` only | `AzureCLI@2` (OIDC): create the resource group, deploy platform infra with `DEPLOY_APP=false` (ACR, AI Foundry, observability), `az acr login`, `docker build/push` tagged `$(Build.BuildId)` and `latest`. |
| `DeployDev` (`templates/deploy-stage.yml`) | after `BuildImage` | `az deployment group what-if`, `az deployment group create` with `IMAGE_TAG=$(Build.BuildId)` (creates a new Container App revision), list revisions, `curl -f https://<fqdn>/health/ready` with retries, end-to-end smoke call to `/api/workflows/evaluate`. |

`infra/main.dev.bicepparam` reads `IMAGE_TAG` and `DEPLOY_APP` from environment variables so the same parameter file serves both phases.

## Adding another environment

1. Create `infra/main.test.bicepparam` (copy the dev file, change `environmentName`, capacity and replicas).
2. Create `sc-azure-multiagent-test`, `vg-multiagent-test` and environment `multiagent-test`.
3. Add another `- template: templates/deploy-stage.yml` block with `dependsOn: DeployDev` and the new names.

## Troubleshooting

| Symptom | Likely cause / fix |
| --- | --- |
| `AADSTS700213` / `AADSTS70025` no matching federated identity | The federated credential issuer/subject does not match the service connection. Copy the values shown on the service connection. |
| `AuthorizationFailed ... roleAssignments/write` | The service principal lacks `Role Based Access Control Administrator` (Step 3). |
| `InvalidTemplateDeployment ... InsufficientQuota` | No quota for the model in that region. Lower `aiModelCapacity`, change `location`, or pick another model/version in `main.dev.bicepparam`. |
| `ContainerAppOperationError ... MANIFEST_UNKNOWN` | Image tag not found in ACR. Ensure `BuildImage` succeeded for the same `Build.BuildId`. |
| `docker push` unauthorized | The service principal needs `Contributor` (or `AcrPush`) on the registry. |
| `/health/ready` returns 503 | `AZURE_AI_PROJECT_ENDPOINT` is missing or invalid; check the deployment outputs and container app environment variables. |
| Smoke test returns 502 | The app identity role assignments can take a few minutes to propagate; re-run the stage. |
