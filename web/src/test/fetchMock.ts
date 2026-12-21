import { vi } from 'vitest'

/** Respuesta JSON para simular la API. */
export function jsonResponse(body: unknown, status = 200): Response {
  return new Response(body === undefined ? null : JSON.stringify(body), {
    status,
    headers: { 'Content-Type': status >= 400 ? 'application/problem+json' : 'application/json' },
  })
}

/** Respuesta SSE que emite los fragmentos indicados (cada uno puede cortar eventos por la mitad). */
export function sseResponse(chunks: string[], options: { delayMs?: number; signal?: AbortSignal } = {}): Response {
  const encoder = new TextEncoder()
  const stream = new ReadableStream<Uint8Array>({
    async start(controller) {
      const abort = () => controller.error(new DOMException('Aborted', 'AbortError'))
      options.signal?.addEventListener('abort', abort)
      try {
        for (const chunk of chunks) {
          if (options.delayMs) await new Promise((r) => setTimeout(r, options.delayMs))
          if (options.signal?.aborted) return
          controller.enqueue(encoder.encode(chunk))
        }
        controller.close()
      } catch {
        // El flujo ya se cerró por abortar.
      }
    },
  })
  return new Response(stream, { status: 200, headers: { 'Content-Type': 'text/event-stream' } })
}

export function sseEvent(event: string, data: unknown): string {
  return `event: ${event}\ndata: ${JSON.stringify(data)}\n\n`
}

type Handler = (url: string, init: RequestInit) => Response | Promise<Response>

/** Sustituye fetch por un manejador y registra cada llamada (URL, método y cabecera Authorization). */
export function mockFetch(handler: Handler) {
  const calls: { url: string; method: string; authorization: string | null; body: string | null }[] = []
  const fn = vi.fn(async (input: RequestInfo | URL, init: RequestInit = {}) => {
    const url = typeof input === 'string' ? input : input.toString()
    calls.push({
      url,
      method: init.method ?? 'GET',
      authorization: new Headers(init.headers).get('Authorization'),
      body: typeof init.body === 'string' ? init.body : null,
    })
    return handler(url, init)
  })
  vi.stubGlobal('fetch', fn)
  return calls
}
