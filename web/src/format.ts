const tokens = new Intl.NumberFormat('es-ES')

export function formatTokens(value: number | null | undefined): string {
  return value === null || value === undefined ? '—' : tokens.format(value)
}

/** Los costes por mensaje son de fracciones de céntimo: se muestran con hasta 6 decimales. */
export function formatUsd(value: number | null | undefined): string {
  if (value === null || value === undefined) return '—'
  if (value === 0) return '$0'
  const decimals = value >= 1 ? 2 : value >= 0.01 ? 4 : 6
  return `$${value.toFixed(decimals)}`
}

export function formatDate(iso: string): string {
  return new Date(iso).toLocaleString('es-ES', { dateStyle: 'short', timeStyle: 'short' })
}
