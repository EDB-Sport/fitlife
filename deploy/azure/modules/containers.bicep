// The container group: every container shares one localhost, and only Nginx's 443 is public (section 9a).
// Nginx terminates TLS with its ACME module (ADR 013); :80 is the gateway inside the group.
//
//   internet --443--> nginx --:5001..5004, :5006--> service --> mongodb :27017, rabbitmq :5672, vault :8200
//                           --:5005----> mcp server --> nginx :80 (Booking's class schedule)
//                           --:5101----> member portal
//                           --/grafana/--> grafana :3000 --> loki :3100 <-- the services' log lines

@description('Azure region.')
param location string

@description('DNS label of the public IP: <label>.<region>.azurecontainer.io.')
param dnsNameLabel string

@description('Storage account that holds the file shares.')
param storageAccountName string

@description('File share for Nginx\'s ACME state: the account key and the certificate (ADR 013).')
param acmeShareName string

@description('ACME directory Nginx orders the certificate from: Let\'s Encrypt production, or its staging directory for a first try.')
param acmeDirectoryUrl string

@description('File share for Loki\'s chunks and index.')
param lokiShareName string

@description('File share for Grafana\'s database.')
param grafanaShareName string

@description('Docker Hub user that owns the pull token.')
param dockerHubUsername string

@description('Docker Hub access token with read-only scope.')
@secure()
param dockerHubToken string

@description('A service of the group.')
type service = {
  @description('Its key in servicePorts, serviceSettings and containerNames: the bounded context, which Nginx routes /api/<context>/ to, or mcp for the MCP server, on /mcp.')
  context: string

  @description('Its image with its tag, e.g. albertarnason/bookingservice:0.1.0.')
  image: string
}

@description('The services in the group, one container each. A further service is one more entry here, with its port in servicePorts, its name in containerNames and its settings in serviceSettings.')
param services service[]

@description('Whether the member portal is in the group. False until it has a release, as there is no image to pull.')
param includeMemberPortal bool

@description('Member portal image with its tag. Unused while includeMemberPortal is false.')
param uiImage string

@description('Health endpoint of the member portal.')
param uiHealthPath string

@description('Nginx image with its tag.')
param nginxImage string

@description('MongoDB image with its tag.')
param mongoImage string

@description('RabbitMQ image with its tag.')
param rabbitmqImage string

@description('Vault image with its tag.')
param vaultImage string

@description('Loki image with its tag.')
param lokiImage string

@description('Grafana image with its tag.')
param grafanaImage string

@description('MongoDB admin user name.')
param mongoRootUsername string

@description('RabbitMQ user that the services connect as.')
param rabbitmqUsername string

@description('Grafana admin user name.')
param grafanaAdminUsername string

@description('See main.bicep.')
@secure()
param mongoRootPassword string

@description('See main.bicep.')
@secure()
param bookingDbPassword string

@description('See main.bicep.')
@secure()
param membershipDbPassword string

@description('See main.bicep.')
@secure()
param identityDbPassword string

@description('See main.bicep.')
@secure()
param notificationDbPassword string

@description('See main.bicep.')
@secure()
param trainingDbPassword string

@description('See main.bicep.')
@secure()
param rabbitmqPassword string

@description('See main.bicep.')
@secure()
param vaultRootToken string

@description('See main.bicep.')
@secure()
param jwtSigningKey string

@description('See main.bicep.')
@secure()
param demoMedlemPassword string

@description('See main.bicep.')
@secure()
param demoTraenerPassword string

@description('See main.bicep.')
@secure()
param demoAdminPassword string

@description('See main.bicep.')
@secure()
param grafanaAdminPassword string

@description('See main.bicep.')
param smtpUsername string

@description('See main.bicep.')
@secure()
param smtpPassword string

@description('See main.bicep.')
param paymentProviderBaseUrl string

// Containers in a group share localhost, so each one listens on its own port.
// Compose reaches the same apps as http://<name>:8080 instead; the Nginx template takes either (course rule #13).
var gatewayPort = 80 // `listen 80` in deploy/compose/nginx/default.conf.template
var acmeStatePath = '/var/cache/nginx/acme' // `state_path` in deploy/azure/nginx/acme.conf.template
var servicePorts = {
  booking: 5001
  membership: 5002
  identity: 5003
  notification: 5004
  mcp: 5005
  training: 5006
}
// The container of each entry of services: its name in deploy/compose/services.yml.
var containerNames = {
  booking: 'booking-svc'
  membership: 'membership-svc'
  identity: 'identity-svc'
  notification: 'notification-svc'
  mcp: 'mcp-server'
  training: 'training-svc'
}
var uiPort = 5101
var mongoPort = 27017
var rabbitmqPort = 5672
var rabbitmqManagementPort = 15672 // inside the group only
var vaultPort = 8200 // inside the group only; dev mode also takes 8201 for its cluster listener
var lokiPort = 3100 // http_listen_port in deploy/compose/loki/loki.yml; its gRPC port 9096 stays inside Loki
var grafanaPort = 3000 // Grafana's default; Nginx routes /grafana/ here

// What a service gets besides what every service gets (ASPNETCORE_HTTP_PORTS, Loki__Url, and Vault and MongoDB unless it
// is in readsNoSecret): the rest of its block in deploy/compose/services.yml, with the group's 127.0.0.1 in place of the
// container name.
var serviceSettings = {
  booking: [
    {
      name: 'Membership__BaseUrl' // who the member behind an account is (#256)
      value: 'http://127.0.0.1:${servicePorts.membership}'
    }
    {
      name: 'WaitlistClosing__Enabled' // closes each waitlist 2 hours before start (#314)
      value: 'true'
    }
    {
      name: 'MembershipEnd__Enabled' // frees the seats after a cancelled membership has ended (#913)
      value: 'true'
    }
    {
      // The demo class schedule (#255, #386): every start tops it up to 4 weeks from then; /health waits for it
      name: 'Seed__Enabled'
      value: 'true'
    }
    {
      // Publishes ReservationMade after the save (#192); a failed publish is only logged
      name: 'RabbitMq__HostName'
      value: '127.0.0.1'
    }
    {
      name: 'RabbitMq__Port'
      value: string(rabbitmqPort)
    }
  ]
  membership: concat(
    [
      {
        name: 'PaymentDeadline__Enabled' // announces a membership Betaling mangler for 7 days (#863)
        value: 'true'
      }
      {
        // Publishes MembershipPaused and PaymentFailed (#251); a failed publish is only logged
        name: 'RabbitMq__HostName'
        value: '127.0.0.1'
      }
      {
        name: 'RabbitMq__Port'
        value: string(rabbitmqPort)
      }
    ],
    // The payment provider (#762). All or none: a monthly charge with no provider to charge would only fail.
    empty(paymentProviderBaseUrl) ? [] : [
      {
        name: 'PaymentProvider__BaseUrl' // the mock that stands in for the provider, outside the group
        value: paymentProviderBaseUrl
      }
      {
        // The saved example the mock answers with: without the header the Postman Mock Server answers provider-error
        name: 'PaymentProvider__MockResponseName'
        value: 'charge-approved'
      }
      {
        name: 'MonthlyCharge__Enabled' // charges the monthly fee on the first day of a month (#753)
        value: 'true'
      }
    ])
  identity: [
    {
      name: 'Seed__DemoAccounts' // one demo account per role (#237); /health waits for them
      value: 'true'
    }
    {
      name: 'Seed__MedlemPassword'
      secureValue: demoMedlemPassword
    }
    {
      name: 'Seed__TraenerPassword'
      secureValue: demoTraenerPassword
    }
    {
      name: 'Seed__AdminPassword'
      secureValue: demoAdminPassword
    }
    // Glemt adgangskode (#1285, ADR 012): the Nulstillingslink mail goes through the group's Gmail account, where compose
    // uses Mailpit. Smtp:Password comes from Vault (the seed writes SMTP_PASSWORD into secret/identity-svc).
    {
      name: 'Smtp__Host'
      value: 'smtp.gmail.com'
    }
    {
      name: 'Smtp__Port'
      value: '587'
    }
    {
      name: 'Smtp__Security'
      value: 'StartTls'
    }
    {
      name: 'Smtp__Username'
      value: smtpUsername
    }
    {
      name: 'Smtp__From' // Gmail sends only from the account it logs in with
      value: smtpUsername
    }
    {
      name: 'PasswordReset__LinkPage' // the portal page that sets a new password, on the public address
      value: 'https://${fqdn}/nulstil-adgangskode'
    }
  ]
  notification: [
    {
      // Consumes the events it turns into notifications (#191); /health is unhealthy until it does (#258)
      name: 'RabbitMq__HostName'
      value: '127.0.0.1'
    }
    {
      name: 'RabbitMq__Port'
      value: string(rabbitmqPort)
    }
    {
      name: 'Membership__BaseUrl' // who the member behind an account is (#1028)
      value: 'http://127.0.0.1:${servicePorts.membership}'
    }
    {
      name: 'Training__BaseUrl' // who a personlig træner's members are, for their own Notifikation (#1118)
      value: 'http://127.0.0.1:${servicePorts.training}'
    }
  ]
  training: [
    {
      name: 'Membership__BaseUrl' // who the member behind an account is, for the member's Samtykke (#1112)
      value: 'http://127.0.0.1:${servicePorts.membership}'
    }
  ]
  mcp: [
    {
      // It reads Booking's class schedule through the gateway (#214): Nginx in the group (compose: http://gateway:80)
      name: 'Gateway__BaseUrl'
      value: 'http://127.0.0.1:${gatewayPort}'
    }
  ]
}

// The services with no database and no secret, so no Vault or MongoDB settings: the MCP server, a channel like the
// member portal (deploy/compose/services.yml).
var readsNoSecret = ['mcp']

// The services that map /health/live, which runs no dependency check: their liveness probe, which restarts the container,
// asks it, so a RabbitMQ outage doesn't restart them (#303, #697). Those that read from RabbitMQ, whose /health fails while
// it is away, and Membership, whose job publishes its saved events once RabbitMQ is back (#1032). topology.test.sh finds
// them in src/.
var liveEndpointServices = ['booking', 'membership', 'notification']

// One database and one user per service, as SERVICE_DATABASES in deploy/compose/infrastructure.yml.
// MongoDB's init script creates the users from it, and Vault's seed script writes the passwords.
var serviceDatabases = 'booking membership identity notification training'

var fqdn = '${dnsNameLabel}.${location}.azurecontainer.io'

// Small requests: the region's limit is per container group, and the stack grows (section 9a).
var smallContainer = {
  requests: {
    cpu: json('0.25')
    memoryInGB: json('0.3')
  }
}
var dotnetContainer = {
  requests: {
    cpu: json('0.25')
    memoryInGB: json('0.5')
  }
}
var rabbitmqContainer = {
  requests: {
    cpu: json('0.25')
    memoryInGB: json('0.5')
  }
}
var monitoringContainer = {
  requests: {
    cpu: json('0.25')
    memoryInGB: json('0.5')
  }
}
var mongoContainer = {
  requests: {
    cpu: json('0.5')
    memoryInGB: json('1.0')
  }
}


@description('A probe on an HTTP health endpoint inside the group. A failing liveness probe restarts the container.')
func healthProbe(path string, port int, initialDelaySeconds int) object => {
  httpGet: {
    path: path
    port: port
    scheme: 'http'
  }
  initialDelaySeconds: initialDelaySeconds
  periodSeconds: 10
  timeoutSeconds: 5
  failureThreshold: 3
}

@description('A probe that runs a command in the container, for containers without an HTTP health endpoint.')
func commandProbe(command string[], initialDelaySeconds int) object => {
  exec: {
    command: command
  }
  initialDelaySeconds: initialDelaySeconds
  periodSeconds: 10
  timeoutSeconds: 10
  failureThreshold: 3
}

// Every container the group can hold besides the ones of services (below). The member portal (#198) is dropped below
// until it has a release.
var containerDefinitions = [
  {
    name: 'nginx'
    properties: {
      image: nginxImage
      // ACI's command replaces the image's entrypoint, so it calls /docker-entrypoint.sh, which renders the templates.
      // load_module is only allowed at the top of nginx.conf, so the ACME module is loaded through -g (ADR 013).
      command: ['/docker-entrypoint.sh', 'nginx', '-g', 'daemon off; load_module modules/ngx_http_acme_module.so;']
      resources: smallContainer
      ports: [
        {
          port: gatewayPort
          protocol: 'TCP'
        }
        {
          port: 443 // `listen 443 ssl` in deploy/azure/nginx/tls.listen.template: the group's only public port
          protocol: 'TCP'
        }
      ]
      environmentVariables: [
        // Read by deploy/azure/nginx/*.template: the name the certificate is for, and where it is ordered.
        {
          name: 'SITE_ADDRESS'
          value: fqdn
        }
        {
          name: 'ACME_DIRECTORY_URL'
          value: acmeDirectoryUrl
        }
        // Rendered into the shared template by the image's envsubst at start, like in compose.
        // A route whose app isn't in the group yet answers 502.
        {
          name: 'NGINX_RESOLVER'
          value: '168.63.129.16' // Azure's DNS. The upstreams are IP addresses, so it is rarely asked.
        }
        {
          name: 'BOOKING_URL'
          value: 'http://127.0.0.1:${servicePorts.booking}'
        }
        {
          name: 'MEMBERSHIP_URL'
          value: 'http://127.0.0.1:${servicePorts.membership}'
        }
        {
          name: 'IDENTITY_URL'
          value: 'http://127.0.0.1:${servicePorts.identity}'
        }
        {
          name: 'NOTIFICATION_URL'
          value: 'http://127.0.0.1:${servicePorts.notification}'
        }
        {
          name: 'TRAINING_URL'
          value: 'http://127.0.0.1:${servicePorts.training}'
        }
        {
          name: 'MCP_SERVER_URL'
          value: 'http://127.0.0.1:${servicePorts.mcp}'
        }
        {
          name: 'MEMBER_PORTAL_URL'
          value: 'http://127.0.0.1:${uiPort}'
        }
        {
          // The template's /grafana/ route (compose: monitoring.yml): the grafana container (#277).
          name: 'GRAFANA_URL'
          value: 'http://127.0.0.1:${grafanaPort}'
        }
        {
          // Log-ins per client address on POST /api/identity/tokens (#366) and PUT /api/identity/accounts/me/password (#1195), as in compose. Above them: 429.
          name: 'LOGIN_RATE_LIMIT'
          value: '10r/m'
        }
        {
          name: 'LOGIN_RATE_BURST'
          value: '10'
        }
      ]
      volumeMounts: [
        {
          name: 'nginx-templates'
          mountPath: '/etc/nginx/templates'
          readOnly: true
        }
        {
          // The account key and the certificate survive a stop, so a start orders no new one (#650).
          name: 'acme-data'
          mountPath: acmeStatePath
        }
      ]
      livenessProbe: healthProbe('/health', gatewayPort, 10)
      readinessProbe: healthProbe('/health', gatewayPort, 5)
    }
  }
  {
    name: 'member-portal'
    properties: {
      image: uiImage
      resources: dotnetContainer
      ports: [
        {
          port: uiPort
          protocol: 'TCP'
        }
      ]
      environmentVariables: [
        {
          name: 'ASPNETCORE_HTTP_PORTS'
          value: string(uiPort)
        }
        {
          // Where the portal's clients reach the services' APIs: Nginx in the group (compose: http://gateway:80)
          name: 'Gateway__BaseUrl'
          value: 'http://127.0.0.1:${gatewayPort}'
        }
        {
          // Its log lines go to the loki container (#277), as in compose
          name: 'Loki__Url'
          value: 'http://127.0.0.1:${lokiPort}'
        }
      ]
      livenessProbe: healthProbe(uiHealthPath, uiPort, 30)
      readinessProbe: healthProbe(uiHealthPath, uiPort, 10)
    }
  }
  {
    name: 'mongodb'
    properties: {
      image: mongoImage
      resources: mongoContainer
      ports: [
        {
          port: mongoPort
          protocol: 'TCP'
        }
      ]
      environmentVariables: [
        {
          name: 'MONGO_INITDB_ROOT_USERNAME'
          value: mongoRootUsername
        }
        {
          name: 'MONGO_INITDB_ROOT_PASSWORD'
          secureValue: mongoRootPassword
        }
        {
          name: 'SERVICE_DATABASES'
          value: serviceDatabases
        }
        {
          name: 'BOOKING_DB_PASSWORD' // the password of the MongoDB user booking-svc
          secureValue: bookingDbPassword
        }
        {
          name: 'MEMBERSHIP_DB_PASSWORD' // the password of the MongoDB user membership-svc
          secureValue: membershipDbPassword
        }
        {
          name: 'IDENTITY_DB_PASSWORD' // the password of the MongoDB user identity-svc
          secureValue: identityDbPassword
        }
        {
          name: 'NOTIFICATION_DB_PASSWORD' // the password of the MongoDB user notification-svc
          secureValue: notificationDbPassword
        }
        {
          name: 'TRAINING_DB_PASSWORD' // the password of the MongoDB user training-svc
          secureValue: trainingDbPassword
        }
      ]
      volumeMounts: [
        {
          name: 'mongodb-data'
          mountPath: '/data/db'
        }
        {
          name: 'mongodb-init'
          mountPath: '/docker-entrypoint-initdb.d'
          readOnly: true
        }
      ]
      livenessProbe: commandProbe(['mongosh', '--quiet', '--eval', 'quit(db.adminCommand("ping").ok ? 0 : 1)'], 30)
      readinessProbe: commandProbe(['mongosh', '--quiet', '--eval', 'quit(db.adminCommand("ping").ok ? 0 : 1)'], 10)
    }
  }
  {
    name: 'rabbitmq'
    properties: {
      image: rabbitmqImage
      resources: rabbitmqContainer
      ports: [
        {
          port: rabbitmqPort
          protocol: 'TCP'
        }
        {
          port: rabbitmqManagementPort
          protocol: 'TCP'
        }
      ]
      environmentVariables: [
        {
          name: 'RABBITMQ_DEFAULT_USER'
          value: rabbitmqUsername
        }
        {
          name: 'RABBITMQ_DEFAULT_PASS'
          secureValue: rabbitmqPassword
        }
      ]
      livenessProbe: commandProbe(['rabbitmq-diagnostics', '-q', 'check_port_connectivity'], 60)
      readinessProbe: commandProbe(['rabbitmq-diagnostics', '-q', 'check_port_connectivity'], 20)
    }
  }
  {
    // Dev mode, as in compose: deploy/compose/vault/start.sh starts the server and seeds it from these
    // variables on every start, because dev-mode Vault keeps its secrets in memory only (#17).
    name: 'vault'
    properties: {
      image: vaultImage
      command: [
        '/bin/sh'
        '/vault/config/start.sh'
      ]
      resources: smallContainer
      ports: [
        {
          port: vaultPort
          protocol: 'TCP'
        }
      ]
      environmentVariables: [
        {
          name: 'VAULT_DEV_ROOT_TOKEN_ID'
          secureValue: vaultRootToken
        }
        {
          name: 'VAULT_DEV_LISTEN_ADDRESS'
          value: '127.0.0.1:${vaultPort}' // the group's localhost; nothing outside it reaches Vault
        }
        {
          name: 'VAULT_ADDR'
          value: 'http://127.0.0.1:${vaultPort}'
        }
        {
          name: 'VAULT_TOKEN'
          secureValue: vaultRootToken
        }
        {
          name: 'SERVICE_DATABASES'
          value: serviceDatabases
        }
        {
          name: 'RABBITMQ_USERNAME'
          value: rabbitmqUsername
        }
        {
          name: 'RABBITMQ_PASSWORD'
          secureValue: rabbitmqPassword
        }
        {
          name: 'JWT_SIGNING_KEY'
          secureValue: jwtSigningKey
        }
        {
          name: 'SMTP_PASSWORD' // the Gmail app password; the seed writes it into secret/identity-svc as Smtp:Password (#1285)
          secureValue: smtpPassword
        }
        {
          name: 'BOOKING_DB_PASSWORD' // the password of the MongoDB user booking-svc
          secureValue: bookingDbPassword
        }
        {
          name: 'MEMBERSHIP_DB_PASSWORD' // the password of the MongoDB user membership-svc
          secureValue: membershipDbPassword
        }
        {
          name: 'IDENTITY_DB_PASSWORD' // the password of the MongoDB user identity-svc
          secureValue: identityDbPassword
        }
        {
          name: 'NOTIFICATION_DB_PASSWORD' // the password of the MongoDB user notification-svc
          secureValue: notificationDbPassword
        }
        {
          name: 'TRAINING_DB_PASSWORD' // the password of the MongoDB user training-svc
          secureValue: trainingDbPassword
        }
      ]
      volumeMounts: [
        {
          name: 'vault-scripts'
          mountPath: '/vault/config'
          readOnly: true
        }
      ]
      livenessProbe: commandProbe(['/bin/sh', '-c', 'vault status >/dev/null'], 10)
      readinessProbe: commandProbe(['/bin/sh', '-c', 'test -f /tmp/vault-seeded && vault status >/dev/null'], 5)
    }
  }
  {
    // The log store (#277): the services push their log lines here (Loki__Url). Its config is the compose file, and its
    // data is on the loki-data share. The image is distroless, so it is probed over HTTP, on /ready.
    name: 'loki'
    properties: {
      image: lokiImage
      command: [
        '/usr/bin/loki'
        '-config.file=/etc/loki/loki.yml'
      ]
      resources: monitoringContainer
      ports: [
        {
          port: lokiPort
          protocol: 'TCP'
        }
      ]
      volumeMounts: [
        {
          name: 'loki-config'
          mountPath: '/etc/loki'
          readOnly: true
        }
        {
          name: 'loki-data'
          mountPath: '/loki' // path_prefix in loki.yml
        }
      ]
      livenessProbe: healthProbe('/ready', lokiPort, 60)
      readinessProbe: healthProbe('/ready', lokiPort, 15)
    }
  }
  {
    // Dashboards and alert rules on Loki's log lines (#277), at /grafana/ through Nginx. The settings of its block in
    // deploy/compose/monitoring.yml, and its provisioning is deploy/compose/grafana/provisioning/, one secret volume
    // per folder (volumes below). Its database is on the grafana-data share.
    name: 'grafana'
    properties: {
      image: grafanaImage
      resources: monitoringContainer
      ports: [
        {
          port: grafanaPort
          protocol: 'TCP'
        }
      ]
      environmentVariables: [
        {
          name: 'GF_SECURITY_ADMIN_USER'
          value: grafanaAdminUsername
        }
        {
          // Set when Grafana creates its database: on the first start with an empty grafana-data share
          name: 'GF_SECURITY_ADMIN_PASSWORD'
          secureValue: grafanaAdminPassword
        }
        {
          // Served under /grafana/ behind Nginx, on the public address
          name: 'GF_SERVER_ROOT_URL'
          value: 'https://${fqdn}/grafana/'
        }
        {
          name: 'GF_SERVER_SERVE_FROM_SUB_PATH'
          value: 'true'
        }
        {
          name: 'GF_USERS_ALLOW_SIGN_UP'
          value: 'false'
        }
        {
          name: 'GF_ANALYTICS_REPORTING_ENABLED'
          value: 'false'
        }
        {
          name: 'GF_ANALYTICS_CHECK_FOR_UPDATES'
          value: 'false'
        }
        {
          name: 'GF_NEWS_NEWS_FEED_ENABLED'
          value: 'false'
        }
        {
          // Read by grafana/provisioning/datasources/loki.yml: the loki container (compose: http://loki:3100)
          name: 'LOKI_URL'
          value: 'http://127.0.0.1:${lokiPort}'
        }
        {
          // Read by grafana/provisioning/alerting/contact-points.yml (#1151). Azure has no address for the
          // group yet (#1151: only if the group wants it there), so it gets the same reserved .invalid
          // address as compose: the contact point provisions and alerts stay in Grafana.
          name: 'ALERT_EMAIL_ADDRESSES'
          value: 'alerts-not-configured@fitlife.invalid'
        }
      ]
      volumeMounts: [
        {
          name: 'grafana-alerting'
          mountPath: '/etc/grafana/provisioning/alerting'
          readOnly: true
        }
        {
          name: 'grafana-dashboards'
          mountPath: '/etc/grafana/provisioning/dashboards'
          readOnly: true
        }
        {
          name: 'grafana-datasources'
          mountPath: '/etc/grafana/provisioning/datasources'
          readOnly: true
        }
        {
          name: 'grafana-plugins'
          mountPath: '/etc/grafana/provisioning/plugins'
          readOnly: true
        }
        {
          name: 'grafana-data'
          mountPath: '/var/lib/grafana'
        }
      ]
      livenessProbe: healthProbe('/grafana/api/health', grafanaPort, 60)
      readinessProbe: healthProbe('/grafana/api/health', grafanaPort, 20)
    }
  }
]

// One container per entry of services. Each gets what the group's services share, then its own settings.
var serviceContainers = [
  for service in services: {
    name: containerNames[service.context]
    properties: {
      image: service.image
      resources: dotnetContainer
      ports: [
        {
          port: servicePorts[service.context]
          protocol: 'TCP'
        }
      ]
      environmentVariables: concat(
        [
          {
            name: 'ASPNETCORE_HTTP_PORTS'
            value: string(servicePorts[service.context])
          }
          {
            // Its log lines go to the loki container (#277), as in compose
            name: 'Loki__Url'
            value: 'http://127.0.0.1:${lokiPort}'
          }
        ],
        contains(readsNoSecret, service.context) ? [] : [
          {
            // Its secret, secret/<context>-svc, from the Vault container in this group (#17). The service
            // waits for Vault and the seed job itself (Vault:WaitSeconds), as in compose.
            name: 'Vault__Address'
            value: 'http://127.0.0.1:${vaultPort}'
          }
          {
            name: 'Vault__Token'
            secureValue: vaultRootToken
          }
          {
            // Its database and user are in appsettings.json, the password in its Vault secret (#17). The group's MongoDB.
            name: 'MongoDb__Host'
            value: '127.0.0.1'
          }
          {
            name: 'MongoDb__Port'
            value: string(mongoPort)
          }
        ],
        serviceSettings[service.context]
      )
      livenessProbe: healthProbe(contains(liveEndpointServices, service.context) ? '/health/live' : '/health', servicePorts[service.context], 30)
      readinessProbe: healthProbe('/health', servicePorts[service.context], 10)
    }
  }
]

resource storageAccount 'Microsoft.Storage/storageAccounts@2025-06-01' existing = {
  name: storageAccountName
}

resource containerGroup 'Microsoft.ContainerInstance/containerGroups@2025-09-01' = {
  name: 'fitlife'
  location: location
  properties: {
    osType: 'Linux'
    sku: 'Standard'
    restartPolicy: 'Always'
    imageRegistryCredentials: [
      {
        server: 'index.docker.io'
        username: dockerHubUsername
        password: dockerHubToken
      }
    ]
    ipAddress: {
      type: 'Public'
      dnsNameLabel: dnsNameLabel
      ports: [
        {
          port: 443
          protocol: 'TCP'
        }
      ]
    }
    containers: concat(filter(containerDefinitions, c => includeMemberPortal || c.name != 'member-portal'), serviceContainers)
    volumes: [
      {
        // One source for the gateway config: the compose template, mounted as a file, plus Azure's TLS (ADR 013).
        name: 'nginx-templates'
        secret: {
          'default.conf.template': loadFileAsBase64('../../compose/nginx/default.conf.template')
          'acme.conf.template': loadFileAsBase64('../nginx/acme.conf.template')
          'tls.listen.template': loadFileAsBase64('../nginx/tls.listen.template')
        }
      }
      {
        // The compose init script: one database and one user per service.
        name: 'mongodb-init'
        secret: {
          '01-service-users.js': loadFileAsBase64('../../compose/mongodb/init/01-service-users.js')
        }
      }
      {
        // The compose start and seed scripts, so Vault is set up the same way in both environments.
        name: 'vault-scripts'
        secret: {
          'start.sh': loadFileAsBase64('../../compose/vault/start.sh')
          'seed.sh': loadFileAsBase64('../../compose/vault/seed.sh')
        }
      }
      {
        // Loki's config: the compose file (#277).
        name: 'loki-config'
        secret: {
          'loki.yml': loadFileAsBase64('../../compose/loki/loki.yml')
        }
      }
      {
        // Grafana's provisioning: the compose files, one secret volume per folder of deploy/compose/grafana/provisioning/
        // (#277). A secret volume holds files but no subfolders. topology.test.sh fails for a file of that folder
        // that isn't here.
        name: 'grafana-alerting'
        secret: {
          'contact-points.yml': loadFileAsBase64('../../compose/grafana/provisioning/alerting/contact-points.yml')
          'error-rate.yml': loadFileAsBase64('../../compose/grafana/provisioning/alerting/error-rate.yml')
          'latency.yml': loadFileAsBase64('../../compose/grafana/provisioning/alerting/latency.yml')
          'notification-policies.yml': loadFileAsBase64('../../compose/grafana/provisioning/alerting/notification-policies.yml')
          'server-errors.yml': loadFileAsBase64('../../compose/grafana/provisioning/alerting/server-errors.yml')
        }
      }
      {
        name: 'grafana-dashboards'
        secret: {
          'fitlife.yml': loadFileAsBase64('../../compose/grafana/provisioning/dashboards/fitlife.yml')
          'logs.json': loadFileAsBase64('../../compose/grafana/provisioning/dashboards/logs.json')
        }
      }
      {
        name: 'grafana-datasources'
        secret: {
          'loki.yml': loadFileAsBase64('../../compose/grafana/provisioning/datasources/loki.yml')
        }
      }
      {
        name: 'grafana-plugins'
        secret: {
          'README.md': loadFileAsBase64('../../compose/grafana/provisioning/plugins/README.md')
        }
      }
      {
        name: 'acme-data'
        azureFile: {
          shareName: acmeShareName
          storageAccountName: storageAccount.name
          storageAccountKey: storageAccount.listKeys().keys[0].value
        }
      }
      {
        // MongoDB's data directory lives as long as the group (#650): a container restart keeps it, a stop empties it.
        // On the next start MongoDB runs its init script again and the services seed the demo data (README "Demo data").
        // Azure Files write operations were the biggest cost of the deployment (research/2026-11-28-azure-costs.md A3).
        name: 'mongodb-data'
        emptyDir: {}
      }
      {
        name: 'loki-data'
        azureFile: {
          shareName: lokiShareName
          storageAccountName: storageAccount.name
          storageAccountKey: storageAccount.listKeys().keys[0].value
        }
      }
      {
        name: 'grafana-data'
        azureFile: {
          shareName: grafanaShareName
          storageAccountName: storageAccount.name
          storageAccountKey: storageAccount.listKeys().keys[0].value
        }
      }
    ]
  }
}

@description('The public HTTPS address of the gateway.')
output publicUrl string = 'https://${containerGroup.properties.ipAddress.?fqdn ?? fqdn}'
