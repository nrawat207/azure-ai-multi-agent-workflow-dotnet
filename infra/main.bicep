targetScope = 'resourceGroup'

@description('Short environment name (for example dev, test, prod). Drives resource naming.')
@minLength(2)
@maxLength(12)
param environmentName string

@description('Azure region for all resources. Must support the chosen Azure AI model deployment.')
param location string = resourceGroup().location

@description('Container image tag to deploy (Azure DevOps passes $(Build.BuildId)).')
param imageTag string = 'latest'

@description('Name of the model deployment created in the Foundry project and used by the agents.')
param aiModelDeploymentName string = 'gpt-4.1-mini'

@description('Model to deploy.')
param aiModelName string = 'gpt-4.1-mini'

@description('Model version to deploy.')
param aiModelVersion string = '2025-04-14'

@description('Model deployment capacity in thousands of tokens per minute.')
param aiModelCapacity int = 30

@description('Container Registry SKU.')
@allowed([
  'Basic'
  'Standard'
  'Premium'
])
param acrSku string = 'Basic'

@description('Container image repository name.')
param imageName string = 'multi-agent-workflow-api'

@description('Deploy the Container App. Set to false for the first run to create the registry, AI Foundry and observability so the image can be pushed before the app is created.')
param deployApp bool = true

@minValue(0)
param minReplicas int = 1

@minValue(1)
param maxReplicas int = 3

@description('Additional resource tags.')
param tags object = {}

var baseName = 'maw-${environmentName}'
var uniqueSuffix = take(uniqueString(resourceGroup().id), 6)
var resourceTags = union(tags, {
  workload: 'azure-ai-multi-agent-workflow'
  environment: environmentName
})

module observability 'modules/observability.bicep' = {
  name: 'observability'
  params: {
    name: baseName
    location: location
    tags: resourceTags
  }
}

module acr 'modules/acr.bicep' = {
  name: 'acr'
  params: {
    name: 'acr${replace(baseName, '-', '')}${uniqueSuffix}'
    location: location
    tags: resourceTags
    sku: acrSku
  }
}

module aiFoundry 'modules/ai-foundry.bicep' = {
  name: 'ai-foundry'
  params: {
    accountName: 'ai-${baseName}-${uniqueSuffix}'
    projectName: 'proj-${baseName}'
    location: location
    tags: resourceTags
    modelDeploymentName: aiModelDeploymentName
    modelName: aiModelName
    modelVersion: aiModelVersion
    modelCapacity: aiModelCapacity
    logAnalyticsWorkspaceId: observability.outputs.workspaceId
    appInsightsId: observability.outputs.appInsightsId
    appInsightsConnectionString: observability.outputs.appInsightsConnectionString
  }
}

module containerApp 'modules/container-app.bicep' = if (deployApp) {
  name: 'container-app'
  params: {
    name: baseName
    location: location
    tags: resourceTags
    acrName: acr.outputs.name
    imageName: imageName
    imageTag: imageTag
    aiAccountName: aiFoundry.outputs.accountName
    aiProjectEndpoint: aiFoundry.outputs.projectEndpoint
    aiModelDeploymentName: aiFoundry.outputs.modelDeploymentName
    appInsightsName: observability.outputs.appInsightsName
    logAnalyticsWorkspaceId: observability.outputs.workspaceId
    minReplicas: minReplicas
    maxReplicas: maxReplicas
  }
}

output acrName string = acr.outputs.name
output acrLoginServer string = acr.outputs.loginServer
output aiProjectEndpoint string = aiFoundry.outputs.projectEndpoint
output aiModelDeploymentName string = aiFoundry.outputs.modelDeploymentName
output appInsightsName string = observability.outputs.appInsightsName
output containerAppName string = deployApp ? containerApp!.outputs.name : ''
output containerAppFqdn string = deployApp ? containerApp!.outputs.fqdn : ''
output containerAppUrl string = deployApp ? 'https://${containerApp!.outputs.fqdn}' : ''
