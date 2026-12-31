// What the service needs before it can run: its identity, its secrets, the key that protects the
// CSDs and GitHub's permission to push images. Deploy to rg-lunair-cfdi-prd.

param location string = resourceGroup().location

@description('Password of the database user lunair_cfdi, which create-database.sql creates.')
@secure()
param databasePassword string

@description('Address of the PAC\'s Timbrado service, without "?wsdl".')
@secure()
param pacUrl string

@secure()
param pacUsername string

@secure()
param pacPassword string

param databaseHost string = 'lunair-identity.postgres.database.azure.com'
param sharedResourceGroup string = 'rg-lunair-shared-prd'

@description('What GitHub calls the main branch of this repository when it signs in. The numbers are GitHub\'s IDs of the owner and the repository.')
param githubSubject string = 'repo:hector-lunair@372526362/Lunair.Cfdi.Service@1517442012:ref:refs/heads/main'

var roles = {
  acrPull: '7f951dda-4ed3-4680-a7ca-43fe172d538d'
  acrPush: '8311e382-0749-4cb8-b61a-304f252e45ec'
  secretsUser: '4633458b-17de-408a-b874-0445c86b69e6'
  // Can only read, wrap and unwrap with a key.
  cryptoServiceEncryptionUser: 'e147488a-f6f5-4113-8e2d-b22465e65bf6'
}

resource identity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: 'id-lunair-cfdi-prd'
  location: location
}

module pullImages 'modules/acr-role.bicep' = {
  name: 'cfdi-acr-pull'
  scope: resourceGroup(sharedResourceGroup)
  params: { principalId: identity.properties.principalId, roleId: roles.acrPull }
}

// This repository has its own identity, so that it can't deploy Lunair.Identity.
resource github 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: 'id-lunair-cfdi-github-prd'
  location: location

  resource mainBranch 'federatedIdentityCredentials' = {
    name: 'github-main'
    properties: {
      issuer: 'https://token.actions.githubusercontent.com'
      subject: githubSubject
      audiences: ['api://AzureADTokenExchange']
    }
  }
}

module pushImages 'modules/acr-role.bicep' = {
  name: 'cfdi-acr-push'
  scope: resourceGroup(sharedResourceGroup)
  params: { principalId: github.properties.principalId, roleId: roles.acrPush }
}

resource vault 'Microsoft.KeyVault/vaults@2023-07-01' = {
  name: 'kv-lunair-cfdi-prd'
  location: location
  properties: {
    tenantId: tenant().tenantId
    sku: { family: 'A', name: 'standard' }
    enableRbacAuthorization: true
    // Losing the key makes the saved CSDs unreadable, so nobody can erase it for good.
    // Once on, this can't be turned off.
    enablePurgeProtection: true
  }

  // Encrypts the Data Protection keys, which encrypt the CSDs. Deploying again keeps the same key.
  resource dataProtectionKey 'keys' = {
    name: 'data-protection'
    properties: { kty: 'RSA', keySize: 3072, keyOps: ['wrapKey', 'unwrapKey'] }
  }

  resource connectionString 'secrets' = {
    name: 'database-connection-string'
    properties: {
      // The quotes allow any character in the password.
      // The user can open 10 connections: one replica, doubled while a new version replaces it.
      value: 'Host=${databaseHost};Database=lunair_cfdi;Username=lunair_cfdi;Password=\'${replace(databasePassword, '\'', '\'\'')}\';SSL Mode=VerifyFull;Maximum Pool Size=5'
    }
  }

  resource url 'secrets' = {
    name: 'pac-url'
    properties: { value: pacUrl }
  }

  resource username 'secrets' = {
    name: 'pac-username'
    properties: { value: pacUsername }
  }

  resource password 'secrets' = {
    name: 'pac-password'
    properties: { value: pacPassword }
  }
}

resource appReadsSecrets 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(vault.id, identity.id, roles.secretsUser)
  scope: vault
  properties: {
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.secretsUser)
  }
}

resource appUsesKey 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(vault::dataProtectionKey.id, identity.id, roles.cryptoServiceEncryptionUser)
  scope: vault::dataProtectionKey
  properties: {
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.cryptoServiceEncryptionUser)
  }
}

output githubClientId string = github.properties.clientId
output tenantId string = tenant().tenantId
output subscriptionId string = subscription().subscriptionId
