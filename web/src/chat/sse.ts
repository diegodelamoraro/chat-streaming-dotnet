/**
 * Parser de Server-Sent Events para leer la respuesta de un POST con fetch (EventSource solo admite GET
 * y no permite la cabecera Authorization). Los fragmentos de red pueden cortar una línea o un evento
 * por cualquier punto, incluido entre "\r" y "\n": el parser acumula hasta tener líneas completas.
 */

export interface SseMessage {
  event: string
  data: string
}

export class SseParser {
  private buffer = ''
  private eventType = ''
  private data: string[] = []
  private readonly onMessage: (message: SseMessage) => void

  constructor(onMessage: (message: SseMessage) => void) {
    this.onMessage = onMessage
  }

  push(chunk: string) {
    this.buffer += chunk
    for (;;) {
      const match = /\r\n|\r|\n/.exec(this.buffer)
      if (!match) return
      // Un "\r" al final puede ser la primera mitad de "\r\n": se espera al siguiente fragmento.
      if (match[0] === '\r' && match.index === this.buffer.length - 1) return
      const line = this.buffer.slice(0, match.index)
      this.buffer = this.buffer.slice(match.index + match[0].length)
      this.processLine(line)
    }
  }

  /** Fin del flujo: procesa la última línea si no terminaba en salto de línea y despacha lo pendiente. */
  end() {
    if (this.buffer.length > 0) {
      const line = this.buffer.replace(/\r$/, '')
      this.buffer = ''
      this.processLine(line)
    }
    this.dispatch()
  }

  private processLine(line: string) {
    if (line === '') {
      this.dispatch()
      return
    }
    if (line.startsWith(':')) return // Comentario (p. ej. keep-alive).

    const colon = line.indexOf(':')
    const field = colon === -1 ? line : line.slice(0, colon)
    let value = colon === -1 ? '' : line.slice(colon + 1)
    if (value.startsWith(' ')) value = value.slice(1)

    if (field === 'event') this.eventType = value
    else if (field === 'data') this.data.push(value)
  }

  private dispatch() {
    if (this.data.length > 0) {
      this.onMessage({ event: this.eventType || 'message', data: this.data.join('\n') })
    }
    this.eventType = ''
    this.data = []
  }
}

/** Lee un cuerpo de respuesta como SSE hasta el final. Si la petición se aborta, lanza AbortError. */
export async function readSse(body: ReadableStream<Uint8Array>, onMessage: (message: SseMessage) => void) {
  const reader = body.getReader()
  const decoder = new TextDecoder()
  const parser = new SseParser(onMessage)
  try {
    for (;;) {
      const { done, value } = await reader.read()
      if (done) break
      parser.push(decoder.decode(value, { stream: true }))
    }
    parser.push(decoder.decode())
    parser.end()
  } finally {
    reader.releaseLock()
  }
}
