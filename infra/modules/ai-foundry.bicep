@description('Azure AI Services (Foundry) account name. Also used as the custom sub-domain, so it must be globally unique.')
@minLength(2)
@maxLength(64)
param accountName string

@description('Azure AI Foundry project name.')
param projectName string

@description('Azure region.')
param location string

@description('Resource tags.')
param tags object = {}

@description('Model deployment name referenced by the application (AZURE_AI_MODEL_DEPLOYMENT_NAME).')
param modelDeploymentName string = 'gpt-4.1-mini'

@description('Model name, for example gpt-4.1-mini or gpt-4o-mini.')
param modelName string = 'gpt-4.1-mini'

@description('Model version.')
param modelVersion string = '2025-04-14'

@description('Deployment SKU. GlobalStandard is pay-per-token (no reserved capacity).')
@allowed([
  'GlobalStandard'
  'Standard'
  'DataZoneStandard'
])
param modelSkuName string = 'GlobalStandard'

@description('Capacity in thousands of tokens per minute.')
@minValue(1)
param modelCapacity int = 30

@description('Log Analytics workspace that receives account diagnostics.')
param logAnalyticsWorkspaceId string

@description('Application Insights resource id linked to the Foundry project for Tracing.')
param appInsightsId string

@description('Application Insights connection string used by the Foundry Tracing connection.')
@secure()
param appInsightsConnectionString string

resource account 'Microsoft.CognitiveServices/accounts@2025-06-01' = {
  name: accountName
  location: location
  tags: tags
  kind: 'AIServices'
  sku: {
    name: 'S0'
  }
  identity: {
    type: 'SystemAssigned'
  }
  properties: {
    customSubDomainName: accountName
    allowProjectManagement: true
    publicNetworkAccess: 'Enabled'
    // Zero-secret posture: API keys are disabled; only Microsoft Entra ID / Managed Identity can call the endpoint.
    disableLocalAuth: true
  }
}

resource project 'Microsoft.CognitiveServices/accounts/projects@2025-06-01' = {
  parent: account
  name: projectName
  location: location
  tags: tags
  identity: {
    type: 'SystemAssigned'
  }
  properties: {
    displayName: projectName
    description: 'Triage -> Compliance multi-agent workflow project.'
  }
}

resource modelDeployment 'Microsoft.CognitiveServices/accounts/deployments@2025-06-01' = {
  parent: account
  name: modelDeploymentName
  sku: {
    name: modelSkuName
    capacity: modelCapacity
  }
  properties: {
    model: {
      format: 'OpenAI'
      name: modelName
      version: modelVersion
    }
    versionUpgradeOption: 'OnceNewDefaultVersionAvailable'
  }
  dependsOn: [
    project
  ]
}

resource appInsightsConnection 'Microsoft.CognitiveServices/accounts/connections@2025-04-01-preview' = {
  parent: account
  name: 'appinsights-tracing'
  properties: {
    category: 'AppInsights'
    target: appInsightsId
    authType: 'ApiKey'
    isSharedToAll: true
    credentials: {
      key: appInsightsConnectionString
    }
    metadata: {
      ApiType: 'Azure'
      ResourceId: appInsightsId
    }
  }
  dependsOn: [
    project
  ]
}

resource diagnostics 'Microsoft.Insights/diagnosticSettings@2021-05-01-preview' = {
  name: 'send-to-log-analytics'
  scope: account
  properties: {
    workspaceId: logAnalyticsWorkspaceId
    logs: [
      {
        categoryGroup: 'allLogs'
        enabled: true
      }
    ]
    metrics: [
      {
        category: 'AllMetrics'
        enabled: true
      }
    ]
  }
}

output accountId string = account.id
output accountName string = account.name
output projectName string = project.name
output modelDeploymentName string = modelDeployment.name
output projectEndpoint string = 'https://${account.name}.services.ai.azure.com/api/projects/${project.name}'
