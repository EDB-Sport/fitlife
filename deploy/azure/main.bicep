// FitLife production on Azure Container Instances (docs/TECHNICAL_REFERENCE.md section 9a, issues #10 and #23).
// One container group: Nginx (HTTPS on 443, ADR 013) -> the services and the member portal, with MongoDB, RabbitMQ
// and Vault next to them, and Loki and Grafana (#277) for the logs, Grafana at /grafana/.
// Deploy: see deploy/azure/README.md. Values for production are in main.bicepparam.
targetScope = 'resourceGroup'

metadata description = 'FitLife production: one container group with Nginx (HTTPS), the services and UIs, MongoDB, RabbitMQ, Vault, Loki and Grafana.'

@description('Azure region for every resource.')
param location string = resourceGroup().location

@description('DNS label of the public IP. The public URL becomes https://<label>.<region>.azurecontainer.io.')
@minLength(3)
@maxLength(63)
param dnsNameLabel string

@description('Docker Hub user that owns the pull token.')
@minLength(1)
param dockerHubUsername string

@description('Docker Hub access token with read-only scope, used to pull every image (course rule #10).')
@secure()
@minLength(1)
param dockerHubToken string

@description('A service of the group.')
type service = {
  @description('Its bounded context, which Nginx routes /api/<context>/ to, or mcp: the MCP server, which Nginx routes /mcp to.')
  context: 'booking' | 'membership' | 'identity' | 'notification' | 'training' | 'mcp'

  @description('Its Docker Hub repository, without a tag, e.g. albertarnason/bookingservice.')
  image: string

  @description('Its released version, X.Y.Z (section 9). Never latest.')
  @minLength(5)
  imageTag: string
}

@description('The services in the container group, one container each. A further service is one more entry (and its port, container name and settings in modules/containers.bicep).')
param services service[]

@description('Whether the member portal is in the container group. False until it has a release (no image to pull yet); then Nginx answers 502 on its routes.')
param includeMemberPortal bool

@description('Docker Hub repository of the member portal (Blazor UI), without a tag.')
param uiImage string

@description('Released version of the member portal image, X.Y.Z. Never latest. Unused while includeMemberPortal is false.')
@minLength(5)
param uiImageTag string

@description('Health endpoint of the member portal, for its liveness and readiness probes (section 7).')
param uiHealthPath string = '/health'

@description('Nginx image. The same version as the gateway in deploy/compose/services.yml.')
param nginxImage string = 'nginx:1.30.7-alpine'

@description('ACME directory Nginx orders its certificate from (ADR 013). Empty means Let\'s Encrypt production; https://acme-staging-v02.api.letsencrypt.org/directory for a first try.')
param acmeDirectoryUrl string = ''

@description('MongoDB image. The same version as deploy/compose/infrastructure.yml.')
param mongoImage string = 'mongo:8.0.38'

@description('RabbitMQ image. The same version as deploy/compose/infrastructure.yml.')
param rabbitmqImage string = 'rabbitmq:4.4.1-management'

@description('Vault image (dev mode). The same version as deploy/compose/infrastructure.yml.')
param vaultImage string = 'hashicorp/vault:2.2.2'

@description('Loki image, the log store. The same version as deploy/compose/monitoring.yml.')
param lokiImage string = 'grafana/loki:3.6.22'

@description('Grafana image, served at /grafana/. The same version as deploy/compose/monitoring.yml.')
param grafanaImage string = 'grafana/grafana:13.3.1'

@description('MongoDB admin user name.')
param mongoRootUsername string = 'root'

@description('RabbitMQ user that the services connect as.')
param rabbitmqUsername string = 'fitlife'

@description('Grafana admin user name.')
param grafanaAdminUsername string = 'fitlife-admin'

// Secrets: the deploy workflow passes them from GitHub Actions secrets (main.bicepparam), and the
// containers get them as secureValue, which the portal doesn't show. The names match deploy/compose/.env.

@description('MongoDB admin password. Used only by the init script that creates the service users, and for debugging.')
@secure()
@minLength(1)
param mongoRootPassword string

@description('Password of the MongoDB user booking-svc, which can reach only the booking database.')
@secure()
@minLength(1)
param bookingDbPassword string

@description('Password of the MongoDB user membership-svc, which can reach only the membership database.')
@secure()
@minLength(1)
param membershipDbPassword string

@description('Password of the MongoDB user identity-svc, which can reach only the identity database.')
@secure()
@minLength(1)
param identityDbPassword string

@description('Password of the MongoDB user notification-svc, which can reach only the notification database.')
@secure()
@minLength(1)
param notificationDbPassword string

@description('Password of the MongoDB user training-svc, which can reach only the training database.')
@secure()
@minLength(1)
param trainingDbPassword string

@description('RabbitMQ password of rabbitmqUsername.')
@secure()
@minLength(1)
param rabbitmqPassword string

@description('Root token of the dev-mode Vault. The services read their secrets from Vault with it (#17).')
@secure()
@minLength(1)
param vaultRootToken string

@description('Key that signs and checks the JWTs (HMAC-SHA256), at least 32 characters. Seeded into Vault.')
@secure()
@minLength(32)
param jwtSigningKey string

// The demo accounts' passwords (#237). Made-up demo data for the public URL, so not the values of deploy/compose/.env.example,
// and not in Vault: Identity gets them as settings, as in compose.

@description('Password of the demo account with the role Medlem, which the smoke test logs in with.')
@secure()
@minLength(1)
param demoMedlemPassword string

@description('Password of the demo account with the role Træner.')
@secure()
@minLength(1)
param demoTraenerPassword string

@description('Password of the demo account with the role Admin.')
@secure()
@minLength(1)
param demoAdminPassword string

@description('Password of the Grafana admin user (#277). Grafana sets it when it creates its database, on the first start with an empty grafana-data share.')
@secure()
@minLength(1)
param grafanaAdminPassword string

@description('Address of the group\'s Gmail account (#1285, ADR 012): Identity logs in to smtp.gmail.com with it and sends the Nulstillingslink mail from it.')
@minLength(1)
param smtpUsername string

@description('App password of the group\'s Gmail account (#1285, ADR 012). Seeded into Vault as Smtp:Password of identity-svc.')
@secure()
@minLength(1)
param smtpPassword string

@description('Address of the mock that stands in for the payment provider, which Membership charges (#762). Empty: Membership gets no address and the monthly charge stays off.')
param paymentProviderBaseUrl string

// Nginx's ACME module keeps its account key and Let's Encrypt certificate here, so a restart doesn't order a new one (ADR 013).
var acmeShareName = 'acme-data'
// An empty acmeDirectoryUrl (an unset repository variable in deploy.yml) means Let's Encrypt production.
var acmeDirectory = empty(acmeDirectoryUrl) ? 'https://acme-v02.api.letsencrypt.org/directory' : acmeDirectoryUrl
// Loki's chunks and index, and Grafana's database (users, alert state), so a restart keeps them (#277).
var lokiShareName = 'loki-data'
var grafanaShareName = 'grafana-data'

// Globally unique, and the same on every deploy to this resource group.
var storageAccountName = 'fitlife${uniqueString(resourceGroup().id)}'

module storage 'modules/storage.bicep' = {
  params: {
    location: location
    storageAccountName: storageAccountName
    shareNames: [
      acmeShareName
      lokiShareName
      grafanaShareName
    ]
  }
}

module containers 'modules/containers.bicep' = {
  // The shares must exist before the group mounts them. The name is passed as a known value,
  // not as storage's output, so what-if can predict the container group (what-if-short-circuiting).
  dependsOn: [
    storage
  ]
  params: {
    location: location
    dnsNameLabel: dnsNameLabel
    storageAccountName: storageAccountName
    acmeShareName: acmeShareName
    acmeDirectoryUrl: acmeDirectory
    lokiShareName: lokiShareName
    grafanaShareName: grafanaShareName
    dockerHubUsername: dockerHubUsername
    dockerHubToken: dockerHubToken
    services: map(services, s => {
      context: s.context
      image: '${s.image}:${s.imageTag}'
    })
    includeMemberPortal: includeMemberPortal
    uiImage: '${uiImage}:${uiImageTag}'
    uiHealthPath: uiHealthPath
    nginxImage: nginxImage
    mongoImage: mongoImage
    rabbitmqImage: rabbitmqImage
    vaultImage: vaultImage
    lokiImage: lokiImage
    grafanaImage: grafanaImage
    mongoRootUsername: mongoRootUsername
    rabbitmqUsername: rabbitmqUsername
    grafanaAdminUsername: grafanaAdminUsername
    mongoRootPassword: mongoRootPassword
    bookingDbPassword: bookingDbPassword
    membershipDbPassword: membershipDbPassword
    identityDbPassword: identityDbPassword
    notificationDbPassword: notificationDbPassword
    trainingDbPassword: trainingDbPassword
    rabbitmqPassword: rabbitmqPassword
    vaultRootToken: vaultRootToken
    jwtSigningKey: jwtSigningKey
    demoMedlemPassword: demoMedlemPassword
    demoTraenerPassword: demoTraenerPassword
    demoAdminPassword: demoAdminPassword
    grafanaAdminPassword: grafanaAdminPassword
    smtpUsername: smtpUsername
    smtpPassword: smtpPassword
    paymentProviderBaseUrl: paymentProviderBaseUrl
  }
}

@description('The public HTTPS address of the gateway. The hand-in links start here.')
output publicUrl string = containers.outputs.publicUrl
