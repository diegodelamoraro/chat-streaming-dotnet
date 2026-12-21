import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { jsonResponse, mockFetch } from '../test/fetchMock'
import { ApiError, REFRESH_TOKEN_KEY, apiJson, login, logout, resetClientForTests, session } from './client'

// Tarea 9.1 — token en memoria, refresh en localStorage y reintento tras 401.

const tokens = (n: number) => ({ tokenType: 'Bearer', accessToken: `acceso-${n}`, expiresIn: 900, refreshToken: `renovacion-${n}` })

beforeEach(() => resetClientForTests())
afterEach(() => vi.unstubAllGlobals())

describe('inicio de sesión', () => {
  it('guarda el token de acceso solo en memoria y el de renovación en localStorage', async () => {
    const calls = mockFetch((url) => (url === '/api/auth/login' ? jsonResponse(tokens(1)) : jsonResponse({ ok: true })))

    await login('ana@example.com', 'clave-segura-1')
    await apiJson('/api/models')

    expect(localStorage.getItem(REFRESH_TOKEN_KEY)).toBe('renovacion-1')
    expect(JSON.stringify({ ...localStorage })).not.toContain('acceso-1')
    expect(calls[1].authorization).toBe('Bearer acceso-1')
    expect(session.isSignedIn()).toBe(true)
  })

  it('con credenciales inválidas lanza ApiError con el mensaje genérico de la API', async () => {
    mockFetch(() => jsonResponse({ status: 401, detail: 'Email o contraseña incorrectos.' }, 401))

    const error = await login('ana@example.com', 'mala').catch((e: unknown) => e)

    expect(error).toBeInstanceOf(ApiError)
    expect((error as ApiError).message).toBe('Email o contraseña incorrectos.')
    expect(session.isSignedIn()).toBe(false)
  })
})

describe('renovación tras 401', () => {
  it('renueva el token y reintenta la petición una vez', async () => {
    let modelsCalls = 0
    const calls = mockFetch((url) => {
      if (url === '/api/auth/login') return jsonResponse(tokens(1))
      if (url === '/api/auth/refresh') return jsonResponse(tokens(2))
      modelsCalls++
      return modelsCalls === 1 ? new Response(null, { status: 401 }) : jsonResponse({ models: [] })
    })
    await login('ana@example.com', 'clave-segura-1')

    const result = await apiJson<{ models: [] }>('/api/models')

    expect(result).toEqual({ models: [] })
    expect(calls.map((c) => c.url)).toEqual(['/api/auth/login', '/api/models', '/api/auth/refresh', '/api/models'])
    expect(JSON.parse(calls[2].body!)).toEqual({ refreshToken: 'renovacion-1' })
    expect(calls[3].authorization).toBe('Bearer acceso-2')
    expect(localStorage.getItem(REFRESH_TOKEN_KEY)).toBe('renovacion-2')
  })

  it('si la renovación falla cierra la sesión y avisa a los suscriptores', async () => {
    mockFetch((url) => {
      if (url === '/api/auth/login') return jsonResponse(tokens(1))
      return new Response(null, { status: 401 })
    })
    await login('ana@example.com', 'clave-segura-1')
    const changes: boolean[] = []
    session.subscribe((signedIn) => changes.push(signedIn))

    const error = await apiJson('/api/models').catch((e: unknown) => e)

    expect((error as ApiError).status).toBe(401)
    expect(session.isSignedIn()).toBe(false)
    expect(localStorage.getItem(REFRESH_TOKEN_KEY)).toBeNull()
    expect(changes).toEqual([false])
  })

  it('no reintenta más de una vez si la petición sigue devolviendo 401', async () => {
    const calls = mockFetch((url) => {
      if (url === '/api/auth/login') return jsonResponse(tokens(1))
      if (url === '/api/auth/refresh') return jsonResponse(tokens(2))
      return new Response(null, { status: 401 })
    })
    await login('ana@example.com', 'clave-segura-1')

    await apiJson('/api/models').catch(() => undefined)

    expect(calls.filter((c) => c.url === '/api/models')).toHaveLength(2)
    expect(session.isSignedIn()).toBe(false)
  })

  it('varias peticiones con 401 a la vez comparten una sola renovación', async () => {
    const seen = new Set<string>()
    const calls = mockFetch((url, init) => {
      if (url === '/api/auth/login') return jsonResponse(tokens(1))
      if (url === '/api/auth/refresh') return jsonResponse(tokens(2))
      const auth = new Headers(init.headers).get('Authorization')
      seen.add(auth ?? '')
      return auth === 'Bearer acceso-2' ? jsonResponse({}) : new Response(null, { status: 401 })
    })
    await login('ana@example.com', 'clave-segura-1')

    await Promise.all([apiJson('/api/models'), apiJson('/api/usage'), apiJson('/api/conversations')])

    expect(calls.filter((c) => c.url === '/api/auth/refresh')).toHaveLength(1)
  })

  it('al recargar la página renueva con el token guardado antes de la primera petición', async () => {
    localStorage.setItem(REFRESH_TOKEN_KEY, 'renovacion-guardada')
    const calls = mockFetch((url) => (url === '/api/auth/refresh' ? jsonResponse(tokens(3)) : jsonResponse({})))

    await apiJson('/api/conversations')

    expect(calls.map((c) => c.url)).toEqual(['/api/auth/refresh', '/api/conversations'])
    expect(calls[1].authorization).toBe('Bearer acceso-3')
  })
})

describe('cierre de sesión', () => {
  it('borra los tokens y las peticiones siguientes van sin Authorization', async () => {
    const calls = mockFetch((url) => (url === '/api/auth/login' ? jsonResponse(tokens(1)) : new Response(null, { status: 401 })))
    await login('ana@example.com', 'clave-segura-1')

    logout()
    await apiJson('/api/models').catch(() => undefined)

    expect(localStorage.getItem(REFRESH_TOKEN_KEY)).toBeNull()
    expect(session.isSignedIn()).toBe(false)
    expect(calls.at(-1)!.authorization).toBeNull()
  })
})

describe('errores de la API', () => {
  it('usa los mensajes de validación de ProblemDetails', async () => {
    mockFetch(() => jsonResponse({ status: 400, errors: { title: ['El título debe tener entre 1 y 100 caracteres.'] } }, 400))

    const error = (await apiJson('/api/conversations', { method: 'POST', body: '{}' }).catch((e: unknown) => e)) as ApiError

    expect(error.status).toBe(400)
    expect(error.message).toBe('El título debe tener entre 1 y 100 caracteres.')
  })
})
