# QuotesApi

## Azure Container Apps environment

### az commands

```bash
az group create -n thinkschool-rg -l centralindia
az containerapp env create -n thinkschool-env -g thinkschool-rg -l centralindia

az containerapp env show -n thinkschool-env -g thinkschool-rg -o json
```

### Output of `az containerapp env show`

```json
{
  "id": "/subscriptions/<subscription-id>/resourceGroups/thinkschool-rg/providers/Microsoft.App/managedEnvironments/thinkschool-env",
  "location": "Central India",
  "name": "thinkschool-env",
  "properties": {
    "appInsightsConfiguration": null,
    "appLogsConfiguration": {
      "destination": "azure-monitor",
      "logAnalyticsConfiguration": null
    },
    "availabilityZones": null,
    "customDomainConfiguration": {
      "certificateKeyVaultProperties": null,
      "certificatePassword": null,
      "certificateValue": null,
      "customDomainVerificationId": "68EE4FE3C71C918B0A7B199B32BCF34F38E595D2A3A85C4081972C22103532BA",
      "dnsSuffix": null,
      "expirationDate": null,
      "subjectName": null,
      "thumbprint": null
    },
    "daprAIConnectionString": null,
    "daprAIInstrumentationKey": null,
    "daprConfiguration": {
      "version": "1.16.4-msft.15"
    },
    "defaultDomain": "jollycoast-b5a7174e.centralindia.azurecontainerapps.io",
    "diskEncryptionConfiguration": null,
    "environmentMode": "WorkloadProfiles",
    "eventStreamEndpoint": "https://centralindia.azurecontainerapps.dev/subscriptions/<subscription-id>/resourceGroups/thinkschool-rg/managedEnvironments/thinkschool-env/eventstream",
    "infrastructureResourceGroup": null,
    "ingressConfiguration": null,
    "kedaConfiguration": {
      "version": "2.20.2"
    },
    "openTelemetryConfiguration": null,
    "peerAuthentication": {
      "mtls": {
        "enabled": false
      }
    },
    "peerTrafficConfiguration": {
      "encryption": {
        "enabled": false
      }
    },
    "provisioningState": "Succeeded",
    "publicNetworkAccess": "Enabled",
    "staticIp": "4.186.168.84",
    "vnetConfiguration": null,
    "workloadProfiles": [
      {
        "enableFips": false,
        "name": "Consumption",
        "workloadProfileType": "Consumption"
      }
    ],
    "zoneRedundant": false
  },
  "resourceGroup": "thinkschool-rg",
  "systemData": {
    "createdAt": "2026-12-11T07:18:02.7765066",
    "createdBy": "<your-email>",
    "createdByType": "User",
    "lastModifiedAt": "2026-12-11T07:18:02.7765066",
    "lastModifiedBy": "<your-email>",
    "lastModifiedByType": "User"
  },
  "type": "Microsoft.App/managedEnvironments"
}
```
