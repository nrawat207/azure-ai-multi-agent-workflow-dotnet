using './main.bicep'

param environmentName = 'dev'
param location = 'eastus2'
param imageTag = readEnvironmentVariable('IMAGE_TAG', 'latest')
param aiModelDeploymentName = 'gpt-4.1-mini'
param aiModelName = 'gpt-4.1-mini'
param aiModelVersion = '2025-04-14'
param aiModelCapacity = 30
param acrSku = 'Basic'
param deployApp = toLower(readEnvironmentVariable('DEPLOY_APP', 'true')) == 'true'
param minReplicas = 0
param maxReplicas = 2
param tags = {
  owner: 'platform-team'
  costCenter: 'ai-labs'
}
