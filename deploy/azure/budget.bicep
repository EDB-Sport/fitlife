// A monthly cost budget with e-mail alerts on the subscription (section 9a, issues #10 and #655).
// Run by a person with rights on the subscription, once per Enabled subscription, never by the deploy workflow.
// A Disabled one answers ReadOnlyDisabledSubscription, so don't run it there (deploy/azure/README.md, "One-time setup"):
//   az deployment sub create --subscription <id> --location switzerlandnorth --template-file deploy/azure/budget.bicep \
//     --parameters amount=<credit minus a margin> contactEmails='["someone@example.com"]'
// Budgets only send mail; the subscription's spending limit is what stops resources.
targetScope = 'subscription'

@description('Budget name.')
param budgetName string = 'fitlife-monthly'

@description('Monthly budget in the subscription\'s billing currency: its credit minus a margin. No default, so each subscription\'s run passes its own.')
@minValue(1)
param amount int

@description('Who gets the alert e-mails. Passed on the command line, so no address is committed.')
@minLength(1)
param contactEmails string[]

@description('First day of the budget period. Defaults to the first of the current month.')
param startDate string = utcNow('yyyy-MM-01')

resource budget 'Microsoft.Consumption/budgets@2026-06-01' = {
  name: budgetName
  properties: {
    category: 'Cost'
    amount: amount
    timeGrain: 'Monthly'
    timePeriod: {
      startDate: startDate
    }
    notifications: {
      // The owner's limits (#655): actual 10, 25, 50 and 90 %, and forecast 100 %.
      actualOver10Percent: {
        enabled: true
        operator: 'GreaterThan'
        threshold: 10
        thresholdType: 'Actual'
        contactEmails: contactEmails
      }
      actualOver25Percent: {
        enabled: true
        operator: 'GreaterThan'
        threshold: 25
        thresholdType: 'Actual'
        contactEmails: contactEmails
      }
      actualOver50Percent: {
        enabled: true
        operator: 'GreaterThan'
        threshold: 50
        thresholdType: 'Actual'
        contactEmails: contactEmails
      }
      actualOver90Percent: {
        enabled: true
        operator: 'GreaterThan'
        threshold: 90
        thresholdType: 'Actual'
        contactEmails: contactEmails
      }
      forecastOver100Percent: {
        enabled: true
        operator: 'GreaterThan'
        threshold: 100
        thresholdType: 'Forecasted'
        contactEmails: contactEmails
      }
    }
  }
}
