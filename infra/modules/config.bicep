param location string
param appName string

@secure()
param adClientId string
@secure()
param adClientSecret string

param environment string

resource appConfig 'Microsoft.AppConfiguration/configurationStores@2023-03-01' = {
  name: 'config-${appName}-${uniqueString(resourceGroup().id)}'
  location: location
  sku: {
    name: 'free'
  }
  properties: {
    enablePurgeProtection: false
    softDeleteRetentionInDays: 0
  }
  identity: {
    type: 'SystemAssigned'
  }
}

resource keyVault 'Microsoft.KeyVault/vaults@2023-07-01' = {
  name: 'kv-${appName}-${uniqueString(resourceGroup().id)}'
  location: location
  properties: {
    sku: { family: 'A', name: 'standard' }
    tenantId: subscription().tenantId
    enableRbacAuthorization: true
    enabledForTemplateDeployment: true
  }
}

// Save key vault endpoint in app config
resource kvKeyVaultEndpoint 'Microsoft.AppConfiguration/configurationStores/keyValues@2023-03-01' = {
  parent: appConfig
  name: 'KeyVault:Endpoint$${environment}'
  properties: {
    value: keyVault.properties.vaultUri
    contentType: 'text/plain'
  }
}

// -------------- entra ID config --------------
resource secretAdClientSecret 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: keyVault
  name: 'client-secret'
  properties: { value: adClientSecret }
}

resource kvClientSecret 'Microsoft.AppConfiguration/configurationStores/keyValues@2023-03-01' = {
  parent: appConfig
  name: 'AzureAd:ClientSecret'
  properties: {
    value: string({
      uri: secretAdClientSecret.properties.secretUri
    })
    contentType: 'application/vnd.microsoft.appconfig.keyvaultref+json;charset=utf-8'
  }
}

resource kvClientId 'Microsoft.AppConfiguration/configurationStores/keyValues@2023-03-01' = {
  parent: appConfig
  name: 'AzureAd:ClientId'
  properties: {
    value: adClientId
    contentType: 'text/plain'
  }
}

// -------------- static config below --------------
resource kvMaxRequestSize 'Microsoft.AppConfiguration/configurationStores/keyValues@2023-03-01' = {
  parent: appConfig
  name: 'Upload:MaxRequestSizeBytes'
  properties: {
    value: '10485760'
    contentType: 'text/plain'
  }
}

resource kvTenantId 'Microsoft.AppConfiguration/configurationStores/keyValues@2023-03-01' = {
  parent: appConfig
  name: 'AzureAd:TenantId'
  properties: {
    value: 'common'
    contentType: 'text/plain'
  }
}

output appConfigName string = appConfig.name
output keyVaultName string = keyVault.name