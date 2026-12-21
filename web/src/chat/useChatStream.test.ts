import { act, renderHook, waitFor } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { resetClientForTests } from '../api/client'
import { jsonResponse, mockFetch, sseEvent, sseResponse } from '../test/fetchMock'
import { CONNECTION_LOST_MESSAGE, useChatStream } from './useChatStream'

// Tarea 9.3 — hook useChatStream con stop() mediante AbortController.

const done = { messageId: 'm1', status: 'completed', inputTokens: 1200, outputTokens: 300, costUsd: 0.0054 }

beforeEach(() => resetClientForTests())
afterEach(() => vi.unstubAllGlobals())

describe('useChatStream', () => {
  it('acumula los fragmentos a medida que llegan y termina con el evento done', async () => {
    const body = sseEvent('delta', { text: 'Hola' }) + sseEvent('delta', { text: ', ¿qué tal?' }) + sseEvent('done', done)
    // Cortes arbitrarios: un evento partido entre dos fragmentos.
    const calls = mockFetch(() => sseResponse([body.slice(0, 20), body.slice(20, 61), body.slice(61)], { delayMs: 5 }))
    const finished = vi.fn()
    const { result } = renderHook(() => useChatStream({ onFinished: finished }))

    act(() => void result.current.send('c1', 'Hola'))
    expect(result.current.status).toBe('streaming')
    expect(result.current.pendingUserMessage).toBe('Hola')

    await waitFor(() => expect(result.current.status).toBe('done'))
    expect(result.current.text).toBe('Hola, ¿qué tal?')
    expect(result.current.done).toEqual(done)
    expect(result.current.accepted).toBe(true)
    expect(finished).toHaveBeenCalledOnce()
    expect(calls[0]).toMatchObject({ url: '/api/conversations/c1/messages', method: 'POST' })
    expect(JSON.parse(calls[0].body!)).toEqual({ content: 'Hola' })
  })

  it('muestra el texto parcial antes de que termine la respuesta', async () => {
    mockFetch(() => sseResponse([sseEvent('delta', { text: 'Primero' }), sseEvent('delta', { text: ' segundo' }), sseEvent('done', done)], { delayMs: 40 }))
    const { result } = renderHook(() => useChatStream())

    act(() => void result.current.send('c1', 'Hola'))

    await waitFor(() => expect(result.current.text).toBe('Primero'))
    expect(result.current.status).toBe('streaming')
    await waitFor(() => expect(result.current.status).toBe('done'))
  })

  it('stop() aborta la petición y deja el estado en cancelado con el texto recibido', async () => {
    let signal: AbortSignal | undefined
    mockFetch((_url, init) => {
      signal = init.signal ?? undefined
      return sseResponse(
        [sseEvent('delta', { text: 'Uno' }), sseEvent('delta', { text: ' dos' }), sseEvent('delta', { text: ' tres' }), sseEvent('done', done)],
        { delayMs: 50, signal: init.signal ?? undefined },
      )
    })
    const { result } = renderHook(() => useChatStream())

    act(() => void result.current.send('c1', 'Cuenta'))
    await waitFor(() => expect(result.current.text).toBe('Uno'))
    act(() => result.current.stop())

    await waitFor(() => expect(result.current.status).toBe('cancelled'))
    expect(signal?.aborted).toBe(true)
    expect(result.current.text.startsWith('Uno')).toBe(true)
    expect(result.current.done).toBeNull()
  })

  it('con un evento error termina en error con el mensaje para el usuario', async () => {
    mockFetch(() => sseResponse([sseEvent('delta', { text: 'Parcial' }), sseEvent('error', { messageId: 'm1', message: 'Inténtalo de nuevo en unos momentos.' })]))
    const { result } = renderHook(() => useChatStream())

    act(() => void result.current.send('c1', 'Hola'))

    await waitFor(() => expect(result.current.status).toBe('error'))
    expect(result.current.error).toBe('Inténtalo de nuevo en unos momentos.')
    expect(result.current.text).toBe('Parcial')
  })

  it('un 409 antes del flujo se muestra con el detalle de la API', async () => {
    mockFetch(() => jsonResponse({ status: 409, title: 'Ya hay una respuesta en curso', detail: 'Espera a que termine la respuesta actual o detenla antes de enviar otro mensaje.' }, 409))
    const { result } = renderHook(() => useChatStream())

    act(() => void result.current.send('c1', 'Hola'))

    await waitFor(() => expect(result.current.status).toBe('error'))
    expect(result.current.error).toContain('Espera a que termine')
    expect(result.current.accepted).toBe(false)
  })

  it('un 400 muestra el mensaje de validación', async () => {
    mockFetch(() => jsonResponse({ status: 400, errors: { content: ['El mensaje debe tener entre 1 y 8000 caracteres.'] } }, 400))
    const { result } = renderHook(() => useChatStream())

    act(() => void result.current.send('c1', ' '))

    await waitFor(() => expect(result.current.status).toBe('error'))
    expect(result.current.error).toBe('El mensaje debe tener entre 1 y 8000 caracteres.')
  })

  it('si el flujo se corta sin evento final lo indica como error de conexión', async () => {
    mockFetch(() => sseResponse([sseEvent('delta', { text: 'Hola' })]))
    const { result } = renderHook(() => useChatStream())

    act(() => void result.current.send('c1', 'Hola'))

    await waitFor(() => expect(result.current.status).toBe('error'))
    expect(result.current.error).toBe(CONNECTION_LOST_MESSAGE)
  })

  it('al desmontar aborta la respuesta en curso', async () => {
    let signal: AbortSignal | undefined
    mockFetch((_url, init) => {
      signal = init.signal ?? undefined
      return sseResponse([sseEvent('delta', { text: 'Uno' }), sseEvent('done', done)], { delayMs: 100, signal: init.signal ?? undefined })
    })
    const { result, unmount } = renderHook(() => useChatStream())

    act(() => void result.current.send('c1', 'Hola'))
    await waitFor(() => expect(signal).toBeDefined())
    unmount()

    await waitFor(() => expect(signal?.aborted).toBe(true))
  })
})
