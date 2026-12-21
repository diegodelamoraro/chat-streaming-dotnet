// Presupuesto mensual del grupo de recursos con avisos por email (tarea 10.4).
// Una demo pública con registro abierto puede consumir tokens y recursos: avisa al 80 % del gasto real
// y cuando la previsión del mes supera el 100 %.

@description('Importe mensual del presupuesto, en la moneda de facturación de la suscripción.')
param amount int = 20

@description('Email que recibe los avisos del presupuesto.')
param contactEmail string

@description('Primer día del mes actual: los presupuestos deben empezar el día 1.')
param startDate string = utcNow('yyyy-MM-01')

resource budget 'Microsoft.Consumption/budgets@2023-11-01' = {
  name: 'chatstream-monthly-budget'
  properties: {
    category: 'Cost'
    amount: amount
    timeGrain: 'Monthly'
    timePeriod: {
      startDate: startDate
    }
    notifications: {
      actualOver80Percent: {
        enabled: true
        operator: 'GreaterThanOrEqualTo'
        threshold: 80
        thresholdType: 'Actual'
        contactEmails: [contactEmail]
      }
      forecastOver100Percent: {
        enabled: true
        operator: 'GreaterThanOrEqualTo'
        threshold: 100
        thresholdType: 'Forecasted'
        contactEmails: [contactEmail]
      }
    }
  }
}

output budgetName string = budget.name
