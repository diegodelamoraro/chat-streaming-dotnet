import { useCallback, useEffect, useRef, useState } from 'react'
import { apiFetch, jsonInit, problemMessage, readProblem } from '../api/client'
import type { DeltaEvent, DoneEvent, ErrorEvent } from '../api/types'
import { readSse } from './sse'

export type ChatStreamStatus = 'idle' | 'streaming' | 'done' | 'error' | 'cancelled'

export interface ChatStreamState {
  status: ChatStreamStatus
  /** Mensaje del usuario en curso, para mostrarlo antes de que la API lo devuelva en el historial. */
  pendingUserMessage: string | null
  /** Texto acumulado de la respuesta. */
  text: string
  done: DoneEvent | null
  error: string | null
  /** La API aceptó el mensaje (respondió 200 y abrió el flujo): el mensaje del usuario quedó guardado. */
  accepted: boolean
}

const IDLE: ChatStreamState = { status: 'idle', pendingUserMessage: null, text: '', done: null, error: null, accepted: false }

export const CONNECTION_LOST_MESSAGE = 'Se perdió la conexión antes de terminar la respuesta.'

/**
 * Envía un mensaje y lee la respuesta SSE (delta → done | error), acumulando el texto a medida que llega.
 * `stop()` aborta la petición con AbortController: la API detiene la generación y guarda el parcial.
 */
export function useChatStream(options: { onFinished?: (state: ChatStreamState) => void } = {}) {
  const [state, setState] = useState<ChatStreamState>(IDLE)
  const controllerRef = useRef<AbortController | null>(null)
  const onFinishedRef = useRef(options.onFinished)
  useEffect(() => {
    onFinishedRef.current = options.onFinished
  })

  // Si el componente se desmonta (p. ej. se cambia de conversación) se aborta la respuesta en curso.
  // El aborto se aplaza un instante: en desarrollo, StrictMode desmonta y vuelve a montar el componente
  // de inmediato, y esa simulación no debe cortar una respuesta recién iniciada.
  const pendingAbortRef = useRef<ReturnType<typeof setTimeout> | null>(null)
  useEffect(() => {
    if (pendingAbortRef.current !== null) clearTimeout(pendingAbortRef.current)
    pendingAbortRef.current = null
    return () => {
      pendingAbortRef.current = setTimeout(() => controllerRef.current?.abort(), 0)
    }
  }, [])

  const send = useCallback(async (conversationId: string, content: string) => {
    controllerRef.current?.abort()
    const controller = new AbortController()
    controllerRef.current = controller

    let text = ''
    let accepted = false
    let final: Partial<ChatStreamState> | null = null
    setState({ ...IDLE, status: 'streaming', pendingUserMessage: content })

    try {
      const response = await apiFetch(
        `/api/conversations/${conversationId}/messages`,
        jsonInit({ method: 'POST', body: JSON.stringify({ content }), signal: controller.signal }),
      )

      // Errores previos al flujo (400, 404, 409): respuesta HTTP normal con ProblemDetails.
      if (!response.ok || !response.body) {
        final = { status: 'error', error: problemMessage(response.status, await readProblem(response)) }
      } else {
        accepted = true
        setState((s) => ({ ...s, accepted: true }))
        await readSse(response.body, (message) => {
          if (message.event === 'delta') {
            text += (JSON.parse(message.data) as DeltaEvent).text
            const current = text
            setState((s) => ({ ...s, text: current }))
          } else if (message.event === 'done') {
            final = { status: 'done', done: JSON.parse(message.data) as DoneEvent }
          } else if (message.event === 'error') {
            final = { status: 'error', error: (JSON.parse(message.data) as ErrorEvent).message }
          }
        })
        final ??= controller.signal.aborted
          ? { status: 'cancelled' }
          : { status: 'error', error: CONNECTION_LOST_MESSAGE }
      }
    } catch {
      final = controller.signal.aborted
        ? { status: 'cancelled' }
        : { status: 'error', error: 'No se pudo conectar con el servidor. Inténtalo de nuevo.' }
    }

    if (controllerRef.current === controller) controllerRef.current = null
    const result: ChatStreamState = { ...IDLE, pendingUserMessage: content, text, accepted, ...final }
    setState(result)
    onFinishedRef.current?.(result)
  }, [])

  const stop = useCallback(() => controllerRef.current?.abort(), [])
  const reset = useCallback(() => setState(IDLE), [])

  return { ...state, send, stop, reset }
}
