// Production values for main.bicep. No secrets here (section 9a).
// The deploy workflow (.github/workflows/deploy.yml) sets the environment variables below:
// the released image tags, and the Docker Hub pull credentials from GitHub Actions secrets.
// Without DOCKERHUB_USERNAME, DOCKERHUB_PULL_TOKEN and the secrets below set, the file does not compile (on purpose).
// PAYMENT_PROVIDER_MOCK_URL is optional (see below).
using 'main.bicep'

param location = 'switzerlandnorth'
// deploy.yml sets DNS_NAME_LABEL: edb-fitlife in the first subscription of AZURE_SUBSCRIPTION_IDS, its own elsewhere
param dnsNameLabel = readEnvironmentVariable('DNS_NAME_LABEL', 'edb-fitlife')

param dockerHubUsername = readEnvironmentVariable('DOCKERHUB_USERNAME')
param dockerHubToken = readEnvironmentVariable('DOCKERHUB_PULL_TOKEN')

// Secrets, from GitHub Actions secrets of the same name (deploy.yml). The names match deploy/compose/.env.
param mongoRootPassword = readEnvironmentVariable('MONGO_ROOT_PASSWORD')
param bookingDbPassword = readEnvironmentVariable('BOOKING_DB_PASSWORD')
param membershipDbPassword = readEnvironmentVariable('MEMBERSHIP_DB_PASSWORD')
param identityDbPassword = readEnvironmentVariable('IDENTITY_DB_PASSWORD')
param notificationDbPassword = readEnvironmentVariable('NOTIFICATION_DB_PASSWORD')
param trainingDbPassword = readEnvironmentVariable('TRAINING_DB_PASSWORD')
param rabbitmqPassword = readEnvironmentVariable('RABBITMQ_PASSWORD')
param vaultRootToken = readEnvironmentVariable('VAULT_DEV_ROOT_TOKEN')
param jwtSigningKey = readEnvironmentVariable('JWT_SIGNING_KEY')
// The demo accounts' passwords (#371): GitHub secrets of the environment production, not the values of .env.example.
param demoMedlemPassword = readEnvironmentVariable('DEMO_MEDLEM_PASSWORD')
param demoTraenerPassword = readEnvironmentVariable('DEMO_TRAENER_PASSWORD')
param demoAdminPassword = readEnvironmentVariable('DEMO_ADMIN_PASSWORD')
// Grafana's admin password (#277): a GitHub secret of the environment production, not the value of .env.example.
param grafanaAdminPassword = readEnvironmentVariable('GRAFANA_ADMIN_PASSWORD')
// Glemt adgangskode (#1285, ADR 012): the group's Gmail account. Its address is the production variable SMTP_USERNAME,
// so it isn't committed; its app password is the production secret SMTP_PASSWORD.
param smtpUsername = readEnvironmentVariable('SMTP_USERNAME')
param smtpPassword = readEnvironmentVariable('SMTP_PASSWORD')

// The mock that stands in for the payment provider (#762, tests/postman/README.md): the repository variable
// PAYMENT_PROVIDER_MOCK_URL (deploy.yml). Without it Membership gets no address and the monthly charge stays off.
param paymentProviderBaseUrl = readEnvironmentVariable('PAYMENT_PROVIDER_MOCK_URL', '')

// The ACME directory Nginx orders its certificate from (ADR 013): the repository variable ACME_DIRECTORY_URL (deploy.yml).
// Unset or empty means Let's Encrypt production; set it to Let's Encrypt staging for a first try.
param acmeDirectoryUrl = readEnvironmentVariable('ACME_DIRECTORY_URL', '')

// The services in the group. One image tag per service, never latest: deploy.yml sets each from the newest
// <prefix>/v* release tag (tools/ci/deploy-versions.sh). A further service is one more entry.
param services = [
  {
    context: 'booking'
    image: 'albertarnason/bookingservice'
    imageTag: readEnvironmentVariable('BOOKING_IMAGE_TAG', '0.1.0')
  }
  {
    context: 'membership'
    image: 'albertarnason/membershipservice'
    imageTag: readEnvironmentVariable('MEMBERSHIP_IMAGE_TAG', '0.1.0')
  }
  {
    context: 'identity'
    image: 'albertarnason/identityservice'
    imageTag: readEnvironmentVariable('IDENTITY_IMAGE_TAG', '0.1.0')
  }
  {
    context: 'notification'
    image: 'albertarnason/notificationservice'
    imageTag: readEnvironmentVariable('NOTIFICATION_IMAGE_TAG', '0.1.0')
  }
  {
    // TrainingService (#1341), container training-svc: personal training with a Træner, on /api/training/
    context: 'training'
    image: 'albertarnason/trainingservice'
    imageTag: readEnvironmentVariable('TRAINING_IMAGE_TAG', '0.1.0')
  }
  {
    // The MCP server (#555), container mcp-server: a channel with no database and no secret, on /mcp
    context: 'mcp'
    image: 'albertarnason/mcpserver'
    imageTag: readEnvironmentVariable('MCP_IMAGE_TAG', '0.1.0')
  }
]

param uiImage = 'albertarnason/memberportal'
param uiImageTag = readEnvironmentVariable('UI_IMAGE_TAG', '0.1.0')
// No UI_IMAGE_TAG, no member portal: deploy.yml sets it only once the portal has a release (#198).
param includeMemberPortal = !empty(readEnvironmentVariable('UI_IMAGE_TAG', ''))
