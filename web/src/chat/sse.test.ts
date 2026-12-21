import { describe, expect, it } from 'vitest'
import { type SseMessage, SseParser, readSse } from './sse'

// Tarea 9.3 — parser SSE: fragmentos partidos, eventos done y error.

function parse(chunks: string[]): SseMessage[] {
  const messages: SseMessage[] = []
  const parser = new SseParser((m) => messages.push(m))
  for (const chunk of chunks) parser.push(chunk)
  parser.end()
  return messages
}

const stream = 'event: delta\ndata: {"text":"Hola"}\n\nevent: delta\ndata: {"text":", mundo"}\n\n' +
  'event: done\ndata: {"messageId":"m1","status":"completed","inputTokens":10,"outputTokens":3,"costUsd":0.000003}\n\n'

describe('SseParser', () => {
  it('lee eventos delta y done completos', () => {
    const messages = parse([stream])

    expect(messages.map((m) => m.event)).toEqual(['delta', 'delta', 'done'])
    expect(JSON.parse(messages[0].data)).toEqual({ text: 'Hola' })
    expect(JSON.parse(messages[2].data).status).toBe('completed')
  })

  it('da el mismo resultado aunque el flujo llegue partido en cualquier punto', () => {
    const expected = parse([stream])

    for (let size = 1; size <= 7; size++) {
      const chunks = stream.match(new RegExp(`[\\s\\S]{1,${size}}`, 'g'))!
      expect(parse(chunks)).toEqual(expected)
    }
  })

  it('admite CRLF y CR como fin de línea, también partidos entre fragmentos', () => {
    const crlf = stream.replaceAll('\n', '\r\n')
    const cr = stream.replaceAll('\n', '\r')
    const expected = parse([stream])

    expect(parse([crlf])).toEqual(expected)
    expect(parse([cr])).toEqual(expected)
    // "\r" al final de un fragmento y "\n" al principio del siguiente: un solo salto de línea.
    expect(parse(['event: delta\r', '\ndata: {"text":"a"}\r', '\n\r', '\n'])).toEqual([{ event: 'delta', data: '{"text":"a"}' }])
  })

  it('lee el evento error', () => {
    const messages = parse(['event: delta\ndata: {"text":"Hola"}\n\n', 'event: error\ndata: {"messageId":"m1","message":"Inténtalo de nuevo en unos momentos."}\n\n'])

    expect(messages.map((m) => m.event)).toEqual(['delta', 'error'])
    expect(JSON.parse(messages[1].data).message).toContain('en unos momentos')
  })

  it('une varias líneas data con salto de línea e ignora comentarios', () => {
    expect(parse([': keep-alive\n', 'data: uno\ndata: dos\n\n'])).toEqual([{ event: 'message', data: 'uno\ndos' }])
  })

  it('despacha el último evento aunque el flujo no termine en línea en blanco', () => {
    expect(parse(['event: done\ndata: {}'])).toEqual([{ event: 'done', data: '{}' }])
  })

  it('no despacha eventos sin data', () => {
    expect(parse(['event: delta\n\n'])).toEqual([])
  })
})

describe('readSse', () => {
  it('decodifica UTF-8 aunque un carácter quede partido entre fragmentos', async () => {
    const bytes = new TextEncoder().encode('event: delta\ndata: {"text":"¿Qué tal? 😊"}\n\n')
    const body = new ReadableStream<Uint8Array>({
      start(controller) {
        for (let i = 0; i < bytes.length; i += 3) controller.enqueue(bytes.slice(i, i + 3))
        controller.close()
      },
    })
    const messages: SseMessage[] = []

    await readSse(body, (m) => messages.push(m))

    expect(JSON.parse(messages[0].data).text).toBe('¿Qué tal? 😊')
  })
})
