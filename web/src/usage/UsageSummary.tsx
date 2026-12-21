import { useQuery } from '@tanstack/react-query'
import { api, queryKeys } from '../api/endpoints'
import type { UsagePeriod } from '../api/types'
import { formatTokens } from '../format'
import { Cost } from './Cost'

function Period({ label, period }: { label: string; period: UsagePeriod }) {
  return (
    <div className="usage-period">
      <div className="usage-label">{label}</div>
      <div>
        <Cost value={period.costUsd} />
      </div>
      <div className="muted">
        {period.responses} respuestas · {formatTokens(period.inputTokens)} / {formatTokens(period.outputTokens)} tokens
      </div>
    </div>
  )
}

export function UsageSummary() {
  const usage = useQuery({ queryKey: queryKeys.usage, queryFn: api.getUsage })
  if (!usage.data) return null
  return (
    <section className="usage" aria-label="Tu consumo">
      <Period label="Este mes" period={usage.data.currentMonth} />
      <Period label="Total" period={usage.data.total} />
    </section>
  )
}
