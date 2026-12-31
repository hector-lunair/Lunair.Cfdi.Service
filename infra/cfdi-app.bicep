// The service's container. Deploy to rg-lunair-cfdi-prd, after cfdi.bicep and once the database
// has its tables.

param location string = resourceGroup().location

@description('Tag of the lunair-cfdi image, such as 317d21d0706d-1. Use the one that is running, unless you want to change it.')
param imageTag string

@description('Turn on once the DNS records exist. Turning it off later takes the domain offline.')
param useDomain bool

param domain string = 'cfdi.lunair.mx'
param sharedResourceGroup string = 'rg-lunair-shared-prd'

resource registry 'Microsoft.ContainerRegistry/registries@2023-07-01' existing = {
  name: 'crlunairprd'
  scope: resourceGroup(sharedResourceGroup)
}

resource environment 'Microsoft.App/managedEnvironments@2025-07-01' existing = {
  name: 'cae-lunair-prd'
  scope: resourceGroup(sharedResourceGroup)
}

resource identity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' existing = {
  name: 'id-lunair-cfdi-prd'
}

resource github 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' existing = {
  name: 'id-lunair-cfdi-github-prd'
}

resource vault 'Microsoft.KeyVault/vaults@2023-07-01' existing = {
  name: 'kv-lunair-cfdi-prd'
}

var secretNames = ['database-connection-string', 'pac-url', 'pac-username', 'pac-password']

resource app 'Microsoft.App/containerApps@2025-07-01' = {
  name: 'ca-lunair-cfdi-prd'
  location: location
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: { '${identity.id}': {} }
  }
  properties: {
    environmentId: environment.id
    workloadProfileName: 'Consumption'
    configuration: {
      activeRevisionsMode: 'Single'
      registries: [
        { server: registry.properties.loginServer, identity: identity.id }
      ]
      secrets: [
        for name in secretNames: {
          name: name
          keyVaultUrl: '${vault.properties.vaultUri}secrets/${name}'
          identity: identity.id
        }
      ]
      ingress: {
        external: true
        targetPort: 8080
        // Auto uses the certificate below as soon as Azure has issued it.
        customDomains: useDomain ? [{ name: domain, bindingType: 'Auto' }] : []
      }
    }
    template: {
      containers: [
        {
          name: 'cfdi'
          image: '${registry.properties.loginServer}/lunair-cfdi:${imageTag}'
          resources: { cpu: json('0.25'), memory: '0.5Gi' }
          env: [
            { name: 'ConnectionStrings__DefaultConnection', secretRef: 'database-connection-string' }
            { name: 'Authentication__Authority', value: 'https://identity.lunair.mx/' }
            { name: 'Authentication__Audience', value: 'lunair-cfdi-api' }
            // Without a version, so that new Data Protection keys use the newest one.
            { name: 'DataProtection__KeyVaultKey', value: '${vault.properties.vaultUri}keys/data-protection' }
            { name: 'SolucionFactible__Url', secretRef: 'pac-url' }
            { name: 'SolucionFactible__Username', secretRef: 'pac-username' }
            { name: 'SolucionFactible__Password', secretRef: 'pac-password' }
            // Tells the app which identity to use for the Key Vault.
            { name: 'AZURE_CLIENT_ID', value: identity.properties.clientId }
          ]
        }
      ]
      scale: {
        // Only runs while it's used, because Lunair.Identity's office hours already take almost all
        // of the free monthly allowance. Set to 1 to avoid the slow first request, at a cost.
        minReplicas: 0
        // The database connection limit in create-database.sql depends on this number.
        maxReplicas: 1
        rules: [
          {
            name: 'requests'
            http: { metadata: { concurrentRequests: '50' } }
          }
        ]
      }
    }
  }
}

// Azure's own roles for deploying can also read the app's secrets and open a console in it.
resource deployer 'Microsoft.Authorization/roleDefinitions@2022-04-01' = {
  name: guid(resourceGroup().id, 'app-deployer')
  properties: {
    // Must be different from the name of Lunair.Identity's role.
    roleName: 'Lunair CFDI App Deployer'
    description: 'View and update container apps, without reading their secrets.'
    type: 'customRole'
    assignableScopes: [resourceGroup().id]
    permissions: [
      { actions: ['Microsoft.App/containerApps/read', 'Microsoft.App/containerApps/write'] }
    ]
  }
}

resource githubDeploys 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(app.id, github.id, deployer.id)
  scope: app
  properties: {
    principalId: github.properties.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: deployer.id
  }
}

module certificate 'modules/managed-certificate.bicep' = if (useDomain) {
  name: 'cfdi-certificate'
  scope: resourceGroup(sharedResourceGroup)
  params: { domain: domain, location: location }
  // Azure only issues certificates for domains that an app already uses.
  dependsOn: [app]
}

output defaultAddress string = app.properties.configuration.ingress.fqdn
output domainVerificationCode string = app.properties.customDomainVerificationId
