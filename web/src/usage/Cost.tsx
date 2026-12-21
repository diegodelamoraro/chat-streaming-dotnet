import { formatUsd } from '../format'

export const ESTIMATE_EXPLANATION =
  'Estimación calculada con los precios configurados para cada modelo; no es una factura del proveedor.'

/** Todo coste que muestra la interfaz va acompañado de la etiqueta "estimado" (spec usage-tracking). */
export function Cost({ value }: { value: number | null | undefined }) {
  return (
    <span className="cost" title={ESTIMATE_EXPLANATION}>
      {formatUsd(value)} <span className="estimate-tag">estimado</span>
    </span>
  )
}
