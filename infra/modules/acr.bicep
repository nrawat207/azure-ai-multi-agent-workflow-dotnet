@description('Globally unique registry name (5-50 alphanumeric characters).')
@minLength(5)
@maxLength(50)
param name string

@description('Azure region.')
param location string

@description('Resource tags.')
param tags object = {}

@description('Registry SKU. Basic is sufficient for dev; use Standard/Premium for production throughput, geo-replication or private link.')
@allowed([
  'Basic'
  'Standard'
  'Premium'
])
param sku string = 'Basic'

resource registry 'Microsoft.ContainerRegistry/registries@2025-04-01' = {
  name: name
  location: location
  tags: tags
  sku: {
    name: sku
  }
  properties: {
    adminUserEnabled: false
    anonymousPullEnabled: false
    publicNetworkAccess: 'Enabled'
  }
}

output id string = registry.id
output name string = registry.name
output loginServer string = registry.properties.loginServer
